// Copyright Bastian Eicher
// Licensed under the MIT License

using NanoByte.Common.Native;

namespace NanoByte.Common.Storage;

/// <summary>
/// Contains test methods for <see cref="Paths"/>.
/// </summary>
[Collection("WorkingDir")]
public class PathsTest
{
    [Fact]
    public void TestCombine()
    {
        Paths.Combine("a", "b").Should().Be(Path.Combine("a", "b"));
        Paths.Combine("a", "b", "c").Should().Be(Path.Combine("a", "b", "c"));
    }

    [Fact]
    public void TestAbsolute()
    {
        Paths.Absolute("test.txt").Should().Be(Path.GetFullPath("test.txt"));
    }

    [Fact]
    public void TestIsAbsolute()
    {
        Paths.IsAbsolute("test.txt").Should().BeFalse();
        if (WindowsUtils.IsWindows)
            Paths.IsAbsolute(@"C:\test.txt").Should().BeTrue();
        else
            Paths.IsAbsolute("/test.txt").Should().BeTrue();
    }

    [Fact]
    public void TestParent()
    {
        Paths.Parent(Path.Combine("a", "b")).Should().Be(Paths.Absolute("a"));
    }

    [Fact]
    public void TestFileName()
    {
        Paths.FileName(Path.Combine("a", "b")).Should().Be("b");
    }

#if NETFRAMEWORK
    [Fact]
    public void TestInvalidCharacters()
    {
        char invalidChar = Path.GetInvalidPathChars()[0];
        string invalidPath = "test" + invalidChar + "test";

        new Action(() => Paths.Combine("a", invalidPath)).Should().Throw<IOException>();
        new Action(() => Paths.Absolute(invalidPath)).Should().Throw<IOException>();
        new Action(() => Paths.IsAbsolute(invalidPath)).Should().Throw<IOException>();
        new Action(() => Paths.Parent(invalidPath)).Should().Throw<IOException>();
        new Action(() => Paths.FileName(invalidPath)).Should().Throw<IOException>();
    }
#endif

    [Theory]
    [InlineData('/')]
    [InlineData('\\')]
    [InlineData(':')]
    [InlineData('*')]
    [InlineData('|')]
    [InlineData('\n')]
    [InlineData('\0')]
    public void TestIsNonPortableFileNameChar(char c)
        => Paths.IsNonPortableFileNameChar(c).Should().BeTrue();

    [Theory]
    [InlineData('a')]
    [InlineData('-')]
    [InlineData('.')]
    [InlineData(' ')]
    [InlineData('é')]
    public void TestIsValidFileNameChar(char c)
        => Paths.IsNonPortableFileNameChar(c).Should().BeFalse();

    [Theory]
    [InlineData("NUL")]
    [InlineData("con")]
    [InlineData("COM1.log")]
    [InlineData("lpt²")]
    [InlineData("AUX .txt")]
    public void TestIsReservedDeviceName(string fileName)
        => Paths.IsReservedDeviceName(fileName).Should().BeTrue();

    [Theory]
    [InlineData("console")]
    [InlineData("auxiliary.c")]
    [InlineData("COM10")]
    [InlineData("my-nul")]
    public void TestIsNotReservedDeviceName(string fileName)
        => Paths.IsReservedDeviceName(fileName).Should().BeFalse();

