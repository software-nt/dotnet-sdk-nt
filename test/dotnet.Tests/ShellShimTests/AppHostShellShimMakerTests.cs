// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using Microsoft.DotNet.Cli.ShellShim;
using Microsoft.Extensions.EnvironmentAbstractions;
using Microsoft.NET.HostModel.AppHost;

namespace Microsoft.DotNet.ShellShim.Tests
{
    [TestClass]
    public class AppHostShellShimMakerTests : SdkTest
    {
        const ushort WindowsGUISubsystem = 0x2;

        public AppHostShellShimMakerTests()
        {
        }

        [TestMethod]
        [OSCondition(OperatingSystems.Windows)]
        public void WhenCallWithWpfDllItCanCreateShimWithWindowsGraphicalUserInterfaceBitSet()
        {
            string shimPath = CreateApphostAndReturnShimPath();

            PEUtils.GetWindowsGraphicalUserInterfaceBit(shimPath).Should().Be(WindowsGUISubsystem);
        }

        [TestMethod]
        [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
        public void GivenNonWindowsMachineWhenCallWithWpfDllItCanCreateShimWithoutThrow()
        {
            Action a = () => CreateApphostAndReturnShimPath();
            a.Should().NotThrow("It should skip copying PE bits without throw");
        }

        [TestMethod]
        [OSCondition(OperatingSystems.Windows)]
        [DataRow("absent")]
        [DataRow("new")]
        [DataRow("same")]
        [DataRow("conflict")]
        public void LegacyStartupHelperIsCopiedOrValidatedWithoutOverwritingSharedFiles(string state)
        {
            string root = TestAssetsManager.CreateTestDirectory(identifier: state).Path;
            string template = Path.Combine(root, "template");
            string shims = Path.Combine(root, "shims");
            Directory.CreateDirectory(template);
            Directory.CreateDirectory(shims);
            File.Copy(Path.Combine(SdkTestContext.Current.ToolsetUnderTest.SdkFolderUnderTest, "AppHostTemplate", "apphost.exe"), Path.Combine(template, "apphost.exe"));
            byte[] expected = [1, 2, 3, 4];
            string destination = Path.Combine(shims, "win95_xmm.dll");
            if (state != "absent")
            {
                File.WriteAllBytes(Path.Combine(template, "win95_xmm.dll"), expected);
            }
            if (state is "same" or "conflict")
            {
                File.WriteAllBytes(destination, state == "same" ? expected : [5, 6, 7]);
            }
            DateTime timestamp = File.GetLastWriteTimeUtc(destination);
            var maker = new AppHostShellShimMaker(template);
            Action create = () => maker.CreateApphostShellShim(
                new FilePath(Path.GetFullPath(Path.Combine("WpfBinaryTestAssets", "testwpf.dll"))),
                new FilePath(Path.Combine(shims, "tool.exe")), TestContext.CancellationToken);
            if (state == "conflict")
            {
                create.Should().Throw<IOException>();
                File.ReadAllBytes(destination).Should().Equal([5, 6, 7]);
            }
            else
            {
                create.Should().NotThrow();
                if (state == "absent")
                {
                    File.Exists(destination).Should().BeFalse();
                }
                else
                {
                    File.ReadAllBytes(destination).Should().Equal(expected);
                }
            }
            if (state is "same" or "conflict")
            {
                File.GetLastWriteTimeUtc(destination).Should().Be(timestamp);
            }
        }

        private string CreateApphostAndReturnShimPath()
        {
            var tempDirectory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            Directory.CreateDirectory(tempDirectory);
            var appHostShellShimMaker = new AppHostShellShimMaker(Path.Combine(SdkTestContext.Current.ToolsetUnderTest.SdkFolderUnderTest, "AppHostTemplate"));
            string shimPath = Path.Combine(tempDirectory, Path.GetRandomFileName());

            appHostShellShimMaker.CreateApphostShellShim(
                new FilePath(Path.GetFullPath(Path.Combine("WpfBinaryTestAssets", "testwpf.dll"))),
                new FilePath(shimPath),
                TestContext.CancellationToken);
            return shimPath;
        }
    }
}
