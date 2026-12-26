// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using NuGet.Versioning;

namespace Microsoft.DotNet.Build.Tasks;

internal static class LegacyWindowsRuntimePack
{
    internal static string GetFacadePrefix(string profile) => profile switch
    {
        "win_nt4" => "winnt4",
        "win_nt5" => "winnt5",
        "win_nt6" => "winnt6",
        "win_95" => "win95",
        _ => throw new InvalidDataException($"Unknown legacy Windows host profile '{profile}'.")
    };

    internal static string[] GetFacadeFiles(string profile)
    {
        string prefix = GetFacadePrefix(profile);
        return profile == "win_nt6" ? [prefix + "_ucrt.dll"] : profile == "win_95" ? [prefix + "_bcrypt.dll", prefix + "_ucrt.dll", "win95_xmm.dll"]
            : [prefix + "_bcrypt.dll", prefix + "_ucrt.dll"];
    }

    internal static string[] GetHostFiles(string profile) => profile == "win_nt6"
        ? ["hostfxr.dll"] : ["hostfxr.dll", "dotnet-fxr.exe", "dotnet-runtime.exe"];

    internal static void Validate(string pack, string version, string tfm, string runtimeRoot, string fxrRoot, string profile)
    {
        if (!NuGetVersion.TryParse(version, out NuGetVersion? parsed) || tfm != $"net{parsed.Major}.{parsed.Minor}")
        {
            throw new InvalidDataException("The runtime pack version must match the selected runtime band.");
        }
        var expected = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string source in Directory.EnumerateFiles(runtimeRoot, "*.dll"))
        {
            using var stream = File.OpenRead(source);
            using var pe = new PEReader(stream);
            string folder = pe.HasMetadata ? "lib/" + tfm : "native";
            expected.Add("runtimes/win-x86/" + folder + "/" + Path.GetFileName(source), source);
        }
        foreach (string name in GetHostFiles(profile))
        {
            expected.Add("runtimes/win-x86/native/" + name, Path.Combine(fxrRoot, name));
        }
        foreach (string name in new[] { "coreclr.dll", "clrjit.dll", "hostpolicy.dll", "System.IO.Compression.Native.dll" }.Concat(GetHostFiles(profile)).Concat(GetFacadeFiles(profile)))
        {
            if (!expected.ContainsKey("runtimes/win-x86/native/" + name))
            {
                throw new InvalidDataException($"The selected runtime lacks required {profile} pack asset '{name}'.");
            }
        }
        XElement list = XDocument.Load(Path.Combine(pack, "data", "RuntimeList.xml")).Root
            ?? throw new InvalidDataException("Missing runtime pack manifest.");
        if ((string?)list.Attribute("FrameworkName") != "Microsoft.NETCore.App"
            || (string?)list.Attribute("TargetFrameworkIdentifier") != ".NETCoreApp"
            || (string?)list.Attribute("TargetFrameworkVersion") != $"{parsed.Major}.{parsed.Minor}")
        {
            throw new InvalidDataException("The runtime pack manifest must describe the selected CoreCLR framework.");
        }
        var declared = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (XElement entry in list.Elements())
        {
            string relative = (string?)entry.Attribute("Path") ?? "";
            // Only canonical manifest paths are accepted, never paths outside the pack.
            if (!declared.Add(relative) || !expected.TryGetValue(relative, out string? source))
            {
                throw new InvalidDataException($"Unexpected or duplicate runtime pack asset '{relative}'.");
            }
            string type = relative.StartsWith("runtimes/win-x86/native/", StringComparison.OrdinalIgnoreCase) ? "Native" : "Managed";
            if ((string?)entry.Attribute("Type") != type)
            {
                throw new InvalidDataException($"Incorrect asset type for '{relative}'.");
            }
            using var actual = File.OpenRead(Path.Combine(pack, relative.Replace('/', Path.DirectorySeparatorChar)));
            using var original = File.OpenRead(source);
            if (!SHA256.HashData(actual).AsSpan().SequenceEqual(SHA256.HashData(original)))
            {
                throw new InvalidDataException($"Runtime pack asset '{relative}' differs from the selected component producer.");
            }
        }
        string metadataPrefix = "runtimes/win-x86/lib/" + tfm + "/Microsoft.NETCore.App";
        string config = metadataPrefix + ".runtimeconfig.json";
        string deps = metadataPrefix + ".deps.json";
        if (JsonNode.Parse(File.ReadAllText(Path.Combine(pack, config)))?["runtimeOptions"]?["tfm"]?.GetValue<string>() != tfm
            || JsonNode.Parse(File.ReadAllText(Path.Combine(pack, deps)))?["runtimeTarget"]?["name"]?.GetValue<string>()
                != $".NETCoreApp,Version=v{parsed.Major}.{parsed.Minor}/win-x86")
        {
            throw new InvalidDataException("The runtime pack's generated metadata must match its framework and RID.");
        }
        // The producer includes these two framework metadata files outside RuntimeList.xml.
        var packaged = new HashSet<string>(declared, StringComparer.OrdinalIgnoreCase) { config, deps };
        var actualFiles = Directory.EnumerateFiles(Path.Combine(pack, "runtimes"), "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(pack, path).Replace(Path.DirectorySeparatorChar, '/'));
        if (!declared.SetEquals(expected.Keys) || !packaged.SetEquals(actualFiles))
        {
            throw new InvalidDataException("The runtime pack must include exactly the selected runtime/host assets.");
        }
    }
}
