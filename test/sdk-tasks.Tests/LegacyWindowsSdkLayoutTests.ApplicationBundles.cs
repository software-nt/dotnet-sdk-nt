// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using Microsoft.DotNet.Build.Tasks;

namespace Microsoft.CoreSdkTasks.Tests;

public partial class LegacyWindowsSdkLayoutTests
{
    [TestMethod]
    public void PlannerBundlesIndependentApplicationTargetsWithoutReplacingHost()
    {
        Fixture fixture = CreateFixture("win_95");
        GetLegacyWindowsSdkLayout task = CreateHostPackTask(fixture);
        ITaskItem nt4 = CreateApplicationBundle(CreateFixture("win_nt4"), "win_nt4", "12.0.0-dev.nt4.17");
        ITaskItem nt5 = CreateApplicationBundle(CreateFixture("win_nt5"), "win_nt5", "12.0.0-dev.nt5.17");
        ITaskItem nt6 = CreateApplicationBundle(CreateFixture("win_nt6"), "win_nt6", "12.0.0-dev.nt6.17");
        task.ApplicationTargets = [nt4, nt5, nt6];
        task.Execute().Should().BeTrue();
        var files = task.Files.ToDictionary(item => Path.GetRelativePath(fixture.Product, item.GetMetadata("DestinationPath")), item => item.ItemSpec);
        string native = Path.GetDirectoryName(Path.GetRelativePath(fixture.Bundled, fixture.PackTemplate))!;
        files["dotnet.exe"].Should().Be(Path.Combine(fixture.Host, "dotnet.exe"));
        files[Path.Combine(native, "apphost.exe")].Should().Be(fixture.PackTemplate);
        files[Path.Combine(native, "apphost.win_95.exe")].Should().Be(fixture.Template);
        files[Path.Combine(native, "apphost.win_nt4.exe")].Should().Be(nt4.GetMetadata("AppHostTemplatePath"));
        files[Path.Combine(native, "apphost.win_nt5.exe")].Should().Be(nt5.GetMetadata("AppHostTemplatePath"));
        files[Path.Combine(native, "apphost.win_nt6.exe")].Should().Be(nt6.GetMetadata("AppHostTemplatePath"));
        files.Keys.Should().Contain(Path.Combine("packs", "Microsoft.NETCore.App.Runtime.win-x86", "12.0.0-dev.nt4.17", "runtimes", "win-x86", "native", "coreclr.dll"));
        files.Keys.Should().Contain(Path.Combine("packs", "Microsoft.NETCore.App.Runtime.win-x86", "12.0.0-dev.nt5.17", "runtimes", "win-x86", "native", "coreclr.dll"));
        Directory.Exists(fixture.Product).Should().BeFalse();
    }

    [TestMethod]
    [DataRow("duplicate-profile")]
    [DataRow("duplicate-version")]
    [DataRow("wrong-rid")]
    [DataRow("wrong-band")]
    [DataRow("missing-path")]
    [DataRow("wrong-bytes")]
    [DataRow("extra-file")]
    [DataRow("overlapping-output")]
    [DataRow("wrong-native-machine")]
    [DataRow("too-new-native")]
    public void InvalidApplicationBundleProducesNoPartialPlan(string failure)
    {
        Fixture fixture = CreateFixture("win_95");
        GetLegacyWindowsSdkLayout task = CreateHostPackTask(fixture);
        Fixture target = CreateFixture("win_nt4");
        ITaskItem item = CreateApplicationBundle(target, "win_nt4", failure == "wrong-band" ? "11.0.0-dev.target" : failure == "duplicate-version" ? "12.0.0-dev" : "12.0.0-dev.nt4.17");
        switch (failure)
        {
            case "duplicate-profile": item.ItemSpec = "win_95"; break;
            case "wrong-rid": item.SetMetadata("RuntimeIdentifier", "win-x64"); break;
            case "missing-path": item.RemoveMetadata("HostFxrLayoutPath"); break;
            case "wrong-bytes": File.WriteAllText(Path.Combine(item.GetMetadata("RuntimePackPath"), "runtimes", "win-x86", "native", "coreclr.dll"), "different producer"); break;
            case "extra-file": File.WriteAllText(Path.Combine(item.GetMetadata("RuntimePackPath"), "runtimes", "win-x86", "native", "extra.dll"), "unexpected"); break;
            case "overlapping-output": item.SetMetadata("RuntimeLayoutPath", fixture.Product); break;
            case "wrong-native-machine": Fixture.WriteNative(target.Template, System.Reflection.PortableExecutable.Machine.Amd64); break;
            case "too-new-native": Fixture.WriteNative(target.Template, minimumWindowsMajor: 6); break;
        }
        task.ApplicationTargets = [item];
        task.Execute().Should().BeFalse();
        task.Files.Should().BeEmpty();
        task.FilesToCopy.Should().BeEmpty();
        Directory.Exists(fixture.Product).Should().BeFalse();
    }

