// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Diagnostics;
using System.Runtime.CompilerServices;
using NanoByte.Common.Native;
using NanoByte.Common.Storage;

namespace NanoByte.Common;

partial class ProcessUtils
{
    /// <summary>
    /// Runs programs with root privileges via a helper program that prompts the user. Used on Linux and macOS, while Windows uses UAC instead.
    /// </summary>
    /// <remarks>
    /// Command-line programs use <c>sudo</c>, which prompts on the terminal. Graphical programs use <c>osascript</c> on macOS and <c>pkexec</c> on Linux, which show a dialog.
    /// </remarks>
    internal static class Elevation
    {
        /// <summary>The exit code of the helper if the user dismissed the authorization prompt.</summary>
        internal const int ExitCodeCanceled = 126;

        /// <summary>The exit code of the helper if the user is not authorized or no authorization could be obtained.</summary>
        internal const int ExitCodeFailed = 127;

        /// <summary>
        /// Builds the command that runs a target with root privileges via a helper program.
        /// </summary>
        /// <param name="target">The absolute path of the executable to run.</param>
        /// <param name="arguments">The arguments to pass to the executable.</param>
        /// <param name="workingDirectory">The absolute path of the directory to run the executable in.</param>
        internal delegate (string FileName, string[] Arguments) Helper(string target, string[] arguments, string workingDirectory);

        private static readonly Lazy<Helper?>
            _cli = new(FindCliHelper),
            _gui = new(FindGuiHelper);

        /// <summary>
        /// Gets the elevation helper to use on the current platform.
        /// </summary>
        /// <param name="gui"><c>true</c> if the calling process is a graphical interface, which needs a dialog rather than a prompt on the terminal.</param>
        /// <returns>The helper; <c>null</c> if there is none (including on Windows, which uses UAC instead).</returns>
        public static Helper? Find(bool gui) => (gui ? _gui : _cli).Value;

        /// <summary>
        /// Uses <c>sudo</c> if standard input is a terminal, which it needs for prompting for the password.
        /// </summary>
        private static Helper? FindCliHelper()
            => UnixUtils.IsUnix && !Console.IsInputRedirected && File.Exists(SudoPath)
                ? Sudo(SudoPath)
                : null;

        /// <summary>
        /// Uses <c>osascript</c> on macOS and <c>pkexec</c> on Linux, which show a dialog.
        /// </summary>
        private static Helper? FindGuiHelper()
        {
            if (!UnixUtils.IsUnix) return null;

            if (UnixUtils.IsMacOSX)
                return File.Exists(OsascriptPath) ? Osascript(OsascriptPath) : null;
            else
                return File.Exists(PkexecPath) ? Pkexec(PkexecPath) : null;
        }

        /// <summary>The start infos modified by <see cref="Apply"/>, mapped to the paths of their original targets.</summary>
        private static readonly ConditionalWeakTable<ProcessStartInfo, string> _applied = new();

        /// <summary>
        /// Modifies <paramref name="startInfo"/> to run its original target via <paramref name="helper"/>.
        /// </summary>
        /// <exception cref="FileNotFoundException">The target executable could not be found.</exception>
        public static void Apply(ProcessStartInfo startInfo, Helper helper)
        {
            string target = ResolveExecutable(startInfo.FileName);
            _applied.Add(startInfo, target); // Throws if already applied, rather than running the helper via itself
            var (fileName, arguments) = helper(target, GetArguments(startInfo), GetWorkingDirectory(startInfo));

            startInfo.FileName = fileName;
#if NET
            startInfo.ArgumentList.Clear();
#endif
            startInfo.Arguments = arguments.JoinEscapeArguments();
            startInfo.UseShellExecute = false;
        }

        /// <summary>
        /// Translates the exit codes the helper uses to report problems into exceptions if <see cref="Apply"/> was called for <paramref name="startInfo"/>.
        /// </summary>
        /// <returns><paramref name="exitCode"/>, if it does not indicate a problem with the helper.</returns>
        /// <exception cref="OperationCanceledException">The user canceled the authorization prompt.</exception>
        /// <exception cref="NotAdminException">The user is not authorized to elevate.</exception>
        public static int HandleExitCode(ProcessStartInfo startInfo, int exitCode)
            => _applied.TryGetValue(startInfo, out string? target)
                ? exitCode switch
                {
                    ExitCodeCanceled => throw new OperationCanceledException(),
                    ExitCodeFailed => throw new NotAdminException(string.Format(Resources.LaunchNeedsAdmin, target)),
                    _ => exitCode
                }
                : exitCode;

