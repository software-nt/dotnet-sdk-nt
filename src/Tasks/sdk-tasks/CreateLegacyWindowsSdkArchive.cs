// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography;

namespace Microsoft.DotNet.Build.Tasks;

/// <summary>Archives only the files owned by the legacy SDK composition target.</summary>
public sealed class CreateLegacyWindowsSdkArchive : Task
{
    [Required] public string LayoutRoot { get; set; } = null!;
    [Required] public ITaskItem[] Files { get; set; } = [];
    [Required] public string DestinationArchive { get; set; } = null!;
    [Output] public string ArchiveSha256 { get; set; } = "";

    public override bool Execute()
    {
        ArchiveSha256 = "";
        string? temporary = null;
        try
        {
            string root = Path.GetFullPath(LayoutRoot);
            string destination = Path.GetFullPath(DestinationArchive);
            var selected = new SortedDictionary<string, string>(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ITaskItem item in Files)
            {
                string file = Path.GetFullPath(item.ItemSpec);
                string relative = Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/');
                if (Path.IsPathRooted(relative) || relative is "." or ".." || relative.StartsWith("../", StringComparison.Ordinal))
                {
                    throw new InvalidDataException($"Archive input '{file}' is outside layout '{root}'.");
                }
                if (!names.Add(relative))
                {
                    throw new InvalidDataException($"Duplicate archive entry '{relative}'.");
                }
                if (string.Equals(file, destination, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(file, destination + ".sha256", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("The archive or its checksum cannot replace an input file.");
                }
                if (!File.Exists(file))
                {
                    throw new FileNotFoundException("Archive input does not exist.", file);
                }
                selected.Add(relative, file);
            }
            if (selected.Count == 0)
            {
                throw new InvalidDataException("The legacy SDK archive has no selected files.");
            }

            // Timestamps cannot detect a damaged archive or a same-size input edit.
            if (!Matches(destination, selected))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
                {
                    foreach ((string name, string file) in selected)
                    {
                        zip.CreateEntryFromFile(file, name, CompressionLevel.Optimal);
                    }
                }
                // A failed write leaves the previous artifact available for diagnosis.
                File.Move(temporary, destination, overwrite: true);
                temporary = null;
            }
            using var archive = File.OpenRead(destination);
            ArchiveSha256 = Convert.ToHexStringLower(SHA256.HashData(archive));
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Log.LogError($"Cannot create legacy Windows SDK archive: {ex.Message}");
            return false;
        }
        finally
        {
            if (temporary != null)
            {
                try
                {
                    File.Delete(temporary);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Log.LogWarning($"Cannot remove temporary archive '{temporary}': {ex.Message}");
                }
            }
        }
    }

    private static bool Matches(string destination, SortedDictionary<string, string> selected)
    {
        if (!File.Exists(destination))
        {
            return false;
        }
        try
        {
            using var archive = ZipFile.OpenRead(destination);
            if (archive.Entries.Count != selected.Count)
            {
                return false;
            }
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                if (!seen.Add(entry.FullName) || !selected.TryGetValue(entry.FullName, out string? file)
                    || entry.Length != new FileInfo(file).Length)
                {
                    return false;
                }
                using Stream packed = entry.Open();
                using var source = File.OpenRead(file);
                if (!SHA256.HashData(packed).AsSpan().SequenceEqual(SHA256.HashData(source)))
                {
                    return false;
                }
            }
            return true;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }
}
