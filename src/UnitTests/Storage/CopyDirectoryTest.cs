// Copyright Bastian Eicher
// Licensed under the MIT License

using NanoByte.Common.Native;

namespace NanoByte.Common.Storage;

/// <summary>
/// Contains test methods for <see cref="CopyDirectory"/>.
/// </summary>
public class CopyDirectoryTest
{
    /// <summary>
    /// Ensures <see cref="CopyDirectory"/> correctly copies a directories from one location to another.
    /// </summary>
    [Fact]
    public void Normal()
    {
        using var source = CreateTestDir();

        using var destination = new TemporaryDirectory("unit-tests");
        Directory.Delete(destination);

        new CopyDirectory(source, destination).Run(TestContext.Current.CancellationToken);

        File.ReadAllBytes(Path.Combine(destination, "subdir", "file"))
            .Should().Equal(File.ReadAllBytes(Path.Combine(source, "subdir", "file")));
        File.GetLastWriteTimeUtc(Path.Combine(destination, "subdir", "file"))
            .Should().Be(new DateTime(2000, 1, 1), because: "Last-write time for copied file");
    }

    /// <summary>
    /// Ensures <see cref="CopyDirectory"/> correctly detects usage errors.
    /// </summary>
    [Fact]
    public void ErrorHandling()
    {
        Assert.Throws<ArgumentException>(() => new CopyDirectory("a", "a"));

        var temp = new TemporaryDirectory("unit-tests");
        temp.Dispose();

        new CopyDirectory(temp, "a").Invoking(x => x.Run(TestContext.Current.CancellationToken))
                                    .Should().Throw<DirectoryNotFoundException>();
    }

    /// <summary>
    /// Ensures <see cref="CopyDirectory"/> correctly rejects overwriting existing directories.
    /// </summary>
    [Fact]
    public void NoOverwrite()
    {
        using var source = CreateTestDir();
        using var destination = CreateTestDir();

        new CopyDirectory(source, destination).Invoking(x => x.Run(TestContext.Current.CancellationToken))
                                              .Should().Throw<IOException>("Should not overwrite existing directory.");
    }

    /// <summary>
    /// Ensures <see cref="CopyDirectory"/> correctly copies a directory on top another.
    /// </summary>
    [Fact]
    public void Overwrite()
    {
        using var source = CreateTestDir();

        using var destination = new TemporaryDirectory("unit-tests");
        string subdir2 = Path.Combine(destination, "subdir");
        Directory.CreateDirectory(subdir2);
        File.WriteAllText(Path.Combine(subdir2, "file"), @"B");
        File.SetLastWriteTimeUtc(Path.Combine(subdir2, "file"), new DateTime(2002, 1, 1));

        new CopyDirectory(source, destination) {Overwrite = true}.Run(TestContext.Current.CancellationToken);

        File.ReadAllBytes(Path.Combine(destination, "subdir", "file"))
            .Should().Equal(File.ReadAllBytes(Path.Combine(source, "subdir", "file")));
        File.GetLastWriteTimeUtc(Path.Combine(destination, "subdir", "file")).Should().Be(
            new DateTime(2000, 1, 1),
            because: "Last-write time for copied file is invalid");
    }

    /// <summary>
    /// Ensures <see cref="CopyDirectory"/> correctly copies symlinks.
    /// </summary>
    [Fact]
    public void CopySymlinks()
    {
        Assert.SkipUnless(UnixUtils.IsUnix, reason: "Can only test POSIX symlinks on Unixoid system");

        using var source = CreateTestDir();
        FileUtils.CreateSymlink(
            sourcePath: Path.Combine(source, "dir-symlink"),
            targetPath: "subdir");
        FileUtils.CreateSymlink(
            sourcePath: Path.Combine(source, "file-symlink"),
            targetPath: Path.Combine("subdir", "file"));

        using var destination = new TemporaryDirectory("unit-tests");

        new CopyDirectory(source, destination).Run(TestContext.Current.CancellationToken);

        FileUtils.IsSymlink(Path.Combine(destination, "dir-symlink"), out string? symlinkTarget).Should().BeTrue();
        symlinkTarget.Should().Be("subdir");

        FileUtils.IsSymlink(Path.Combine(destination, "file-symlink"), out symlinkTarget).Should().BeTrue();
        symlinkTarget.Should().Be(Path.Combine("subdir", "file"));
    }

    /// <summary>
    /// Ensures <see cref="CopyDirectory"/> correctly copies hardlinks.
    /// </summary>
    [Fact]
    public void CopyHardlinks()
    {
        using var source = CreateTestDir();
        FileUtils.CreateHardlink(
            sourcePath: Path.Combine(source, "hardlink"),
            targetPath: Path.Combine(source, "subdir", "file"));

        using var destination = new TemporaryDirectory("unit-tests");

        new CopyDirectory(source, destination).Run(TestContext.Current.CancellationToken);

        FileUtils.AreHardlinked(
                      Path.Combine(destination, "hardlink"),
                      Path.Combine(destination, "subdir", "file"))
                 .Should().BeTrue();
    }

