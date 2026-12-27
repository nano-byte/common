// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Diagnostics;
using System.Text;
using NanoByte.Common.Native;
using NanoByte.Common.Storage;

namespace NanoByte.Common;

[Collection(nameof(Locations))]
public class ProcessUtilsTest
{
    [Fact]
    public void TestAssembly()
    {
        string assemblyPath = Path.Combine(Locations.InstallBase,
#if NETFRAMEWORK
            "my assembly.exe"
#else
            "my assembly.dll"
#endif
        );

        FileUtils.Touch(assemblyPath);
        ProcessStartInfo startInfo;
        try
        {
            startInfo = ProcessUtils.Assembly("my assembly", "my", "args");
        }
        finally
        {
            File.Delete(assemblyPath);
        }

#if NETFRAMEWORK
        if (WindowsUtils.IsWindows)
        {
            startInfo.FileName.Should().Be(assemblyPath);
            startInfo.Arguments.Should().Be("my args");
        }
        else
        {
            startInfo.FileName.Should().EndWith("mono");
            startInfo.Arguments.Should().Be($"{assemblyPath.EscapeArgument()} my args");
        }
#else
        startInfo.FileName.Should().Contain("dotnet");
        startInfo.Arguments.Should().Be($"{assemblyPath.EscapeArgument()} my args");
#endif
    }

    /// <summary>
    /// Runs <paramref name="action"/> with <see cref="Locations.InstallBase"/> pointing to an empty temp directory.
    /// </summary>
    private static void WithInstallBase(Action<string> action)
    {
        using var tempDir = new TemporaryDirectory("unit-tests");
        string originalInstallBase = Locations.InstallBase;
        try
        {
            Locations.OverrideInstallBase(tempDir);
            action(tempDir);
        }
        finally
        {
            Locations.OverrideInstallBase(originalInstallBase);
        }
    }

    private static string CreateDll(string directory)
    {
        string path = Path.Combine(directory, "my assembly.dll");
        FileUtils.Touch(path);
        return path;
    }

    private static string CreateNative(string directory)
    {
#if NET
        string path = Path.Combine(directory, WindowsUtils.IsWindows ? "my assembly.exe" : "my assembly");
        FileUtils.Touch(path);
        if (UnixUtils.IsUnix) FileUtils.SetExecutable(path, true);
#else
        string path = Path.Combine(directory, "my assembly.exe");
        FileUtils.Touch(path);
#endif
        return path;
    }

    private static void AssertLaunchesNative(ProcessStartInfo startInfo, string nativePath)
    {
#if !NET
        if (!WindowsUtils.IsWindows)
        {
            startInfo.FileName.Should().EndWith("mono");
            startInfo.Arguments.Should().Be($"{nativePath.EscapeArgument()} my args");
            return;
        }
#endif
        startInfo.FileName.Should().Be(nativePath);
        startInfo.Arguments.Should().Be("my args");
    }

#if NET
    private static readonly string _hostFileName = WindowsUtils.IsWindows ? "dotnet.exe" : "dotnet";

    /// <summary>
    /// Whether the tests were started via <c>dotnet NanoByte.Common.UnitTests.dll</c> rather than via the apphost.
    /// </summary>
    private static readonly bool _runningInHost = Path.GetFileName(Environment.ProcessPath) == _hostFileName;

    /// <summary>
    /// Creates a fake <c>dotnet</c> host and points <c>DOTNET_ROOT</c> at it while running <paramref name="action"/>.
    /// </summary>
    /// <param name="action">Receives the path of the host <see cref="ProcessUtils.Assembly(string,string[])"/> should pick for a DLL.</param>
    private static void WithDotNetRoot(Action<string> action)
    {
        using var dotnetRoot = new TemporaryDirectory("unit-tests");
        string fakeHostPath = Path.Combine(dotnetRoot, _hostFileName);
        FileUtils.Touch(fakeHostPath);

        string? originalValue = Environment.GetEnvironmentVariable("DOTNET_ROOT");
        try
        {
            Environment.SetEnvironmentVariable("DOTNET_ROOT", dotnetRoot);
            action(_runningInHost ? Environment.ProcessPath! : fakeHostPath);
        }
        finally
        {
            Environment.SetEnvironmentVariable("DOTNET_ROOT", originalValue);
        }
    }
#endif

