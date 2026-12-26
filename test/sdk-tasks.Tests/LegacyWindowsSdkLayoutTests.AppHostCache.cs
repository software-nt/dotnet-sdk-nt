// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Security;
using Microsoft.Build.Evaluation;

namespace Microsoft.CoreSdkTasks.Tests;

public partial class LegacyWindowsSdkLayoutTests
{
    [TestMethod]
    public void ChangingApplicationTargetInvalidatesEqualTimestampHostTemplates()
    {
        Fixture fixture = CreateFixture("win_95");
        string native = Path.GetDirectoryName(fixture.PackTemplate)!;
        DateTime old = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        foreach (string profile in new[] { "win_95", "win_nt4", "windows" })
        {
            string template = Path.Combine(native, $"apphost.{profile}.exe");
            File.WriteAllText(template, profile.PadRight(24, ' '));
            File.SetLastWriteTimeUtc(template, old);
        }
        string intermediate = Path.Combine(fixture.Root, "obj");
        Directory.CreateDirectory(intermediate);
        string assembly = Path.Combine(intermediate, "App.dll");
        File.WriteAllText(assembly, "same assembly");
        File.SetLastWriteTimeUtc(assembly, old);
        string output = Path.Combine(intermediate, "apphost.exe");
        string executions = Path.Combine(fixture.Root, "executions.txt");
        string project = Path.Combine(fixture.Root, "apphost-cache.proj");
        string builtIn = Path.Combine(Path.GetDirectoryName(typeof(Project).Assembly.Location)!, "Microsoft.Build.Tasks.Core.dll");
        File.WriteAllText(project, $$"""
            <Project>
              <UsingTask TaskName="Copy" AssemblyFile="{{SecurityElement.Escape(builtIn)}}" />
              <UsingTask TaskName="Delete" AssemblyFile="{{SecurityElement.Escape(builtIn)}}" />
              <UsingTask TaskName="ReadLinesFromFile" AssemblyFile="{{SecurityElement.Escape(builtIn)}}" />
              <UsingTask TaskName="WriteLinesToFile" AssemblyFile="{{SecurityElement.Escape(builtIn)}}" />
              <PropertyGroup>
                <_LegacyWindowsSdkHost>win_95</_LegacyWindowsSdkHost>
                <BundledNETCoreAppTargetFrameworkVersion>12.0</BundledNETCoreAppTargetFrameworkVersion>
                <TargetFrameworkIdentifier>.NETCoreApp</TargetFrameworkIdentifier>
                <_TargetFrameworkVersionWithoutV>12.0</_TargetFrameworkVersionWithoutV>
                <RuntimeIdentifier>win-x86</RuntimeIdentifier><AppHostRuntimeIdentifier>win-x86</AppHostRuntimeIdentifier>
                <UseAppHost>true</UseAppHost>
                <AppHostSourcePath>{{SecurityElement.Escape(fixture.PackTemplate)}}</AppHostSourcePath>
                <IntermediateOutputPath>{{SecurityElement.Escape(intermediate)}}</IntermediateOutputPath>
                <AppHostIntermediatePath>{{SecurityElement.Escape(output)}}</AppHostIntermediatePath>
              </PropertyGroup>
              <ItemGroup><ResolvedAppHostPack Include="host"><Path>{{SecurityElement.Escape(fixture.PackTemplate)}}</Path></ResolvedAppHostPack></ItemGroup>
              <Import Project="{{SecurityElement.Escape(Path.Combine(fixture.Root, "LegacyWindowsRuntimePack.targets"))}}" />
              <Target Name="ProcessFrameworkReferences" />
              <Target Name="ResolveFrameworkReferences" DependsOnTargets="ProcessFrameworkReferences" />
              <!-- Mirror the SDK's timestamp-based apphost target, with equally
                   old input templates and an unchanged managed assembly. -->
              <Target Name="_CreateAppHost" DependsOnTargets="ResolveFrameworkReferences"
                      Inputs="{{SecurityElement.Escape(assembly)}};$(AppHostSourcePath)" Outputs="$(AppHostIntermediatePath)">
                <Copy SourceFiles="$(AppHostSourcePath)" DestinationFiles="$(AppHostIntermediatePath)" />
                <WriteLinesToFile File="{{SecurityElement.Escape(executions)}}" Lines="$(LegacyWindowsTarget)" Overwrite="false" />
              </Target>
            </Project>
            """);
        foreach ((string target, int count) in new[] { ("win_95", 1), ("win_95", 1), ("windows", 2), ("win_nt4", 3), ("win_95", 4), ("win_95", 4) })
        {
            using var collection = new ProjectCollection(new Dictionary<string, string> { ["LegacyWindowsTarget"] = target });
            var logger = new ApplicationTargetLogger();
            SdkLayoutBuild.Run(collection, project, fixture.Root, ["_CreateAppHost"], logger, () => logger.Text);
            File.ReadAllText(output).TrimEnd().Should().Be(target);
            File.ReadAllLines(executions).Length.Should().Be(count);
            File.GetLastWriteTimeUtc(output).Should().Be(old);
            File.ReadAllText(Path.Combine(intermediate, "LegacyWindowsAppHost.inputs")).Trim()
                .Should().Be(Path.Combine(native, $"apphost.{target}.exe"));
        }
    }
}