        /// <summary>
        /// Gets the individual arguments of a <see cref="ProcessStartInfo"/>.
        /// </summary>
        internal static string[] GetArguments(ProcessStartInfo startInfo)
        {
#if NET
            if (startInfo.ArgumentList.Count != 0) return startInfo.ArgumentList.ToArray();
#endif
            return SplitStartInfoArguments(startInfo.Arguments);
        }

        /// <summary>
        /// Gets the absolute path of the directory a <see cref="ProcessStartInfo"/> would run in.
        /// </summary>
        private static string GetWorkingDirectory(ProcessStartInfo startInfo)
            => string.IsNullOrEmpty(startInfo.WorkingDirectory)
                ? Directory.GetCurrentDirectory()
                : Path.GetFullPath(startInfo.WorkingDirectory);

        /// <summary>
        /// Builds a POSIX shell command that replaces itself with the target.
        /// </summary>
        /// <param name="fileName">The absolute path of the executable to run.</param>
        /// <param name="arguments">The arguments to pass to the executable.</param>
        /// <param name="workingDirectory">The absolute path of the directory to change to first; <c>null</c> to keep the working directory the command is run in.</param>
        internal static string GetShellCommand(string fileName, string[] arguments, string? workingDirectory = null)
        {
            string command = $"exec {arguments.Prepend(fileName).JoinEscapeArgumentsPosix()}";
            return workingDirectory == null
                ? command
                : $"cd {workingDirectory.EscapeArgumentPosix()} || exit 1; {command}";
        }

        /// <summary>
        /// Resolves the absolute path of an executable using the current working directory and search path, since the elevated process has different ones.
        /// </summary>
        /// <exception cref="FileNotFoundException">The executable could not be found.</exception>
        internal static string ResolveExecutable(string fileName)
        {
            if (Path.IsPathRooted(fileName) || fileName.Contains('/'))
            {
                string path = Path.GetFullPath(fileName);
                if (File.Exists(path)) return path;
            }
            else
            {
                // Like a shell, skip files in the search path that are not executable
                // Resolve relative entries in the search path against the current working directory, since the elevated process changes to a different one
                if (Locations.GetSearchPath()
                             .Select(dir => Path.GetFullPath(Path.Combine(dir, fileName)))
                             .FirstOrDefault(IsRunnable) is {} path)
                    return path;
            }

            throw new FileNotFoundException(string.Format(Resources.FileNotFound, fileName), fileName);
        }

        /// <summary>
        /// Determines whether a file exists and, on Unix, is marked as executable.
        /// </summary>
        private static bool IsRunnable(string path)
#if NET
            => UnixUtils.IsUnix ? FileUtils.IsExecutable(path) : File.Exists(path);
#else
            => File.Exists(path);
#endif

        /// <summary>The path of the <c>pkexec</c> executable. Hard-coded rather than looked up in the search path, so that a file planted there cannot show a fake authorization dialog.</summary>
        internal const string PkexecPath = "/usr/bin/pkexec";

        /// <summary>
        /// Uses polkit's <c>pkexec</c>, which shows the desktop environment's authorization dialog.
        /// </summary>
        /// <param name="executablePath">The path of the <c>pkexec</c> executable.</param>
        /// <remarks>
        /// Runs the target directly rather than via a shell, so that the dialog names the target.
        /// Passes <c>--keep-cwd</c> (needs polkit 121 or newer), so that the target runs in the working directory <c>pkexec</c> itself is started in, instead of root's home directory.
        /// This is the working directory of the <see cref="ProcessStartInfo"/>, which <see cref="Apply"/> leaves unchanged.
        /// </remarks>
        internal static Helper Pkexec(string executablePath)
            => (target, arguments, _) => (executablePath, ["--keep-cwd", target, ..arguments]);

