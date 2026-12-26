// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Security;
using Microsoft.Build.Evaluation;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Microsoft.CoreSdkTasks.Tests;

public partial class LegacyWindowsSdkLayoutTests
{
    [TestMethod]
    [DataRow("win_95", "", "win_95", true)]
    [DataRow("win_nt5", "", "win_nt5", false)]
    [DataRow("win_95", "windows", "windows", false)]
    [DataRow("win_95", "WINDOWS", "windows", false)]
    [DataRow("win_95", "win_nt4", "win_nt4", false)]
    [DataRow("win_95", "win_nt5", "win_nt5", false)]
    [DataRow("win_95", "win_nt6", "win_nt6", false)]
    [DataRow("win_nt5", "win_95", "win_95", true)]
    public void ApplicationHostTargetIsIndependentOfSdkHost(string host, string target, string expected, bool helper)
    {
        Dictionary<string, string> result = ReadApplicationTarget(host, target);
        Path.GetFileName(result["host"]).Should().Be($"apphost.{expected}.exe");
        result["target"].Should().Be(expected);
        result["helper"].Should().Be(helper ? "win95_xmm.dll" : "");
        result["shared"].Should().Be(host == "win_95" ? "false" : "");
    }

    [TestMethod]
    public void ModernX64TargetUsesRestoredStockHostWithoutPrivateAlias()
    {
        Dictionary<string, string> result = ReadApplicationTarget("win_95", "windows", selfContained: true,
            modernAlias: false, extraProperties: "<RuntimeIdentifier>win-x64</RuntimeIdentifier><AppHostRuntimeIdentifier>win-x64</AppHostRuntimeIdentifier>");
        Path.GetFileName(result["host"]).Should().Be("apphost.exe");
        result["pack"].Should().Be("12.0.0-stock");
        result["helper"].Should().BeEmpty();
        result["options"].Should().BeEmpty();
    }

    [TestMethod]
    public void ModernX86TargetStillRequiresItsPrivateAlias()
    {
        ReadApplicationTarget("win_95", "windows", modernAlias: false, error: "LEGACYSDK1004");
    }

    [TestMethod]
    public void CustomApplicationHostRetainsItsOwnTemplate()
    {
        Dictionary<string, string> result = ReadApplicationTarget("win_95", "windows", custom: true);
        Path.GetFileName(result["host"]).Should().Be("custom.exe");
        result["helper"].Should().BeEmpty();
    }

    [TestMethod]
    [DataRow("win_nt4")]
    [DataRow("win_nt5")]
    [DataRow("win_nt6")]
    public void ApplicationRuntimePackFollowsSelectedTarget(string target)
    {
        Dictionary<string, string> result = ReadApplicationTarget("win_95", target, selfContained: true);
        result["pack"].Should().Be("12.0.0-" + target);
    }

    [TestMethod]
    public void ModernTargetRetainsOrdinaryRuntimeDefaults()
    {
        Dictionary<string, string> result = ReadApplicationTarget("win_95", "windows", selfContained: true);
        result["pack"].Should().Be("12.0.0-stock");
        result["helper"].Should().BeEmpty();
    }

    [TestMethod]
    [DataRow("misspelled", "LEGACYSDK1003")]
    [DataRow("win_nt4", "LEGACYSDK1004")]
    public void InvalidOrUnavailableApplicationTargetDoesNotUseAnotherHost(string target, string diagnostic)
    {
        ReadApplicationTarget("win_95", target, available: false, error: diagnostic);
    }

    [TestMethod]
    public void MissingSelectedRuntimePackDoesNotUseSdkHostPack()
    {
        ReadApplicationTarget("win_95", "win_nt6", selfContained: true, available: false, error: "LEGACYSDK1005");
    }