    [Fact]
    public void AssemblyWithDllAndNative()
        => WithInstallBase(dir =>
        {
            string dllPath = CreateDll(dir);
            string nativePath = CreateNative(dir);

            var startInfo = ProcessUtils.Assembly("my assembly", "my", "args");

#if NET
            if (_runningInHost)
            {
                startInfo.FileName.Should().Be(Environment.ProcessPath);
                startInfo.Arguments.Should().Be($"{dllPath.EscapeArgument()} my args");
            }
            else AssertLaunchesNative(startInfo, nativePath);
#else
            AssertLaunchesNative(startInfo, nativePath);
#endif
        });

    [Fact]
    public void AssemblyWithNativeOnly()
        => WithInstallBase(dir =>
        {
            string nativePath = CreateNative(dir);

            AssertLaunchesNative(ProcessUtils.Assembly("my assembly", "my", "args"), nativePath);
        });

    [Fact]
    public void AssemblyWithDllOnly()
        => WithInstallBase(dir =>
        {
            string dllPath = CreateDll(dir);

#if NET
            WithDotNetRoot(expectedHost =>
            {
                var startInfo = ProcessUtils.Assembly("my assembly", "my", "args");

                startInfo.FileName.Should().Be(expectedHost);
                startInfo.Arguments.Should().Be($"{dllPath.EscapeArgument()} my args");
            });
#else
            Action action = () => ProcessUtils.Assembly("my assembly", "my", "args");
            action.Should().Throw<FileNotFoundException>(because: $"{dllPath} cannot be launched on .NET Framework");
#endif
        });

    [Fact]
    public void AssemblyNotFound()
        => WithInstallBase(dir =>
        {
            Action action = () => ProcessUtils.Assembly("my assembly", "my", "args");

            action.Should().Throw<FileNotFoundException>()
                  .Which.FileName.Should().Be(Path.Combine(dir,
#if NET
                       "my assembly"
#else
                       "my assembly.exe"
#endif
                   ));
        });

#if NET
    [Fact]
    public void AssemblyContinuesSearchIfDotNetRootHasNoHost()
    {
        Assert.SkipWhen(_runningInHost, "The host of the current process is used instead of searching for one");

        WithInstallBase(dir =>
        {
            CreateDll(dir);
            string decoyPath = Path.Combine(dir, _hostFileName);
            FileUtils.Touch(decoyPath);

            using var emptyRoot = new TemporaryDirectory("unit-tests");
            string? originalValue = Environment.GetEnvironmentVariable("DOTNET_ROOT");
            try
            {
                Environment.SetEnvironmentVariable("DOTNET_ROOT", emptyRoot);
                ProcessUtils.Assembly("my assembly").FileName.Should().Be(decoyPath);
            }
            finally
            {
                Environment.SetEnvironmentVariable("DOTNET_ROOT", originalValue);
            }
        });
    }

    [Fact]
    public void AssemblyDoesNotPreferNonExecutableNative()
    {
        Assert.SkipUnless(UnixUtils.IsUnix, reason: "Only Unixoid systems have an executable flag");

        WithInstallBase(dir =>
        {
            string dllPath = CreateDll(dir);
            FileUtils.SetExecutable(CreateNative(dir), false);

            WithDotNetRoot(expectedHost =>
            {
                var startInfo = ProcessUtils.Assembly("my assembly", "my", "args");

                startInfo.FileName.Should().Be(expectedHost);
                startInfo.Arguments.Should().Be($"{dllPath.EscapeArgument()} my args");
            });
        });
    }

    [Fact]
    public void AssemblyKeepsNonExecutableNativeWithoutDll()
    {
        Assert.SkipUnless(UnixUtils.IsUnix, reason: "Only Unixoid systems have an executable flag");

        WithInstallBase(dir =>
        {
            string nativePath = CreateNative(dir);
            FileUtils.SetExecutable(nativePath, false);

            ProcessUtils.Assembly("my assembly").FileName.Should().Be(nativePath, because: "launching it reports the real problem (permission denied)");
        });
    }
#endif

    [Theory]
    [InlineData(new[] {"part1"}, "part1")]
    [InlineData(new[] {"part1", "part2"}, "part1 part2")]
    [InlineData(new[] {"part1 \" part2", "part3"}, "\"part1 \\\" part2\" part3")]
    public void TestJoinEscapeArguments(string[] parts, string result)
        => parts.JoinEscapeArguments().Should().Be(result);