    [TestMethod]
    public void AdditionalNineXTargetProvidesItsApphostStartupHelperInAnNtSdk()
    {
        Fixture fixture = CreateFixture();
        GetLegacyWindowsSdkLayout task = CreateHostPackTask(fixture);
        ITaskItem target = CreateApplicationBundle(CreateFixture("win_95"), "win_95", "12.0.0-dev.win95.17");
        task.ApplicationTargets = [target];
        task.Execute().Should().BeTrue();
        string native = Path.GetDirectoryName(Path.GetRelativePath(fixture.Bundled, fixture.PackTemplate))!;
        ITaskItem helper = task.Files.Single(item => Path.GetRelativePath(fixture.Product, item.GetMetadata("DestinationPath")) == Path.Combine(native, "win95_xmm.dll"));
        helper.ItemSpec.Should().Be(Path.Combine(target.GetMetadata("RuntimeLayoutPath"), "shared", "Microsoft.NETCore.App", "12.0.0", "win95_xmm.dll"));
        task.Files.Single(item => item.GetMetadata("DestinationPath") == Path.Combine(fixture.Product, "dotnet.exe"))
            .ItemSpec.Should().Be(Path.Combine(fixture.Host, "dotnet.exe"));
    }

    [TestMethod]
    public void AdditionalTargetsHaveDistinctCatalogVersionsAndContentCaches()
    {
        Fixture fixture = CreateFixture("win_95");
        var pack = fixture.WriteRuntimePack();
        ITaskItem nt4 = CreateApplicationBundle(CreateFixture("win_nt4"), "win_nt4", "12.0.0-dev.nt4.17");
        ITaskItem nt5 = CreateApplicationBundle(CreateFixture("win_nt5"), "win_nt5", "12.0.0-dev.nt5.17");
        string generated = Path.Combine(fixture.Root, "generated.props");
        var task = new GenerateLegacyWindowsRuntimePackConfig
        {
            BuildEngine = new MockBuildEngine(), LegacyWindowsHost = "win_95", RuntimeVersion = "12.0.0",
            RuntimePackArchive = pack.Archive, SourceProps = Path.Combine(fixture.Sdk, "Microsoft.NETCoreSdk.BundledVersions.props"),
            DestinationProps = generated, ApplicationTargets = [nt4, nt5], ApplicationTargetCachePath = Path.Combine(fixture.Root, "cache")
        };
        task.Execute().Should().BeTrue();
        var catalog = XDocument.Load(generated).Descendants("_LegacyWindowsSdkTargetPack")
            .ToDictionary(item => (string)item.Attribute("Include")!, item => (string)item.Attribute("RuntimePackVersion")!);
        catalog.Should().BeEquivalentTo(new Dictionary<string, string>
        {
            ["win_95"] = "12.0.0-dev", ["win_nt4"] = "12.0.0-dev.nt4.17", ["win_nt5"] = "12.0.0-dev.nt5.17"
        });
        task.ApplicationTargetsToExtract.Select(item => item.GetMetadata("RuntimePackPath")).Distinct().Should().HaveCount(2);
        foreach (ITaskItem prepared in task.ApplicationTargetsToExtract)
        {
            Path.IsPathFullyQualified(prepared.GetMetadata("RuntimePackPath")).Should().BeTrue();
            Directory.Exists(prepared.GetMetadata("RuntimePackPath")).Should().BeFalse("configuration only plans extraction");
        }
    }

