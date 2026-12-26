// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Reflection.PortableExecutable;
using Microsoft.DotNet.Build.Tasks;

namespace Microsoft.CoreSdkTasks.Tests;

public partial class LegacyWindowsSdkLayoutTests
{
    private static readonly string[] s_vstestComponentFiles =
    [
        "Microsoft.TestPlatform.CoreUtilities.dll",
        "Microsoft.TestPlatform.CommunicationUtilities.dll",
        Path.Combine("Extensions", "Microsoft.VisualStudio.TestPlatform.Extensions.Trx.TestLogger.dll")
    ];

    [TestMethod]
    [DataRow("win_nt4")]
    [DataRow("win_nt5")]
    public void TargetComposesPinnedVSTestAndPreservesOtherTestAssets(string profile)
    {
        Fixture fixture = CreateFixture(profile);
        string component = WriteVSTestComponents(fixture);
        string[] retained =
        [
            "testhost.dll",
            "vstest.console.deps.json",
            "vstest.console.runtimeconfig.json",
            Path.Combine("ref", "Microsoft.TestPlatform.CoreUtilities.dll"),
            Path.Combine("Extensions", "Microsoft.TestPlatform.Extensions.BlameDataCollector.dll")
        ];
        foreach (string relative in retained)
        {
            fixture.WriteSdk(relative, "retained " + relative);
        }

        var properties = new Dictionary<string, string> { ["LegacyWindowsVSTestPath"] = component };
        fixture.Build(properties);
        string sdk = Path.Combine(fixture.Product, "sdk", Fixture.Version);
        foreach (string relative in s_vstestComponentFiles)
        {
            File.ReadAllBytes(Path.Combine(sdk, relative)).Should().Equal(File.ReadAllBytes(Path.Combine(component, relative)));
        }
        foreach (string relative in retained)
        {
            File.ReadAllBytes(Path.Combine(sdk, relative)).Should().Equal(File.ReadAllBytes(Path.Combine(fixture.Sdk, relative)));
        }

        Dictionary<string, DateTime> times = Directory.GetFiles(fixture.Product, "*", SearchOption.AllDirectories)
            .ToDictionary(path => path, File.GetLastWriteTimeUtc);
        fixture.Build(properties);
        AssertTimes(times);
        File.Delete(Path.Combine(component, s_vstestComponentFiles[1]));
        fixture.Build(properties, success: false);
        AssertTimes(times);
    }

    [TestMethod]
    public void VSTestIsOnlyReplacedWhenExplicitlySelected()
    {
        Fixture fixture = CreateFixture();
        WriteVSTestComponents(fixture);
        GetLegacyWindowsSdkLayout task = fixture.CreateTask();
        task.Execute().Should().BeTrue();
        foreach (string relative in s_vstestComponentFiles)
        {
            task.Files.Single(item => item.GetMetadata("DestinationPath") == Path.Combine(fixture.Product, "sdk", Fixture.Version, relative))
                .ItemSpec.Should().Be(Path.Combine(fixture.Sdk, relative));
        }
    }

    [TestMethod]
    [DataRow("missing-parser")]
    [DataRow("missing-transport")]
    [DataRow("missing-logger")]
    [DataRow("missing-sdk-assembly")]
    [DataRow("native-image")]
    [DataRow("wrong-identity")]
    [DataRow("wrong-version")]
    [DataRow("output-inside-input")]
    [DataRow("input-inside-output")]
    public void InvalidVSTestComponentsProduceNoPartialPlan(string failure)
    {
        Fixture fixture = CreateFixture();
        string component = WriteVSTestComponents(fixture);
        string parser = Path.Combine(component, s_vstestComponentFiles[0]);
        GetLegacyWindowsSdkLayout task = fixture.CreateTask();
        task.VSTestPath = component;
        switch (failure)
        {
            case "missing-parser": File.Delete(parser); break;
            case "missing-transport": File.Delete(Path.Combine(component, s_vstestComponentFiles[1])); break;
            case "missing-logger": File.Delete(Path.Combine(component, s_vstestComponentFiles[2])); break;
            case "missing-sdk-assembly": File.Delete(Path.Combine(fixture.Sdk, s_vstestComponentFiles[2])); break;
            case "native-image": Fixture.WriteNative(parser, Machine.I386); break;
            case "wrong-identity": Fixture.WriteManaged(parser, "Another.Assembly", new System.Version(15, 0, 0, 0)); break;
            case "wrong-version": Fixture.WriteManaged(parser, version: new System.Version(16, 0, 0, 0)); break;
            case "output-inside-input": task.DestinationRoot = Path.Combine(component, "output"); break;
            case "input-inside-output": task.VSTestPath = Path.Combine(fixture.Product, "input"); break;
        }
        task.Execute().Should().BeFalse();
        task.Log.HasLoggedErrors.Should().BeTrue();
        task.Files.Should().BeEmpty();
        task.FilesToCopy.Should().BeEmpty();
        Directory.Exists(fixture.Product).Should().BeFalse();
    }

    private static string WriteVSTestComponents(Fixture fixture)
    {
        string component = Path.Combine(fixture.Root, "vstest-input");
        foreach (string relative in s_vstestComponentFiles)
        {
            string original = Path.Combine(fixture.Sdk, relative);
            Fixture.WriteManaged(original, version: new System.Version(15, 0, 0, 0));
            string selected = Path.Combine(component, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(selected)!);
            File.Copy(original, selected);
            using FileStream stream = new(selected, FileMode.Append);
            stream.WriteByte(42);
        }
        return component;
    }
}
