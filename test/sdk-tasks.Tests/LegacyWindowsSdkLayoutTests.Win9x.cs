// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Security;
using Microsoft.Build.Evaluation;

namespace Microsoft.CoreSdkTasks.Tests;

public partial class LegacyWindowsSdkLayoutTests
{
    [TestMethod]
    [DataRow("win_95", "", "false")]
    [DataRow("win_nt4", "", "")]
    [DataRow("win_nt5", "", "")]
    [DataRow("win_95", "true", "true")]
    [DataRow("win_95", "false", "false")]
    public void Win9xCompilerDefaultsToLocalCompilationAndHonorsExplicitSettings(string profile, string configured, string expected)
    {
        Fixture fixture = CreateFixture(profile);
        string project = Path.Combine(fixture.Root, "compiler-default.proj");
        File.WriteAllText(project, $$"""
            <Project>
              <PropertyGroup><_LegacyWindowsSdkHost>{{profile}}</_LegacyWindowsSdkHost><UseSharedCompilation>{{configured}}</UseSharedCompilation></PropertyGroup>
              <Import Project="{{SecurityElement.Escape(Path.Combine(fixture.Root, "LegacyWindowsRuntimePack.targets"))}}" />
            </Project>
            """);
        using var collection = new ProjectCollection();
        collection.LoadProject(project).GetPropertyValue("UseSharedCompilation").Should().Be(expected);
    }

    [TestMethod]
    public void Win9xLayoutPlacesTheSameStartupHelperBesideEveryAppHost()
    {
        Fixture fixture = CreateFixture("win_95");
        var pack = fixture.WriteRuntimePack();
        fixture.Build(new() { ["LegacyWindowsRuntimePackArchive"] = pack.Archive });
        byte[] expected = File.ReadAllBytes(Path.Combine(fixture.Runtime, "shared", "Microsoft.NETCore.App", "12.0.0", "win95_xmm.dll"));
        foreach (string relative in new[]
        {
            "win95_xmm.dll",
            "host/fxr/12.0.0/win95_xmm.dll",
            "sdk/12.0.100-dev/win95_xmm.dll",
            "sdk/12.0.100-dev/Roslyn/bincore/win95_xmm.dll",
            "sdk/12.0.100-dev/AppHostTemplate/win95_xmm.dll",
            "packs/Microsoft.NETCore.App.Host.win-x86/12.0.0/runtimes/win-x86/native/win95_xmm.dll",
            "shared/Microsoft.NETCore.App/12.0.0/win95_xmm.dll",
            "packs/Microsoft.NETCore.App.Runtime.win-x86/12.0.0-dev/runtimes/win-x86/native/win95_xmm.dll"
        })
        {
            File.ReadAllBytes(Path.Combine(fixture.Product, relative)).Should().Equal(expected, relative);
        }
        string props = File.ReadAllText(Path.Combine(fixture.Product, "sdk", Fixture.Version, "Microsoft.NETCoreSdk.BundledVersions.props"));
        props.Should().Contain("<_LegacyWindowsSdkHost>win_95</_LegacyWindowsSdkHost>");
    }

    [TestMethod]
    [DataRow("win95_xmm.dll")]
    [DataRow("win95_ucrt.dll")]
    [DataRow("win95_bcrypt.dll")]
    public void Win9xPlannerRejectsMissingStartupDependencies(string missing)
    {
        Fixture fixture = CreateFixture("win_95");
        File.Delete(Path.Combine(fixture.Runtime, "shared", "Microsoft.NETCore.App", "12.0.0", missing));
        var task = fixture.CreateTask();
        task.Execute().Should().BeFalse();
        task.Files.Should().BeEmpty();
        Directory.Exists(fixture.Product).Should().BeFalse();
        task.Log.HasLoggedErrors.Should().BeTrue();
    }

    [TestMethod]
    public void Win9xPlannerRequiresThePrivateRuntimePackBeforeCopying()
    {
        Fixture fixture = CreateFixture("win_95");
        var task = fixture.CreateTask();
        task.Execute().Should().BeFalse();
        task.Files.Should().BeEmpty();
        Directory.Exists(fixture.Product).Should().BeFalse();
    }

