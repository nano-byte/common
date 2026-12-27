// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Diagnostics.CodeAnalysis;
using NanoByte.Common.Native;

namespace NanoByte.Common.Storage;

[Collection("WorkingDir")] // Resolves relative paths
public class AtomicWriteTest
{
    [Fact]
    public void TestAtomicWrite()
    {
        using var tempDir = new TemporaryDirectory("unit-tests");
        string filePath = Path.Combine(tempDir, "file");
        byte[] fileData = [1, 2, 3];

        using (var atomic = new AtomicWrite(filePath))
        {
            File.WriteAllBytes(atomic.WritePath, fileData);
            atomic.Commit();
        }

        File.ReadAllBytes(filePath).Should().Equal(fileData);
    }

    [Fact]
    public void TestAtomicWriteOverwriteExisting()
    {
        using var tempDir = new TemporaryDirectory("unit-tests");
        string filePath = Path.Combine(tempDir, "file");
        byte[] oldData = [1, 2, 3];
        byte[] newData = [4, 5, 6];
        File.WriteAllBytes(filePath, oldData);

        using (var atomic = new AtomicWrite(filePath))
        {
            File.WriteAllBytes(atomic.WritePath, newData);
            atomic.Commit();
        }

        File.ReadAllBytes(filePath).Should().Equal(newData);
    }

    [Fact]
    public void TestAtomicWriteRollback()
    {
        using var tempDir = new TemporaryDirectory("unit-tests");
        string filePath = Path.Combine(tempDir, "file");
        byte[] oldData = [1, 2, 3];
        byte[] newData = [4, 5, 6];
        File.WriteAllBytes(filePath, oldData);

        using (var atomic = new AtomicWrite(filePath))
            File.WriteAllBytes(atomic.WritePath, newData);

        File.ReadAllBytes(filePath).Should().Equal(oldData);
    }

    [Fact]
    public void TestAtomicWriteRollbackNoExisting()
    {
        using var tempDir = new TemporaryDirectory("unit-tests");
        string filePath = Path.Combine(tempDir, "file");
        byte[] fileData = [1, 2, 3];

        using (var atomic = new AtomicWrite(filePath))
        {
            File.WriteAllBytes(atomic.WritePath, fileData);
            // atomic.Commit(); // No commit
        }

        File.Exists(filePath).Should().BeFalse();
    }

    [Fact]
    public void TestAtomicRead()
    {
        using var tempDir = new TemporaryDirectory("unit-tests");
        string filePath = Path.Combine(tempDir, "file");

        using (new AtomicRead(filePath))
        {
            // Should be able to nest reads
            using (new AtomicRead(filePath))
            {}
        }
    }

#if NET
    [Theory]
    [InlineData("600"), InlineData("664"), InlineData("750"), InlineData("444")]
    [SuppressMessage("Interoperability", "CA1416:Validate platform compatibility", Justification = "Skipped on other platforms")]
    public void TestAtomicWriteKeepsUnixPermissions(string mode)
    {
        Assert.SkipUnless(UnixUtils.IsUnix, "Can only test POSIX permissions on Unixoid systems");

        using var tempDir = new TemporaryDirectory("unit-tests");
        string filePath = Path.Combine(tempDir, "file");
        var unixMode = (UnixFileMode)Convert.ToInt32(mode, 8);
        File.WriteAllText(filePath, "old");
        File.SetUnixFileMode(filePath, unixMode);

        using (var atomic = new AtomicWrite(filePath))
        {
            File.WriteAllText(atomic.WritePath, "new");
            atomic.Commit();
        }

        File.ReadAllText(filePath).Should().Be("new");
        File.GetUnixFileMode(filePath).Should().Be(unixMode);
        Directory.GetFileSystemEntries(tempDir).Should().Equal(filePath);
    }

    [Fact]
    [SuppressMessage("Interoperability", "CA1416:Validate platform compatibility", Justification = "Skipped on other platforms")]
    public void TestAtomicWriteKeepsExplicitlySetUnixPermissions()
    {
        Assert.SkipUnless(UnixUtils.IsUnix, "Can only test POSIX permissions on Unixoid systems");

        using var tempDir = new TemporaryDirectory("unit-tests");
        string filePath = Path.Combine(tempDir, "file");
        File.WriteAllText(filePath, "old");
        File.SetUnixFileMode(filePath, UnixFileMode.UserRead | UnixFileMode.UserWrite);

        using (var atomic = new AtomicWrite(filePath))
        {
            File.WriteAllText(atomic.WritePath, "new");
            FileUtils.SetExecutable(atomic.WritePath, true);
            atomic.Commit();
        }

        FileUtils.IsExecutable(filePath).Should().BeTrue();
    }
#endif

    [Fact]
    public void TestAtomicWriteCommitWithoutWriting()
    {
        using var tempDir = new TemporaryDirectory("unit-tests");
        string filePath = Path.Combine(tempDir, "file");
        File.WriteAllText(filePath, "old");

        using (var atomic = new AtomicWrite(filePath))
            atomic.Commit();

        File.ReadAllText(filePath).Should().Be("old");
        Directory.GetFileSystemEntries(tempDir).Should().Equal(filePath);
    }

    [Theory]
    [InlineData("same"), InlineData("relative"), InlineData("upper-case"), InlineData("slashes")]
    public void TestLockIgnoresPathSpelling(string spelling)
    {
        Assert.SkipUnless(WindowsUtils.IsWindows, "Locks are only used on Windows");

        string name = "atomic-test-" + Path.GetRandomFileName();
        string path = Path.GetFullPath(name);
        string otherPath = spelling switch
        {
            "relative" => name,
            "upper-case" => path.ToUpperInvariant(),
            "slashes" => path.Replace('\\', '/'),
            _ => path
        };

        var otherThread = new Thread(() =>
        {
            using (new AtomicRead(otherPath)) {}
        });
        using (new AtomicRead(path))
        {
            otherThread.Start();
            otherThread.Join(millisecondsTimeout: 200).Should().BeFalse(because: "Both paths refer to the same file");
        }
        otherThread.Join(millisecondsTimeout: 10000).Should().BeTrue();
    }
}
