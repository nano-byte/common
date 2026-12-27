// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Runtime.Versioning;
using Microsoft.Win32;

namespace NanoByte.Common.Native;

[SupportedOSPlatform("windows")]
public class RegistryUtilsTest
{
    public RegistryUtilsTest()
    {
        Assert.SkipUnless(WindowsUtils.IsWindows, "Can only test registry functions on Windows or newer");
    }

    [Fact]
    public void TestGetLastWriteTime()
    {
        Registry.CurrentUser.GetLastWriteTime()
                .Should().BeAfter(new DateTime(2000, 1, 1));
    }

    [Fact]
    public void TestOpenHklmKeyFallsBackTo32Bit()
    {
        Assert.SkipUnless(Environment.Is64BitProcess, "32-bit processes only see the 32-bit registry view");

        using var hklm32 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
        string? name = hklm32.GetSubKeyNames("SOFTWARE")
                             .Except(Registry.LocalMachine.GetSubKeyNames("SOFTWARE"), StringComparer.OrdinalIgnoreCase)
                             .FirstOrDefault(x => CanOpen(hklm32, $@"SOFTWARE\{x}"));
        Assert.SkipWhen(name == null, "No key that only exists in the 32-bit registry view");

        using var key = RegistryUtils.OpenHklmKey($@"SOFTWARE\{name}", out bool x64);
        x64.Should().BeFalse();
        using var expected = hklm32.OpenSubKeyChecked($@"SOFTWARE\{name}");
        key.GetSubKeyNames().Should().Equal(expected.GetSubKeyNames());
        key.GetValueNames().Should().Equal(expected.GetValueNames());
    }

    private static bool CanOpen(RegistryKey root, string subkeyName)
    {
        try
        {
            using var key = root.TryOpenSubKey(subkeyName);
            return key != null;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    [Fact]
    public void TestOpenHklmKeyPrefers64Bit()
    {
        using var key = RegistryUtils.OpenHklmKey(@"SOFTWARE\Microsoft", out bool x64);
        x64.Should().Be(Environment.Is64BitProcess);
    }

    [Fact]
    public void TestOpenHklmKeyMissing()
    {
        Action action = () => RegistryUtils.OpenHklmKey(@"SOFTWARE\NanoByte.Common.UnitTests.Missing", out _);
        action.Should().Throw<IOException>();
    }
}
