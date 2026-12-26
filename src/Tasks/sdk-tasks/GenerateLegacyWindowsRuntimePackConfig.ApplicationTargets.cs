// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Security.Cryptography;
using System.Xml.Linq;
using NuGet.Versioning;

namespace Microsoft.DotNet.Build.Tasks;

public sealed partial class GenerateLegacyWindowsRuntimePackConfig
{
    public ITaskItem[] ApplicationTargets { get; set; } = [];
    public string ApplicationTargetCachePath { get; set; } = "";
    [Output] public ITaskItem[] ApplicationTargetsToExtract { get; private set; } = [];

    private ITaskItem[] AddApplicationTargets(XElement root, XNamespace ns, NuGetVersion runtime, string hostPackVersion)
    {
        if (ApplicationTargets.Length != 0 && string.IsNullOrWhiteSpace(ApplicationTargetCachePath))
        {
            throw new InvalidDataException("Additional application targets require a separate intermediate package cache.");
        }
        var profiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { LegacyWindowsHost };
        var versions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { hostPackVersion };
        var prepared = new List<ITaskItem>();
        var catalog = new XElement(ns + "ItemGroup");
        foreach (ITaskItem component in ApplicationTargets)
        {
            string profile = LegacyWindowsTargetComponent.GetProfile(component);
            string version = LegacyWindowsTargetComponent.ReadVersion(component, runtime);
            if (!profiles.Add(profile) || !versions.Add(version))
            {
                throw new InvalidDataException("Application targets must have distinct profiles and runtime-pack versions, including the SDK host profile.");
            }
            string archive = LegacyWindowsTargetComponent.GetPath(component, "RuntimePackArchive");
            using var stream = File.OpenRead(archive);
            string hash = Convert.ToHexString(SHA256.HashData(stream));
            var item = new TaskItem(component) { ItemSpec = profile };
            item.SetMetadata("RuntimePackArchive", archive);
            item.SetMetadata("RuntimePackPath", Path.GetFullPath(Path.Combine(ApplicationTargetCachePath, profile, hash, "pack")));
            prepared.Add(item);
            catalog.Add(new XElement(ns + "_LegacyWindowsSdkTargetPack", new XAttribute("Include", profile),
                new XAttribute("RuntimeIdentifier", "win-x86"), new XAttribute("RuntimePackVersion", version)));
        }
        if (prepared.Count != 0)
        {
            root.Add(new XText("\n  "), catalog, new XText("\n"));
        }
        return prepared.ToArray();
    }
}
