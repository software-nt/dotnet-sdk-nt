// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using NuGet.Versioning;

namespace Microsoft.DotNet.Build.Tasks;

/// <summary>
/// Plans a separate portable SDK using explicitly supplied, matching legacy components.
/// This task validates all inputs before the layout targets copy or remove any output.
/// </summary>
public sealed partial class GetLegacyWindowsSdkLayout : Task
{
    private static readonly string[] s_msbuildAssemblies =
    [
        "MSBuild.dll", "Microsoft.Build.dll", "Microsoft.Build.Framework.dll",
        "Microsoft.Build.Tasks.Core.dll", "Microsoft.Build.Utilities.Core.dll", "Microsoft.NET.StringTools.dll"
    ];

    private static readonly string[] s_roslynMSBuildFiles =
    [
        "Microsoft.CodeAnalysis.Workspaces.MSBuild.dll",
        Path.Combine("BuildHost-netcore", "Microsoft.CodeAnalysis.Workspaces.MSBuild.BuildHost.dll")
    ];

    [Required] public string SdkSourcePath { get; set; } = null!;
    [Required] public string BundledLayoutPath { get; set; } = null!;
    [Required] public string DestinationRoot { get; set; } = null!;
    [Required] public string SdkVersion { get; set; } = null!;
    [Required] public string RuntimeVersion { get; set; } = null!;
    [Required] public string HostLayoutPath { get; set; } = null!;
    [Required] public string HostFxrLayoutPath { get; set; } = null!;
    [Required] public string RuntimeLayoutPath { get; set; } = null!;
    [Required] public string MSBuildPath { get; set; } = null!;
    [Required] public string RoslynToolsetPath { get; set; } = null!;
    [Required] public string AppHostTemplatePath { get; set; } = null!;
    [Required] public string AppHostLayoutPath { get; set; } = null!;
    public string RuntimePackPath { get; set; } = "";
    public string RuntimePackVersion { get; set; } = "";
    public string RuntimePackSdkPropsPath { get; set; } = "";
    public string RuntimePackSdkTargetsPath { get; set; } = "";
    public string ILLinkPackArchive { get; set; } = "";
    public string HostFxrVersion { get; set; } = "";
    public string NuGetCommonPath { get; set; } = "";
    public string RoslynMSBuildPath { get; set; } = "";
    public string AspNetCoreLayoutPath { get; set; } = "";
    public string AspNetCoreVersion { get; set; } = "";
    public string LegacyWindowsHost { get; set; } = "win_nt5";
    [Required] public ITaskItem[] HostConfigurationOptions { get; set; } = [];

    [Output] public ITaskItem[] Files { get; private set; } = [];
    [Output] public ITaskItem[] FilesToCopy { get; private set; } = [];

    public override bool Execute()
    {
        Files = [];
        FilesToCopy = [];
        try
        {
            ITaskItem[] files = GetFiles();
            ITaskItem[] changed = files.Where(item => !HaveSameContents(item.ItemSpec, item.GetMetadata("DestinationPath"))).ToArray();
            Files = files;
            FilesToCopy = changed;
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or BadImageFormatException or InvalidOperationException or System.Text.Json.JsonException or System.Xml.XmlException or KeyNotFoundException or NuGet.Packaging.Core.PackagingException)
        {
            Log.LogError($"Cannot compose the legacy Windows SDK: {ex.Message}");
            return false;
        }
    }

