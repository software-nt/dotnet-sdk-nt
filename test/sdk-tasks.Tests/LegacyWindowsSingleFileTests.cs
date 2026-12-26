// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Security;
using System.Text;
using Microsoft.Build.Evaluation;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Microsoft.CoreSdkTasks.Tests;

[TestClass]
[DoNotParallelize]
public class LegacyWindowsSingleFileTests : SdkTest
{
    [TestMethod]
    [DataRow("default", true)]
    [DataRow("framework-dependent", false)]
    [DataRow("ordinary-self-contained", false)]
    [DataRow("native-aot", false)]
    [DataRow("other-band", false)]
    [DataRow("other-rid", false)]
    [DataRow("other-pack-version", false)]
    [DataRow("no-core-reference", false)]
    [DataRow("mono", false)]
    [DataRow("native-aot-label", false)]
    [DataRow("custom-label", false)]
    [DataRow("custom-host", false)]
    [DataRow("custom-host-compression", false)]
    public void DynamicBundleUsesOnlyTheSelectedPrivateNativeAssets(string scenario, bool selected)
    {
        Fixture fixture = CreateFixture(scenario);
        fixture.Build();
        string[] snapshot = File.ReadAllLines(fixture.Output);
        string expectedHost = selected ? "ported/apphost.exe" : scenario.StartsWith("custom-host", StringComparison.Ordinal)
            ? "custom/singlefilehost.exe" : "stock/singlefilehost.exe";
        snapshot.Should().Contain("host=" + expectedHost).And.Contain("dynamic=" + (selected ? "true" : ""));
        string native = selected ? "false|true" : "true|false";
        foreach (string kind in new[] { "asset", "copy" })
        {
            snapshot.Should().Contain(kind + "=private/coreclr.dll|" + native)
                .And.Contain(kind + "=private/corelib.dll|false|false")
                .And.Contain(kind + "=other/version.dll|true|false")
                .And.Contain(kind + "=other/rid.dll|true|false")
                .And.Contain(kind + "=other/package.dll|true|false");
        }
    }

    [TestMethod]
    [DataRow("EnableCompressionInSingleFile", "LEGACYSDK1001")]
    [DataRow("IncludeNativeLibrariesForSelfExtract", "LEGACYSDK1002")]
    [DataRow("IncludeAllContentForSelfExtract", "LEGACYSDK1002")]
    public void DynamicBundleRejectsFeaturesRequiringAnEmbeddedHost(string property, string code)
    {
        Fixture fixture = CreateFixture("default", property);
        fixture.Build(success: false);
        fixture.Log.Should().Contain(code);
        File.Exists(fixture.Output).Should().BeFalse();
    }