    [Theory]
    [InlineData("", "\"\"", "Empty strings need to be escaped in order not to vanish")]
    [InlineData("test", "test", "Simple strings shouldn't be modified")]
    [InlineData("test1 test2", "\"test1 test2\"", "Strings with whitespaces should be encapsulated")]
    [InlineData("test1 test2\\", "\"test1 test2\\\\\"", "Trailing backslashes should be escaped")]
    [InlineData("test1\"test2", "test1\\\"test2", "Quotation marks should be escaped")]
    [InlineData("test1\\\\test2", "test1\\\\test2", "Consecutive slashes without quotation marks should not be escaped")]
    [InlineData("test1\\\"test2", "test1\\\\\\\"test2", "Slashes with quotation marks should be escaped")]
    public void TestEscapeArgument(string unescaped, string escaped, string because)
        => unescaped.EscapeArgument().Should().Be(escaped, because);

    [Theory]
    [InlineData(new[] {"/path/to/app", "--arg", "a,b", "1.0+x@y:z%"}, "/path/to/app --arg a,b 1.0+x@y:z%")]
    [InlineData(new[] {"/my dir/app", ""}, "\"/my dir/app\" \"\"")]
    [InlineData(new[] {"a=b", "c=d"}, "\"a=b\" c=d")]
    public void TestJoinEscapeArgumentsPosix(string[] parts, string result)
        => parts.JoinEscapeArgumentsPosix().Should().Be(result);

    [Theory]
    [InlineData("", "\"\"", "Empty strings need to be quoted in order not to vanish")]
    [InlineData("test", "test", "Simple strings shouldn't be modified")]
    [InlineData("--flag=a,b:c/d.e_f@g%h+i-j", "--flag=a,b:c/d.e_f@g%h+i-j", "Punctuation without special meaning shouldn't be modified")]
    [InlineData("/home/m\u00FCller/\u7530\u4E2D\U0001F600", "/home/m\u00FCller/\u7530\u4E2D\U0001F600", "Non-ASCII characters have no special meaning")]
    [InlineData("test1 test2", "\"test1 test2\"", "Strings with whitespaces should be encapsulated")]
    [InlineData("a\u3000b", "\"a\u3000b\"", "Non-ASCII whitespace should be encapsulated")]
    [InlineData("it's", "\"it's\"", "Single quotes should be encapsulated")]
    [InlineData("back\\slash \"quoted\"", "\"back\\\\slash \\\"quoted\\\"\"", "Backslashes and quotation marks should be escaped")]
    [InlineData("$HOME `x` $(y)", "\"\\$HOME \\`x\\` \\$(y)\"", "Variables and command substitutions should not be expanded")]
    [InlineData("* ~ # ; &", "\"* ~ # ; &\"", "Globs, home directory, comments and operators should not be interpreted")]
    public void TestEscapeArgumentPosix(string unescaped, string escaped, string because)
        => unescaped.EscapeArgumentPosix().Should().Be(escaped, because);

    [Theory]
    [InlineData(null, new string[0])]
    [InlineData("", new string[0])]
    [InlineData("--foo --bar", new[] {"--foo", "--bar"})]
    [InlineData("  --foo", new[] {"--foo"})]
    [InlineData("--name=\"My App\"", new[] {"--name=My App"})]
    [InlineData("\"my arg\" --foo", new[] {"my arg", "--foo"})]
    [InlineData("--foo \"my arg", new[] {"--foo", "my arg"})]
    [InlineData("--foo \"", new[] {"--foo", ""})]
    public void TestSplitArguments(string? arguments, string[] expected)
        => ProcessUtils.SplitArguments(arguments).Should().Equal(expected);

