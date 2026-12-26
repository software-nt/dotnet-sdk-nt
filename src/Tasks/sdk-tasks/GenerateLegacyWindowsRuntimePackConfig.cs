// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Text;
using System.Xml.Linq;
using NuGet.Packaging;
using NuGet.Versioning;

namespace Microsoft.DotNet.Build.Tasks;

/// <summary>Creates a separate SDK props file for the selected private runtime pack.</summary>
public sealed partial class GenerateLegacyWindowsRuntimePackConfig : Task
{
    [Required] public string RuntimePackArchive { get; set; } = null!;
    public string LegacyWindowsHost { get; set; } = "win_nt5";
    public string ILLinkPackArchive { get; set; } = "";
    [Required] public string RuntimeVersion { get; set; } = null!;
    [Required] public string SourceProps { get; set; } = null!;
    [Required] public string DestinationProps { get; set; } = null!;
    [Output] public string RuntimePackVersion { get; private set; } = "";

    public override bool Execute()
    {
        RuntimePackVersion = "";
        ApplicationTargetsToExtract = [];
        try
        {
            _ = LegacyWindowsRuntimePack.GetFacadePrefix(LegacyWindowsHost);
            using var package = new PackageArchiveReader(RuntimePackArchive);
            var identity = package.GetIdentity();
            if (!identity.Id.Equals("Microsoft.NETCore.App.Runtime.win-x86", StringComparison.OrdinalIgnoreCase)
                || !NuGetVersion.TryParse(RuntimeVersion, out NuGetVersion? runtime)
                || identity.Version.Major != runtime.Major || identity.Version.Minor != runtime.Minor)
            {
                throw new InvalidDataException("The private runtime pack must be Microsoft.NETCore.App.Runtime.win-x86 in the selected runtime band.");
            }
            if (Path.GetFullPath(SourceProps).Equals(Path.GetFullPath(DestinationProps), StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("The private SDK props must not overwrite the ordinary SDK props.");
            }
            var document = XDocument.Load(SourceProps, LoadOptions.PreserveWhitespace);
            XElement root = document.Root ?? throw new InvalidDataException("Missing SDK props root.");
            if (root.Name.LocalName != "Project")
            {
                throw new InvalidDataException("SDK props must contain an MSBuild Project.");
            }
            XNamespace ns = root.Name.Namespace;
            string version = identity.Version.ToNormalizedString();
            root.Add(new XText("\n  "), new XElement(ns + "PropertyGroup",
                new XElement(ns + "_LegacyWindowsSdkRuntimePackVersion", version),
                new XElement(ns + "_LegacyWindowsSdkHost", LegacyWindowsHost)),
                new XText("\n  "), new XElement(ns + "ItemGroup",
                    new XElement(ns + "_LegacyWindowsSdkTargetPack", new XAttribute("Include", LegacyWindowsHost),
                        new XAttribute("RuntimeIdentifier", "win-x86"), new XAttribute("RuntimePackVersion", version))),
                new XText("\n  "), new XElement(ns + "Import", new XAttribute("Project",
                    "$(MSBuildThisFileDirectory)LegacyWindowsRuntimePack.targets")), new XText("\n"));
            if (!string.IsNullOrEmpty(ILLinkPackArchive))
            {
                string linkerVersion = LegacyWindowsILLinkPack.Validate(ILLinkPackArchive, RuntimeVersion, LegacyWindowsHost).Version.ToNormalizedString();
                root.Add(new XText("\n  "), new XElement(ns + "PropertyGroup",
                    new XElement(ns + "_LegacyWindowsSdkILLinkPackVersion", linkerVersion)), new XText("\n"));
            }
            ITaskItem[] applicationTargets = AddApplicationTargets(root, ns, runtime, version);
            string content = document.ToString(SaveOptions.DisableFormatting);
            if (!File.Exists(DestinationProps) || File.ReadAllText(DestinationProps) != content)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(DestinationProps))!);
                File.WriteAllText(DestinationProps, content, new UTF8Encoding(false));
            }
            ApplicationTargetsToExtract = applicationTargets;
            RuntimePackVersion = version;
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or System.Xml.XmlException or NuGet.Packaging.Core.PackagingException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException or BadImageFormatException)
        {
            Log.LogError($"Cannot configure the legacy Windows SDK runtime pack: {ex.Message}");
            return false;
        }
    }
}