    [Theory]
    [InlineData("hello")]
    [InlineData("my file.txt")]
    [InlineData("café")]
    [InlineData(".hidden")]
    [InlineData("-x")]
    [InlineData("a=b;c'd")]
    [InlineData("console")]
    public void TestIsPortableFileName(string fileName)
        => Paths.IsPortableFileName(fileName).Should().BeTrue();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("foo.")]
    [InlineData("foo ")]
    [InlineData("a/b")]
    [InlineData(@"a\b")]
    [InlineData("a:b")]
    [InlineData("a\"b")]
    [InlineData("a\nb")]
    [InlineData("NUL")]
    [InlineData("COM1.txt")]
    public void TestIsNotPortableFileName(string? fileName)
        => Paths.IsPortableFileName(fileName).Should().BeFalse();

    [Fact]
    public void TestAreEqualAbsolutePath()
    {
        string path = WindowsUtils.IsWindows ? @"C:\some\path" : "/some/path";
        Paths.AreEqual(path, path).Should().BeTrue();
    }

    [Fact]
    public void TestAreEqualRelativePath()
        => Paths.AreEqual("abc", Path.Combine("xyz", "..", "abc")).Should().BeTrue();

    [Fact]
    public void TestAreEqualWorkingDirectory()
        => Paths.AreEqual("abc", Path.Combine(Directory.GetCurrentDirectory(), "abc")).Should().BeTrue();

    [Fact]
    public void TestAreEqualDirectorySeparator()
        => Paths.AreEqual("abc/def", Path.Combine("abc", "def")).Should().BeTrue();

    [Fact]
    public void TestAreEqualTrailingSLash()
        => Paths.AreEqual(
                         WindowsUtils.IsWindows ? @"C:\some\path" : "/some/path",
                         WindowsUtils.IsWindows ? @"C:\some\path\" : "/some/path/")
                    .Should().BeTrue();

    [Fact]
    public void TestAreEqualCaseSensitive()
    {
        Assert.SkipWhen(WindowsUtils.IsWindows || UnixUtils.IsMacOSX, "Windows and macOS use case-insensitive paths");
        Paths.AreEqual("abc", "ABC").Should().BeFalse();
    }

    [Fact]
    public void TestAreEqualCaseInsensitive()
    {
        Assert.SkipUnless(WindowsUtils.IsWindows || UnixUtils.IsMacOSX, "Only Windows and macOS use case-insensitive paths");
        Paths.AreEqual("abc", "ABC").Should().BeTrue();
    }

    [Fact]
    public void TestAreEqualFalse()
        => Paths.AreEqual("abc", "xyz").Should().BeFalse();

    [Fact]
    public void TestAreEqualUnnormalizable()
        => Paths.AreEqual("", "").Should().BeTrue();

    [Fact]
    public void TestAreEqualUnnormalizableFalse()
        => Paths.AreEqual("", "abc").Should().BeFalse();

    [Fact]
    public void TestToNative()
        => Paths.ToNative("a/b")
                .Should().Be(Path.Combine("a", "b"));

    [Fact]
    public void TestToUnix()
        => Paths.ToUnix(Path.Combine("a", "b"))
                .Should().Be("a/b");

    [Theory]
    [InlineData("/")]
    [InlineData("/test")]
    [InlineData(@"\test")]
    [InlineData(@"C:\test")]
    [InlineData("c:/test")]
    [InlineData("C:test")]
    [InlineData("C:")]
    [InlineData(@"\\server\share")]
    [InlineData("//server/share")]
    [InlineData(@"\\?\C:\test")]
    public void TestIsBreakoutAbsolute(string path)
        => Paths.IsBreakout(path).Should().BeTrue(because: "Should detect absolute paths for all platforms");

    [Theory]
    [InlineData("..")]
    [InlineData("/..")]
    [InlineData("../")]
    [InlineData("/../")]
    [InlineData("a/../b")]
    [InlineData("../a")]
    [InlineData("a/..")]
    [InlineData(@"..\")]
    [InlineData(@"..\a")]
    [InlineData(@"a\..")]
    [InlineData(@"a\..\..\b")]
    [InlineData(@"a/b\..\c")]
    public void TestIsBreakoutParentReference(string path)
        => Paths.IsBreakout(path).Should().BeTrue(because: "Should detect parent directory references for all platforms");

    [Theory]
    [InlineData("a/C:/b")]
    [InlineData(@"a\C:\b")]
    [InlineData("a/C:")]
    public void TestIsBreakoutNestedDriveLetter(string path)
        => Paths.IsBreakout(path).Should().BeTrue(because: "Should detect drive letters in the middle of the path");

    [Fact]
    public void TestIsBreakoutNullChar()
        => Paths.IsBreakout("a\0b").Should().BeTrue();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("./a")]
    [InlineData("a")]
    [InlineData("a/b")]
    [InlineData(@"a\b")]
    [InlineData("a/./b")]
    [InlineData("..a")]
    [InlineData("a/..a")]
    [InlineData("a..")]
    [InlineData("a/a..")]
    [InlineData("a|b")]
    [InlineData("ab:c")]
    public void TestIsNotBreakout(string? path)
        => Paths.IsBreakout(path).Should().BeFalse();

    [Fact]
    public void TestRelativeTo()
    {
        if (WindowsUtils.IsWindows)
        {
            new FileInfo(@"C:\test\a\b").RelativeTo(new DirectoryInfo(@"C:\test")).Should().Be(@"a\b");
            new FileInfo(@"C:\test\a\b").RelativeTo(new FileInfo(@"C:\file")).Should().Be(@"test\a\b");
            new DirectoryInfo(@"C:\test1").RelativeTo(new DirectoryInfo(@"C:\test2")).Should().Be(@"..\test1");
        }
        else
        {
            new FileInfo("/test/a/b").RelativeTo(new DirectoryInfo("/test")).Should().Be("a/b");
            new FileInfo("/test/a/b").RelativeTo(new FileInfo("/file")).Should().Be("test/a/b");
            new DirectoryInfo("/test1").RelativeTo(new DirectoryInfo("/test2")).Should().Be("../test1");
        }
    }

    [Fact]
    public void TestGetFilesAbsolute()
    {
        using var tempDir = new TemporaryDirectory("unit-tests");
        File.WriteAllText(Path.Combine(tempDir, "a.txt"), @"a");
        File.WriteAllText(Path.Combine(tempDir, "b.txt"), @"b");
        File.WriteAllText(Path.Combine(tempDir, "c.inf"), @"c");
        File.WriteAllText(Path.Combine(tempDir, "d.nfo"), @"d");

        string subdirPath = Path.Combine(tempDir, "dir");
        Directory.CreateDirectory(subdirPath);
        File.WriteAllText(Path.Combine(subdirPath, "1.txt"), @"1");
        File.WriteAllText(Path.Combine(subdirPath, "2.inf"), @"a");

        Paths.ResolveFiles([
            Path.Combine(tempDir, "*.txt"), // Wildcard
            Path.Combine(tempDir, "d.nfo"), // Specific file
            subdirPath // Directory with implicit default wildcard
        ], "*.txt").Select(x => x.FullName).Should().BeEquivalentTo(
            Path.Combine(tempDir, "a.txt"),
            Path.Combine(tempDir, "b.txt"),
            Path.Combine(tempDir, "d.nfo"),
            Path.Combine(subdirPath, "1.txt"));
    }

    [Fact]
    public void TestGetFilesRelative()
    {
        using var tempDir = new TemporaryWorkingDirectory("unit-tests");
        File.WriteAllText("a.txt", @"a");
        File.WriteAllText("b.txt", @"b");
        File.WriteAllText("c.inf", @"c");
        File.WriteAllText("d.nfo", @"d");

        const string subdirPath = "dir";
        Directory.CreateDirectory(subdirPath);
        File.WriteAllText(Path.Combine(subdirPath, "1.txt"), @"1");
        File.WriteAllText(Path.Combine(subdirPath, "2.inf"), @"a");

        Paths.ResolveFiles([
            "*.txt", // Wildcard
            "d.nfo", // Specific file
            subdirPath // Directory with implicit default wildcard
        ], "*.txt").Select(x => x.FullName).Should().BeEquivalentTo(
            Path.Combine(Environment.CurrentDirectory, "a.txt"),
            Path.Combine(Environment.CurrentDirectory, "b.txt"),
            Path.Combine(Environment.CurrentDirectory, "d.nfo"),
            Path.Combine(Environment.CurrentDirectory, subdirPath, "1.txt"));
    }

    [Theory]
    [InlineData("%2E%2E")]
    [InlineData("a%41")]
    [InlineData("a%20b")]
    [InlineData("a%2Fb")]
    [InlineData("100%")]
    [InlineData("a#b")]
    [InlineData("a+b")]
    [InlineData(" lead")]
    [InlineData("e\u0301")]
    [InlineData("\uE000")]
    public void TestRelativeToPreservesNames(string name)
        => AssertRelativeToPreservesName(name);

    [Fact]
    public void TestRelativeToPreservesNoncharacters()
        => AssertRelativeToPreservesName("\uFFFE");

    [Theory]
    [InlineData("trail ")]
    [InlineData("trail\t")]
    [InlineData("trail\n")]
    [InlineData("a:b")]
    [InlineData(@"a\b")]
    [InlineData("a?b")]
    [InlineData("...")]
    public void TestRelativeToPreservesNamesUnix(string name)
    {
        Assert.SkipUnless(UnixUtils.IsUnix, "Windows does not support these file names");
        AssertRelativeToPreservesName(name);
    }

    private static void AssertRelativeToPreservesName(string name)
    {
        var baseDir = new DirectoryInfo(WindowsUtils.IsWindows ? @"C:\test" : "/test");
        string path = Path.Combine(baseDir.FullName, name);
        new FileInfo(path).RelativeTo(baseDir).Should().Be(name);
        new DirectoryInfo(path).RelativeTo(baseDir).Should().Be(name);
        new FileInfo(Path.Combine(path, "file")).RelativeTo(baseDir).Should().Be(Path.Combine(name, "file"));
        new FileInfo(Path.Combine(path, "file")).RelativeTo(new DirectoryInfo(path)).Should().Be("file");
    }

    [Fact]
    public void TestRelativeToSelfAndParents()
    {
        string root = WindowsUtils.IsWindows ? @"C:\" : "/";
        var parent = new DirectoryInfo(root + "test");
        var dir = new DirectoryInfo(Path.Combine(parent.FullName, "dir"));
        var file = new FileInfo(Path.Combine(parent.FullName, "file"));

        dir.RelativeTo(dir).Should().BeEmpty();
        dir.RelativeTo(new DirectoryInfo(dir.FullName + Path.DirectorySeparatorChar)).Should().BeEmpty();
        file.RelativeTo(file).Should().BeEmpty();
        parent.RelativeTo(file).Should().Be(".", because: "files are resolved relative to their parent directory");
        parent.RelativeTo(dir).Should().Be("..");
        file.RelativeTo(dir).Should().Be(Path.Combine("..", "file"));
        new DirectoryInfo(root).RelativeTo(dir).Should().Be(Path.Combine("..", ".."));
        dir.RelativeTo(new DirectoryInfo(root)).Should().Be(Path.Combine("test", "dir"));
        new DirectoryInfo(dir.FullName + "2").RelativeTo(dir).Should().Be(Path.Combine("..", "dir2"));
    }

    [Fact]
    public void TestRelativeToWindows()
    {
        Assert.SkipUnless(WindowsUtils.IsWindows, "Drive letters and network shares only exist on Windows");

        new FileInfo(@"C:\TEST\a").RelativeTo(new DirectoryInfo(@"c:\test")).Should().Be("a", because: "Windows paths are case-insensitive");
        new FileInfo(@"D:\test\a").RelativeTo(new DirectoryInfo(@"C:\test")).Should().Be(@"D:\test\a", because: "there is no relative path between drives");
        new FileInfo(@"\\server\share\dir\a").RelativeTo(new DirectoryInfo(@"\\server\share")).Should().Be(@"dir\a");
        new FileInfo(@"\\server2\share\a").RelativeTo(new DirectoryInfo(@"\\server1\share")).Should().Be(@"\\server2\share\a", because: "there is no relative path between servers");
    }
}