    [TestMethod]
    [DataRow("duplicate-profile")]
    [DataRow("duplicate-version")]
    [DataRow("wrong-band")]
    [DataRow("wrong-rid")]
    [DataRow("missing-cache")]
    public void InvalidTargetCatalogPreservesPreviousPropsAndClearsOutputs(string failure)
    {
        Fixture fixture = CreateFixture();
        var pack = fixture.WriteRuntimePack();
        ITaskItem target = CreateApplicationBundle(CreateFixture("win_nt4"), "win_nt4", failure == "wrong-band" ? "11.0.0-dev.target" : failure == "duplicate-version" ? "12.0.0-dev" : "12.0.0-dev.nt4.17");
        if (failure == "duplicate-profile") { target.ItemSpec = "win_nt5"; }
        if (failure == "wrong-rid") { target.SetMetadata("RuntimeIdentifier", "win-x64"); }
        string generated = Path.Combine(fixture.Root, "generated.props");
        File.WriteAllText(generated, "previous valid props");
        var task = new GenerateLegacyWindowsRuntimePackConfig
        {
            BuildEngine = new MockBuildEngine(), RuntimeVersion = "12.0.0", RuntimePackArchive = pack.Archive,
            SourceProps = Path.Combine(fixture.Sdk, "Microsoft.NETCoreSdk.BundledVersions.props"), DestinationProps = generated,
            ApplicationTargets = [target], ApplicationTargetCachePath = failure == "missing-cache" ? "" : Path.Combine(fixture.Root, "cache")
        };
        task.Execute().Should().BeFalse();
        task.RuntimePackVersion.Should().BeEmpty();
        task.ApplicationTargetsToExtract.Should().BeEmpty();
        File.ReadAllText(generated).Should().Be("previous valid props");
    }

