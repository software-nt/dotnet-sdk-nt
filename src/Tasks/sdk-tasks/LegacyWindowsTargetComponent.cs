// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using NuGet.Packaging;
using NuGet.Versioning;

namespace Microsoft.DotNet.Build.Tasks;

/// <summary>Validates the identity of an additional application target bundle.</summary>
internal static class LegacyWindowsTargetComponent
{
    internal static string GetProfile(ITaskItem component)
    {
        string profile = component.ItemSpec.ToLowerInvariant();
        if (profile is not ("win_95" or "win_nt4" or "win_nt5" or "win_nt6")
            || component.GetMetadata("RuntimeIdentifier") != "win-x86")
        {
            throw new InvalidDataException("Additional legacy application targets currently require win_95, win_nt4, win_nt5 or win_nt6 and win-x86.");
        }
        return profile;
    }

    internal static string GetPath(ITaskItem component, string metadata)
    {
        string path = component.GetMetadata(metadata);
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new InvalidDataException($"Application target '{component.ItemSpec}' requires {metadata}.");
        }
        return Path.GetFullPath(path);
    }

    internal static string ReadVersion(ITaskItem component, NuGetVersion runtime)
    {
        _ = GetProfile(component);
        using var package = new PackageArchiveReader(GetPath(component, "RuntimePackArchive"));
        var identity = package.GetIdentity();
        if (!identity.Id.Equals("Microsoft.NETCore.App.Runtime.win-x86", StringComparison.OrdinalIgnoreCase)
            || identity.Version.Major != runtime.Major || identity.Version.Minor != runtime.Minor)
        {
            throw new InvalidDataException("Additional application runtime packs must be Microsoft.NETCore.App.Runtime.win-x86 in the selected runtime band.");
        }
        return identity.Version.ToNormalizedString();
    }
}
