// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.IO.Compression;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Security;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Build.Evaluation;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using Microsoft.DotNet.Build.Tasks;

namespace Microsoft.CoreSdkTasks.Tests;

[TestClass]
// The actual-target checks use MSBuild's process-wide in-process build state.
[DoNotParallelize]
public partial class LegacyWindowsSdkLayoutTests : SdkTest
{
    [TestMethod]
    public void PlannerSelectsPortedComponentsAndPreservesReferenceAssemblies()
    {
        Fixture fixture = CreateFixture();
        GetLegacyWindowsSdkLayout task = fixture.CreateTask();
        task.Execute().Should().BeTrue();
        Dictionary<string, string> files = task.Files.ToDictionary(
            item => Path.GetRelativePath(fixture.Product, item.GetMetadata("DestinationPath")), item => item.ItemSpec);
        files["dotnet.exe"].Should().Be(Path.Combine(fixture.Host, "dotnet.exe"));
        files[Path.Combine("sdk", Fixture.Version, "MSBuild.dll")].Should().Be(Path.Combine(fixture.MSBuild, "MSBuild.dll"));
        files[Path.Combine("sdk", Fixture.Version, "FSharp", "Microsoft.Build.Framework.dll")]
            .Should().Be(Path.Combine(fixture.MSBuild, "Microsoft.Build.Framework.dll"));
        files[Path.Combine("sdk", Fixture.Version, "ref", "Microsoft.Build.Framework.dll")]
            .Should().Be(Path.Combine(fixture.Sdk, "ref", "Microsoft.Build.Framework.dll"));
        files[Path.Combine("packs", "Microsoft.NETCore.App.Host.win-x86", "12.0.0", "runtimes", "win-x86", "native", "apphost.exe")]
            .Should().Be(fixture.PackTemplate);
        files.Keys.Should().NotContain(Path.Combine("shared", "Unselected", "1.0.0", "unrelated.dll"));
        Directory.Exists(fixture.Product).Should().BeFalse("planning must not write files");
    }

    [TestMethod]
    [DataRow("missing-host")]
    [DataRow("missing-worker")]
    [DataRow("wrong-native-machine")]
    [DataRow("wrong-managed-identity")]
    [DataRow("wrong-runtime-band")]
    [DataRow("wrong-sdk-band")]
    [DataRow("wrong-rid")]
    [DataRow("missing-profile")]
    [DataRow("mismatched-roslyn")]
    [DataRow("missing-apphost-pack")]
    [DataRow("overlapping-output")]
    public void InvalidInputsProduceNoPartialPlan(string failure)
    {
        Fixture fixture = CreateFixture();
        GetLegacyWindowsSdkLayout task = fixture.CreateTask();
        switch (failure)
        {
            case "missing-host": File.Delete(Path.Combine(fixture.Host, "dotnet.exe")); break;
            case "missing-worker": File.Delete(Path.Combine(fixture.Fxr, "host", "fxr", "12.0.0", "dotnet-runtime.exe")); break;
            case "wrong-native-machine": Fixture.WriteNative(Path.Combine(fixture.Host, "dotnet.exe"), Machine.Amd64); break;
            case "wrong-managed-identity": Fixture.WriteManaged(Path.Combine(fixture.MSBuild, "Microsoft.Build.dll"), "Wrong.Name"); break;
            case "wrong-runtime-band": Fixture.WriteManaged(Path.Combine(fixture.Runtime, "shared", "Microsoft.NETCore.App", "12.0.0", "System.Private.CoreLib.dll"), version: new System.Version(11, 0, 0, 0)); break;
            case "wrong-sdk-band": task.SdkVersion = "11.0.100"; break;
            case "wrong-rid": File.WriteAllText(fixture.Deps, "{ \"runtimeTarget\": { \"name\": \".NETCoreApp,Version=v12.0/win-x64\" } }"); break;
            case "missing-profile": File.WriteAllText(Path.Combine(fixture.Sdk, "dotnet.runtimeconfig.json"), "{ \"runtimeOptions\": { \"tfm\": \"net12.0\" } }"); break;
            case "mismatched-roslyn": Fixture.WriteManaged(Path.Combine(fixture.Toolset, "bincore", "csc.dll")); break;
            case "missing-apphost-pack": File.Delete(fixture.PackTemplate); break;
            case "overlapping-output": task.DestinationRoot = Path.Combine(fixture.Sdk, "output"); break;
        }
        task.Execute().Should().BeFalse();
        task.Log.HasLoggedErrors.Should().BeTrue();
        task.Files.Should().BeEmpty();
        Directory.Exists(fixture.Product).Should().BeFalse();
    }

