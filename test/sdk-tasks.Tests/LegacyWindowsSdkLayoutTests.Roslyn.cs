// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Reflection.PortableExecutable;
using Microsoft.DotNet.Build.Tasks;

namespace Microsoft.CoreSdkTasks.Tests;

public partial class LegacyWindowsSdkLayoutTests
{
    private static readonly string[] s_roslynMSBuildComponentFiles =
    [
        "Microsoft.CodeAnalysis.Workspaces.MSBuild.dll",
        Path.Combine("BuildHost-netcore", "Microsoft.CodeAnalysis.Workspaces.MSBuild.BuildHost.dll")
    ];

    [TestMethod]
    [DataRow("win_nt4")]
    [DataRow("win_nt5")]
    public void TargetComposesPinnedRoslynMSBuildAndPreservesOtherToolAssets(string profile)
    {
        Fixture fixture = CreateFixture(profile);
        string component = WriteRoslynMSBuildComponents(fixture);
        string format = Path.Combine("DotnetTools", "dotnet-format");
        string[] retained =
        [
            Path.Combine(format, "Microsoft.CodeAnalysis.Workspaces.MSBuild.Contracts.dll"),
            Path.Combine(format, "BuildHost-netcore", "Microsoft.CodeAnalysis.Workspaces.MSBuild.BuildHost.deps.json"),
            Path.Combine(format, "BuildHost-netcore", "Microsoft.CodeAnalysis.Workspaces.MSBuild.BuildHost.runtimeconfig.json"),
            Path.Combine(format, "BuildHost-net472", "Microsoft.CodeAnalysis.Workspaces.MSBuild.BuildHost.exe"),
            Path.Combine("DotnetTools", "dotnet-watch", "Microsoft.CodeAnalysis.Workspaces.MSBuild.dll")
        ];
        foreach (string relative in retained)
        {
            fixture.WriteSdk(relative, "retained " + relative);
        }
        var properties = new Dictionary<string, string> { ["LegacyWindowsRoslynMSBuildPath"] = component };
        fixture.Build(properties);
        string sdk = Path.Combine(fixture.Product, "sdk", Fixture.Version);
        foreach (string relative in s_roslynMSBuildComponentFiles)
        {
            File.ReadAllBytes(Path.Combine(sdk, format, relative)).Should().Equal(File.ReadAllBytes(Path.Combine(component, relative)));
        }
        foreach (string relative in retained)
        {
            File.ReadAllBytes(Path.Combine(sdk, relative)).Should().Equal(File.ReadAllBytes(Path.Combine(fixture.Sdk, relative)));
        }
        Dictionary<string, DateTime> times = Directory.GetFiles(fixture.Product, "*", SearchOption.AllDirectories)
            .ToDictionary(path => path, File.GetLastWriteTimeUtc);
        fixture.Build(properties);
        AssertTimes(times);
        File.Delete(Path.Combine(component, s_roslynMSBuildComponentFiles[1]));
        fixture.Build(properties, success: false);
        AssertTimes(times);
    }

    [TestMethod]
    public void RoslynMSBuildIsOnlyReplacedWhenExplicitlySelected()
    {
        Fixture fixture = CreateFixture();
        WriteRoslynMSBuildComponents(fixture);
        GetLegacyWindowsSdkLayout task = fixture.CreateTask();
        task.Execute().Should().BeTrue();
        foreach (string relative in s_roslynMSBuildComponentFiles)
        {
            string path = Path.Combine("DotnetTools", "dotnet-format", relative);
            task.Files.Single(item => item.GetMetadata("DestinationPath") == Path.Combine(fixture.Product, "sdk", Fixture.Version, path))
                .ItemSpec.Should().Be(Path.Combine(fixture.Sdk, path));
        }
    }

    [TestMethod]
    [DataRow("missing-client")]
    [DataRow("missing-build-host")]
    [DataRow("missing-sdk-assembly")]
    [DataRow("native-image")]
    [DataRow("wrong-identity")]
    [DataRow("wrong-version")]
    [DataRow("output-inside-input")]
    [DataRow("input-inside-output")]
    public void InvalidRoslynMSBuildComponentsProduceNoPartialPlan(string failure)
    {
        Fixture fixture = CreateFixture();
        string component = WriteRoslynMSBuildComponents(fixture);
        string client = Path.Combine(component, s_roslynMSBuildComponentFiles[0]);
        GetLegacyWindowsSdkLayout task = fixture.CreateTask();
        task.RoslynMSBuildPath = component;
        switch (failure)
        {
            case "missing-client": File.Delete(client); break;
            case "missing-build-host": File.Delete(Path.Combine(component, s_roslynMSBuildComponentFiles[1])); break;
            case "missing-sdk-assembly": File.Delete(Path.Combine(fixture.Sdk, "DotnetTools", "dotnet-format", s_roslynMSBuildComponentFiles[1])); break;
            case "native-image": Fixture.WriteNative(client, Machine.I386); break;
            case "wrong-identity": Fixture.WriteManaged(client, "Another.Assembly", new System.Version(5, 14, 0, 0)); break;
            case "wrong-version": Fixture.WriteManaged(client, version: new System.Version(5, 15, 0, 0)); break;
            case "output-inside-input": task.DestinationRoot = Path.Combine(component, "output"); break;
            case "input-inside-output": task.RoslynMSBuildPath = Path.Combine(fixture.Product, "input"); break;
        }
        task.Execute().Should().BeFalse();
        task.Log.HasLoggedErrors.Should().BeTrue();
        task.Files.Should().BeEmpty();
        task.FilesToCopy.Should().BeEmpty();
        Directory.Exists(fixture.Product).Should().BeFalse();
    }

    private static string WriteRoslynMSBuildComponents(Fixture fixture)
    {
        string component = Path.Combine(fixture.Root, "roslyn-msbuild-input");
        foreach (string relative in s_roslynMSBuildComponentFiles)
        {
            string original = Path.Combine(fixture.Sdk, "DotnetTools", "dotnet-format", relative);
            Fixture.WriteManaged(original, version: new System.Version(5, 14, 0, 0));
            string selected = Path.Combine(component, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(selected)!);
            File.Copy(original, selected);
            using FileStream stream = new(selected, FileMode.Append);
            stream.WriteByte(42);
        }
        return component;
    }
}
