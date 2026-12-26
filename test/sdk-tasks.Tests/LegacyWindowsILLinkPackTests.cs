// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;
using System.Security;
using System.Text;
using Microsoft.Build.Evaluation;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using Microsoft.DotNet.Build.Tasks;

namespace Microsoft.CoreSdkTasks.Tests;

[TestClass]
[DoNotParallelize]
public class LegacyWindowsILLinkPackTests : SdkTest
{
    [TestMethod]
    public void ProfiledLinkerVersionIsAddedWithoutRewritingTheSourceOrWarmOutput()
    {
        var task = CreateTask();
        byte[] source = File.ReadAllBytes(task.SourceProps);
        task.Execute().Should().BeTrue();
        XDocument props = XDocument.Load(task.DestinationProps);
        props.Descendants("_LegacyWindowsSdkILLinkPackVersion").Single().Value.Should().Be("12.0.0-dev");
        File.ReadAllBytes(task.SourceProps).Should().Equal(source);
        DateTime timestamp = File.GetLastWriteTimeUtc(task.DestinationProps);
        task.Execute().Should().BeTrue();
        File.GetLastWriteTimeUtc(task.DestinationProps).Should().Be(timestamp);
        task.RuntimePackVersion.Should().Be("12.0.0-dev");
    }

    [TestMethod]
    [DataRow("identity")]
    [DataRow("band")]
    [DataRow("runtime-band")]
    [DataRow("tfm")]
    [DataRow("clock")]
    [DataRow("missing-targets")]
    [DataRow("native-tool")]
    [DataRow("invalid-json")]
    public void InvalidLinkerPackagePreservesTheExistingConfiguration(string failure)
    {
        var task = CreateTask();
        task.Execute().Should().BeTrue();
        byte[] before = File.ReadAllBytes(task.DestinationProps);
        DateTime timestamp = File.GetLastWriteTimeUtc(task.DestinationProps);
        WriteLinker(task.ILLinkPackArchive, failure);
        task.Execute().Should().BeFalse();
        task.RuntimePackVersion.Should().BeEmpty();
        task.Log.HasLoggedErrors.Should().BeTrue();
        File.ReadAllBytes(task.DestinationProps).Should().Equal(before);
        File.GetLastWriteTimeUtc(task.DestinationProps).Should().Be(timestamp);
    }

    [TestMethod]
    [DataRow("12.0", "12.0.0-dev", "12.0.0-dev")]
    [DataRow("11.0", "12.0.0-dev", "12.0.0-stock")]
    [DataRow("12.0", "", "12.0.0-stock")]
    public void LinkerDefaultsAffectOnlyTheSelectedFrameworkBand(string band, string version, string expected)
    {
        string root = TestAssetsManager.CreateTestDirectory(identifier: Guid.NewGuid().ToString("N")).Path;
        string target = LayoutFiles.GetPath("LegacyWindowsRuntimePack.targets", Path.Combine("src", "Layout", "redist", "targets", "LegacyWindowsRuntimePack.targets"));
        string project = Path.Combine(root, "consumer.proj");
        string output = Path.Combine(root, "snapshot.txt");
        string builtin = Path.Combine(Path.GetDirectoryName(typeof(Project).Assembly.Location)!, "Microsoft.Build.Tasks.Core.dll");
        File.WriteAllText(project, $$"""
            <Project>
              <UsingTask TaskName="WriteLinesToFile" AssemblyFile="{{SecurityElement.Escape(builtin)}}" />
              <PropertyGroup>
                <TargetFrameworkIdentifier>.NETCoreApp</TargetFrameworkIdentifier>
                <BundledNETCoreAppTargetFrameworkVersion>12.0</BundledNETCoreAppTargetFrameworkVersion>
                <_TargetFrameworkVersionWithoutV>{{band}}</_TargetFrameworkVersionWithoutV>
                <_LegacyWindowsSdkILLinkPackVersion>{{version}}</_LegacyWindowsSdkILLinkPackVersion>
                <RuntimeFrameworkVersion>99.0.0-explicit</RuntimeFrameworkVersion>
              </PropertyGroup>
              <ItemGroup>
                <KnownILLinkPack Include="Microsoft.NET.ILLink.Tasks" TargetFramework="net12.0" ILLinkPackVersion="12.0.0-stock" />
                <KnownILLinkPack Include="Microsoft.NET.ILLink.Tasks" TargetFramework="net11.0" ILLinkPackVersion="11.0.0-stock" />
              </ItemGroup>
              <Import Project="{{SecurityElement.Escape(target)}}" />
              <Target Name="ProcessFrameworkReferences" />
              <Target Name="Snapshot" DependsOnTargets="ProcessFrameworkReferences">
                <WriteLinesToFile File="{{SecurityElement.Escape(output)}}" Overwrite="true"
                    Lines="@(KnownILLinkPack->'%(TargetFramework)=%(ILLinkPackVersion)');override=$(RuntimeFrameworkVersion)" />
              </Target>
            </Project>
            """);
        using var collection = new ProjectCollection();
        var logger = new TestLogger();
        SdkLayoutBuild.Run(collection, project, root, ["Snapshot"], logger, () => logger.Text);
        File.ReadAllLines(output).Should().Contain("net12.0=" + expected).And.Contain("net11.0=11.0.0-stock").And.Contain("override=99.0.0-explicit");
    }

