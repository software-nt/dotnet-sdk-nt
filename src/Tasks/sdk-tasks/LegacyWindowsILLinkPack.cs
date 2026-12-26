// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Reflection.PortableExecutable;
using System.Text.Json;
using NuGet.Packaging;
using NuGet.Packaging.Core;
using NuGet.Versioning;

namespace Microsoft.DotNet.Build.Tasks;

internal static class LegacyWindowsILLinkPack
{
    internal static PackageIdentity Validate(string path, string runtimeVersion, string profile = "win_nt5")
    {
        using var package = new PackageArchiveReader(path);
        PackageIdentity identity = package.GetIdentity();
        if (!identity.Id.Equals("Microsoft.NET.ILLink.Tasks", StringComparison.OrdinalIgnoreCase)
            || !NuGetVersion.TryParse(runtimeVersion, out NuGetVersion? runtime)
            || identity.Version.Major != runtime.Major || identity.Version.Minor != runtime.Minor)
        {
            throw new InvalidDataException("The private linker package must be Microsoft.NET.ILLink.Tasks in the selected runtime band.");
        }
        var files = package.GetFiles().ToHashSet(StringComparer.Ordinal);
        foreach (string name in new[] { "build/Microsoft.NET.ILLink.Tasks.props", "build/Microsoft.NET.ILLink.targets",
            "tools/net/illink.deps.json", "tools/net/illink.runtimeconfig.json" })
        {
            if (!files.Contains(name))
            {
                throw new InvalidDataException($"The private linker package is missing '{name}'.");
            }
        }
        foreach (string name in new[] { "tools/net/ILLink.Tasks.dll", "tools/net/illink.dll", "tools/net/Mono.Cecil.dll" })
        {
            using Stream input = package.GetStream(name);
            using var image = new MemoryStream();
            input.CopyTo(image);
            image.Position = 0;
            using var pe = new PEReader(image);
            if (!pe.HasMetadata)
            {
                throw new InvalidDataException($"The linker package asset '{name}' must be managed.");
            }
        }
        using Stream config = package.GetStream("tools/net/illink.runtimeconfig.json");
        using JsonDocument document = JsonDocument.Parse(config);
        JsonElement options = document.RootElement.GetProperty("runtimeOptions");
        JsonElement framework = options.GetProperty("framework");
        if (framework.GetProperty("name").GetString() != "Microsoft.NETCore.App"
            || !NuGetVersion.TryParse(framework.GetProperty("version").GetString(), out NuGetVersion? requested)
            || requested.Major != runtime.Major || requested.Minor != runtime.Minor
            || options.GetProperty("tfm").GetString() != $"net{runtime.Major}.{runtime.Minor}")
        {
            throw new InvalidDataException("The linker tool runtime configuration must match the selected runtime band.");
        }
        JsonElement properties = options.GetProperty("configProperties");
        List<(string Name, bool Expected)> expectedProperties =
        [
            ("System.Globalization.Invariant", true), ("System.Globalization.PredefinedCulturesOnly", false),
            ("System.Runtime.UseLegacyWindowsClock", true), ("System.Diagnostics.Tracing.EventSource.IsSupported", false),
            ("System.Security.Cryptography.UseLegacyManagedHashing", true)
        ];
        if (profile == "win_95")
        {
            expectedProperties.AddRange([
                ("System.IO.UseWin32DirectoryEnumeration", true),
                ("System.Runtime.InteropServices.UseExplicitGCHandleChecks", true),
                ("System.Diagnostics.Process.UseToolhelpSnapshot", true),
                ("System.Threading.ThreadPool.UseWindowsThreadPool", false)
            ]);
        }
        foreach ((string name, bool expected) in expectedProperties)
        {
            if (!properties.TryGetProperty(name, out JsonElement value)
                || value.ValueKind != (expected ? JsonValueKind.True : JsonValueKind.False))
            {
                throw new InvalidDataException($"The linker tool runtime configuration must enable the selected profile option '{name}'.");
            }
        }
        return identity;
    }
}