    private Dictionary<string, string> ReadApplicationTarget(string host, string target,
        bool custom = false, bool selfContained = false, bool available = true, string? error = null,
        string extraProperties = "", string extraItems = "", bool modernAlias = true)
    {
        Fixture fixture = CreateFixture(host);
        string native = Path.GetDirectoryName(fixture.PackTemplate)!;
        string[] profiles = ["windows", "win_95", "win_nt4", "win_nt5", "win_nt6"];
        foreach (string profile in profiles.Where(profile => (available || profile == host || profile == "windows") && (modernAlias || profile != "windows")))
        {
            File.Copy(fixture.Template, Path.Combine(native, $"apphost.{profile}.exe"));
        }
        File.WriteAllText(Path.Combine(native, "win95_xmm.dll"), "helper");
        string configuredHost = custom ? Path.Combine(native, "custom.exe") : fixture.PackTemplate;
        if (custom)
        {
            File.Copy(fixture.Template, configuredHost);
        }
        string output = Path.Combine(fixture.Root, "selected-target.txt");
        string project = Path.Combine(fixture.Root, "selected-target.proj");
        string builtIn = Path.Combine(Path.GetDirectoryName(typeof(Project).Assembly.Location)!, "Microsoft.Build.Tasks.Core.dll");
        string index = available ? string.Join(Environment.NewLine, profiles.Where(p => p != "windows")
            .Select(p => $"<_LegacyWindowsSdkTargetPack Include=\"{p}\" RuntimeIdentifier=\"win-x86\" RuntimePackVersion=\"12.0.0-{p}\" />")) : "";
        File.WriteAllText(project, $$"""
            <Project>
              <UsingTask TaskName="WriteLinesToFile" AssemblyFile="{{SecurityElement.Escape(builtIn)}}" />
              <PropertyGroup>
                <_LegacyWindowsSdkHost>{{host}}</_LegacyWindowsSdkHost>
                <_LegacyWindowsSdkRuntimePackVersion>12.0.0-host</_LegacyWindowsSdkRuntimePackVersion>
                <BundledNETCoreAppTargetFrameworkVersion>12.0</BundledNETCoreAppTargetFrameworkVersion>
                <TargetFrameworkIdentifier>.NETCoreApp</TargetFrameworkIdentifier>
                <_TargetFrameworkVersionWithoutV>12.0</_TargetFrameworkVersionWithoutV>
                <LegacyWindowsTarget>{{target}}</LegacyWindowsTarget>
                <RuntimeIdentifier>win-x86</RuntimeIdentifier><AppHostRuntimeIdentifier>win-x86</AppHostRuntimeIdentifier>
                <UseAppHost>true</UseAppHost><SelfContained>{{selfContained}}</SelfContained>
                <AppHostSourcePath>{{SecurityElement.Escape(configuredHost)}}</AppHostSourcePath>
                {{extraProperties}}
              </PropertyGroup>
              <ItemGroup>
                <ResolvedAppHostPack Include="host"><Path>{{SecurityElement.Escape(fixture.PackTemplate)}}</Path></ResolvedAppHostPack>
                <FrameworkReference Include="Microsoft.NETCore.App" />
                <KnownFrameworkReference Include="Microsoft.NETCore.App" TargetFramework="net12.0" LatestRuntimeFrameworkVersion="12.0.0-stock" />
                {{index}}
                {{extraItems}}
              </ItemGroup>
              <Import Project="{{SecurityElement.Escape(Path.Combine(fixture.Root, "LegacyWindowsRuntimePack.targets"))}}" />
              <Target Name="ProcessFrameworkReferences" />
              <Target Name="ResolveFrameworkReferences" DependsOnTargets="ProcessFrameworkReferences" />
              <Target Name="AssignTargetPaths" DependsOnTargets="ResolveFrameworkReferences" />
              <Target Name="_GenerateRuntimeConfigurationFilesInputCache" />
              <Target Name="Snapshot" DependsOnTargets="AssignTargetPaths;_GenerateRuntimeConfigurationFilesInputCache">
                <PropertyGroup>
                  <SelectedHelper>@(Content->'%(TargetPath)')</SelectedHelper>
                  <SelectedPack>@(KnownFrameworkReference->'%(LatestRuntimeFrameworkVersion)')</SelectedPack>
                  <SelectedOptions>@(RuntimeHostConfigurationOption->'%(Identity)=%(Value)', '|')</SelectedOptions>
                </PropertyGroup>
                <WriteLinesToFile File="{{SecurityElement.Escape(output)}}" Overwrite="true"
                  Lines="host=$(AppHostSourcePath);target=$(_LegacyWindowsApplicationTarget);helper=$(SelectedHelper);pack=$(SelectedPack);shared=$(UseSharedCompilation);options=$(SelectedOptions)" />
              </Target>
            </Project>
            """);
        using var collection = new ProjectCollection();
        var logger = new ApplicationTargetLogger();
        SdkLayoutBuild.Run(collection, project, fixture.Root, ["Snapshot"], logger, () => logger.Text, success: error is null);
        if (error is not null)
        {
            logger.ErrorCodes.Should().Contain(error);
            File.Exists(output).Should().BeFalse();
            return [];
        }
        return File.ReadAllLines(output).Select(line => line.Split('=', 2))
            .ToDictionary(parts => parts[0], parts => parts[1]);
    }

    private sealed class ApplicationTargetLogger : Logger
    {
        private readonly List<string> _messages = [];
        public List<string> ErrorCodes { get; } = [];
        public string Text => string.Join(Environment.NewLine, _messages);

        public override void Initialize(IEventSource source)
        {
            source.AnyEventRaised += (_, args) => _messages.Add(args.Message ?? "");
            source.ErrorRaised += (_, args) => ErrorCodes.Add(args.Code ?? "");
        }
    }

}
