// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Runtime.Versioning;
using NanoByte.Common.Storage;

namespace NanoByte.Common.Native;

/// <summary>
/// Contains test methods for <see cref="WindowsRestartManager"/>.
/// </summary>
[SupportedOSPlatform("windows6.0")]
public class WindowsRestartManagerTest
{
    public WindowsRestartManagerTest()
    {
        Assert.SkipUnless(WindowsUtils.IsWindowsVista, reason: "Restart Manager only available on Windows Vista or higher");
    }

    [Fact]
    public void TestListApps()
    {
        using var restartManager = new WindowsRestartManager();
        restartManager.RegisterResources(@"C:\Windows\explorer.exe");
        restartManager.ListApps(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Ensures all sessions are ended, including the first one in a process, which has the handle 0.
    /// </summary>
    [Fact]
    public void TestDisposeEndsSession()
    {
        using var tempFile = new TemporaryFile("unit-tests");

        for (int i = 0; i < 2; i++)
        {
            var restartManager = new WindowsRestartManager();
            restartManager.RegisterResources(tempFile);
            restartManager.Dispose();

            Action action = () => restartManager.RegisterResources(tempFile);
            action.Should().Throw<Exception>(because: "the session handle should no longer be valid");
        }
    }

    /// <summary>
    /// Ensures disposing an instance repeatedly does not end the session of another instance that was assigned the same handle.
    /// </summary>
    [Fact]
    public void TestDisposeTwice()
    {
        using var tempFile = new TemporaryFile("unit-tests");

        var first = new WindowsRestartManager();
        first.Dispose();
        using var second = new WindowsRestartManager();
        first.Dispose();

        second.RegisterResources(tempFile);
    }
}