    [Theory]
    [InlineData(null, new string[0])]
    [InlineData("", new string[0])]
    [InlineData("   ", new string[0])]
    [InlineData("--foo --bar", new[] {"--foo", "--bar"})]
    [InlineData("  --foo   --bar  ", new[] {"--foo", "--bar"})]
    [InlineData("--name=\"My App\" 'a b'", new[] {"--name=My App", "a b"})]
    [InlineData("a\\ b", new[] {"a b"})]
    [InlineData("\"\" ''", new[] {"", ""})]
    [InlineData("\"a\\\"b\\c\" 'a\\b'", new[] {"a\"b\\c", "a\\b"})]
    [InlineData("a\tb\nc", new[] {"a", "b", "c"})]
    [InlineData("a b\rc", new[] {"a b\rc"})]
    [InlineData("a\\", new[] {"a\\"})]
    [InlineData("gdb \\\n--args foo", new[] {"gdb", "--args", "foo"})]
    [InlineData("ab\\\ncd", new[] {"abcd"})]
    [InlineData("\"a\\\nb\"", new[] {"ab"})]
    [InlineData("'a\\\nb'", new[] {"a\\\nb"})]
    [InlineData("\\\n", new string[0])]
    [InlineData("'a b", new[] {"a b"})]
    [InlineData("\"a b", new[] {"a b"})]
    [InlineData("--foo \"", new[] {"--foo", ""})]
    [InlineData("/home/o'brien/app --flag", new[] {"/home/obrien/app --flag"})]
    [InlineData("'a\\", new[] {"a\\"})]
    [InlineData("\"a\\", new[] {"a\\"})]
    [InlineData("\"a\\\"", new[] {"a\""})]
    public void TestSplitArgumentsPosix(string? commandLine, string[] expected)
        => ProcessUtils.SplitArgumentsPosix(commandLine).Should().Equal(expected);

    [Theory]
    [InlineData("", new string[0])]
    [InlineData(" \t ", new string[0])]
    [InlineData("a\tb  c", new[] {"a", "b", "c"})]
    [InlineData("a\nb", new[] {"a\nb"})]
    [InlineData("\"a b\" \"\"", new[] {"a b", ""})]
    [InlineData("a\\b \\\\c", new[] {"a\\b", "\\\\c"})]
    [InlineData("a\\\"b", new[] {"a\"b"})]
    [InlineData("a\\\\\"b c\"", new[] {"a\\b c"})]
    [InlineData("a\\\\\\\"b", new[] {"a\\\"b"})]
    [InlineData("\"a\"\"b\"", new[] {"a\"b"})]
    [InlineData("a\"\"b", new[] {"ab"})]
    [InlineData("'a b'", new[] {"'a", "b'"})]
    [InlineData("\"a b", new[] {"a b"})]
    [InlineData("a\\", new[] {"a\\"})]
    public void TestSplitStartInfoArguments(string arguments, string[] expected)
    {
        ProcessUtils.SplitStartInfoArguments(arguments).Should().Equal(expected);
        if (WindowsUtils.IsWindows)
            ProcessUtils.SplitArguments(arguments).Should().Equal(expected, because: "CommandLineToArgv follows the same rules");
    }

    [Theory]
    [InlineData("executable", "my args", "executable my args")]
    [InlineData("my executable", "my args", "\"my executable\" my args")]
    public void TestToCommandLine(string executable, string args, string commandLine)
        => new ProcessStartInfo(executable, args).ToCommandLine().Should().Be(commandLine);

    [Theory]
    [InlineData("executable", "", "executable")]
    [InlineData("executable", "my args", "executable my args")]
    [InlineData("my executable", "\"my arg\" \"\"", "\"my executable\" \"my arg\" \"\"")]
    [InlineData("/home/o'brien/app", "it's", "\"/home/o'brien/app\" \"it's\"")]
    [InlineData("executable", "C:\\temp \"a\\\\b c\"", "executable \"C:\\\\temp\" \"a\\\\\\\\b c\"")]
    [InlineData("executable", "\"cost $5 `now`\"", "executable \"cost \\$5 \\`now\\`\"")]
    [InlineData("executable", "\"quote \\\" inside\"", "executable \"quote \\\" inside\"")]
    [InlineData("executable", "a;b a&b a|b a>b", "executable \"a;b\" \"a&b\" \"a|b\" \"a>b\"")]
    [InlineData("executable", "*.txt #x ~/x $(id)", "executable \"*.txt\" \"#x\" \"~/x\" \"\\$(id)\"")]
    [InlineData("/opt/a&b/app", "", "\"/opt/a&b/app\"")]
    [InlineData("executable", "\"a\u00A0b\"", "executable \"a\u00A0b\"")]
    [InlineData("executable", "\"a\u3000b\"", "executable \"a\u3000b\"")]
    [InlineData("/home/m\u00FCller/app", "\u00FCber", "/home/m\u00FCller/app \u00FCber")]
    [InlineData("/home/\u7530\u4E2D/app", "\U0001F600", "/home/\u7530\u4E2D/app \U0001F600")]
    [InlineData("/home/m\u00FCller/my app", "", "\"/home/m\u00FCller/my app\"")]
    [InlineData("executable", "--flag=a,b:c/d.e_f@g%h+i-j", "executable --flag=a,b:c/d.e_f@g%h+i-j")]
    [InlineData("a=b", "--flag", "\"a=b\" --flag")]
    [InlineData("/opt/a=b/app", "c=d", "\"/opt/a=b/app\" c=d")]
    public void TestToCommandLinePosix(string executable, string args, string commandLine)
        => ProcessUtils.ToCommandLinePosix(new(executable, args)).Should().Be(commandLine);

#if NET
    [Theory]
    [InlineData(new[] {"--flag", "a b"}, "app --flag \"a b\"")]
    [InlineData(new[] {""}, "app \"\"")]
    public void TestToCommandLineArgumentList(string[] args, string commandLine)
    {
        var startInfo = new ProcessStartInfo("app", args);
        startInfo.ToCommandLine().Should().Be(commandLine);
        ProcessUtils.ToCommandLinePosix(startInfo).Should().Be(commandLine);
    }
#endif

