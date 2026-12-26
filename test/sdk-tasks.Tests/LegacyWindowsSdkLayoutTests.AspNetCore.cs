// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Reflection.PortableExecutable;
using System.Text.Json;
using Microsoft.DotNet.Build.Tasks;

namespace Microsoft.CoreSdkTasks.Tests;

public partial class LegacyWindowsSdkLayoutTests
{
    private const string AspNetVersion = "12.0.0-test";

    [TestMethod]
    [DataRow("win_nt4")]
    [DataRow("win_nt5")]
    public void TargetComposesTheSelectedAspNetFrameworkWithoutModifyingIt(string profile)
    {
        Fixture fixture = CreateFixture(profile);
        string input = WriteAspNetFramework(fixture);
        var properties = new Dictionary<string, string>
        {
            ["LegacyWindowsAspNetCoreLayoutPath"] = input,
            ["LegacyWindowsAspNetCoreVersion"] = AspNetVersion
        };
        fixture.Build(properties);
        string source = Path.Combine(input, "shared", "Microsoft.AspNetCore.App", AspNetVersion);
        string output = Path.Combine(fixture.Product, "shared", "Microsoft.AspNetCore.App", AspNetVersion);
        foreach (string path in Directory.GetFiles(source))
        {
            File.ReadAllBytes(Path.Combine(output, Path.GetFileName(path))).Should().Equal(File.ReadAllBytes(path));
        }
        Dictionary<string, DateTime> times = Directory.GetFiles(fixture.Product, "*", SearchOption.AllDirectories)
            .ToDictionary(path => path, File.GetLastWriteTimeUtc);
        fixture.Build(properties);
        AssertTimes(times);
        Fixture.WriteManaged(Path.Combine(source, "Microsoft.AspNetCore.dll"), "Wrong.Identity");
        fixture.Build(properties, success: false);
        AssertTimes(times);
    }

