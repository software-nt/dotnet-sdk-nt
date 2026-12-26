// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Reflection.PortableExecutable;
using Microsoft.DotNet.Build.Tasks;

namespace Microsoft.CoreSdkTasks.Tests;

public partial class LegacyWindowsSdkLayoutTests
{
    [TestMethod]
    [DataRow("win_nt4")]
    [DataRow("win_nt5")]
    public void TargetComposesSelectedNuGetCommonAndPreservesDesktopTools(string profile)
    {
        Fixture fixture = CreateFixture(profile);
        string original = WriteSdkNuGet(fixture);
        string desktop = Path.Combine(fixture.Sdk, "tools", "net472", "NuGet.Common.dll");
        Fixture.WriteManaged(desktop, version: new System.Version(8, 2, 0, 0));
        byte[] desktopBytes = File.ReadAllBytes(desktop);
        string component = WriteNuGetComponent(fixture);
        var properties = new Dictionary<string, string> { ["LegacyWindowsNuGetCommonPath"] = component };
        fixture.Build(properties);
        string sdk = Path.Combine(fixture.Product, "sdk", Fixture.Version);
        File.ReadAllBytes(Path.Combine(sdk, "NuGet.Common.dll")).Should().Equal(File.ReadAllBytes(component));
        File.ReadAllBytes(Path.Combine(sdk, "tools", "net472", "NuGet.Common.dll")).Should().Equal(desktopBytes);
        Dictionary<string, DateTime> times = Directory.GetFiles(fixture.Product, "*", SearchOption.AllDirectories)
            .ToDictionary(path => path, File.GetLastWriteTimeUtc);
        fixture.Build(properties);
        AssertTimes(times);
        Fixture.WriteManaged(component, version: new System.Version(8, 3, 0, 0));
        fixture.Build(properties, success: false);
        AssertTimes(times);
    }

    [TestMethod]
    public void NuGetCommonIsOnlyReplacedWhenExplicitlySelected()
    {
        Fixture fixture = CreateFixture();
        string original = WriteSdkNuGet(fixture);
        WriteNuGetComponent(fixture);
        GetLegacyWindowsSdkLayout task = fixture.CreateTask();
        task.Execute().Should().BeTrue();
        task.Files.Single(item => item.GetMetadata("DestinationPath")
            == Path.Combine(fixture.Product, "sdk", Fixture.Version, "NuGet.Common.dll")).ItemSpec.Should().Be(original);
    }

    [TestMethod]
    [DataRow("missing-file")]
    [DataRow("missing-sdk-assembly")]
    [DataRow("native-image")]
    [DataRow("wrong-identity")]
    [DataRow("wrong-version")]
    [DataRow("overlapping-output")]
    public void InvalidNuGetComponentsProduceNoPartialPlan(string failure)
    {
        Fixture fixture = CreateFixture();
        string original = WriteSdkNuGet(fixture);
        string component = WriteNuGetComponent(fixture);
        GetLegacyWindowsSdkLayout task = fixture.CreateTask();
        task.NuGetCommonPath = component;
        switch (failure)
        {
            case "missing-file": File.Delete(component); break;
            case "missing-sdk-assembly": File.Delete(original); break;
            case "native-image": Fixture.WriteNative(component, Machine.I386); break;
            case "wrong-identity": Fixture.WriteManaged(component, "Another.Assembly", new System.Version(8, 2, 0, 0)); break;
            case "wrong-version": Fixture.WriteManaged(component, version: new System.Version(8, 3, 0, 0)); break;
            case "overlapping-output": task.DestinationRoot = Path.GetDirectoryName(component)!; break;
        }
        task.Execute().Should().BeFalse();
        task.Log.HasLoggedErrors.Should().BeTrue();
        task.Files.Should().BeEmpty();
        Directory.Exists(fixture.Product).Should().BeFalse();
    }

    private static string WriteSdkNuGet(Fixture fixture)
    {
        string path = Path.Combine(fixture.Sdk, "NuGet.Common.dll");
        Fixture.WriteManaged(path, version: new System.Version(8, 2, 0, 0));
        return path;
    }

    private static string WriteNuGetComponent(Fixture fixture)
    {
        string path = Path.Combine(fixture.Root, "nuget-input", "NuGet.Common.dll");
        Fixture.WriteManaged(path, version: new System.Version(8, 2, 0, 0));
        // Change bytes while retaining a valid PE and the selected assembly identity.
        using FileStream stream = new(path, FileMode.Append);
        stream.WriteByte(42);
        return path;
    }
}