    [TestMethod]
    public void Win9xPlannerRejectsAnNt5NativeHostBeforeCopying()
    {
        Fixture fixture = CreateFixture("win_95");
        Fixture.WriteNative(Path.Combine(fixture.Host, "dotnet.exe"));
        var task = fixture.CreateTask();
        task.Execute().Should().BeFalse();
        task.Files.Should().BeEmpty();
        Directory.Exists(fixture.Product).Should().BeFalse();
    }

    [TestMethod]
    [DataRow("win_95", "12.0", "win-x86", true, false, false, true)]
    [DataRow("win_nt4", "12.0", "win-x86", true, false, false, false)]
    [DataRow("win_nt5", "12.0", "win-x86", true, false, false, false)]
    [DataRow("win_95", "11.0", "win-x86", true, false, false, false)]
    [DataRow("win_95", "12.0", "win-x64", true, false, false, false)]
    [DataRow("win_95", "12.0", "win-x86", false, false, false, false)]
    [DataRow("win_95", "12.0", "win-x86", true, true, false, false)]
    [DataRow("win_95", "12.0", "win-x86", true, false, true, false)]
    public void FrameworkDependentStartupHelperIsScopedToTheSelectedAppHost(
        string profile, string band, string rid, bool appHost, bool selfContained, bool aot, bool expected)
    {
        Fixture fixture = CreateFixture(profile);
        string output = Path.Combine(fixture.Root, "helper.txt");
        string consumer = Path.Combine(fixture.Root, "helper.proj");
        string builtIn = Path.Combine(Path.GetDirectoryName(typeof(Project).Assembly.Location)!, "Microsoft.Build.Tasks.Core.dll");
        File.WriteAllText(consumer, $$"""
            <Project>
              <UsingTask TaskName="WriteLinesToFile" AssemblyFile="{{SecurityElement.Escape(builtIn)}}" />
              <PropertyGroup>
                <_LegacyWindowsSdkHost>{{profile}}</_LegacyWindowsSdkHost>
                <BundledNETCoreAppTargetFrameworkVersion>12.0</BundledNETCoreAppTargetFrameworkVersion>
                <TargetFrameworkIdentifier>.NETCoreApp</TargetFrameworkIdentifier>
                <_TargetFrameworkVersionWithoutV>{{band}}</_TargetFrameworkVersionWithoutV>
                <UseAppHost>{{appHost}}</UseAppHost><SelfContained>{{selfContained}}</SelfContained><PublishAot>{{aot}}</PublishAot>
              </PropertyGroup>
              <Import Project="{{SecurityElement.Escape(Path.Combine(fixture.Root, "LegacyWindowsRuntimePack.targets"))}}" />
              <Target Name="ResolveFrameworkReferences">
                <PropertyGroup><AppHostRuntimeIdentifier>{{rid}}</AppHostRuntimeIdentifier>
                  <AppHostSourcePath>{{SecurityElement.Escape(fixture.Template)}}</AppHostSourcePath></PropertyGroup>
              </Target>
              <Target Name="AssignTargetPaths" />
              <Target Name="Snapshot" DependsOnTargets="AssignTargetPaths">
                <WriteLinesToFile File="{{SecurityElement.Escape(output)}}" Overwrite="true"
                  Lines="@(Content->'%(Filename)%(Extension)|%(TargetPath)|%(CopyToOutputDirectory)|%(CopyToPublishDirectory)|%(ExcludeFromSingleFile)')" />
              </Target>
            </Project>
            """);
        using var collection = new ProjectCollection();
        var logger = new LayoutLogger();
        SdkLayoutBuild.Run(collection, consumer, fixture.Root, ["Snapshot"], logger, () => logger.Text);
        File.ReadAllText(output).Trim().Should().Be(expected
            ? "win95_xmm.dll|win95_xmm.dll|PreserveNewest|PreserveNewest|true" : "");
    }
}
