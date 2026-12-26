// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace Microsoft.CoreSdkTasks.Tests;

public partial class LegacyWindowsSdkLayoutTests
{
    [TestMethod]
    [DataRow("win_95")]
    [DataRow("win_nt4")]
    [DataRow("win_nt5")]
    [DataRow("win_nt6")]
    public void LegacyApplicationTargetEnablesOsAwareDefaults(string target)
    {
        Dictionary<string, string> options = ApplicationOptions(ReadApplicationTarget("win_95", target));
        options["System.Runtime.UseLegacyWindowsCompatibility"].Should().Be("true");
        options["System.Globalization.PredefinedCulturesOnly"].Should().Be("false");
        options.Should().NotContainKey("System.Globalization.Invariant");
        options.Should().NotContainKey("System.Diagnostics.Tracing.EventSource.IsSupported");
        options.Should().NotContainKey("System.Runtime.UseLegacyWindowsClock");
        options.Should().NotContainKey("System.IO.UseWin32DirectoryEnumeration");
        options.Should().NotContainKey("System.Security.Cryptography.UseLegacyManagedHashing");
        if (target == "win_95")
        {
            options["System.Diagnostics.Process.UseToolhelpSnapshot"].Should().Be("true");
            options["System.Threading.ThreadPool.UseWindowsThreadPool"].Should().Be("false");
        }
        else
        {
            options.Count.Should().Be(2);
        }
    }

    [TestMethod]
    [DataRow("windows", "")]
    [DataRow("", "<RuntimeIdentifier>linux-x64</RuntimeIdentifier><AppHostRuntimeIdentifier>linux-x64</AppHostRuntimeIdentifier>")]
    [DataRow("", "<_TargetFrameworkVersionWithoutV>11.0</_TargetFrameworkVersionWithoutV>")]
    [DataRow("win_95", "<PublishAot>true</PublishAot>")]
    public void OrdinaryOrUnrelatedApplicationsRetainTheirRuntimeDefaults(string target, string properties)
    {
        ApplicationOptions(ReadApplicationTarget("win_95", target, extraProperties: properties)).Should().BeEmpty();
    }

    [TestMethod]
    public void ExplicitApplicationRuntimePropertiesOverrideLegacyDefaults()
    {
        Dictionary<string, string> options = ApplicationOptions(ReadApplicationTarget("win_95", "win_95", extraProperties: """
            <UseLegacyWindowsCompatibility>false</UseLegacyWindowsCompatibility>
            <PredefinedCulturesOnly>true</PredefinedCulturesOnly>
            <UseToolhelpSnapshot>false</UseToolhelpSnapshot>
            <UseWindowsThreadPool>true</UseWindowsThreadPool>
            """));
        options["System.Runtime.UseLegacyWindowsCompatibility"].Should().Be("false");
        options["System.Globalization.PredefinedCulturesOnly"].Should().Be("true");
        options["System.Diagnostics.Process.UseToolhelpSnapshot"].Should().Be("false");
        options["System.Threading.ThreadPool.UseWindowsThreadPool"].Should().Be("true");
    }

    [TestMethod]
    public void ExplicitRuntimeOptionsArePreservedWithoutDuplicateEntries()
    {
        Dictionary<string, string> options = ApplicationOptions(ReadApplicationTarget("win_95", "win_95", extraItems: """
            <RuntimeHostConfigurationOption Include="System.Runtime.UseLegacyWindowsCompatibility" Value="false" />
            <RuntimeHostConfigurationOption Include="System.Globalization.PredefinedCulturesOnly" Value="true" />
            <RuntimeHostConfigurationOption Include="System.Globalization.Invariant" Value="false" />
            <RuntimeHostConfigurationOption Include="System.Diagnostics.Tracing.EventSource.IsSupported" Value="false" />
            <RuntimeHostConfigurationOption Include="System.Diagnostics.Process.UseToolhelpSnapshot" Value="false" />
            <RuntimeHostConfigurationOption Include="System.Threading.ThreadPool.UseWindowsThreadPool" Value="true" />
            """));
        options.Count.Should().Be(6);
        options["System.Runtime.UseLegacyWindowsCompatibility"].Should().Be("false");
        options["System.Globalization.PredefinedCulturesOnly"].Should().Be("true");
        options["System.Globalization.Invariant"].Should().Be("false");
        options["System.Diagnostics.Tracing.EventSource.IsSupported"].Should().Be("false");
        options["System.Diagnostics.Process.UseToolhelpSnapshot"].Should().Be("false");
        options["System.Threading.ThreadPool.UseWindowsThreadPool"].Should().Be("true");
    }

    [TestMethod]
    [DataRow("win_95")]
    [DataRow("win_nt4")]
    public void X86OnlyOperatingSystemsRejectX64(string target)
    {
        ReadApplicationTarget("win_95", target, error: "LEGACYSDK1003", extraProperties:
            "<RuntimeIdentifier>win-x64</RuntimeIdentifier><AppHostRuntimeIdentifier>win-x64</AppHostRuntimeIdentifier>");
    }

    [TestMethod]
    public void ExplicitRuntimeVersionRetainsExternalPackResolution()
    {
        Dictionary<string, string> result = ReadApplicationTarget("win_95", "win_nt6", available: false, selfContained: true,
            extraProperties: "<RuntimeFrameworkVersion>12.0.0-external</RuntimeFrameworkVersion><UseAppHost>false</UseAppHost>");
        result["pack"].Should().Be("12.0.0-stock");
    }

    [TestMethod]
    public void CustomRuntimePackLabelsRetainExternalPackResolution()
    {
        Dictionary<string, string> result = ReadApplicationTarget("win_95", "win_nt6", available: false, selfContained: true,
            extraProperties: "<UseAppHost>false</UseAppHost>", extraItems:
            "<FrameworkReference Update=\"Microsoft.NETCore.App\" RuntimePackLabels=\"external\" />");
        result["pack"].Should().Be("12.0.0-stock");
    }

    private static Dictionary<string, string> ApplicationOptions(Dictionary<string, string> result) =>
        result["options"].Split('|', StringSplitOptions.RemoveEmptyEntries).Select(item => item.Split('=', 2))
            .ToDictionary(parts => parts[0], parts => parts[1]);
}
