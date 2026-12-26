// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using Microsoft.DotNet.Build.Tasks;

namespace Microsoft.CoreSdkTasks.Tests;

[TestClass]
public class LegacyWindowsSdkArchiveTests : SdkTest
{
    [TestMethod]
    public void ArchiveContainsOnlySelectedFilesWithPortableRelativeNames()
    {
        var fixture = CreateFixture();
        File.WriteAllText(Path.Combine(fixture.Root, "unowned.cache"), "exclude me");
        var task = fixture.Task();
        task.Execute().Should().BeTrue();
        using var archive = ZipFile.OpenRead(fixture.Archive);
        archive.Entries.Select(entry => entry.FullName).Should().Equal("dotnet.exe", "sdk/version/tool.dll");
        using var reader = new StreamReader(archive.GetEntry("sdk/version/tool.dll")!.Open());
        reader.ReadToEnd().Should().Be("tool payload");
        task.ArchiveSha256.Should().Be(Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(fixture.Archive))));
    }

    [TestMethod]
    public void WarmBuildKeepsArchiveAndRepairsChangedContentsAndCorruption()
    {
        var fixture = CreateFixture();
        fixture.Task().Execute().Should().BeTrue();
        // Use a sentinel rather than relying on filesystem timestamp resolution.
        DateTime sentinel = new(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(fixture.Archive, sentinel);
        File.SetLastWriteTimeUtc(fixture.Host, sentinel.AddDays(1));
        fixture.Task().Execute().Should().BeTrue();
        File.GetLastWriteTimeUtc(fixture.Archive).Should().Be(sentinel);

        DateTime inputTime = File.GetLastWriteTimeUtc(fixture.Host);
        File.WriteAllText(fixture.Host, "HOST payload");
        File.SetLastWriteTimeUtc(fixture.Host, inputTime);
        fixture.Task().Execute().Should().BeTrue();
        using (var archive = ZipFile.OpenRead(fixture.Archive))
        using (var reader = new StreamReader(archive.GetEntry("dotnet.exe")!.Open()))
        {
            reader.ReadToEnd().Should().Be("HOST payload");
        }
        File.WriteAllText(fixture.Archive, "damaged zip");
        fixture.Task().Execute().Should().BeTrue();
        using (var archive = ZipFile.OpenRead(fixture.Archive))
        {
            archive.Entries.Should().HaveCount(2);
        }
        File.Delete(fixture.Archive);
        fixture.Task().Execute().Should().BeTrue();
        File.Exists(fixture.Archive).Should().BeTrue();
    }

    [TestMethod]
    public void RemovedInputsRemoveArchiveEntries()
    {
        var fixture = CreateFixture();
        fixture.Task().Execute().Should().BeTrue();
        fixture.Task([fixture.Host]).Execute().Should().BeTrue();
        using var archive = ZipFile.OpenRead(fixture.Archive);
        archive.Entries.Select(entry => entry.FullName).Should().Equal("dotnet.exe");
    }

    [TestMethod]
    [DataRow("outside")]
    [DataRow("duplicate")]
    [DataRow("case-duplicate")]
    [DataRow("missing")]
    [DataRow("empty")]
    [DataRow("archive-is-input")]
    [DataRow("checksum-is-input")]
    public void InvalidInputsLeaveExistingArchiveUntouched(string failure)
    {
        var fixture = CreateFixture();
        fixture.Task().Execute().Should().BeTrue();
        byte[] before = File.ReadAllBytes(fixture.Archive);
        DateTime timestamp = File.GetLastWriteTimeUtc(fixture.Archive);
        string[] files = failure switch
        {
            "outside" => [fixture.Archive],
            "duplicate" => [fixture.Host, fixture.Host],
            "case-duplicate" => [fixture.Host, Path.Combine(fixture.Root, "DOTNET.EXE")],
            "missing" => [Path.Combine(fixture.Root, "missing.dll")],
            "empty" => [],
            _ => [fixture.Host]
        };
        if (failure == "checksum-is-input")
        {
            string checksum = Path.Combine(fixture.Root, "checksum.sha256");
            File.WriteAllText(checksum, "selected source");
            files = [checksum];
        }
        var task = fixture.Task(files);
        if (failure == "archive-is-input")
        {
            task.DestinationArchive = fixture.Host;
        }
        if (failure == "checksum-is-input")
        {
            task.DestinationArchive = Path.Combine(fixture.Root, "checksum");
        }
        task.Execute().Should().BeFalse();
        task.Log.HasLoggedErrors.Should().BeTrue();
        task.ArchiveSha256.Should().BeEmpty();
        File.ReadAllBytes(fixture.Archive).Should().Equal(before);
        File.GetLastWriteTimeUtc(fixture.Archive).Should().Be(timestamp);
        File.ReadAllText(fixture.Host).Should().Be("host payload");
        Directory.GetFiles(Path.GetDirectoryName(fixture.Archive)!, "*.tmp").Should().BeEmpty();
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public void FailedReplacementPreservesPreviousArchiveAndRemovesTemporaryFile()
    {
        var fixture = CreateFixture();
        fixture.Task().Execute().Should().BeTrue();
        byte[] before = File.ReadAllBytes(fixture.Archive);
        File.WriteAllText(fixture.Host, "changed input");
        using var held = new FileStream(fixture.Archive, FileMode.Open, FileAccess.Read, FileShare.Read);
        var task = fixture.Task();
        task.Execute().Should().BeFalse();
        task.Log.HasLoggedErrors.Should().BeTrue();
        task.ArchiveSha256.Should().BeEmpty();
        File.ReadAllBytes(fixture.Archive).Should().Equal(before);
        Directory.GetFiles(Path.GetDirectoryName(fixture.Archive)!, "*.tmp").Should().BeEmpty();
    }

    private Fixture CreateFixture() => new(TestAssetsManager.CreateTestDirectory(identifier: Guid.NewGuid().ToString("N")).Path);

    private sealed class Fixture
    {
        public Fixture(string directory)
        {
            Root = Path.Combine(directory, "layout");
            Archive = Path.Combine(directory, "artifacts", "sdk.zip");
            Directory.CreateDirectory(Path.GetDirectoryName(Tool)!);
            File.WriteAllText(Host, "host payload");
            File.WriteAllText(Tool, "tool payload");
        }

        public string Root { get; }
        public string Archive { get; }
        public string Host => Path.Combine(Root, "dotnet.exe");
        public string Tool => Path.Combine(Root, "sdk", "version", "tool.dll");

        public CreateLegacyWindowsSdkArchive Task(string[]? files = null) => new()
        {
            BuildEngine = new MockBuildEngine(), LayoutRoot = Root, DestinationArchive = Archive,
            Files = (files ?? [Tool, Host]).Select(file => (ITaskItem)new TaskItem(file)).ToArray()
        };
    }
}