    private static Fixture CreateFixture(string scenario, string? unsupportedProperty = null)
    {
        string root = Path.Combine(SdkTestContext.Current.TestExecutionDirectory, "LegacySingleFile", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string target = LayoutFiles.GetPath("LegacyWindowsRuntimePack.targets",
            Path.Combine("src", "Layout", "redist", "targets", "LegacyWindowsRuntimePack.targets"));
        string output = Path.Combine(root, "snapshot.txt");
        string project = Path.Combine(root, "consumer.proj");
        string builtIn = Path.Combine(Path.GetDirectoryName(typeof(Project).Assembly.Location)!, "Microsoft.Build.Tasks.Core.dll");
        string label = scenario switch { "mono" => "Mono", "native-aot-label" => "NativeAOT", "custom-label" => "Custom", _ => "" };
        string reference = scenario == "no-core-reference" ? "" : $"<FrameworkReference Include=\"Microsoft.NETCore.App\" RuntimePackLabels=\"{label}\" />";
        string extra = unsupportedProperty is null ? "" : $"<{unsupportedProperty}>true</{unsupportedProperty}>";
        File.WriteAllText(project, $$"""
            <Project>
              <UsingTask TaskName="WriteLinesToFile" AssemblyFile="{{SecurityElement.Escape(builtIn)}}" />
              <UsingTask TaskName="Error" AssemblyFile="{{SecurityElement.Escape(builtIn)}}" />
              <PropertyGroup>
                <TargetFrameworkIdentifier>.NETCoreApp</TargetFrameworkIdentifier>
                <BundledNETCoreAppTargetFrameworkVersion>12.0</BundledNETCoreAppTargetFrameworkVersion>
                <_TargetFrameworkVersionWithoutV>{{(scenario == "other-band" ? "11.0" : "12.0")}}</_TargetFrameworkVersionWithoutV>
                <RuntimeIdentifier>{{(scenario == "other-rid" ? "win-x64" : "win-x86")}}</RuntimeIdentifier>
                <SelfContained>{{(scenario == "framework-dependent" ? "false" : "true")}}</SelfContained>
                <PublishSingleFile>{{(scenario == "ordinary-self-contained" ? "false" : "true")}}</PublishSingleFile>
                <PublishAot>{{(scenario == "native-aot" ? "true" : "false")}}</PublishAot>
                <_LegacyWindowsSdkRuntimePackVersion>12.0.0-dev</_LegacyWindowsSdkRuntimePackVersion>
                <AppHostSourcePath>ported/apphost.exe</AppHostSourcePath>
                <SingleFileHostSourcePath>{{(scenario.StartsWith("custom-host", StringComparison.Ordinal) ? "custom/singlefilehost.exe" : "stock/singlefilehost.exe")}}</SingleFileHostSourcePath>
                <EnableCompressionInSingleFile>{{(scenario == "custom-host-compression" ? "true" : "false")}}</EnableCompressionInSingleFile>
                {{extra}}
              </PropertyGroup>
              <ItemGroup>
                {{reference}}
                <ResolvedSingleFileHostPack Include="host-pack" Path="stock/singlefilehost.exe" />
                <KnownFrameworkReference Include="Microsoft.NETCore.App" TargetFramework="net12.0" />
                <RuntimePackAsset Include="private/coreclr.dll" AssetType="native" NuGetPackageId="Microsoft.NETCore.App.Runtime.win-x86" NuGetPackageVersion="{{(scenario == "other-pack-version" ? "99.0.0-custom" : "12.0.0-dev")}}" RuntimeIdentifier="win-x86" DropFromSingleFile="true" ExcludeFromSingleFile="false" />
                <RuntimePackAsset Include="private/corelib.dll" AssetType="runtime" NuGetPackageId="Microsoft.NETCore.App.Runtime.win-x86" NuGetPackageVersion="12.0.0-dev" RuntimeIdentifier="win-x86" DropFromSingleFile="false" ExcludeFromSingleFile="false" />
                <RuntimePackAsset Include="other/version.dll" AssetType="native" NuGetPackageId="Microsoft.NETCore.App.Runtime.win-x86" NuGetPackageVersion="99.0.0-custom" RuntimeIdentifier="win-x86" DropFromSingleFile="true" ExcludeFromSingleFile="false" />
                <RuntimePackAsset Include="other/rid.dll" AssetType="native" NuGetPackageId="Microsoft.NETCore.App.Runtime.win-x86" NuGetPackageVersion="12.0.0-dev" RuntimeIdentifier="win-x64" DropFromSingleFile="true" ExcludeFromSingleFile="false" />
                <RuntimePackAsset Include="other/package.dll" AssetType="native" NuGetPackageId="Other.Package" NuGetPackageVersion="12.0.0-dev" RuntimeIdentifier="win-x86" DropFromSingleFile="true" ExcludeFromSingleFile="false" />
              </ItemGroup>
              <Import Project="{{SecurityElement.Escape(target)}}" />
              <Target Name="ProcessFrameworkReferences" />
              <Target Name="ResolveRuntimePackAssets" DependsOnTargets="ProcessFrameworkReferences">
                <ItemGroup><ReferenceCopyLocalPaths Include="@(RuntimePackAsset)" /></ItemGroup>
              </Target>
              <Target Name="_GetAppHostCreationConfiguration" />
              <Target Name="Snapshot" DependsOnTargets="ResolveRuntimePackAssets;_GetAppHostCreationConfiguration">
                <WriteLinesToFile File="{{SecurityElement.Escape(output)}}" Overwrite="true"
                    Lines="host=$(SingleFileHostSourcePath);dynamic=$(_LegacyWindowsSdkDynamicSingleFileHost);@(RuntimePackAsset->'asset=%(Identity)|%(DropFromSingleFile)|%(ExcludeFromSingleFile)');@(ReferenceCopyLocalPaths->'copy=%(Identity)|%(DropFromSingleFile)|%(ExcludeFromSingleFile)')" />
              </Target>
            </Project>
            """);
        return new Fixture(project, root, output);
    }

    private sealed class Fixture(string project, string root, string output)
    {
        private readonly LayoutLogger _logger = new();
        public string Output => output;
        public string Log => _logger.Text;

        public void Build(bool success = true)
        {
            using var collection = new ProjectCollection();
            SdkLayoutBuild.Run(collection, project, root, ["Snapshot"], _logger, () => _logger.Text, success);
        }
    }

    private sealed class LayoutLogger : Logger
    {
        private readonly StringBuilder _text = new();
        public string Text => _text.ToString();

        public override void Initialize(IEventSource eventSource)
        {
            eventSource.AnyEventRaised += (_, args) => _text.AppendLine(
                args is BuildErrorEventArgs error ? error.Code + ": " + error.Message : args.Message);
        }
    }
}