    /// <summary>
    /// Ensures <see cref="CopyDirectory"/> correctly follows symlinks.
    /// </summary>
    [Fact]
    public void FollowSymlinks()
    {
        Assert.SkipUnless(UnixUtils.IsUnix, reason: "Can only test POSIX symlinks on Unixoid system");

        using var source = CreateTestDir();
        FileUtils.CreateSymlink(sourcePath: Path.Combine(source, "dir-symlink"), targetPath: "subdir");
        FileUtils.CreateSymlink(sourcePath: Path.Combine(source, "file-symlink"), targetPath: Path.Combine("subdir", "file"));

        using var destination = new TemporaryDirectory("unit-tests");

        new CopyDirectory(source, destination) {FollowSymlinks = true}.Run(TestContext.Current.CancellationToken);

        FileUtils.IsSymlink(Path.Combine(destination, "dir-symlink"), out _).Should().BeFalse();
        File.ReadAllBytes(Path.Combine(destination, "dir-symlink", "file"))
            .Should().Equal(File.ReadAllBytes(Path.Combine(destination, "subdir", "file")));

        FileUtils.IsSymlink(Path.Combine(destination, "file-symlink"), out _).Should().BeFalse();
        File.ReadAllBytes(Path.Combine(destination, "file-symlink"))
            .Should().Equal(File.ReadAllBytes(Path.Combine(destination, "subdir", "file")));
    }

    /// <summary>
    /// Ensures <see cref="CopyDirectory"/> does not interpret percent-encoding in names.
    /// </summary>
    [Fact]
    public void PercentEncodedNames()
    {
        using var source = new TemporaryDirectory("unit-tests");
        Directory.CreateDirectory(Path.Combine(source, "%2E%2E"));
        File.WriteAllText(Path.Combine(source, "%2E%2E", "file"), "A");
        File.WriteAllText(Path.Combine(source, "a%41"), "B");

        using var tempDir = new TemporaryDirectory("unit-tests");
        string destination = Path.Combine(tempDir, "destination");
        new CopyDirectory(source, destination).Run(TestContext.Current.CancellationToken);

        Directory.GetFileSystemEntries(tempDir).Should().Equal([destination], because: "should not write outside of the destination");
        FileUtils.GetFilesRecursive(destination).Should().BeEquivalentTo(
            Path.Combine(destination, "%2E%2E", "file"),
            Path.Combine(destination, "a%41"));
    }

    /// <summary>
    /// Ensures directory symlinks are preserved even if they are copied before their targets.
    /// </summary>
    [Fact]
    public void CopyDirectorySymlinkBeforeTarget()
    {
        using var source = new TemporaryDirectory("unit-tests");
        Directory.CreateDirectory(Path.Combine(source, "z-target"));
        File.WriteAllText(Path.Combine(source, "z-target", "file"), "A");
        CreateSymlinkOrSkip(Path.Combine(source, "a-symlink"), "z-target");

        using var destination = new TemporaryDirectory("unit-tests");

        new CopyDirectory(source, destination).Run(TestContext.Current.CancellationToken);

        FileUtils.IsSymlink(Path.Combine(destination, "a-symlink"), out string? target).Should().BeTrue();
        target.Should().Be("z-target");
        Directory.GetFiles(Path.Combine(destination, "a-symlink")).Should().Equal(Path.Combine(destination, "a-symlink", "file"));
    }

    private static void CreateSymlinkOrSkip(string sourcePath, string targetPath)
    {
        try
        {
            FileUtils.CreateSymlink(sourcePath, targetPath);
        }
        catch (NotAdminException)
        {
            throw new Exception($"{Xunit.v3.DynamicSkipToken.Value}Cannot test NTFS symlinks due to insufficient privileges");
        }
    }

    /// <summary>
    /// Ensures <see cref="CopyDirectory"/> with <see cref="CopyDirectory.Overwrite"/> can replace existing hardlinks.
    /// </summary>
    [Fact]
    public void OverwriteHardlinks()
    {
        using var source = CreateTestDir();
        FileUtils.CreateHardlink(
            sourcePath: Path.Combine(source, "hardlink"),
            targetPath: Path.Combine(source, "subdir", "file"));

        using var destination = new TemporaryDirectory("unit-tests");

        for (int i = 0; i < 2; i++)
        {
            new CopyDirectory(source, destination) {Overwrite = true}.Run(TestContext.Current.CancellationToken);

            FileUtils.AreHardlinked(
                          Path.Combine(destination, "hardlink"),
                          Path.Combine(destination, "subdir", "file"))
                     .Should().BeTrue();
            File.ReadAllText(Path.Combine(destination, "hardlink")).Should().Be("A");
        }
    }