    [TestMethod]
    public void AspNetFrameworkIsOnlyIncludedWhenExplicitlySelected()
    {
        Fixture fixture = CreateFixture();
        WriteAspNetFramework(fixture);
        GetLegacyWindowsSdkLayout task = fixture.CreateTask();
        task.Execute().Should().BeTrue();
        task.Files.Should().NotContain(item => item.GetMetadata("DestinationPath")
            .Contains(Path.Combine("shared", "Microsoft.AspNetCore.App"), StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow("missing-version")]
    [DataRow("missing-layout")]
    [DataRow("wrong-band")]
    [DataRow("missing-assembly")]
    [DataRow("wrong-assembly-identity")]
    [DataRow("wrong-assembly-band")]
    [DataRow("wrong-native-machine")]
    [DataRow("wrong-rid")]
    [DataRow("wrong-framework-id")]
    [DataRow("wrong-tfm")]
    [DataRow("wrong-core-dependency")]
    [DataRow("newer-core-dependency")]
    [DataRow("newer-tool-dependency")]
    [DataRow("wrong-tool-band")]
    [DataRow("overlapping-output")]
    public void InvalidAspNetComponentsProduceNoPartialPlan(string failure)
    {
        Fixture fixture = CreateFixture();
        string input = WriteAspNetFramework(fixture);
        string source = Path.Combine(input, "shared", "Microsoft.AspNetCore.App", AspNetVersion);
        string config = Path.Combine(source, "Microsoft.AspNetCore.App.runtimeconfig.json");
        string deps = Path.Combine(source, "Microsoft.AspNetCore.App.deps.json");
        GetLegacyWindowsSdkLayout task = fixture.CreateTask();
        task.AspNetCoreLayoutPath = input;
        task.AspNetCoreVersion = AspNetVersion;
        switch (failure)
        {
            case "missing-version": task.AspNetCoreVersion = ""; break;
            case "missing-layout": task.AspNetCoreLayoutPath = ""; break;
            case "wrong-band": task.AspNetCoreVersion = "11.0.0"; break;
            case "missing-assembly": File.Delete(Path.Combine(source, "Microsoft.AspNetCore.Hosting.dll")); break;
            case "wrong-assembly-identity": Fixture.WriteManaged(Path.Combine(source, "Microsoft.AspNetCore.dll"), "Wrong.Identity"); break;
            case "wrong-assembly-band": Fixture.WriteManaged(Path.Combine(source, "Microsoft.AspNetCore.dll"), version: new System.Version(11, 0)); break;
            case "wrong-native-machine": Fixture.WriteNative(Path.Combine(source, "aspnetcorev2_inprocess.dll"), Machine.Amd64); break;
            case "wrong-rid": File.WriteAllText(deps, File.ReadAllText(deps).Replace("win-x86", "win-x64")); break;
            case "wrong-framework-id": File.WriteAllText(deps, File.ReadAllText(deps).Replace("Microsoft.AspNetCore.App.Runtime", "Unselected.Runtime")); break;
            case "wrong-tfm": File.WriteAllText(config, File.ReadAllText(config).Replace("net12.0", "net11.0")); break;
            case "wrong-core-dependency": File.WriteAllText(config, File.ReadAllText(config).Replace("Microsoft.NETCore.App", "Other.App")); break;
            case "newer-core-dependency": File.WriteAllText(config, File.ReadAllText(config).Replace("12.0.0", "12.0.1")); break;
            case "newer-tool-dependency": WriteAspNetToolConfig(fixture, "12.0.1"); break;
            case "wrong-tool-band": WriteAspNetToolConfig(fixture, "11.0.0"); break;
            case "overlapping-output": task.DestinationRoot = Path.Combine(input, "output"); break;
        }
        task.Execute().Should().BeFalse();
        task.Log.HasLoggedErrors.Should().BeTrue();
        task.Files.Should().BeEmpty();
        Directory.Exists(task.DestinationRoot).Should().BeFalse();
    }

    private static string WriteAspNetFramework(Fixture fixture)
    {
        string input = Path.Combine(fixture.Root, "aspnet-input");
        string source = Path.Combine(input, "shared", "Microsoft.AspNetCore.App", AspNetVersion);
        Directory.CreateDirectory(source);
        foreach (string name in new[] { "Microsoft.AspNetCore.dll", "Microsoft.AspNetCore.Hosting.dll", "Microsoft.AspNetCore.Components.dll" })
        {
            Fixture.WriteManaged(Path.Combine(source, name));
        }
        // The optional IIS native asset is copied unchanged, without claiming that
        // it runs on the selected legacy OS. Console watch uses managed assets.
        Fixture.WriteNative(Path.Combine(source, "aspnetcorev2_inprocess.dll"), minimumWindowsMajor: 10);
        File.WriteAllText(Path.Combine(source, "Microsoft.AspNetCore.App.runtimeconfig.json"), """
            { "runtimeOptions": { "tfm": "net12.0", "framework": { "name": "Microsoft.NETCore.App", "version": "12.0.0" } } }
            """);
        File.WriteAllText(Path.Combine(source, "Microsoft.AspNetCore.App.deps.json"), """
            { "runtimeTarget": { "name": ".NETCoreApp,Version=v12.0/win-x86" },
              "libraries": { "Microsoft.AspNetCore.App.Runtime.win-x86/12.0.0-test": { "type": "package" } } }
            """);
        fixture.WriteSdk("testhost-latest.runtimeconfig.json", """
            { "runtimeOptions": {
                // Existing testhost configs retain comments and trailing commas.
                "framework": { "name": "Microsoft.NETCore.App", "version": "1.0.0" },
              } }
            """);
        WriteAspNetToolConfig(fixture, AspNetVersion);
        return input;
    }

    private static void WriteAspNetToolConfig(Fixture fixture, string version) => fixture.WriteSdk(
        "DotnetTools/dotnet-watch/dotnet-watch.runtimeconfig.json",
        JsonSerializer.Serialize(new { runtimeOptions = new { frameworks = new[] { new { name = "Microsoft.AspNetCore.App", version } } } }));
}
