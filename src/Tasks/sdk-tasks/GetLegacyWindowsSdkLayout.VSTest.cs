// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace Microsoft.DotNet.Build.Tasks;

public sealed partial class GetLegacyWindowsSdkLayout
{
    private static readonly string[] s_vstestFiles =
    [
        "Microsoft.TestPlatform.CoreUtilities.dll",
        "Microsoft.TestPlatform.CommunicationUtilities.dll",
        Path.Combine("Extensions", "Microsoft.VisualStudio.TestPlatform.Extensions.Trx.TestLogger.dll")
    ];

    public string VSTestPath { get; set; } = "";

    private void ValidateVSTestComponents(string destination)
    {
        if (string.IsNullOrEmpty(VSTestPath))
        {
            return;
        }

        string input = Path.GetFullPath(VSTestPath);
        if (IsWithin(input, destination) || IsWithin(destination, input))
        {
            throw new InvalidDataException("The VSTest component must not overlap the SDK output.");
        }

        foreach (string relative in s_vstestFiles)
        {
            string selected = Path.Combine(input, relative);
            string original = Path.Combine(SdkSourcePath, relative);
            RequireManaged(selected);
            RequireManaged(original);
            if (!System.Reflection.AssemblyName.GetAssemblyName(selected).FullName.Equals(
                System.Reflection.AssemblyName.GetAssemblyName(original).FullName, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("The VSTest component must retain the SDK assembly identities.");
            }
        }
    }
}