    [Fact]
    public void TestFromCommandLine()
    {
        var startInfo = ProcessUtils.FromCommandLine("executable my args");
        startInfo.FileName.Should().Be("executable");
        startInfo.Arguments.Should().Be("my args");

        startInfo = ProcessUtils.FromCommandLine("\"my executable\" my args");
        startInfo.FileName.Should().Be("my executable");
        startInfo.Arguments.Should().Be("my args");

        startInfo = ProcessUtils.FromCommandLine("\"my executable\"");
        startInfo.FileName.Should().Be("my executable");
        startInfo.Arguments.Should().Be("");

        startInfo = ProcessUtils.FromCommandLine("");
        startInfo.FileName.Should().Be("");
        startInfo.Arguments.Should().Be("");
    }

    [Theory]
    [InlineData("executable", "executable", "")]
    [InlineData("executable my args", "executable", "my args")]
    [InlineData("\"my executable\"", "my executable", "")]
    [InlineData("\"my executable\" my args", "my executable", "my args")]
    [InlineData("'my executable' 'my args'", "my executable", "\"my args\"")]
    [InlineData("my\\ executable arg", "my executable", "arg")]
    [InlineData("", "", "")]
    public void TestFromCommandLinePosix(string commandLine, string fileName, string arguments)
    {
        var startInfo = ProcessUtils.FromCommandLineParts(ProcessUtils.SplitArgumentsPosix(commandLine));
        startInfo.FileName.Should().Be(fileName);
        startInfo.Arguments.Should().Be(arguments);
    }

    [Fact]
    public void ElevationResolvesExecutable()
    {
        using var tempDir = new TemporaryDirectory("unit-tests");
        string target = Path.Combine(tempDir, "app");
        File.WriteAllText(target, "");
        ProcessUtils.Elevation.ResolveExecutable(target).Should().Be(target);

        string fromSearchPath = ProcessUtils.Elevation.ResolveExecutable(WindowsUtils.IsWindows ? "cmd.exe" : "sh");
        Path.IsPathRooted(fromSearchPath).Should().BeTrue();
        File.Exists(fromSearchPath).Should().BeTrue();

        Action missing = () => ProcessUtils.Elevation.ResolveExecutable("does-not-exist-anywhere");
        missing.Should().Throw<FileNotFoundException>();
    }

    [Fact]
    public void ElevationApplyThrowsIfTargetMissing()
    {
        var startInfo = new ProcessStartInfo("does-not-exist-anywhere");
        Action action = () => ProcessUtils.Elevation.Apply(startInfo, ProcessUtils.Elevation.Pkexec(ProcessUtils.Elevation.PkexecPath));
        action.Should().Throw<FileNotFoundException>();
        startInfo.FileName.Should().Be("does-not-exist-anywhere", because: "the start info should be left unchanged");
    }