    [TestMethod]
    [DataRow("win_nt4")]
    [DataRow("win_95")]
    [DataRow("win_nt6")]
    public void LayoutTargetExtractsAndComposesAnIndependentApplicationBundle(string profile)
    {
        Fixture fixture = CreateFixture();
        var hostPack = fixture.WriteRuntimePack();
        ITaskItem target = CreateApplicationBundle(CreateFixture(profile), profile, "12.0.0-dev.target17");
        var document = XDocument.Load(Path.Combine(fixture.Root, "components.props"));
        document.Root!.Add(new XElement("ItemGroup", new XElement("LegacyWindowsApplicationTarget", new XAttribute("Include", profile),
            new[] { "RuntimeIdentifier", "RuntimePackArchive", "AppHostTemplatePath", "RuntimeLayoutPath", "HostFxrLayoutPath" }
                .Select(name => new XElement(name, target.GetMetadata(name))))));
        document.Save(Path.Combine(fixture.Root, "components.props"));
        fixture.Build(new() { ["LegacyWindowsRuntimePackArchive"] = hostPack.Archive });
        string native = Path.GetDirectoryName(Path.GetRelativePath(fixture.Bundled, fixture.PackTemplate))!;
        File.ReadAllBytes(Path.Combine(fixture.Product, native, "apphost." + profile + ".exe"))
            .Should().Equal(File.ReadAllBytes(target.GetMetadata("AppHostTemplatePath")));
        File.Exists(Path.Combine(fixture.Product, "packs", "Microsoft.NETCore.App.Runtime.win-x86", "12.0.0-dev.target17", "runtimes", "win-x86", "native", "coreclr.dll")).Should().BeTrue();
        XDocument.Load(Path.Combine(fixture.Product, "sdk", Fixture.Version, "Microsoft.NETCoreSdk.BundledVersions.props"))
            .Descendants("_LegacyWindowsSdkTargetPack").Should().Contain(item => (string?)item.Attribute("Include") == profile
                && (string?)item.Attribute("RuntimePackVersion") == "12.0.0-dev.target17");

        string alias = Path.Combine(fixture.Product, native, "apphost." + profile + ".exe");
        DateTime timestamp = File.GetLastWriteTimeUtc(alias);
        byte[] corrupted = File.ReadAllBytes(alias);
        corrupted[^1] ^= 1;
        File.WriteAllBytes(alias, corrupted);
        File.SetLastWriteTimeUtc(alias, timestamp);
        string cachedRuntime = Directory.GetFiles(Path.Combine(fixture.Root, "obj"), "coreclr.dll", SearchOption.AllDirectories)
            .Single(path => path.Contains(Path.DirectorySeparatorChar + "targets" + Path.DirectorySeparatorChar, StringComparison.Ordinal));
        File.WriteAllText(cachedRuntime, "damaged intermediate package cache");
        fixture.Build(new() { ["LegacyWindowsRuntimePackArchive"] = hostPack.Archive });
        File.ReadAllBytes(alias).Should().Equal(File.ReadAllBytes(target.GetMetadata("AppHostTemplatePath")));

        // Removing a component retires only its previously owned output paths.
        document.Descendants("LegacyWindowsApplicationTarget").Remove();
        document.Save(Path.Combine(fixture.Root, "components.props"));
        fixture.Build(new() { ["LegacyWindowsRuntimePackArchive"] = hostPack.Archive });
        File.Exists(alias).Should().BeFalse();
        File.Exists(Path.Combine(fixture.Product, "packs", "Microsoft.NETCore.App.Runtime.win-x86", "12.0.0-dev.target17", "runtimes", "win-x86", "native", "coreclr.dll")).Should().BeFalse();
        File.ReadAllBytes(Path.Combine(fixture.Product, native, "apphost.exe")).Should().Equal(File.ReadAllBytes(fixture.PackTemplate));
        XDocument.Load(Path.Combine(fixture.Product, "sdk", Fixture.Version, "Microsoft.NETCoreSdk.BundledVersions.props"))
            .Descendants("_LegacyWindowsSdkTargetPack").Should().NotContain(item => (string?)item.Attribute("Include") == profile);
    }

    private static GetLegacyWindowsSdkLayout CreateHostPackTask(Fixture fixture)
    {
        var pack = fixture.WriteRuntimePack();
        GetLegacyWindowsSdkLayout task = fixture.CreateTask();
        task.RuntimePackPath = pack.Root;
        task.RuntimePackVersion = "12.0.0-dev";
        task.RuntimePackSdkPropsPath = Path.Combine(fixture.Sdk, "Microsoft.NETCoreSdk.BundledVersions.props");
        task.RuntimePackSdkTargetsPath = Path.Combine(fixture.Root, "LegacyWindowsRuntimePack.targets");
        return task;
    }

    private static ITaskItem CreateApplicationBundle(Fixture fixture, string profile, string version)
    {
        var pack = fixture.WriteRuntimePack();
        string nuspec = Directory.GetFiles(pack.Root, "*.nuspec").Single();
        XDocument document = XDocument.Load(nuspec);
        document.Descendants("version").Single().Value = version;
        document.Save(nuspec);
        File.Delete(pack.Archive);
        ZipFile.CreateFromDirectory(pack.Root, pack.Archive);
        return new TaskItem(profile, new Dictionary<string, string>
        {
            ["RuntimeIdentifier"] = "win-x86", ["RuntimePackArchive"] = pack.Archive, ["RuntimePackPath"] = pack.Root,
            ["AppHostTemplatePath"] = fixture.Template, ["RuntimeLayoutPath"] = fixture.Runtime, ["HostFxrLayoutPath"] = fixture.Fxr
        });
    }
}
