// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace Microsoft.DotNet.Watch.UnitTests;

[TestClass]
public class ProcessUtilitiesTests
{
    [TestMethod]
    public void CtrlBreakRejectsBroadcastProcessGroup()
    {
        ArgumentOutOfRangeException error = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => ProcessUtilities.SendWindowsCtrlBreakEvent(0));
        Assert.AreEqual("processId", error.ParamName);
    }
}