    [TestMethod]
    [DataRow("win_95", "", "AssemblyTaskFactory")]
    [DataRow("win_nt4", "", "")]
    [DataRow("win_nt5", "", "")]
    [DataRow("win_95", "TaskHostFactory", "TaskHostFactory")]
    public void Win9xUsesCompatibleInProcessLinkerTasksAndRetainsExplicitSettings(string profile, string configured, string expected)
    {
        string root = TestAssetsManager.CreateTestDirectory(identifier: Guid.NewGuid().ToString("N")).Path;
        string target = LayoutFiles.GetPath("LegacyWindowsRuntimePack.targets", Path.Combine("src", "Layout", "redist", "targets", "LegacyWindowsRuntimePack.targets"));
        string project = Path.Combine(root, "factory.proj");
        File.WriteAllText(project, $$"""
            <Project>
              <PropertyGroup><_LegacyWindowsSdkHost>{{profile}}</_LegacyWindowsSdkHost><_ILLinkTaskFactory>{{configured}}</_ILLinkTaskFactory></PropertyGroup>
              <Import Project="{{SecurityElement.Escape(target)}}" />
            </Project>
            """);
        using var collection = new ProjectCollection();
        Project evaluated = collection.LoadProject(project);
        evaluated.GetPropertyValue("MSBuildRuntimeType").Should().Be("Core");
        evaluated.GetPropertyValue("_ILLinkTaskFactory").Should().Be(expected);
    }

    [TestMethod]
    [DataRow("", true)]
    [DataRow("directory", false)]
    [DataRow("handles", false)]
    [DataRow("snapshot", false)]
    [DataRow("threadpool", false)]
    public void Win9xLinkerPackageRequiresItsStandaloneRuntimeOptions(string failure, bool expected)
    {
        var task = CreateTask();
        task.LegacyWindowsHost = "win_95";
        WriteLinker(task.ILLinkPackArchive, failure, win9x: true);
        task.Execute().Should().Be(expected);
    }

    [TestMethod]
    public void Win9xRejectsAnNtOnlyLinkerPackageWithoutReplacingExistingProps()
    {
        var task = CreateTask();
        task.Execute().Should().BeTrue();
        byte[] before = File.ReadAllBytes(task.DestinationProps);
        task.LegacyWindowsHost = "win_95";
        task.Execute().Should().BeFalse();
        task.RuntimePackVersion.Should().BeEmpty();
        File.ReadAllBytes(task.DestinationProps).Should().Equal(before);
    }

    private sealed class TestLogger : Logger
    {
        private readonly StringBuilder _text = new();
        public string Text => _text.ToString();
        public override void Initialize(IEventSource eventSource)
        {
            eventSource.AnyEventRaised += (_, args) => _text.AppendLine(args.Message);
        }
    }