    [TestMethod]
    public void TargetRepairsMissingOutputsAndRemovesOnlyItsOwnStaleFiles()
    {
        Fixture fixture = CreateFixture();
        string oldSource = fixture.WriteSdk("old.txt", "old payload");
        fixture.Build();
        foreach (string name in new[] { "MSBuild", "csc", "vbc", "VBCSCompiler" })
        {
            string relative = name == "MSBuild" ? name + ".exe" : Path.Combine("Roslyn", "bincore", name + ".exe");
            string host = Path.Combine(fixture.Product, "sdk", Fixture.Version, relative);
            Encoding.ASCII.GetString(File.ReadAllBytes(host), 0x40, 64).Should()
                .StartWith(name + ".dll|" + (name == "MSBuild" ? "../.." : "../../../..") + "|");
        }
        Dictionary<string, DateTime> times = Directory.GetFiles(fixture.Product, "*", SearchOption.AllDirectories)
            .ToDictionary(path => path, File.GetLastWriteTimeUtc);
        fixture.Build();
        AssertTimes(times);
        File.SetLastWriteTimeUtc(oldSource, File.GetLastWriteTimeUtc(oldSource).AddMinutes(5));
        fixture.Build();
        AssertTimes(times);
        string corrupted = Path.Combine(fixture.Product, "sdk", Fixture.Version, "old.txt");
        File.WriteAllText(corrupted, "bad payload");
        File.SetLastWriteTimeUtc(corrupted, File.GetLastWriteTimeUtc(oldSource));
        fixture.Build();
        File.ReadAllText(corrupted).Should().Be("old payload");
        times.Remove(corrupted);
        string missing = Path.Combine(fixture.Product, "sdk", Fixture.Version, "MSBuild.dll");
        File.Delete(missing);
        fixture.Build();
        File.ReadAllBytes(missing).Should().Equal(File.ReadAllBytes(Path.Combine(fixture.MSBuild, "MSBuild.dll")));
        times.Remove(missing);
        AssertTimes(times);

        string unowned = Path.Combine(fixture.Product, "user-notes.txt");
        File.WriteAllText(unowned, "preserve");
        File.Delete(oldSource);
        fixture.WriteSdk("new.txt", "new payload");
        fixture.Build();
        File.Exists(Path.Combine(fixture.Product, "sdk", Fixture.Version, "old.txt")).Should().BeFalse();
        File.ReadAllText(Path.Combine(fixture.Product, "sdk", Fixture.Version, "new.txt")).Should().Be("new payload");
        File.ReadAllText(unowned).Should().Be("preserve");
    }

    [TestMethod]
    public void FailedValidationLeavesExistingProductUntouchedAndDefaultBuildDoesNotCompose()
    {
        Fixture fixture = CreateFixture();
        fixture.Build(new Dictionary<string, string> { ["LegacyWindowsSdkComponentsFile"] = "" });
        Directory.Exists(fixture.Product).Should().BeFalse();
        fixture.Build();
        Dictionary<string, byte[]> bytes = Directory.GetFiles(fixture.Product, "*", SearchOption.AllDirectories)
            .ToDictionary(path => path, File.ReadAllBytes);
        Dictionary<string, DateTime> times = bytes.Keys.ToDictionary(path => path, File.GetLastWriteTimeUtc);
        Fixture.WriteNative(Path.Combine(fixture.Host, "dotnet.exe"), Machine.Amd64);
        fixture.Build(success: false);
        foreach ((string path, byte[] contents) in bytes)
        {
            File.ReadAllBytes(path).Should().Equal(contents);
        }
        AssertTimes(times);
    }