    /// <summary>
    /// Ensures <see cref="CopyDirectory"/> with <see cref="CopyDirectory.Overwrite"/> can replace existing symlinks without touching their targets.
    /// </summary>
    [Fact]
    public void OverwriteSymlinks()
    {
        using var outside = CreateTestDir();
        using var source = CreateTestDir();
        CreateSymlinkOrSkip(Path.Combine(source, "dir-symlink"), outside);
        CreateSymlinkOrSkip(Path.Combine(source, "file-symlink"), Path.Combine(outside, "subdir", "file"));
        CreateSymlinkOrSkip(Path.Combine(source, "dangling-symlink"), "missing");

        using var destination = new TemporaryDirectory("unit-tests");

        for (int i = 0; i < 2; i++)
        {
            new CopyDirectory(source, destination) {Overwrite = true}.Run(TestContext.Current.CancellationToken);

            FileUtils.IsSymlink(Path.Combine(destination, "dir-symlink"), out string? target).Should().BeTrue();
            target.Should().Be(outside);
            FileUtils.IsSymlink(Path.Combine(destination, "file-symlink"), out target).Should().BeTrue();
            target.Should().Be(Path.Combine(outside, "subdir", "file"));
            FileUtils.IsSymlink(Path.Combine(destination, "dangling-symlink"), out target).Should().BeTrue();
            target.Should().Be("missing");
            File.ReadAllText(Path.Combine(outside, "subdir", "file")).Should().Be("A");
        }
    }

    /// <summary>
    /// Ensures <see cref="CopyDirectory"/> with <see cref="CopyDirectory.Overwrite"/> does not replace an entire directory with a link.
    /// </summary>
    [Fact]
    public void OverwriteDirectoryWithLink()
    {
        using var source = CreateTestDir();
        CreateSymlinkOrSkip(Path.Combine(source, "link"), "subdir");

        using var destination = new TemporaryDirectory("unit-tests");
        Directory.CreateDirectory(Path.Combine(destination, "link"));
        File.WriteAllText(Path.Combine(destination, "link", "other"), "B");

        new CopyDirectory(source, destination) {Overwrite = true}
           .Invoking(x => x.Run(TestContext.Current.CancellationToken))
           .Should().Throw<Exception>().Which.Should().Match(x => x is IOException || x is UnauthorizedAccessException);
        File.ReadAllText(Path.Combine(destination, "link", "other")).Should().Be("B");
    }

    /// <summary>
    /// Ensures <see cref="CopyDirectory"/> detects differently spelled paths pointing to the same directory.
    /// </summary>
    [Fact]
    public void RejectSameDirectory()
    {
        Assert.Throws<ArgumentException>(() => new CopyDirectory("a", "a" + Path.DirectorySeparatorChar));
        Assert.Throws<ArgumentException>(() => new CopyDirectory("a", Path.Combine("b", "..", "a")));
        Assert.Throws<ArgumentException>(() => new CopyDirectory("a", Path.GetFullPath("a")));
    }

    /// <summary>
    /// Ensures <see cref="CopyDirectory"/> can copy a directory into its own subdirectory without endless recursion.
    /// </summary>
    [Fact]
    public void CopyIntoSubdirectory()
    {
        using var source = CreateTestDir();
        string destination = Path.Combine(source, "backup");

        new CopyDirectory(source, destination).Run(TestContext.Current.CancellationToken);

        FileUtils.GetFilesRecursive(source).Should().BeEquivalentTo(
            Path.Combine(source, "subdir", "file"),
            Path.Combine(destination, "subdir", "file"));
    }

#if NET
    /// <summary>
    /// Ensures <see cref="CopyDirectory"/> repairs symlinks with slashes in their target, which Windows is unable to follow.
    /// </summary>
    [Fact]
    public void CopySymlinkWithSlashes()
    {
        using var source = CreateTestDir();
        CreateSymlinkOrSkip(Path.Combine(source, "test"), "subdir");
        File.CreateSymbolicLink(Path.Combine(source, "file-symlink"), "subdir/file");

        using var destination = new TemporaryDirectory("unit-tests");

        new CopyDirectory(source, destination).Run(TestContext.Current.CancellationToken);

        File.ReadAllText(Path.Combine(destination, "file-symlink")).Should().Be("A");
    }
#endif

    [MustDisposeResource]
    internal static TemporaryDirectory CreateTestDir()
    {
        var tempDir = new TemporaryDirectory("unit-tests");
        string subdir1 = Path.Combine(tempDir, "subdir");
        Directory.CreateDirectory(subdir1);
        File.WriteAllText(Path.Combine(subdir1, "file"), @"A");
        File.SetLastWriteTimeUtc(Path.Combine(subdir1, "file"), new DateTime(2000, 1, 1));
        File.SetAttributes(Path.Combine(subdir1, "file"), FileAttributes.ReadOnly);
        return tempDir;
    }
}