    private ITaskItem[] GetFiles()
    {
        string[] facades = LegacyWindowsRuntimePack.GetFacadeFiles(LegacyWindowsHost);
        if (!NuGetVersion.TryParse(RuntimeVersion, out NuGetVersion? runtime)
            || !NuGetVersion.TryParse(SdkVersion, out NuGetVersion? sdk)
            || runtime.Major != sdk.Major || runtime.Minor != sdk.Minor)
        {
            throw new InvalidDataException("SDK and runtime versions must be valid NuGet versions in the same major/minor band.");
        }
        string fxrVersion = string.IsNullOrEmpty(HostFxrVersion) ? RuntimeVersion : HostFxrVersion;
        if (!NuGetVersion.TryParse(fxrVersion, out _))
        {
            throw new InvalidDataException("HostFxrVersion must be a valid NuGet version.");
        }
        string destination = Path.GetFullPath(DestinationRoot);
        foreach (string source in new[] { SdkSourcePath, BundledLayoutPath, HostLayoutPath, HostFxrLayoutPath, RuntimeLayoutPath, MSBuildPath, RoslynToolsetPath, AppHostLayoutPath, Path.GetDirectoryName(AppHostTemplatePath)! })
        {
            string input = Path.GetFullPath(source);
            if (IsWithin(input, destination) || IsWithin(destination, input))
            {
                throw new InvalidDataException($"Output '{destination}' must not overlap input '{input}'.");
            }
        }

        if (!string.IsNullOrEmpty(NuGetCommonPath))
        {
            string selected = Path.GetFullPath(NuGetCommonPath);
            if (IsWithin(selected, destination) || IsWithin(destination, selected))
            {
                throw new InvalidDataException("The NuGet.Common component must not overlap the output.");
            }
            RequireManaged(selected);
            string original = Path.Combine(SdkSourcePath, "NuGet.Common.dll");
            RequireManaged(original);
            if (!System.Reflection.AssemblyName.GetAssemblyName(selected).FullName.Equals(
                System.Reflection.AssemblyName.GetAssemblyName(original).FullName, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("The NuGet.Common component must retain the SDK assembly identity.");
            }
        }

        string fxrRoot = Path.Combine(HostFxrLayoutPath, "host", "fxr", fxrVersion);
        string runtimeRoot = Path.Combine(RuntimeLayoutPath, "shared", "Microsoft.NETCore.App", RuntimeVersion);
        RequireNative(Path.Combine(HostLayoutPath, "dotnet.exe"));
        RequireNative(AppHostTemplatePath);
        foreach (string name in LegacyWindowsRuntimePack.GetHostFiles(LegacyWindowsHost))
        {
            RequireNative(Path.Combine(fxrRoot, name));
        }
        foreach (string name in new[] { "coreclr.dll", "clrjit.dll", "hostpolicy.dll", "System.IO.Compression.Native.dll" }.Concat(facades))
        {
            RequireNative(Path.Combine(runtimeRoot, name));
        }
        System.Version corelibVersion = RequireManaged(Path.Combine(runtimeRoot, "System.Private.CoreLib.dll"));
        if (corelibVersion.Major != runtime.Major || corelibVersion.Minor != runtime.Minor)
        {
            throw new InvalidDataException("CoreLib does not match the selected runtime band.");
        }
        RequireFile(Path.Combine(runtimeRoot, "Microsoft.NETCore.App.runtimeconfig.json"));
        string depsPath = Path.Combine(runtimeRoot, "Microsoft.NETCore.App.deps.json");
        RequireFile(depsPath);
        string? rid = JsonNode.Parse(File.ReadAllText(depsPath))?["runtimeTarget"]?["name"]?.GetValue<string>();
        if (rid is null || !rid.EndsWith("/win-x86", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"Shared-runtime manifest '{depsPath}' must target win-x86.");
        }
        string runtimeConfig = Path.Combine(SdkSourcePath, "dotnet.runtimeconfig.json");
        RequireFile(runtimeConfig);
        JsonNode? options = JsonNode.Parse(File.ReadAllText(runtimeConfig))?["runtimeOptions"];
        string? tfm = options?["tfm"]?.GetValue<string>();
        if (HostConfigurationOptions.Length == 0)
        {
            throw new InvalidDataException("The legacy SDK runtime options must be supplied.");
        }
        foreach (ITaskItem option in HostConfigurationOptions)
        {
            if (!bool.TryParse(option.GetMetadata("Value"), out bool expected)
                || options?["configProperties"]?[option.ItemSpec] is not System.Text.Json.Nodes.JsonValue value
                || !value.TryGetValue(out bool actual) || actual != expected)
            {
                throw new InvalidDataException($"SDK runtime config '{runtimeConfig}' does not enable the selected profile option '{option.ItemSpec}'.");
            }
        }
        if (tfm != $"net{runtime.Major}.{runtime.Minor}")
        {
            throw new InvalidDataException($"SDK runtime config '{runtimeConfig}' does not match the selected runtime band.");
        }

        foreach (string name in s_msbuildAssemblies)
        {
            RequireManaged(Path.Combine(MSBuildPath, name));
        }
        foreach (string name in new[] { "csc", "vbc", "VBCSCompiler" })
        {
            RequireMatchingManaged(Path.Combine(RoslynToolsetPath, "bincore", name + ".dll"),
                Path.Combine(SdkSourcePath, "Roslyn", "bincore", name + ".dll"));
        }
        RequireMatchingManaged(Path.Combine(RoslynToolsetPath, "Microsoft.Build.Tasks.CodeAnalysis.dll"),
            Path.Combine(SdkSourcePath, "Roslyn", "Microsoft.Build.Tasks.CodeAnalysis.dll"));

        if (!string.IsNullOrEmpty(RoslynMSBuildPath))
        {
            string input = Path.GetFullPath(RoslynMSBuildPath);
            if (IsWithin(input, destination) || IsWithin(destination, input))
            {
                throw new InvalidDataException("The Roslyn MSBuild component must not overlap the SDK output.");
            }
            foreach (string relative in s_roslynMSBuildFiles)
            {
                string selected = Path.Combine(input, relative);
                string original = Path.Combine(SdkSourcePath, "DotnetTools", "dotnet-format", relative);
                RequireManaged(selected);
                RequireManaged(original);
                if (!System.Reflection.AssemblyName.GetAssemblyName(selected).FullName.Equals(
                    System.Reflection.AssemblyName.GetAssemblyName(original).FullName, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("The Roslyn MSBuild component must retain the SDK assembly identities.");
                }
            }
        }

        ValidateVSTestComponents(destination);

        if (!string.IsNullOrEmpty(RuntimePackPath))
        {
            string packRoot = Path.GetFullPath(RuntimePackPath);
            if (IsWithin(packRoot, destination) || IsWithin(destination, packRoot))
            {
                throw new InvalidDataException("The runtime pack input must not overlap the SDK output.");
            }
            LegacyWindowsRuntimePack.Validate(packRoot, RuntimePackVersion, tfm, runtimeRoot, fxrRoot, LegacyWindowsHost);
            RequireFile(RuntimePackSdkPropsPath);
            RequireFile(RuntimePackSdkTargetsPath);
        }
        else if (!string.IsNullOrEmpty(RuntimePackVersion))
        {
            throw new InvalidDataException("A runtime pack version requires its component input path.");
        }

        List<ApplicationTarget> applicationTargets = ValidateApplicationTargets(destination, tfm, runtime);

        // The Win9x apphost imports win95_xmm.dll before managed startup. The
        // private pack also installs the target that copies it to application outputs.
        if (LegacyWindowsHost == "win_95" && string.IsNullOrEmpty(RuntimePackPath))
        {
            throw new InvalidDataException("The win_95 SDK requires its private runtime pack and application startup-helper target.");
        }

        string? aspNetRoot = GetAspNetCoreFramework(runtime, tfm, destination);

        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string sdkPrefix = Path.Combine("sdk", SdkVersion);
        AddTree(SdkSourcePath, sdkPrefix);
        foreach (string scope in new[] { "packs", "templates", "sdk-manifests", "library-packs" })
        {
            string directory = Path.Combine(BundledLayoutPath, scope);
            if (Directory.Exists(directory))
            {
                AddTree(directory, scope);
            }
        }
        string hostPacks = Path.Combine(BundledLayoutPath, "packs", "Microsoft.NETCore.App.Host.win-x86");
        string[] apphosts = Directory.Exists(hostPacks)
            ? Directory.GetFiles(hostPacks, "apphost.exe", SearchOption.AllDirectories) : [];
        if (apphosts.Length == 0)
        {
            throw new InvalidDataException($"No x86 apphost pack was produced under '{hostPacks}'.");
        }
        string referencePacks = Path.Combine(BundledLayoutPath, "packs", "Microsoft.NETCore.App.Ref");
        if (!Directory.Exists(referencePacks)
            || !Directory.GetFiles(referencePacks, "System.Runtime.dll", SearchOption.AllDirectories)
                .Any(path => Path.GetFileName(Path.GetDirectoryName(path)) == tfm))
        {
            throw new InvalidDataException($"No {tfm} reference pack was produced under '{referencePacks}'.");
        }

        Add(Path.Combine(HostLayoutPath, "dotnet.exe"), "dotnet.exe");
        foreach (string name in new[] { "LICENSE.txt", "ThirdPartyNotices.txt", "dnx.cmd" })
        {
            string source = Path.Combine(BundledLayoutPath, name);
            if (!File.Exists(source))
            {
                source = Path.Combine(HostLayoutPath, name);
            }
            RequireFile(source);
            Add(source, name);
        }
        AddTree(fxrRoot, Path.Combine("host", "fxr", fxrVersion));
        AddTree(runtimeRoot, Path.Combine("shared", "Microsoft.NETCore.App", RuntimeVersion));
        if (aspNetRoot is not null)
        {
            AddTree(aspNetRoot, Path.Combine("shared", "Microsoft.AspNetCore.App", AspNetCoreVersion));
        }
        if (!string.IsNullOrEmpty(ILLinkPackArchive))
        {
            if (string.IsNullOrEmpty(RuntimePackPath))
            {
                throw new InvalidDataException("The private linker package requires the NT5 runtime-pack component.");
            }
            var linker = LegacyWindowsILLinkPack.Validate(ILLinkPackArchive, RuntimeVersion, LegacyWindowsHost);
            Add(ILLinkPackArchive, Path.Combine("library-packs", linker.Id + "." + linker.Version.ToNormalizedString() + ".nupkg"));
        }


        // Replace runtime copies, retaining the SDK's API reference assemblies under ref/.
        foreach ((string relative, string source) in files.ToArray())
        {
            if (relative.StartsWith(sdkPrefix + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                && !relative.Split(Path.DirectorySeparatorChar).Any(part => part.Equals("ref", StringComparison.OrdinalIgnoreCase))
                && s_msbuildAssemblies.Contains(Path.GetFileName(source), StringComparer.OrdinalIgnoreCase))
            {
                files[relative] = Path.Combine(MSBuildPath, Path.GetFileName(source));
            }
        }
        foreach (string name in s_msbuildAssemblies)
        {
            Add(Path.Combine(MSBuildPath, name), Path.Combine(sdkPrefix, name), replace: true);
        }
        if (!string.IsNullOrEmpty(NuGetCommonPath))
        {
            // The desktop tools retain their separate .NET Framework assembly.
            Add(NuGetCommonPath, Path.Combine(sdkPrefix, "NuGet.Common.dll"), replace: true);
        }
        if (!string.IsNullOrEmpty(RoslynMSBuildPath))
        {
            // Only dotnet-format consumes this pinned component. Keep its contracts,
            // dependency manifests, profiled configs and .NET Framework host intact.
            foreach (string relative in s_roslynMSBuildFiles)
            {
                Add(Path.Combine(RoslynMSBuildPath, relative), Path.Combine(sdkPrefix, "DotnetTools", "dotnet-format", relative), replace: true);
            }
        }
        if (!string.IsNullOrEmpty(VSTestPath))
        {
            foreach (string relative in s_vstestFiles)
            {
                Add(Path.Combine(VSTestPath, relative), Path.Combine(sdkPrefix, relative), replace: true);
            }
        }
        foreach (string apphost in apphosts)
        {
            string relative = Path.GetRelativePath(BundledLayoutPath, apphost);
            string directory = Path.GetDirectoryName(relative)!;
            // Keep the stock template available for an explicit modern target.
            // Adjacent aliases avoid another deeply nested pack hierarchy on 9x/NT.
            Add(apphost, Path.Combine(directory, "apphost.windows.exe"));
            Add(AppHostTemplatePath, Path.Combine(directory, $"apphost.{LegacyWindowsHost}.exe"));
            foreach (ApplicationTarget target in applicationTargets)
            {
                Add(target.AppHost, Path.Combine(directory, $"apphost.{target.Profile}.exe"));
                if (target.Profile == "win_95")
                {
                    Add(Path.Combine(target.Runtime, "win95_xmm.dll"), Path.Combine(directory, "win95_xmm.dll"));
                }
            }
            // The ordinary apphost.exe remains the stock pack payload.
        }
        Add(AppHostTemplatePath, Path.Combine(sdkPrefix, "AppHostTemplate", "apphost.exe"), replace: true);
        foreach (string name in new[] { "MSBuild", "csc", "vbc", "VBCSCompiler" })
        {
            string host = Path.Combine(AppHostLayoutPath, name + ".exe");
            RequireNative(host);
            Add(host, name == "MSBuild" ? Path.Combine(sdkPrefix, name + ".exe")
                : Path.Combine(sdkPrefix, "Roslyn", "bincore", name + ".exe"), replace: true);
        }

        if (LegacyWindowsHost == "win_95")
        {
            // Win95 and Win98 both need the app-local startup helper, including
            // on newer Windows. A DLL beside the SDK root cannot satisfy imports
            // of apphosts in the compiler, MSBuild or application directories.
            string helper = Path.Combine(runtimeRoot, "win95_xmm.dll");
            string[] directories = ["", Path.Combine("host", "fxr", fxrVersion), sdkPrefix,
                Path.Combine(sdkPrefix, "Roslyn", "bincore"), Path.Combine(sdkPrefix, "AppHostTemplate")];
            foreach (string directory in directories.Concat(apphosts.Select(path => Path.GetDirectoryName(Path.GetRelativePath(BundledLayoutPath, path))!)))
            {
                Add(helper, Path.Combine(directory, "win95_xmm.dll"), replace: true);
            }
        }

        if (!string.IsNullOrEmpty(RuntimePackPath))
        {
            string prefix = Path.Combine("packs", "Microsoft.NETCore.App.Runtime.win-x86", RuntimePackVersion);
            AddTree(Path.Combine(RuntimePackPath, "data"), Path.Combine(prefix, "data"));
            AddTree(Path.Combine(RuntimePackPath, "runtimes"), Path.Combine(prefix, "runtimes"));
            Add(RuntimePackSdkPropsPath, Path.Combine(sdkPrefix, "Microsoft.NETCoreSdk.BundledVersions.props"), replace: true);
            Add(RuntimePackSdkTargetsPath, Path.Combine(sdkPrefix, "LegacyWindowsRuntimePack.targets"));
        }

        foreach (ApplicationTarget target in applicationTargets)
        {
            string prefix = Path.Combine("packs", "Microsoft.NETCore.App.Runtime.win-x86", target.Version);
            AddTree(Path.Combine(target.Pack, "data"), Path.Combine(prefix, "data"));
            AddTree(Path.Combine(target.Pack, "runtimes"), Path.Combine(prefix, "runtimes"));
        }

        return files.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase).Select(pair =>
        {
            var item = new TaskItem(Path.GetFullPath(pair.Value));
            item.SetMetadata("DestinationPath", Path.Combine(destination, pair.Key));
            return (ITaskItem)item;
        }).ToArray();

        void AddTree(string source, string prefix)
        {
            if (!Directory.Exists(source))
            {
                throw new DirectoryNotFoundException(source);
            }
            foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                Add(file, Path.Combine(prefix, Path.GetRelativePath(source, file)));
            }
        }

        void Add(string source, string relative, bool replace = false)
        {
            if (!replace && files.ContainsKey(relative))
            {
                throw new InvalidDataException($"Duplicate layout path '{relative}'.");
            }
            files[relative] = Path.GetFullPath(source);
        }
    }

    private string? GetAspNetCoreFramework(NuGetVersion runtime, string tfm, string destination)
    {
        if (string.IsNullOrEmpty(AspNetCoreLayoutPath) && string.IsNullOrEmpty(AspNetCoreVersion))
        {
            return null;
        }
        if (string.IsNullOrEmpty(AspNetCoreLayoutPath)
            || !NuGetVersion.TryParse(AspNetCoreVersion, out NuGetVersion? version)
            || version.Major != runtime.Major || version.Minor != runtime.Minor)
        {
            throw new InvalidDataException("The ASP.NET Core component requires a layout path and a version in the selected runtime band.");
        }
        string input = Path.GetFullPath(AspNetCoreLayoutPath);
        if (IsWithin(input, destination) || IsWithin(destination, input))
        {
            throw new InvalidDataException("The ASP.NET Core input must not overlap the SDK output.");
        }
        string frameworkRoot = Path.Combine(input, "shared", "Microsoft.AspNetCore.App", AspNetCoreVersion);
        JsonNode? config = JsonNode.Parse(File.ReadAllText(Path.Combine(frameworkRoot, "Microsoft.AspNetCore.App.runtimeconfig.json")))?["runtimeOptions"];
        JsonNode? dependency = config?["framework"];
        if (config?["tfm"]?.GetValue<string>() != tfm
            || dependency?["name"]?.GetValue<string>() != "Microsoft.NETCore.App"
            || !NuGetVersion.TryParse(dependency?["version"]?.GetValue<string>(), out NuGetVersion? requiredCore)
            || requiredCore.Major != runtime.Major || requiredCore.Minor != runtime.Minor
            || VersionComparer.VersionRelease.Compare(requiredCore, runtime) > 0)
        {
            throw new InvalidDataException("The ASP.NET Core framework must depend on the selected CoreCLR runtime band and version.");
        }
        JsonNode? deps = JsonNode.Parse(File.ReadAllText(Path.Combine(frameworkRoot, "Microsoft.AspNetCore.App.deps.json")));
        string identity = "Microsoft.AspNetCore.App.Runtime.win-x86/" + version.ToNormalizedString();
        if (deps?["runtimeTarget"]?["name"]?.GetValue<string>() != $".NETCoreApp,Version=v{runtime.Major}.{runtime.Minor}/win-x86"
            || deps?["libraries"]?[identity] is null)
        {
            throw new InvalidDataException("The ASP.NET Core manifest must match its selected package version and win-x86 RID.");
        }
        foreach (string path in Directory.EnumerateFiles(frameworkRoot, "*.dll"))
        {
            using FileStream stream = File.OpenRead(path);
            using var pe = new PEReader(stream);
            if (pe.PEHeaders.CoffHeader.Machine != Machine.I386 || pe.PEHeaders.PEHeader?.Magic != PEMagic.PE32)
            {
                throw new InvalidDataException($"ASP.NET Core component '{path}' must support a 32-bit process.");
            }
        }
        foreach (string name in new[] { "Microsoft.AspNetCore.dll", "Microsoft.AspNetCore.Hosting.dll", "Microsoft.AspNetCore.Components.dll" })
        {
            System.Version assembly = RequireManaged(Path.Combine(frameworkRoot, name));
            if (assembly.Major != runtime.Major || assembly.Minor != runtime.Minor)
            {
                throw new InvalidDataException($"ASP.NET Core assembly '{name}' does not match the selected runtime band.");
            }
        }
        foreach (string path in Directory.EnumerateFiles(SdkSourcePath, "*.runtimeconfig.json", SearchOption.AllDirectories))
        {
            JsonNode? options = JsonNode.Parse(File.ReadAllText(path), documentOptions: new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            })?["runtimeOptions"];
            foreach (JsonNode? framework in (options?["frameworks"] as JsonArray ?? new JsonArray()).Append(options?["framework"]))
            {
                if (framework?["name"]?.GetValue<string>() == "Microsoft.AspNetCore.App"
                    && (!NuGetVersion.TryParse(framework["version"]?.GetValue<string>(), out NuGetVersion? required)
                        || required.Major != version.Major || required.Minor != version.Minor
                        || VersionComparer.VersionRelease.Compare(required, version) > 0))
                {
                    throw new InvalidDataException($"SDK tool '{path}' requires a different or newer ASP.NET Core framework.");
                }
            }
        }
        // This stages the selected dependency unchanged. Optional native IIS assets
        // retain their producer's OS baseline; this does not qualify IIS hosting.
        return frameworkRoot;
    }