    [TestMethod]
    public void ArchiveTargetIsOptInAndExcludesUnownedLayoutFiles()
    {
        Fixture fixture = CreateFixture();
        string archive = Path.Combine(fixture.Root, "artifacts", "sdk.zip");
        var properties = new Dictionary<string, string> { ["LegacyWindowsSdkArchivePath"] = archive };
        fixture.Build(properties, target: "GenerateLegacyWindowsSdkArchive");
        File.Exists(archive).Should().BeFalse();
        fixture.Build();
        File.WriteAllText(Path.Combine(fixture.Product, "unowned.cache"), "keep locally");
        properties["BuildLegacyWindowsSdkArchive"] = "true";
        fixture.Build(properties, target: "GenerateLegacyWindowsSdkArchive");
        using (var zip = ZipFile.OpenRead(archive))
        {
            zip.GetEntry("dotnet.exe").Should().NotBeNull();
            zip.GetEntry("sdk/" + Fixture.Version + "/Roslyn/bincore/csc.exe").Should().NotBeNull();
            zip.GetEntry("unowned.cache").Should().BeNull();
        }
        string checksum = File.ReadAllText(archive + ".sha256");
        checksum.Trim().Should().Be(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(archive))));
        DateTime timestamp = File.GetLastWriteTimeUtc(archive);
        DateTime checksumTime = File.GetLastWriteTimeUtc(archive + ".sha256");
        fixture.Build(properties, target: "GenerateLegacyWindowsSdkArchive");
        File.GetLastWriteTimeUtc(archive).Should().Be(timestamp);
        File.GetLastWriteTimeUtc(archive + ".sha256").Should().Be(checksumTime);
        properties["LegacyWindowsSdkComponentsFile"] = "";
        fixture.Build(properties, success: false, target: "GenerateLegacyWindowsSdkArchive");
        File.GetLastWriteTimeUtc(archive).Should().Be(timestamp);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("wrong-version")]
    [DataRow("wrong-rid")]
    [DataRow("wrong-bytes")]
    [DataRow("missing-worker")]
    [DataRow("extra-asset")]
    [DataRow("missing-entry")]
    [DataRow("duplicate-entry")]
    [DataRow("wrong-type")]
    [DataRow("wrong-metadata")]
    public void RuntimePackMustMatchSelectedComponentProducers(string failure)
    {
        Fixture fixture = CreateFixture();
        var pack = fixture.WriteRuntimePack();
        string manifest = Path.Combine(pack.Root, "data", "RuntimeList.xml");
        XDocument document = XDocument.Load(manifest);
        string worker = Path.Combine(pack.Root, "runtimes", "win-x86", "native", "dotnet-runtime.exe");
        switch (failure)
        {
            case "wrong-rid": document.Root!.Elements().First().SetAttributeValue("Path", "runtimes/win-x64/native/coreclr.dll"); break;
            case "wrong-bytes": File.WriteAllText(worker, "different producer"); break;
            case "missing-worker": File.Delete(worker); break;
            case "extra-asset": File.WriteAllText(Path.Combine(pack.Root, "runtimes", "win-x86", "native", "extra.dll"), "unexpected"); break;
            case "missing-entry": document.Root!.Elements().First().Remove(); break;
            case "duplicate-entry": document.Root!.Add(new XElement(document.Root.Elements().First())); break;
            case "wrong-type": document.Root!.Elements().First().SetAttributeValue("Type", "Other"); break;
            case "wrong-metadata": File.WriteAllText(Path.Combine(pack.Root, "runtimes", "win-x86", "lib", "net12.0", "Microsoft.NETCore.App.runtimeconfig.json"), "{}"); break;
        }
        document.Save(manifest);
        GetLegacyWindowsSdkLayout task = fixture.CreateTask();
        task.RuntimePackPath = pack.Root;
        task.RuntimePackVersion = failure == "wrong-version" ? "11.0.0-dev" : "12.0.0-dev";
        task.RuntimePackSdkPropsPath = Path.Combine(fixture.Sdk, "Microsoft.NETCoreSdk.BundledVersions.props");
        task.RuntimePackSdkTargetsPath = Path.Combine(fixture.Root, "LegacyWindowsRuntimePack.targets");
        task.Execute().Should().Be(failure == "");
        if (failure == "")
        {
            task.Files.Select(item => item.GetMetadata("DestinationPath")).Should().Contain(Path.Combine(
                fixture.Product, "packs", "Microsoft.NETCore.App.Runtime.win-x86", "12.0.0-dev", "runtimes", "win-x86", "native", "dotnet-runtime.exe"));
        }
        else
        {
            task.Files.Should().BeEmpty();
        }
        Directory.Exists(fixture.Product).Should().BeFalse();
    }

    [TestMethod]
    [DataRow("12.0", "win-x86", "true", "", "", "12.0.0-dev", "true", "", "", "12.0.0-dev")]
    [DataRow("12.0", "win-x86", "false", "", "", "12.0.0-stock", "", "", "", "12.0.0-stock")]
    [DataRow("11.0", "win-x86", "true", "", "", "12.0.0-stock", "", "", "", "12.0.0-stock")]
    [DataRow("12.0", "win-x64", "true", "", "", "12.0.0-stock", "", "", "", "12.0.0-stock")]
    [DataRow("12.0", "win-x86", "true", "true", "", "12.0.0-stock", "", "", "", "12.0.0-stock")]
    [DataRow("12.0", "win-x86", "true", "", "false", "12.0.0-dev", "false", "", "", "12.0.0-dev")]
    [DataRow("12.0", "win-x86", "true", "", "", "12.0.0-stock", "", "NativeAOT", "", "12.0.0-stock")]
    [DataRow("12.0", "win-x86", "true", "", "", "12.0.0-stock", "", "Mono", "", "12.0.0-stock")]
    [DataRow("12.0", "win-x86", "true", "", "", "12.0.0-stock", "", "Custom", "", "12.0.0-stock")]
    [DataRow("12.0", "win-x86", "false", "", "", "12.0.0-dev", "true", "", "true", "12.0.0-stock")]
    [DataRow("12.0", "win-x86", "false", "", "false", "12.0.0-dev", "false", "", "true", "12.0.0-stock")]
    [DataRow("12.0", "win-x64", "false", "", "", "12.0.0-stock", "", "", "true", "12.0.0-stock")]
    [DataRow("12.0", "win-x86", "false", "", "", "12.0.0-stock", "", "Mono", "true", "12.0.0-stock")]
    public void RuntimePackDefaultsAreScopedAndRespectExplicitDownloadSettings(string band, string rid, string selfContained, string aot, string downloads, string expected, string expectedDownloads, string labels, string singleFile, string expectedDefault)
    {
        Fixture fixture = CreateFixture();
        var pack = fixture.WriteRuntimePack();
        var properties = new Dictionary<string, string> { ["LegacyWindowsRuntimePackArchive"] = pack.Archive };
        fixture.Build(properties);
        string props = Path.Combine(fixture.Product, "sdk", Fixture.Version, "Microsoft.NETCoreSdk.BundledVersions.props");
        DateTime timestamp = File.GetLastWriteTimeUtc(props);
        fixture.Build(properties);
        File.GetLastWriteTimeUtc(props).Should().Be(timestamp);
        string source = File.ReadAllText(Path.Combine(fixture.Sdk, "Microsoft.NETCoreSdk.BundledVersions.props"));
        source.Should().NotContain("LegacyWindowsRuntimePack.targets");
        string consumer = Path.Combine(fixture.Root, "consumer.proj");
        string output = Path.Combine(fixture.Root, "consumer.txt");
        string builtIn = Path.Combine(Path.GetDirectoryName(typeof(Project).Assembly.Location)!, "Microsoft.Build.Tasks.Core.dll");
        File.WriteAllText(consumer, $$"""
            <Project>
              <UsingTask TaskName="WriteLinesToFile" AssemblyFile="{{SecurityElement.Escape(builtIn)}}" />
              <PropertyGroup>
                <TargetFrameworkIdentifier>.NETCoreApp</TargetFrameworkIdentifier>
                <_TargetFrameworkVersionWithoutV>{{band}}</_TargetFrameworkVersionWithoutV>
                <RuntimeIdentifier>{{rid}}</RuntimeIdentifier><SelfContained>{{selfContained}}</SelfContained>
                <PublishSingleFile>{{singleFile}}</PublishSingleFile>
                <PublishAot>{{aot}}</PublishAot><DisableTransitiveFrameworkReferenceDownloads>{{downloads}}</DisableTransitiveFrameworkReferenceDownloads>
                <RuntimeFrameworkVersion>99.0.0-explicit</RuntimeFrameworkVersion>
              </PropertyGroup>
              <ItemGroup><FrameworkReference Include="Microsoft.NETCore.App" RuntimePackLabels="{{labels}}" /></ItemGroup>
              <Import Project="{{SecurityElement.Escape(props)}}" />
              <Target Name="ProcessFrameworkReferences" />
              <Target Name="Snapshot" DependsOnTargets="ProcessFrameworkReferences">
                <WriteLinesToFile File="{{SecurityElement.Escape(output)}}" Overwrite="true"
                  Lines="@(KnownFrameworkReference->'%(TargetFramework)=%(LatestRuntimeFrameworkVersion)');@(KnownFrameworkReference->'default-%(TargetFramework)=%(DefaultRuntimeFrameworkVersion)');downloads=$(DisableTransitiveFrameworkReferenceDownloads);runtime=$(RuntimeFrameworkVersion)" />
              </Target>
            </Project>
            """);
        using var collection = new ProjectCollection();
        var logger = new LayoutLogger();
        SdkLayoutBuild.Run(collection, consumer, fixture.Root, ["Snapshot"], logger, () => logger.Text);
        File.ReadAllLines(output).Should().Contain("net12.0=" + expected).And.Contain("net11.0=11.0.0-stock")
            .And.Contain("default-net12.0=" + expectedDefault).And.Contain("default-net11.0=11.0.0-stock")
            .And.Contain("downloads=" + expectedDownloads).And.Contain("runtime=99.0.0-explicit");
    }

    [TestMethod]
    [DataRow("wrong-band")]
    [DataRow("wrong-id")]
    [DataRow("corrupt-archive")]
    [DataRow("invalid-props")]
    public void InvalidRuntimePackConfigurationPreservesPreviousGeneratedProps(string failure)
    {
        Fixture fixture = CreateFixture();
        var pack = fixture.WriteRuntimePack();
        string output = Path.Combine(fixture.Root, "generated", "private.props");
        var task = new GenerateLegacyWindowsRuntimePackConfig
        {
            BuildEngine = new MockBuildEngine(), RuntimePackArchive = pack.Archive, RuntimeVersion = "12.0.0",
            SourceProps = Path.Combine(fixture.Sdk, "Microsoft.NETCoreSdk.BundledVersions.props"), DestinationProps = output
        };
        task.Execute().Should().BeTrue();
        byte[] before = File.ReadAllBytes(output);
        DateTime timestamp = File.GetLastWriteTimeUtc(output);
        switch (failure)
        {
            case "wrong-band": task.RuntimeVersion = "11.0.0"; break;
            case "corrupt-archive": File.WriteAllText(pack.Archive, "not a package"); break;
            case "invalid-props": File.WriteAllText(task.SourceProps, "<Other/>"); break;
            case "wrong-id":
                using (var zip = ZipFile.Open(pack.Archive, ZipArchiveMode.Update))
                {
                    zip.GetEntry("Microsoft.NETCore.App.Runtime.win-x86.nuspec")!.Delete();
                    using var writer = new StreamWriter(zip.CreateEntry("Other.nuspec").Open());
                    writer.Write("<package><metadata><id>Other</id><version>12.0.0-dev</version><authors>test</authors><description>test</description></metadata></package>");
                }
                break;
        }
        task.Execute().Should().BeFalse();
        task.RuntimePackVersion.Should().BeEmpty();
        task.Log.HasLoggedErrors.Should().BeTrue();
        File.ReadAllBytes(output).Should().Equal(before);
        File.GetLastWriteTimeUtc(output).Should().Be(timestamp);
    }

    [TestMethod]
    [DataRow("win_nt4")]
    [DataRow("win_nt5")]
    [DataRow("win_95")]
    public void TargetComposesTheSelectedRuntimePack(string profile)
    {
        Fixture fixture = CreateFixture(profile);
        var pack = fixture.WriteRuntimePack();
        fixture.Build(new() { ["LegacyWindowsRuntimePackArchive"] = pack.Archive });
        string prefix = profile.Replace("_", "");
        string native = Path.Combine(fixture.Product, "packs", "Microsoft.NETCore.App.Runtime.win-x86", "12.0.0-dev", "runtimes", "win-x86", "native");
        File.ReadAllBytes(Path.Combine(native, prefix + "_ucrt.dll")).Should().Equal(
            File.ReadAllBytes(Path.Combine(pack.Root, "runtimes", "win-x86", "native", prefix + "_ucrt.dll")));
    }

    [TestMethod]
    [DataRow("win_nt4", "win_nt5")]
    [DataRow("win_nt5", "win_nt4")]
    public void PlannerRejectsFacadesFromAnotherNtProfile(string profile, string other)
    {
        Fixture fixture = CreateFixture(profile);
        string framework = Path.Combine(fixture.Runtime, "shared", "Microsoft.NETCore.App", "12.0.0");
        foreach (string suffix in new[] { "_bcrypt.dll", "_ucrt.dll" })
        {
            File.Move(Path.Combine(framework, profile.Replace("_", "") + suffix),
                Path.Combine(framework, other.Replace("_", "") + suffix));
        }
        GetLegacyWindowsSdkLayout task = fixture.CreateTask();
        task.Execute().Should().BeFalse();
        task.Files.Should().BeEmpty();
        Directory.Exists(fixture.Product).Should().BeFalse();
    }

    [TestMethod]
    [DataRow("win_nt4", "winnt4_bcrypt.dll")]
    [DataRow("win_nt4", "winnt4_ucrt.dll")]
    [DataRow("win_nt5", "winnt5_bcrypt.dll")]
    [DataRow("win_nt5", "winnt5_ucrt.dll")]
    public void PlannerRequiresBothFacadesWithoutARuntimePack(string profile, string missing)
    {
        Fixture fixture = CreateFixture(profile);
        File.Delete(Path.Combine(fixture.Runtime, "shared", "Microsoft.NETCore.App", "12.0.0", missing));
        GetLegacyWindowsSdkLayout task = fixture.CreateTask();
        task.Execute().Should().BeFalse();
        task.Files.Should().BeEmpty();
        Directory.Exists(fixture.Product).Should().BeFalse();
    }

    [TestMethod]
    public void Nt4PlannerRejectsAnNt5NativeHostBeforeCopying()
    {
        Fixture fixture = CreateFixture("win_nt4");
        Fixture.WriteNative(Path.Combine(fixture.Host, "dotnet.exe"));
        GetLegacyWindowsSdkLayout task = fixture.CreateTask();
        task.Execute().Should().BeFalse();
        task.Files.Should().BeEmpty();
        Directory.Exists(fixture.Product).Should().BeFalse();
    }

    private Fixture CreateFixture(string profile = "win_nt5") => new(TestAssetsManager.CreateTestDirectory(identifier: Guid.NewGuid().ToString("N")).Path, profile);

    private static void AssertTimes(Dictionary<string, DateTime> times)
    {
        foreach ((string path, DateTime time) in times)
        {
            File.GetLastWriteTimeUtc(path).Should().Be(time, path);
        }
    }

    private sealed class Fixture
    {
        public const string Version = "12.0.100-dev";
        private static readonly string[] MSBuildNames = ["MSBuild.dll", "Microsoft.Build.dll", "Microsoft.Build.Framework.dll", "Microsoft.Build.Tasks.Core.dll", "Microsoft.Build.Utilities.Core.dll", "Microsoft.NET.StringTools.dll"];
        private readonly string _project;
        private readonly string _profile;
        private readonly Dictionary<string, bool> _options = new()
        {
            ["System.Runtime.UseLegacyWindowsCompatibility"] = true,
            ["System.Globalization.PredefinedCulturesOnly"] = false,
            ["Microsoft.Build.EnableLegacyWindows"] = true
        };

        public Fixture(string root, string profile = "win_nt5")
        {
            Root = root;
            _profile = profile;
            if (profile == "win_95")
            {
                _options.Add("System.Diagnostics.Process.UseToolhelpSnapshot", true);
                _options.Add("System.Threading.ThreadPool.UseWindowsThreadPool", false);
            }
            foreach (string name in new[] { "dotnet.exe", "LICENSE.txt", "ThirdPartyNotices.txt", "dnx.cmd" })
            {
                if (name == "dotnet.exe")
                {
                    WriteProfileNative(Path.Combine(Host, name));
                }
                else
                {
                    Write(Path.Combine(Host, name), name);
                }
            }
            foreach (string name in profile == "win_nt6" ? new[] { "hostfxr.dll" } : new[] { "hostfxr.dll", "dotnet-fxr.exe", "dotnet-runtime.exe" })
            {
                WriteProfileNative(Path.Combine(Fxr, "host", "fxr", "12.0.0", name));
            }
            string framework = Path.Combine(Runtime, "shared", "Microsoft.NETCore.App", "12.0.0");
            foreach (string name in new[] { "coreclr.dll", "clrjit.dll", "hostpolicy.dll", "System.IO.Compression.Native.dll",
                _profile.Replace("_", "") + "_ucrt.dll" }.Concat(profile == "win_nt6" ? [] : new[] { _profile.Replace("_", "") + "_bcrypt.dll" }))
            {
                WriteProfileNative(Path.Combine(framework, name));
            }
            if (profile == "win_95")
            {
                WriteProfileNative(Path.Combine(framework, "win95_xmm.dll"));
            }
            WriteManaged(Path.Combine(framework, "System.Private.CoreLib.dll"));
            Write(Deps, "{ \"runtimeTarget\": { \"name\": \".NETCoreApp,Version=v12.0/win-x86\" } }");
            Write(Path.Combine(framework, "Microsoft.NETCore.App.runtimeconfig.json"), "{}");
            WriteProfileNative(Template);
            foreach (string name in new[] { "MSBuild", "csc", "vbc", "VBCSCompiler" })
            {
                WriteProfileNative(Path.Combine(AppHosts, name + ".exe"));
            }
            Write(Path.Combine(Bundled, "shared", "Unselected", "1.0.0", "unrelated.dll"), "unselected");
            WriteProfileNative(PackTemplate);
            Write(Path.Combine(Bundled, "packs", "Microsoft.NETCore.App.Ref", "12.0.0", "ref", "net12.0", "System.Runtime.dll"), "reference");
            Write(Path.Combine(Bundled, "templates", "template.nupkg"), "template");
            Write(Path.Combine(Bundled, "sdk-manifests", "manifest.json"), "{}");
            foreach (string name in MSBuildNames)
            {
                WriteManaged(Path.Combine(MSBuild, name));
                WriteManaged(Path.Combine(Sdk, name));
            }
            WriteManaged(Path.Combine(Sdk, "FSharp", "Microsoft.Build.Framework.dll"));
            WriteManaged(Path.Combine(Sdk, "ref", "Microsoft.Build.Framework.dll"));
            foreach (string name in new[] { "csc.dll", "vbc.dll", "VBCSCompiler.dll", "Microsoft.Build.Tasks.CodeAnalysis.dll" })
            {
                string subdir = name == "Microsoft.Build.Tasks.CodeAnalysis.dll" ? "" : "bincore";
                string source = Path.Combine(Toolset, subdir, name);
                WriteManaged(source);
                string staged = Path.Combine(Sdk, "Roslyn", subdir, name);
                Directory.CreateDirectory(Path.GetDirectoryName(staged)!);
                File.Copy(source, staged);
            }
            WriteSdk("dotnet.runtimeconfig.json", JsonSerializer.Serialize(new { runtimeOptions = new { tfm = "net12.0", configProperties = _options } }));
            string assembly = typeof(GetLegacyWindowsSdkLayout).Assembly.Location;
            string builtIn = Path.Combine(Path.GetDirectoryName(typeof(Project).Assembly.Location)!, "Microsoft.Build.Tasks.Core.dll");
            foreach (string name in new[] { "LegacyWindows.props", "GenerateLegacyWindowsSdkLayout.targets", "LegacyWindowsRuntimePack.targets" })
            {
                string source = LayoutFiles.GetPath(name, name.EndsWith("props", StringComparison.Ordinal)
                    ? Path.Combine("src", "Layout", name) : Path.Combine("src", "Layout", "redist", "targets", name));
                File.Copy(source, Path.Combine(root, name));
            }
            string config = Write(Path.Combine(root, "components.props"), $"<Project><PropertyGroup><LegacyWindowsRuntimeVersion>12.0.0</LegacyWindowsRuntimeVersion></PropertyGroup></Project>");
            string tasks = string.Join(Environment.NewLine, new[] { "Copy", "Delete", "FindUnderPath", "GetFileHash", "MakeDir", "ReadLinesFromFile", "Unzip", "WriteLinesToFile" }
                .Select(name => $"<UsingTask TaskName=\"{name}\" AssemblyFile=\"{Escape(builtIn)}\" />"));
            _project = Write(Path.Combine(root, "composition.proj"), $$"""
                <Project>
                  <UsingTask TaskName="GenerateLegacyWindowsRuntimePackConfig" AssemblyFile="{{Escape(assembly)}}" />
                  <UsingTask TaskName="CreateLegacyWindowsSdkArchive" AssemblyFile="{{Escape(assembly)}}" />
                  <UsingTask TaskName="GetLegacyWindowsSdkLayout" AssemblyFile="{{Escape(assembly)}}" />
                  <UsingTask TaskName="CreateAppHost" AssemblyFile="{{Escape(typeof(CreateAppHost).Assembly.Location)}}" />
                  {{tasks}}
                  <PropertyGroup>
                    <LegacyWindowsHost>{{_profile}}</LegacyWindowsHost>
                    <TargetOS>windows</TargetOS><TargetArchitecture>x86</TargetArchitecture>
                    <LegacyWindowsSdkComponentsFile>{{Escape(config)}}</LegacyWindowsSdkComponentsFile>
                    <OutputPath>{{Escape(Sdk + Path.DirectorySeparatorChar)}}</OutputPath><RedistInstallerLayoutPath>{{Escape(Bundled)}}</RedistInstallerLayoutPath>
                    <IntermediateOutputPath>{{Escape(Path.Combine(root, "obj"))}}</IntermediateOutputPath>
                    <MicrosoftNETBuildTasksAssembly>{{Escape(typeof(CreateAppHost).Assembly.Location)}}</MicrosoftNETBuildTasksAssembly>
                    <Version>{{Version}}</Version><LegacyWindowsSdkOutputPath>{{Escape(Product)}}</LegacyWindowsSdkOutputPath>
                    <LegacyWindowsHostLayoutPath>{{Escape(Host)}}</LegacyWindowsHostLayoutPath>
                    <LegacyWindowsHostFxrLayoutPath>{{Escape(Fxr)}}</LegacyWindowsHostFxrLayoutPath>
                    <LegacyWindowsRuntimeLayoutPath>{{Escape(Runtime)}}</LegacyWindowsRuntimeLayoutPath>
                    <LegacyWindowsMSBuildPath>{{Escape(MSBuild)}}</LegacyWindowsMSBuildPath>
                    <LegacyWindowsRoslynToolsetPath>{{Escape(Toolset)}}</LegacyWindowsRoslynToolsetPath>
                    <LegacyWindowsAppHostTemplatePath>{{Escape(Template)}}</LegacyWindowsAppHostTemplatePath>
                  </PropertyGroup>
                  <Import Project="LegacyWindows.props" />
                  <Import Project="GenerateLegacyWindowsSdkLayout.targets" />
                </Project>
                """);
        }

        public string Root { get; }
        public string Product => Path.Combine(Root, "product");
        public string Sdk => Path.Combine(Root, "sdk-input");
        public string Bundled => Path.Combine(Root, "bundled-input");
        public string Host => Path.Combine(Root, "host-input");
        public string Fxr => Path.Combine(Root, "fxr-input");
        public string Runtime => Path.Combine(Root, "runtime-input");
        public string MSBuild => Path.Combine(Root, "msbuild-input");
        public string Toolset => Path.Combine(Root, "roslyn-input");
        public string AppHosts => Path.Combine(Root, "apphost-input");
        public string Template => Path.Combine(Root, "template-input", "apphost.exe");
        public string Deps => Path.Combine(Runtime, "shared", "Microsoft.NETCore.App", "12.0.0", "Microsoft.NETCore.App.deps.json");
        public string PackTemplate => Path.Combine(Bundled, "packs", "Microsoft.NETCore.App.Host.win-x86", "12.0.0", "runtimes", "win-x86", "native", "apphost.exe");
        public string WriteSdk(string relative, string text) => Write(Path.Combine(Sdk, relative), text);

        public GetLegacyWindowsSdkLayout CreateTask() => new()
        {
            BuildEngine = new MockBuildEngine(), LegacyWindowsHost = _profile, SdkSourcePath = Sdk, BundledLayoutPath = Bundled,
            DestinationRoot = Product, SdkVersion = Version, RuntimeVersion = "12.0.0",
            HostLayoutPath = Host, HostFxrLayoutPath = Fxr, RuntimeLayoutPath = Runtime,
            MSBuildPath = MSBuild, RoslynToolsetPath = Toolset, AppHostTemplatePath = Template, AppHostLayoutPath = AppHosts,
            HostConfigurationOptions = _options.Select(pair => (ITaskItem)new TaskItem(pair.Key,
                new Dictionary<string, string> { ["Value"] = pair.Value.ToString() })).ToArray()
        };

        public (string Root, string Archive) WriteRuntimePack()
        {
            string pack = Path.Combine(Root, "runtime-pack-input");
            string framework = Path.Combine(Runtime, "shared", "Microsoft.NETCore.App", "12.0.0");
            var list = new XElement("FileList", new XAttribute("FrameworkName", "Microsoft.NETCore.App"),
                new XAttribute("TargetFrameworkIdentifier", ".NETCoreApp"), new XAttribute("TargetFrameworkVersion", "12.0"));
            foreach (string source in Directory.GetFiles(framework, "*.dll").Concat(Directory.GetFiles(Path.Combine(Fxr, "host", "fxr", "12.0.0"))))
            {
                using var stream = File.OpenRead(source);
                using var pe = new PEReader(stream);
                string relative = "runtimes/win-x86/" + (pe.HasMetadata ? "lib/net12.0/" : "native/") + Path.GetFileName(source);
                string destination = Path.Combine(pack, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(source, destination);
                list.Add(new XElement("File", new XAttribute("Path", relative), new XAttribute("Type", pe.HasMetadata ? "Managed" : "Native")));
            }
            Write(Path.Combine(pack, "data", "RuntimeList.xml"), new XDocument(list).ToString());
            Write(Path.Combine(pack, "runtimes", "win-x86", "lib", "net12.0", "Microsoft.NETCore.App.runtimeconfig.json"), "{ \"runtimeOptions\": { \"tfm\": \"net12.0\" } }");
            File.Copy(Deps, Path.Combine(pack, "runtimes", "win-x86", "lib", "net12.0", "Microsoft.NETCore.App.deps.json"));
            Write(Path.Combine(pack, "Microsoft.NETCore.App.Runtime.win-x86.nuspec"), "<package><metadata><id>Microsoft.NETCore.App.Runtime.win-x86</id><version>12.0.0-dev</version><authors>test</authors><description>test</description></metadata></package>");
            WriteSdk("Microsoft.NETCoreSdk.BundledVersions.props", """
                <Project><PropertyGroup><BundledNETCoreAppTargetFrameworkVersion>12.0</BundledNETCoreAppTargetFrameworkVersion></PropertyGroup>
                <ItemGroup><KnownFrameworkReference Include="Microsoft.NETCore.App" TargetFramework="net12.0" LatestRuntimeFrameworkVersion="12.0.0-stock" DefaultRuntimeFrameworkVersion="12.0.0-stock" />
                <KnownFrameworkReference Include="Microsoft.NETCore.App" TargetFramework="net11.0" LatestRuntimeFrameworkVersion="11.0.0-stock" DefaultRuntimeFrameworkVersion="11.0.0-stock" /></ItemGroup></Project>
                """);
            string archive = Path.Combine(Root, "runtime-pack.nupkg");
            ZipFile.CreateFromDirectory(pack, archive);
            return (pack, archive);
        }

        public void Build(Dictionary<string, string>? properties = null, bool success = true, string target = "GenerateLegacyWindowsSdkLayout")
        {
            using var collection = new ProjectCollection(properties ?? []);
            var logger = new LayoutLogger();
            SdkLayoutBuild.Run(collection, _project, Root, [target], logger, () => logger.Text, success);
        }

        private static string Escape(string value) => SecurityElement.Escape(value)!;
        private static string Write(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
            return path;
        }

        public static void WriteManaged(string path, string? name = null, System.Version? version = null)
        {
            var metadata = new MetadataBuilder();
            name ??= Path.GetFileNameWithoutExtension(path);
            metadata.AddModule(0, metadata.GetOrAddString(name + ".dll"), metadata.GetOrAddGuid(Guid.NewGuid()), default, default);
            metadata.AddAssembly(metadata.GetOrAddString(name), version ?? new System.Version(12, 0, 0, 0), default, default, 0, AssemblyHashAlgorithm.None);
            var builder = new ManagedPEBuilder(new PEHeaderBuilder(machine: Machine.I386, imageCharacteristics: Characteristics.ExecutableImage | Characteristics.Dll),
                new MetadataRootBuilder(metadata), new BlobBuilder(), flags: CorFlags.ILOnly);
            var bytes = new BlobBuilder();
            builder.Serialize(bytes);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes.ToArray());
        }

        private void WriteProfileNative(string path) => WriteNative(path, minimumWindowsMajor: (ushort)(_profile == "win_nt5" ? 5 : 4));

        public static void WriteNative(string path, Machine machine = Machine.I386, ushort minimumWindowsMajor = 5)
        {
            using var stream = new MemoryStream(new byte[1024]);
            using var writer = new BinaryWriter(stream);
            writer.Write((ushort)0x5a4d);
            stream.Position = 0x3c; writer.Write(0x80);
            stream.Position = 0x80; writer.Write(0x4550); writer.Write((ushort)machine); writer.Write((ushort)1);
            stream.Position = 0x94; writer.Write((ushort)0xe0); writer.Write((ushort)0x102);
            writer.Write((ushort)0x10b);
            stream.Position = 0xa8; writer.Write(0x1000); writer.Write(0x1000); writer.Write(0);
            writer.Write(0x400000); writer.Write(0x1000); writer.Write(0x200);
            writer.Write(minimumWindowsMajor); writer.Write((ushort)0);
            stream.Position = 0xc8; writer.Write(minimumWindowsMajor); writer.Write((ushort)0);
            stream.Position = 0xd0; writer.Write(0x2000); writer.Write(0x200);
            stream.Position = 0xdc; writer.Write((ushort)3);
            stream.Position = 0xf4; writer.Write(16);
            stream.Position = 0x178; writer.Write(Encoding.ASCII.GetBytes(".text\0\0\0"));
            writer.Write(1); writer.Write(0x1000); writer.Write(0x200); writer.Write(0x200);
            stream.Position = 0x19c; writer.Write(0x60000020);
            stream.Position = 0x200; writer.Write((byte)0xc3);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, stream.ToArray());
        }
    }

    private sealed class LayoutLogger : Logger
    {
        private readonly List<string> _messages = [];
        public string Text => string.Join(Environment.NewLine, _messages);
        public override void Initialize(IEventSource source) => source.AnyEventRaised += (_, args) =>
        {
            if (args.Message is not null)
            {
                _messages.Add(args.Message);
            }
        };
    }
}