    [Fact]
    public void ElevationApplyTwiceThrows()
    {
        using var tempDir = new TemporaryDirectory("unit-tests");
        string target = Path.Combine(tempDir, "app");
        File.WriteAllText(target, "");

        var startInfo = new ProcessStartInfo(target);
        ProcessUtils.Elevation.Apply(startInfo, ProcessUtils.Elevation.Pkexec(target));
        Action action = () => ProcessUtils.Elevation.Apply(startInfo, ProcessUtils.Elevation.Pkexec(target));
        action.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void ElevationIgnoresExitCodesOfUnappliedStartInfos()
    {
        var plain = new ProcessStartInfo("/usr/bin/pkexec", "/bin/true");
        ProcessUtils.Elevation.HandleExitCode(plain, ProcessUtils.Elevation.ExitCodeCanceled).Should().Be(ProcessUtils.Elevation.ExitCodeCanceled, because: "running pkexec directly is not elevation via AsAdmin()");
    }

#if NET
    /// <summary>
    /// Creates a shell script that stands in for an elevation helper.
    /// </summary>
    private static string CreateFakeHelper(string directory, string body)
    {
        string path = Path.Combine(directory, "helper");
        File.WriteAllText(path, $"#!/bin/sh\n{body}\n");
        FileUtils.SetExecutable(path, true);
        return path;
    }

    /// <summary>
    /// Creates a shell script that stands in for <c>pkexec</c>: changes to <c>/</c> (like root's home directory) unless passed <c>--keep-cwd</c>, then runs the target.
    /// </summary>
    private static string CreateFakePkexec(string directory)
        => CreateFakeHelper(directory, "if [ \"$1\" = --keep-cwd ]; then shift; else cd /; fi\nexec \"$@\"");

    /// <summary>
    /// Creates a start info for a shell script elevated via <paramref name="helper"/>.
    /// </summary>
    private static ProcessStartInfo Elevate(ProcessUtils.Elevation.Helper helper, string script, string? workingDirectory = null)
    {
        var startInfo = new ProcessStartInfo("/bin/sh", ["-c", script]) {WorkingDirectory = workingDirectory ?? ""};
        ProcessUtils.Elevation.Apply(startInfo, helper);
        return startInfo;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void PkexecRunPassesExitCode(int exitCode)
    {
        Assert.SkipUnless(UnixUtils.IsUnix, reason: "Needs a POSIX shell");

        using var tempDir = new TemporaryDirectory("unit-tests");
        var startInfo = Elevate(ProcessUtils.Elevation.Pkexec(CreateFakePkexec(tempDir)), $"exit {exitCode}");

        startInfo.Run().Should().Be(exitCode);
    }

    [Theory]
    [InlineData(ProcessUtils.Elevation.ExitCodeCanceled, typeof(OperationCanceledException))]
    [InlineData(ProcessUtils.Elevation.ExitCodeFailed, typeof(NotAdminException))]
    public void PkexecRunThrowsOnHelperExitCode(int exitCode, Type exceptionType)
    {
        Assert.SkipUnless(UnixUtils.IsUnix, reason: "Needs a POSIX shell");

        using var tempDir = new TemporaryDirectory("unit-tests");
        var startInfo = Elevate(ProcessUtils.Elevation.Pkexec(CreateFakeHelper(tempDir, $"exit {exitCode}")), "exit 0");

        Action action = () => startInfo.Run();
        action.Should().Throw<Exception>().Which.Should().BeOfType(exceptionType);
    }

    [Fact]
    public void PkexecRunsTargetDirectly()
    {
        Assert.SkipUnless(UnixUtils.IsUnix, reason: "Needs a POSIX shell");

        using var tempDir = new TemporaryDirectory("unit-tests");
        string helper = CreateFakePkexec(tempDir);
        var startInfo = Elevate(ProcessUtils.Elevation.Pkexec(helper), "echo out; echo err >&2; exit 4", workingDirectory: tempDir);

        startInfo.FileName.Should().Be(helper);
        startInfo.Arguments.Should().StartWith("--keep-cwd /bin/sh -c ", because: "the target should be passed to pkexec directly, so that its dialog names the target");

        var (exitCode, errorOutput) = startInfo.RunWithErrorOutput();
        exitCode.Should().Be(4);
        errorOutput.Trim().Should().Be("err");
    }

    [Fact]
    public void PkexecRunsInWorkingDirectory()
    {
        Assert.SkipUnless(UnixUtils.IsUnix, reason: "Needs a POSIX shell");

        using var tempDir = new TemporaryDirectory("unit-tests");
        var startInfo = Elevate(ProcessUtils.Elevation.Pkexec(CreateFakePkexec(tempDir)), "pwd >&2; exit 4", workingDirectory: tempDir);

        var (exitCode, errorOutput) = startInfo.RunWithErrorOutput();
        exitCode.Should().Be(4);
        errorOutput.Trim().Should().Be(Path.GetFullPath(tempDir));
    }

    [Fact]
    public void SudoRunsInWorkingDirectory()
    {
        Assert.SkipUnless(UnixUtils.IsUnix, reason: "Needs a POSIX shell");

        using var tempDir = new TemporaryDirectory("unit-tests");
        var startInfo = Elevate(ProcessUtils.Elevation.Sudo(CreateFakeHelper(tempDir, "exec \"$@\"")), "pwd >&2; exit 4", workingDirectory: tempDir);

        var (exitCode, errorOutput) = startInfo.RunWithErrorOutput();
        exitCode.Should().Be(4);
        errorOutput.Trim().Should().Be(Path.GetFullPath(tempDir));
    }

    [Fact]
    public void SudoRunPassesExitCodeAndErrorOutput()
    {
        Assert.SkipUnless(UnixUtils.IsUnix, reason: "Needs a POSIX shell");

        using var tempDir = new TemporaryDirectory("unit-tests");
        var startInfo = Elevate(ProcessUtils.Elevation.Sudo(CreateFakeHelper(tempDir, "exec \"$@\"")), "echo out; echo err >&2; exit 3");

        var (exitCode, errorOutput) = startInfo.RunWithErrorOutput();
        exitCode.Should().Be(3);
        errorOutput.Trim().Should().Be("err");
    }

    [Fact]
    public void SudoRunThrowsIfNotAuthorized()
    {
        Assert.SkipUnless(UnixUtils.IsUnix, reason: "Needs a POSIX shell");

        using var tempDir = new TemporaryDirectory("unit-tests");
        var startInfo = Elevate(ProcessUtils.Elevation.Sudo(CreateFakeHelper(tempDir, "exit 1")), "exit 0");

        Action action = () => startInfo.Run();
        action.Should().Throw<NotAdminException>();
    }

    /// <summary>
    /// Creates a shell script that stands in for <c>osascript</c> and runs the shell command passed to the AppleScript without elevation.
    /// </summary>
    private static string CreateFakeOsascript(string directory)
        => CreateFakeHelper(directory, "exec /bin/sh -c \"$7\"");

    [Fact]
    public void OsascriptRunPassesExitCodeAndDiscardsOutput()
    {
        Assert.SkipUnless(UnixUtils.IsUnix, reason: "Needs a POSIX shell");

        using var tempDir = new TemporaryDirectory("unit-tests");
        var startInfo = Elevate(ProcessUtils.Elevation.Osascript(CreateFakeOsascript(tempDir)), "echo out; echo err >&2; exit 3");

        var (exitCode, errorOutput) = startInfo.RunWithErrorOutput();
        exitCode.Should().Be(3);
        errorOutput.Should().BeEmpty();
    }

    [Theory]
    [InlineData("execution error: User canceled. (-128)", typeof(OperationCanceledException))]
    [InlineData("execution error: Something else. (-60005)", typeof(NotAdminException))]
    public void OsascriptRunThrowsOnError(string message, Type exceptionType)
    {
        Assert.SkipUnless(UnixUtils.IsUnix, reason: "Needs a POSIX shell");

        using var tempDir = new TemporaryDirectory("unit-tests");
        var startInfo = Elevate(ProcessUtils.Elevation.Osascript(CreateFakeHelper(tempDir, $"echo '{message}' >&2; exit 1")), "exit 0");

        Action action = () => startInfo.Run();
        action.Should().Throw<Exception>().Which.Should().BeOfType(exceptionType);
    }
#endif

    [Fact]
    public void RunWithErrorOutputCapturesErrorOutput()
    {
        var startInfo = WindowsUtils.IsWindows
            ? new ProcessStartInfo("cmd.exe", "/c \"echo out& echo err 1>&2& exit 3\"")
            : new ProcessStartInfo("/bin/sh", "-c \"echo out; echo err >&2; exit 3\"");

        var (exitCode, errorOutput) = startInfo.RunWithErrorOutput();
        exitCode.Should().Be(3);
        errorOutput.Trim().Should().Be("err");

        startInfo.RedirectStandardError.Should().BeFalse(because: "redirection settings should be restored");
    }

    [Fact]
    public void StartThrowsIfExecutableMissing()
    {
        using var tempDir = new TemporaryDirectory("unit-tests");

        foreach (string path in new[] {"does-not-exist-anywhere", Path.Combine(tempDir, "missing"), Path.Combine(tempDir, "missing-dir", "missing")})
        {
            Action action = () => new ProcessStartInfo(path) {UseShellExecute = false}.Start();
            action.Should().Throw<FileNotFoundException>().Which.FileName.Should().Be(path);
        }
    }

    [Fact]
    public void StartDoesNotReportMissingWorkingDirectoryAsMissingExecutable()
    {
        using var tempDir = new TemporaryDirectory("unit-tests");
        var startInfo = WindowsUtils.IsWindows
            ? new ProcessStartInfo("cmd.exe", "/c exit")
            : new ProcessStartInfo("/bin/sh", "-c exit");
        startInfo.UseShellExecute = false;
        startInfo.WorkingDirectory = Path.Combine(tempDir, "missing");

        Action action = () => startInfo.Start();
        action.Should().Throw<IOException>().Which.Should().NotBeOfType<FileNotFoundException>();
    }

#if NET
    [Fact]
    public void StartDoesNotReportMissingInterpreterAsMissingExecutable()
    {
        Assert.SkipUnless(UnixUtils.IsUnix, reason: "Only Unixoid systems support shebangs");

        using var tempDir = new TemporaryDirectory("unit-tests");
        string script = Path.Combine(tempDir, "script");
        File.WriteAllText(script, "#!/does/not/exist\n");
        FileUtils.SetExecutable(script, true);

        Action action = () => new ProcessStartInfo(script).Start();
        action.Should().Throw<IOException>().Which.Should().NotBeOfType<FileNotFoundException>();
    }
#endif

    [Fact]
    public async Task RunAsyncPassesExitCode()
    {
        var startInfo = WindowsUtils.IsWindows
            ? new ProcessStartInfo("cmd.exe", "/c \"exit 3\"") {UseShellExecute = false}
            : new ProcessStartInfo("/bin/sh", "-c \"exit 3\"");

        (await startInfo.RunAsync(TestContext.Current.CancellationToken)).Should().Be(3);
    }

    [Fact]
    public async Task WaitForExitCodeAsyncCanceled()
    {
        var startInfo = WindowsUtils.IsWindows
            ? new ProcessStartInfo("ping.exe", "-n 30 127.0.0.1") {UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true}
            : new ProcessStartInfo("/bin/sh", "-c \"sleep 30\"");
        using var process = startInfo.Start();
        try
        {
            using var cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            cancellationTokenSource.CancelAfter(TimeSpan.FromMilliseconds(200));

            Func<Task> action = () => process.WaitForExitCodeAsync(cancellationTokenSource.Token);
            await action.Should().ThrowAsync<OperationCanceledException>();
            process.HasExited.Should().BeFalse(because: "cancellation should only stop waiting");
        }
        finally
        {
            process.Kill();
        }
    }

    [Theory]
    [InlineData("/my dir/executable", "--flag \"/my dir/file\"")]
    [InlineData("/usr/bin/dotnet", "\"/my dir/app.dll\" arg")]
    [InlineData("/usr/bin/executable", "\"quote \\\" inside\"")]
    [InlineData("/home/o'brien/app", "--flag")]
    [InlineData("/usr/bin/echo", "it's two")]
    [InlineData("/usr/bin/grep", "--pattern=\\d+ file")]
    [InlineData("/usr/bin/echo", "C:\\temp\\x")]
    [InlineData("/usr/bin/echo", "\"a\\\\b c\"")]
    [InlineData("/usr/bin/echo", "\"cost \\$5 now\"")]
    [InlineData("/usr/bin/echo", "\"trailing slash\\\\\" \"\"")]
    [InlineData("/usr/bin/echo", "")]
    [InlineData("/opt/a&b/app", "\"a;b c\" *.txt")]
    [InlineData("/usr/bin/echo", "\"a b\"")]
    [InlineData("/usr/bin/echo", "\"a\\\nb\"")]
    [InlineData("/home/m\u00FCller/app", "\u00FCber \"a\u00A0b\"")]
    [InlineData("a=b", "c=d")]
    public void TestCommandLineRoundTrip(string fileName, string arguments)
    {
        var startInfo = new ProcessStartInfo(fileName, arguments);

        var posixResult = ProcessUtils.FromCommandLineParts(ProcessUtils.SplitArgumentsPosix(ProcessUtils.ToCommandLinePosix(startInfo)));
        posixResult.FileName.Should().Be(fileName);
        posixResult.Arguments.Should().Be(arguments);

        var platformResult = ProcessUtils.FromCommandLine(startInfo.ToCommandLine());
        platformResult.FileName.Should().Be(fileName);
        platformResult.Arguments.Should().Be(arguments);
    }
}