    private static bool IsWithin(string path, string parent) =>
        path.Equals(parent, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(Path.TrimEndingDirectorySeparator(parent) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static void RequireFile(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Required component file was not found: {path}", path);
        }
    }

    private void RequireNative(string path, string? selectedProfile = null)
    {
        RequireFile(path);
        using FileStream stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        if (pe.PEHeaders.CoffHeader.Machine != Machine.I386 || pe.PEHeaders.PEHeader?.Magic != PEMagic.PE32 || pe.HasMetadata)
        {
            throw new InvalidDataException($"Native component '{path}' must be an x86 PE32 image.");
        }
        string profile = selectedProfile ?? LegacyWindowsHost;
        var maximum = profile == "win_nt6" ? new System.Version(6, 1) : new System.Version(profile == "win_nt5" ? 5 : 4, 0);
        PEHeader header = pe.PEHeaders.PEHeader!;
        if (new System.Version(header.MajorOperatingSystemVersion, header.MinorOperatingSystemVersion) > maximum
            || new System.Version(header.MajorSubsystemVersion, header.MinorSubsystemVersion) > maximum)
        {
            throw new InvalidDataException($"Native component '{path}' exceeds the {profile} PE version baseline {maximum}.");
        }
    }

    private static System.Version RequireManaged(string path)
    {
        RequireFile(path);
        using FileStream stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        if (!pe.HasMetadata || pe.PEHeaders.CoffHeader.Machine != Machine.I386 || pe.PEHeaders.PEHeader?.Magic != PEMagic.PE32)
        {
            throw new InvalidDataException($"Managed component '{path}' must support a 32-bit process.");
        }
        MetadataReader metadata = pe.GetMetadataReader();
        if (!metadata.IsAssembly || !metadata.GetString(metadata.GetAssemblyDefinition().Name)
            .Equals(Path.GetFileNameWithoutExtension(path), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"Managed component '{path}' does not have the expected assembly identity.");
        }
        return metadata.GetAssemblyDefinition().Version;
    }

    private static bool HaveSameContents(string source, string destination)
    {
        if (!File.Exists(destination) || new FileInfo(source).Length != new FileInfo(destination).Length)
        {
            return false;
        }
        using FileStream input = File.OpenRead(source);
        using FileStream output = File.OpenRead(destination);
        return SHA256.HashData(input).AsSpan().SequenceEqual(SHA256.HashData(output));
    }

    private static void RequireMatchingManaged(string source, string staged)
    {
        RequireManaged(source);
        RequireManaged(staged);
        if (!HaveSameContents(source, staged))
        {
            throw new InvalidDataException($"SDK tool '{staged}' does not match the selected Roslyn toolset '{source}'.");
        }
    }
}
