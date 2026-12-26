// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using NuGet.Versioning;

namespace Microsoft.DotNet.Build.Tasks;

public sealed partial class GetLegacyWindowsSdkLayout
{
    /// <summary>Additional apphost/runtime bundles, independent of the SDK host.</summary>
    public ITaskItem[] ApplicationTargets { get; set; } = [];

    private sealed record ApplicationTarget(string Profile, string Version, string AppHost, string Pack, string Runtime);

    private List<ApplicationTarget> ValidateApplicationTargets(string destination, string tfm, NuGetVersion runtime)
    {
        var targets = new List<ApplicationTarget>();
        var profiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { LegacyWindowsHost };
        var versions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { RuntimePackVersion };
        if (ApplicationTargets.Length != 0 && string.IsNullOrEmpty(RuntimePackPath))
        {
            throw new InvalidDataException("Additional application targets require the SDK's private runtime-pack configuration.");
        }
        foreach (ITaskItem component in ApplicationTargets)
        {
            string profile = LegacyWindowsTargetComponent.GetProfile(component);
            string version = LegacyWindowsTargetComponent.ReadVersion(component, runtime);
            if (!profiles.Add(profile) || !versions.Add(version))
            {
                throw new InvalidDataException("Application targets must have distinct profiles and runtime-pack versions, including the SDK host profile.");
            }
            string template = LegacyWindowsTargetComponent.GetPath(component, "AppHostTemplatePath");
            string pack = LegacyWindowsTargetComponent.GetPath(component, "RuntimePackPath");
            string runtimeLayout = LegacyWindowsTargetComponent.GetPath(component, "RuntimeLayoutPath");
            string fxrLayout = LegacyWindowsTargetComponent.GetPath(component, "HostFxrLayoutPath");
            foreach (string input in new[] { template, pack, runtimeLayout, fxrLayout,
                LegacyWindowsTargetComponent.GetPath(component, "RuntimePackArchive") })
            {
                if (IsWithin(input, destination) || IsWithin(destination, input))
                {
                    throw new InvalidDataException("Application target inputs must not overlap the SDK output.");
                }
            }
            RequireNative(template, profile);
            string runtimeRoot = Path.Combine(runtimeLayout, "shared", "Microsoft.NETCore.App", RuntimeVersion);
            string fxrRoot = Path.Combine(fxrLayout, "host", "fxr", string.IsNullOrEmpty(HostFxrVersion) ? RuntimeVersion : HostFxrVersion);
            foreach (string name in new[] { "coreclr.dll", "clrjit.dll", "hostpolicy.dll", "System.IO.Compression.Native.dll" }.Concat(LegacyWindowsRuntimePack.GetFacadeFiles(profile)))
            {
                RequireNative(Path.Combine(runtimeRoot, name), profile);
            }
            foreach (string name in LegacyWindowsRuntimePack.GetHostFiles(profile))
            {
                RequireNative(Path.Combine(fxrRoot, name), profile);
            }
            System.Version corelib = RequireManaged(Path.Combine(runtimeRoot, "System.Private.CoreLib.dll"));
            if (corelib.Major != runtime.Major || corelib.Minor != runtime.Minor)
            {
                throw new InvalidDataException("Application target CoreLib must match the selected runtime band.");
            }
            LegacyWindowsRuntimePack.Validate(pack, version, tfm, runtimeRoot, fxrRoot, profile);
            targets.Add(new ApplicationTarget(profile, version, template, pack, runtimeRoot));
        }
        return targets;
    }
}