        /// <summary>The path of the <c>sudo</c> executable. Hard-coded rather than looked up in the search path, so that a file planted there cannot capture the password.</summary>
        internal const string SudoPath = "/usr/bin/sudo";

        /// <summary>
        /// The wrapper script for <see cref="Sudo"/>. <c>$0</c> is the path of <c>sudo</c>, <c>$1</c> the shell command to run with root privileges.
        /// </summary>
        internal static readonly string SudoScript = string.Join("\n",
            $"m=$(mktemp -d) || exit {ExitCodeFailed}",
            "\"$0\" /bin/sh -c 'rmdir \"$0\" && eval \"$1\"' \"$m\" \"$1\"",
            "r=$?",
            $"if [ -d \"$m\" ]; then rmdir \"$m\"; exit {ExitCodeFailed}; fi",
            "exit $r");

        /// <summary>
        /// Uses <c>sudo</c>, which prompts for the password on the terminal and keeps standard input and live output working.
        /// </summary>
        /// <param name="executablePath">The path of the <c>sudo</c> executable.</param>
        /// <remarks>
        /// Does not change the working directory itself, since <c>sudo</c> keeps the one it is started in.
        /// This is the working directory of the <see cref="ProcessStartInfo"/>, which <see cref="Apply"/> leaves unchanged.
        /// Changing to it again by path could fail where root cannot access it, such as on FUSE or root-squashed NFS mounts.
        /// </remarks>
        internal static Helper Sudo(string executablePath)
            => ShellWrapper(SudoScript, executablePath, changeDirectory: false);

        /// <summary>The default path of the <c>osascript</c> executable.</summary>
        internal const string OsascriptPath = "/usr/bin/osascript";

        /// <summary>
        /// The wrapper script for <see cref="Osascript"/>. <c>$0</c> is the path of <c>osascript</c>, <c>$1</c> the shell command to run with administrator privileges.
        /// The command is passed to AppleScript via <c>argv</c> rather than embedded in the script to avoid AppleScript string escaping.
        /// <c>osascript</c> only reports whether the command failed, so the command echoes its exit code instead and its output is discarded.
        /// On success only the trailing digits of the captured output are used as the exit code, since <c>osascript</c> may print warnings to stderr before it.
        /// AppleScript reports cancellation with the error number -128.
        /// </summary>
        internal static readonly string OsascriptScript = string.Join("\n",
            "if r=$(\"$0\" -e 'on run argv' -e 'return do shell script (item 1 of argv) with administrator privileges' -e 'end run' \"( $1 ) >/dev/null 2>&1; echo \\$?\" 2>&1); then",
            "  c=${r##*[!0-9]}",
            $"  exit \"${{c:-{ExitCodeFailed}}}\"",
            "fi",
            "echo \"$r\" >&2",
            $"case $r in *'(-128)'*) exit {ExitCodeCanceled};; esac",
            $"exit {ExitCodeFailed}");

        /// <summary>
        /// Uses AppleScript's <c>do shell script … with administrator privileges</c>, which shows the macOS authorization dialog.
        /// </summary>
        /// <param name="executablePath">The path of the <c>osascript</c> executable.</param>
        /// <remarks>Changes the working directory explicitly, since <c>do shell script</c> always starts in <c>/</c>.</remarks>
        internal static Helper Osascript(string executablePath)
            => ShellWrapper(OsascriptScript, executablePath, changeDirectory: true);

        /// <summary>
        /// Runs a wrapper script via <c>/bin/sh</c>, passing it the path of the elevation helper as <c>$0</c> and the shell command to run with root privileges as <c>$1</c>.
        /// </summary>
        /// <param name="script">The wrapper script.</param>
        /// <param name="executablePath">The path of the elevation helper executable.</param>
        /// <param name="changeDirectory"><c>true</c> if the shell command needs to change to the working directory itself, because the helper does not keep it.</param>
        private static Helper ShellWrapper(string script, string executablePath, bool changeDirectory)
            => (target, arguments, workingDirectory) => ("/bin/sh", ["-c", script, executablePath, GetShellCommand(target, arguments, changeDirectory ? workingDirectory : null)]);
    }
}
