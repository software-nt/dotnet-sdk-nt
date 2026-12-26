// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using Microsoft.DotNet.Cli.Commands.Test;

namespace Microsoft.DotNet.Cli.Test.Tests;

[TestClass]
public class VSTestFeatureFlagTests : SdkTest
{
    [TestMethod]
    [DataRow(PlatformID.Win32Windows, null, true)]
    [DataRow(PlatformID.Win32Windows, "0", true)]
    [DataRow(PlatformID.Win32Windows, "1", true)]
    [DataRow(PlatformID.Win32NT, null, false)]
    [DataRow(PlatformID.Win32NT, "0", false)]
    [DataRow(PlatformID.Win32NT, "1", true)]
    [DataRow(PlatformID.Unix, null, false)]
    [DataRow(PlatformID.Unix, "1", true)]
    public void ArtifactPostProcessingRespectsPlatformCapability(PlatformID platform, string? value, bool disabled)
    {
        var flags = new FeatureFlag(platform, _ => value);
        flags.IsSet(FeatureFlag.DISABLE_ARTIFACTS_POSTPROCESSING).Should().Be(disabled);
    }

    [TestMethod]
    [DataRow(PlatformID.Win32Windows)]
    [DataRow(PlatformID.Win32NT)]
    [DataRow(PlatformID.Unix)]
    public void OtherFlagsRetainEnvironmentValuesAndReadThemOnlyOnce(PlatformID platform)
    {
        string? value = " 0 ";
        int reads = 0;
        var flags = new FeatureFlag(platform, _ =>
        {
            reads++;
            return value;
        });

        flags.IsSet(FeatureFlag.DISABLE_ARTIFACTS_DIRECTORY_VERIFICATION).Should().BeFalse();
        value = "1";
        flags.IsSet(FeatureFlag.DISABLE_ARTIFACTS_DIRECTORY_VERIFICATION).Should().BeFalse();
        reads.Should().Be(1);
        var fresh = new FeatureFlag(platform, _ => value);
        fresh.IsSet(FeatureFlag.DISABLE_ARTIFACTS_DIRECTORY_VERIFICATION).Should().BeTrue();
    }
}
