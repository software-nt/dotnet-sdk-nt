// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

#nullable disable

using Microsoft.Extensions.EnvironmentAbstractions;
using Microsoft.NET.HostModel.AppHost;

namespace Microsoft.DotNet.Cli.ShellShim;

internal class AppHostShellShimMaker(string appHostSourceDirectory, IFilePermissionSetter filePermissionSetter = null) : IAppHostShellShimMaker
{
    private const string ApphostNameWithoutExtension = "apphost";
    private readonly string _appHostSourceDirectory = appHostSourceDirectory;
    private readonly IFilePermissionSetter _filePermissionSetter =
            filePermissionSetter
            ?? new FilePermissionSetter();
    private const ushort WindowsGUISubsystem = 0x2;

    public void CreateApphostShellShim(FilePath entryPoint, FilePath shimPath, CancellationToken cancellationToken)
    {
        string appHostSourcePath;
        if (OperatingSystem.IsWindows())
        {
            appHostSourcePath = Path.Combine(_appHostSourceDirectory, ApphostNameWithoutExtension + ".exe");
        }
        else
        {
            appHostSourcePath = Path.Combine(_appHostSourceDirectory, ApphostNameWithoutExtension);
        }

        var appHostDestinationFilePath = Path.GetFullPath(shimPath.Value);
        string entryPointFullPath = Path.GetFullPath(entryPoint.Value);
        var appBinaryFilePath = Path.GetRelativePath(Path.GetDirectoryName(appHostDestinationFilePath), entryPointFullPath);

        var windowsGraphicalUserInterfaceBit = PEUtils.GetWindowsGraphicalUserInterfaceBit(entryPointFullPath);
        var windowsGraphicalUserInterface = windowsGraphicalUserInterfaceBit == WindowsGUISubsystem && OperatingSystem.IsWindows();

        HostWriter.CreateAppHost(appHostSourceFilePath: appHostSourcePath,
                                 appHostDestinationFilePath: appHostDestinationFilePath,
                                 appBinaryFilePath: appBinaryFilePath,
                                 windowsGraphicalUserInterface: windowsGraphicalUserInterface,
                                 assemblyToCopyResourcesFrom: entryPointFullPath,
                                 enableMacOSCodeSign: OperatingSystem.IsMacOS());

        // The private Win95/98 apphost imports this startup DLL. A tool shim
        // needs it beside the executable, just like an ordinary apphost output.
        string helper = Path.Combine(_appHostSourceDirectory, "win95_xmm.dll");
        if (OperatingSystem.IsWindows() && File.Exists(helper))
        {
            string destination = Path.Combine(Path.GetDirectoryName(appHostDestinationFilePath), "win95_xmm.dll");
            if (File.Exists(destination))
            {
                // Other tool shims can share the directory. Never replace a
                // helper which might belong to another installation.
                if (!File.ReadAllBytes(helper).AsSpan().SequenceEqual(File.ReadAllBytes(destination)))
                {
                    throw new IOException($"The existing apphost startup helper differs: {destination}");
                }
            }
            else
            {
                File.Copy(helper, destination);
            }
        }

        _filePermissionSetter.SetUserExecutionPermission(appHostDestinationFilePath, cancellationToken);
    }
}