    private GenerateLegacyWindowsRuntimePackConfig CreateTask()
    {
        string root = TestAssetsManager.CreateTestDirectory(identifier: Guid.NewGuid().ToString("N")).Path;
        string native = Path.Combine(root, "runtime.nupkg");
        using (var zip = ZipFile.Open(native, ZipArchiveMode.Create))
        {
            Write(zip, "runtime.nuspec", Nuspec("Microsoft.NETCore.App.Runtime.win-x86", "12.0.0-dev"));
        }
        string linker = Path.Combine(root, "linker.nupkg");
        WriteLinker(linker, "");
        string source = Path.Combine(root, "original.props");
        File.WriteAllText(source, "<Project><PropertyGroup><BundledNETCoreAppTargetFrameworkVersion>12.0</BundledNETCoreAppTargetFrameworkVersion></PropertyGroup></Project>");
        return new GenerateLegacyWindowsRuntimePackConfig
        {
            BuildEngine = new MockBuildEngine(), RuntimePackArchive = native, ILLinkPackArchive = linker,
            RuntimeVersion = "12.0.0", SourceProps = source, DestinationProps = Path.Combine(root, "private.props")
        };
    }

    private static void WriteLinker(string path, string failure, bool win9x = false)
    {
        using var stream = File.Create(path);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
        Write(zip, "linker.nuspec", Nuspec(failure == "identity" ? "Other.Package" : "Microsoft.NET.ILLink.Tasks", failure == "band" ? "11.0.0-dev" : "12.0.0-dev"));
        Write(zip, "build/Microsoft.NET.ILLink.Tasks.props", "<Project/>");
        if (failure != "missing-targets")
        {
            Write(zip, "build/Microsoft.NET.ILLink.targets", "<Project/>");
        }
        Write(zip, "tools/net/illink.deps.json", "{}");
        var properties = new Dictionary<string, bool>
        {
            ["System.Globalization.Invariant"] = true, ["System.Globalization.PredefinedCulturesOnly"] = false,
            ["System.Runtime.UseLegacyWindowsClock"] = failure != "clock",
            ["System.Diagnostics.Tracing.EventSource.IsSupported"] = false,
            ["System.Security.Cryptography.UseLegacyManagedHashing"] = true
        };
        if (win9x)
        {
            properties["System.IO.UseWin32DirectoryEnumeration"] = failure != "directory";
            properties["System.Runtime.InteropServices.UseExplicitGCHandleChecks"] = failure != "handles";
            properties["System.Diagnostics.Process.UseToolhelpSnapshot"] = failure != "snapshot";
            properties["System.Threading.ThreadPool.UseWindowsThreadPool"] = failure == "threadpool";
        }
        string config = JsonSerializer.Serialize(new { runtimeOptions = new
        {
            tfm = failure == "tfm" ? "net11.0" : "net12.0",
            framework = new { name = "Microsoft.NETCore.App", version = failure == "runtime-band" ? "11.0.0" : "12.0.0-dev" },
            configProperties = properties
        }});
        Write(zip, "tools/net/illink.runtimeconfig.json", failure == "invalid-json" ? "{" : config);
        foreach (string name in new[] { "ILLink.Tasks.dll", "illink.dll", "Mono.Cecil.dll" })
        {
            using Stream entry = zip.CreateEntry("tools/net/" + name).Open();
            byte[] data = failure == "native-tool" && name == "illink.dll" ? [1, 2, 3] : File.ReadAllBytes(typeof(GenerateLegacyWindowsRuntimePackConfig).Assembly.Location);
            entry.Write(data);
        }
    }

    private static string Nuspec(string id, string version) => $"<package><metadata><id>{id}</id><version>{version}</version><authors>test</authors><description>test</description></metadata></package>";

    private static void Write(ZipArchive zip, string name, string text)
    {
        using var writer = new StreamWriter(zip.CreateEntry(name).Open());
        writer.Write(text);
    }
}
