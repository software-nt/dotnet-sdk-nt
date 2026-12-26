// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace Microsoft.CoreSdkTasks.Tests;

public partial class LegacyWindowsSdkLayoutTests
{
    [TestMethod]
    [DataRow("win_nt4")]
    [DataRow("win_nt5")]
    [DataRow("win_95")]
    public void LayoutPreservesOrdinaryAndNamedLegacyApphostTemplates(string profile)
    {
        Fixture fixture = CreateFixture(profile);
        // Distinguish the original pack payload from the ported template.
        using (FileStream stream = File.OpenWrite(fixture.PackTemplate))
        {
            stream.Seek(0, SeekOrigin.End);
            stream.Write("ordinary apphost"u8);
        }
        byte[] ordinary = File.ReadAllBytes(fixture.PackTemplate);
        byte[] legacy = File.ReadAllBytes(fixture.Template);
        var pack = fixture.WriteRuntimePack();
        var properties = new Dictionary<string, string> { ["LegacyWindowsRuntimePackArchive"] = pack.Archive };
        fixture.Build(properties);

        string native = Path.GetDirectoryName(Path.Combine(fixture.Product,
            Path.GetRelativePath(fixture.Bundled, fixture.PackTemplate)))!;
        string modernHost = Path.Combine(native, "apphost.windows.exe");
        string namedLegacyHost = Path.Combine(native, $"apphost.{profile}.exe");
        File.ReadAllBytes(modernHost).Should().Equal(ordinary);
        File.ReadAllBytes(namedLegacyHost).Should().Equal(legacy);
        File.ReadAllBytes(Path.Combine(native, "apphost.exe")).Should().Equal(ordinary);
        File.ReadAllBytes(fixture.PackTemplate).Should().Equal(ordinary, "composition must preserve its inputs");
        File.ReadAllBytes(Path.Combine(fixture.Product, "sdk", Fixture.Version, "AppHostTemplate", "apphost.exe"))
            .Should().Equal(legacy, "SDK tool shims still follow the host profile");

        DateTime modernTime = File.GetLastWriteTimeUtc(modernHost);
        DateTime legacyTime = File.GetLastWriteTimeUtc(namedLegacyHost);
        fixture.Build(properties);
        File.GetLastWriteTimeUtc(modernHost).Should().Be(modernTime);
        File.GetLastWriteTimeUtc(namedLegacyHost).Should().Be(legacyTime);
        File.WriteAllText(modernHost, "corrupted sidecar");
        File.Delete(namedLegacyHost);
        fixture.Build(properties);
        File.ReadAllBytes(modernHost).Should().Equal(ordinary);
        File.ReadAllBytes(namedLegacyHost).Should().Equal(legacy);
        File.ReadAllBytes(Path.Combine(native, "apphost.exe")).Should().Equal(ordinary);
    }
}
