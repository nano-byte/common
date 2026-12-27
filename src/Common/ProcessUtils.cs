// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Collections;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;
using Windows.Win32.Foundation;
using NanoByte.Common.Native;
using NanoByte.Common.Storage;
using NanoByte.Common.Streams;

namespace NanoByte.Common;

/// <summary>
/// Provides methods for launching child processes.
/// </summary>
public static partial class ProcessUtils
{
    extension(ProcessStartInfo startInfo)
    {
        /// <summary>
        /// Starts a new <see cref="Process"/> and runs it in parallel with this one. Handles and wraps <see cref="Win32Exception"/>s.
        /// </summary>
        /// <returns>The newly launched process.</returns>
        /// <exception cref="IOException">There was a problem launching the executable.</exception>
        /// <exception cref="FileNotFoundException">The executable file could not be found.</exception>
        /// <exception cref="NotAdminException">The target process requires elevation but the UAC prompt could not be displayed because <see cref="ProcessStartInfo.UseShellExecute"/> is <c>false</c>.</exception>
        /// <exception cref="OperationCanceledException">The user was asked for intervention by the OS (e.g. a UAC prompt) and the user canceled.</exception>
        public Process Start()
        {
            #region Sanity checks
            if (startInfo == null) throw new ArgumentNullException(nameof(startInfo));
            #endregion

            Log.Debug($"Launching process: {startInfo.ToCommandLine()}");
            try
            {
                return Process.Start(startInfo) ?? throw new IOException(string.Format(Resources.FailedToStart, startInfo.FileName));
            }
            catch (Win32Exception ex)
            {
                throw ex.NativeErrorCode switch
                {
                    (int)WIN32_ERROR.ERROR_CANCELLED => new OperationCanceledException(),
                    (int)WIN32_ERROR.ERROR_ELEVATION_REQUIRED => new NotAdminException(string.Format(Resources.LaunchNeedsAdmin, startInfo.FileName)),
                    _ when IsExecutableMissing(startInfo, ex.NativeErrorCode) => new FileNotFoundException(ex.Message, startInfo.FileName, ex),
                    _ => new IOException(ex.Message, ex)
                };
            }
        }

        /// <summary>
        /// Starts a new <see cref="Process"/> and waits for it to complete. Handles and wraps <see cref="Win32Exception"/>s.
        /// </summary>
        /// <returns>The exit code of the process.</returns>
        /// <exception cref="IOException">There was a problem launching the executable.</exception>
        /// <exception cref="FileNotFoundException">The executable file could not be found.</exception>
        /// <exception cref="NotAdminException">The target process requires elevation but the UAC prompt could not be displayed because <see cref="ProcessStartInfo.UseShellExecute"/> is <c>false</c>, or the user is not authorized to elevate.</exception>
        /// <exception cref="OperationCanceledException">The user was asked for intervention by the OS (e.g. a UAC prompt) and the user canceled.</exception>
        /// <remarks>If <see cref="AsAdmin"/> was applied on Linux or macOS, this method translates the exit codes 126 and 127 of the elevation helper (<c>pkexec</c>, <c>sudo</c> or <c>osascript</c>) into exceptions.</remarks>
        public int Run()
        {
            #region Sanity checks
            if (startInfo == null) throw new ArgumentNullException(nameof(startInfo));
            #endregion

            return Elevation.HandleExitCode(startInfo, startInfo.Start().WaitForExitCode());
        }

        /// <summary>
        /// Starts a new <see cref="Process"/> and waits asynchronously for it to complete. Handles and wraps <see cref="Win32Exception"/>s.
        /// </summary>
        /// <param name="cancellationToken">Used to stop waiting for the process. Does not terminate the process.</param>
        /// <returns>The exit code of the process.</returns>
        /// <exception cref="IOException">There was a problem launching the executable.</exception>
        /// <exception cref="FileNotFoundException">The executable file could not be found.</exception>
        /// <exception cref="NotAdminException">The target process requires elevation but the UAC prompt could not be displayed because <see cref="ProcessStartInfo.UseShellExecute"/> is <c>false</c>, or the user is not authorized to elevate.</exception>
        /// <exception cref="OperationCanceledException">The user was asked for intervention by the OS (e.g. a UAC prompt) and the user canceled, or <paramref name="cancellationToken"/> was signaled.</exception>
        /// <remarks>If <see cref="AsAdmin"/> was applied on Linux or macOS, this method translates the exit codes 126 and 127 of the elevation helper (<c>pkexec</c>, <c>sudo</c> or <c>osascript</c>) into exceptions.</remarks>
        public async Task<int> RunAsync(CancellationToken cancellationToken = default)
        {
            #region Sanity checks
            if (startInfo == null) throw new ArgumentNullException(nameof(startInfo));
            #endregion

            using var process = startInfo.Start();
            return Elevation.HandleExitCode(startInfo, await process.WaitForExitCodeAsync(cancellationToken).ConfigureAwait(false));
        }

        /// <summary>
        /// Starts a new <see cref="Process"/>, waits for it to complete and captures its error output. Handles and wraps <see cref="Win32Exception"/>s.
        /// </summary>
        /// <returns>The exit code of the process and its error output (stderr). The error output is empty if <see cref="ProcessStartInfo.Verb"/> is set (e.g., by <see cref="AsAdmin"/> on Windows), since this prevents capturing output.</returns>
        /// <exception cref="IOException">There was a problem launching the executable.</exception>
        /// <exception cref="FileNotFoundException">The executable file could not be found.</exception>
        /// <exception cref="NotAdminException">The target process requires elevation, or the user is not authorized to elevate.</exception>
        /// <exception cref="OperationCanceledException">The user was asked for intervention by the OS (e.g. an authorization prompt) and the user canceled.</exception>
        public (int ExitCode, string ErrorOutput) RunWithErrorOutput()
        {
            #region Sanity checks
            if (startInfo == null) throw new ArgumentNullException(nameof(startInfo));
            #endregion

            if (!string.IsNullOrEmpty(startInfo.Verb)) return (startInfo.Run(), "");

            bool useShellExecute = startInfo.UseShellExecute, redirectStandardError = startInfo.RedirectStandardError;
            startInfo.UseShellExecute = false;
            startInfo.RedirectStandardError = true;
            try
            {
                using var process = startInfo.Start();
                var outputConsumer = startInfo.RedirectStandardOutput ? new StreamConsumer(process.StandardOutput) : null; // Drain output redirected by the caller to avoid deadlocks
                string errorOutput = process.StandardError.ReadToEnd();
                outputConsumer?.WaitForEnd();
                return (Elevation.HandleExitCode(startInfo, process.WaitForExitCode()), errorOutput);
            }
            finally
            {
                startInfo.UseShellExecute = useShellExecute;
                startInfo.RedirectStandardError = redirectStandardError;
            }
        }

        /// <summary>
        /// Modifies a <see cref="ProcessStartInfo"/> to request elevation to Administrator/root.
        /// </summary>
        /// <param name="gui"><c>true</c> if the calling process is a graphical interface.</param>
        /// <exception cref="PlatformNotSupportedException">The current process does not already have admin rights and the operating system does not support elevation for <paramref name="gui"/> or it is disabled. Check <see cref="OSUtils.CanElevate"/> first.</exception>
        /// <exception cref="FileNotFoundException">On Linux and macOS: The executable could not be found.</exception>
        /// <exception cref="ArgumentException">On Linux and macOS: This method was already called for the start info.</exception>
        /// <remarks>
        /// <para>Leaves the start info unchanged if the current process already has admin rights, since the target inherits them.</para>
        /// <para>On Linux and macOS, the elevation helper reports cancellation via the exit code 126 and failed authorization via 127. <c>Run()</c> reports these as <see cref="OperationCanceledException"/> and <see cref="NotAdminException"/>, like on Windows, but thereby also misreports a target process that exits with these codes itself. <c>Start()</c> does not translate them.</para>
        /// </remarks>
        public ProcessStartInfo AsAdmin(bool gui = false)
        {
            #region Sanity checks
            if (startInfo == null) throw new ArgumentNullException(nameof(startInfo));
            #endregion

            if (OSUtils.IsAdmin) return startInfo;

            if (WindowsUtils.IsWindows)
            {
                if (!WindowsUtils.HasUac) throw new PlatformNotSupportedException("The current operating system does not support UAC or it is disabled.");

                startInfo.Verb = "runas";
                startInfo.UseShellExecute = true;
                return startInfo;
            }

            Elevation.Apply(startInfo, Elevation.Find(gui) ?? throw new PlatformNotSupportedException(gui
                ? "The current operating system does not support elevation via a dialog."
                : "Elevation needs sudo and a terminal on standard input."));
            return startInfo;
        }

        /// <summary>
        /// Converts a start info into a command-line with proper escaping for the current platform, which <see cref="FromCommandLine"/> can convert back.
        /// </summary>
        [Pure]
        public string ToCommandLine()
        {
            #region Sanity checks
            if (startInfo == null) throw new ArgumentNullException(nameof(startInfo));
            #endregion

            if (!WindowsUtils.IsWindows) return ToCommandLinePosix(startInfo);

            string arguments = startInfo.Arguments;
#if NET
            if (startInfo.ArgumentList.Count != 0) arguments = startInfo.ArgumentList.JoinEscapeArguments();
#endif
            return $"{startInfo.FileName.EscapeArgument()} {arguments}";
        }

        /// <summary>
        /// Deconstructs a <see cref="ProcessStartInfo"/> like a tuple.
        /// </summary>
        [Pure]
        public void Deconstruct(out string fileName, out string arguments)
        {
            fileName = startInfo.FileName;
            arguments = startInfo.Arguments;
        }
    }

    /// <summary>
    /// Determines whether starting a process failed because the executable itself, rather than something else it needs, is missing.
    /// </summary>
    private static bool IsExecutableMissing(ProcessStartInfo startInfo, int errorCode)
    {
        // ERROR_FILE_NOT_FOUND on Windows and ENOENT on Unix have the same value
        if (errorCode != (int)WIN32_ERROR.ERROR_FILE_NOT_FOUND
         && !(WindowsUtils.IsWindows && errorCode == (int)WIN32_ERROR.ERROR_PATH_NOT_FOUND)) return false;

        // Unix reports a missing working directory with the same error code
        if (!string.IsNullOrEmpty(startInfo.WorkingDirectory) && !Directory.Exists(startInfo.WorkingDirectory)) return false;

        // Unix reports a missing script interpreter with the same error code
        return WindowsUtils.IsWindows || !File.Exists(startInfo.FileName);
    }

    /// <summary>
    /// Starts a new <see cref="Process"/> and runs it in parallel with this one. Handles and wraps <see cref="Win32Exception"/>s.
    /// </summary>
    /// <param name="fileName">The path of the file to open or executable to launch.</param>
    /// <param name="arguments">The command-line arguments to pass to the executable.</param>
    /// <returns>The newly launched process.</returns>
    /// <exception cref="IOException">There was a problem launching the executable.</exception>
    /// <exception cref="FileNotFoundException">The executable file could not be found.</exception>
    /// <exception cref="NotAdminException">The target process requires elevation but the UAC prompt could not be displayed because <see cref="ProcessStartInfo.UseShellExecute"/> is <c>false</c>.</exception>
    /// <exception cref="OperationCanceledException">The user was asked for intervention by the OS (e.g. a UAC prompt) and the user canceled.</exception>
    public static Process Start(string fileName, IEnumerable<string> arguments)
        => new ProcessStartInfo(fileName, arguments.JoinEscapeArguments()).Start();

    /// <summary>
    /// Starts a new <see cref="Process"/> and runs it in parallel with this one. Handles and wraps <see cref="Win32Exception"/>s.
    /// </summary>
    /// <param name="fileName">The path of the file to open or executable to launch.</param>
    /// <param name="arguments">The command-line arguments to pass to the executable.</param>
    /// <returns>The newly launched process.</returns>
    /// <exception cref="IOException">There was a problem launching the executable.</exception>
    /// <exception cref="FileNotFoundException">The executable file could not be found.</exception>
    /// <exception cref="NotAdminException">The target process requires elevation but the UAC prompt could not be displayed because <see cref="ProcessStartInfo.UseShellExecute"/> is <c>false</c>.</exception>
    /// <exception cref="OperationCanceledException">The user was asked for intervention by the OS (e.g. a UAC prompt) and the user canceled.</exception>
    public static Process Start(string fileName, params string[] arguments)
        => Start(fileName, arguments.AsEnumerable());

    extension(Process process)
    {
        /// <summary>
        /// Waits for a running <see cref="Process"/> to complete.
        /// </summary>
        /// <returns>The exit code of the process.</returns>
        public int WaitForExitCode()
        {
            #region Sanity checks
            if (process == null) throw new ArgumentNullException(nameof(process));
            #endregion

            process.WaitForExit();
            Log.Debug($"Process {process.Id} finished with exit code {process.ExitCode}: {process.StartInfo.ToCommandLine()}");
            return process.ExitCode;
        }

        /// <summary>
        /// Waits for a running <see cref="Process"/> to complete with an exit code of zero.
        /// </summary>
        /// <exception cref="ExitCodeException">The process exited with a non-zero <see cref="Process.ExitCode"/>.</exception>
        public void WaitForSuccess()
        {
            if (process.WaitForExitCode() != 0)
                throw new ExitCodeException(process);
        }

        /// <summary>
        /// Waits asynchronously for a running <see cref="Process"/> to complete.
        /// </summary>
        /// <param name="cancellationToken">Used to stop waiting for the process. Does not terminate the process.</param>
        /// <returns>The exit code of the process.</returns>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was signaled.</exception>
        /// <remarks>If the output of the process is redirected and read asynchronously, this also waits for it to be read completely.</remarks>
        public async Task<int> WaitForExitCodeAsync(CancellationToken cancellationToken = default)
        {
            #region Sanity checks
            if (process == null) throw new ArgumentNullException(nameof(process));
            #endregion

#if NET
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
#else
            var completion = new TaskCompletionSource<bool>();
            void OnExited(object? sender, EventArgs e) => completion.TrySetResult(true);

            process.EnableRaisingEvents = true;
            process.Exited += OnExited;
            try
            {
                if (process.HasExited) completion.TrySetResult(true); // Process may have exited before the event handler was registered
                using (cancellationToken.Register(() => completion.TrySetCanceled()))
                    await completion.Task.ConfigureAwait(false);
            }
            finally
            {
                process.Exited -= OnExited;
            }

            process.WaitForExit(); // Returns immediately, but makes sure asynchronously read output has been read completely
#endif

            Log.Debug($"Process {process.Id} finished with exit code {process.ExitCode}: {process.StartInfo.ToCommandLine()}");
            return process.ExitCode;
        }
    }

    /// <summary>
    /// Creates a <see cref="ProcessStartInfo"/> for launching an assembly located in <see cref="Locations.InstallBase"/>.
    /// </summary>
    /// <param name="name">The name of the assembly to launch (without the file extension).</param>
    /// <param name="arguments">The command-line arguments to pass to the assembly.</param>
    /// <exception cref="FileNotFoundException">The specified assembly or the <c>dotnet</c> host needed to launch it could not be found.</exception>
    [Pure]
    public static ProcessStartInfo Assembly(string name, IEnumerable<string> arguments)
    {
        #region Sanity checks
        if (name == null) throw new ArgumentNullException(nameof(name));
        if (arguments == null) throw new ArgumentNullException(nameof(arguments));
        #endregion

#if NET
        string basePath = Paths.Combine(Locations.InstallBase, name);
        string dllPath = $"{basePath}.dll";
        string nativePath = WindowsUtils.IsWindows ? $"{basePath}.exe" : basePath;

        bool nativeExists = File.Exists(nativePath);
        bool nativeRunnable = WindowsUtils.IsWindows ? nativeExists : FileUtils.IsExecutable(nativePath);

        string? processPath = Environment.ProcessPath;
        string? hostPath = string.Equals(Path.GetFileName(processPath), DotNetHostFileName, WindowsUtils.IsWindows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
            ? processPath
            : null;

        string executablePath;
        if (File.Exists(dllPath) && (hostPath != null || !nativeRunnable))
        {
            executablePath = hostPath ?? FindDotNetHost();
            arguments = [dllPath, ..arguments];
        }
        else if (nativeExists) executablePath = nativePath;
        else throw new FileNotFoundException(string.Format(Resources.UnableToLocateAssembly, name), basePath);
#else
        string executablePath = Paths.Combine(Locations.InstallBase, $"{name}.exe");
        if (!File.Exists(executablePath)) throw new FileNotFoundException(string.Format(Resources.UnableToLocateAssembly, name), executablePath);

        if (!WindowsUtils.IsWindows)
        {
            arguments = [executablePath, ..arguments];
            executablePath = Process.GetCurrentProcess().MainModule?.FileName ?? "";
            if (!executablePath.EndsWith("mono")) executablePath = "mono";
        }
#endif

        return new ProcessStartInfo(executablePath, arguments.JoinEscapeArguments()) {UseShellExecute = false};
    }

#if NET

    private static string DotNetHostFileName => WindowsUtils.IsWindows ? "dotnet.exe" : "dotnet";

    private static string FindDotNetHost()
    {
        if (Environment.GetEnvironmentVariable("DOTNET_ROOT") is {Length: > 0} root)
        {
            string path = Paths.Combine(root, DotNetHostFileName);
            if (File.Exists(path)) return path;
        }

        return Locations.GetInstalledFilePath(DotNetHostFileName);
    }
#endif


    /// <summary>
    /// Creates a <see cref="ProcessStartInfo"/> for launching an assembly located in <see cref="Locations.InstallBase"/>.
    /// </summary>
    /// <param name="name">The name of the assembly to launch (without the file extension).</param>
    /// <param name="arguments">The command-line arguments to pass to the assembly.</param>
    /// <exception cref="FileNotFoundException">The specified assembly or the <c>dotnet</c> host needed to launch it could not be found.</exception>
    [Pure]
    public static ProcessStartInfo Assembly(string name, params string[] arguments)
        => Assembly(name, arguments.AsEnumerable());

    /// <summary>
    /// Workaround for environment variable problems, like variable names that differ only in casing when running on Windows.
    /// </summary>
    /// <remarks>Call this before any access to <see cref="ProcessStartInfo.EnvironmentVariables"/> to avoid <see cref="ArgumentException"/>s.</remarks>
    public static void SanitizeEnvironmentVariables()
    {
        if (!WindowsUtils.IsWindows) return;

        var groups = new Dictionary<string, List<DictionaryEntry>>(StringComparer.OrdinalIgnoreCase);
        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            string key = (string)entry.Key;
            if (groups.TryGetValue(key, out var list))
                list.Add(entry);
            else
                groups[key] = [entry];
        }

        foreach (var (_, entries) in groups)
        {
            if (entries.Count <= 1)
                continue;

            var canonical = entries.OrderBy(x => (string)x.Key, StringComparer.Ordinal).First();

            foreach (var entry in entries)
                Environment.SetEnvironmentVariable((string)entry.Key, null);
            Environment.SetEnvironmentVariable((string)canonical.Key, canonical.Value as string);
        }
    }

    /// <summary>
    /// Combines multiple strings into one for use as a command-line argument using <see cref="EscapeArgument"/>.
    /// </summary>
    /// <param name="parts">The strings to be combined.</param>
    [Pure]
    public static string JoinEscapeArguments(this IEnumerable<string> parts)
    {
        #region Sanity checks
        if (parts == null) throw new ArgumentNullException(nameof(parts));
        #endregion

        return StringUtils.Join(" ", parts.Select(EscapeArgument));
    }

    /// <summary>
    /// Escapes a string for use as a command-line argument, making sure it is encapsulated within <c>"</c> if it contains whitespace characters.
    /// </summary>
    [Pure]
    public static string EscapeArgument(this string value)
    {
        #region Sanity checks
        if (value == null) throw new ArgumentNullException(nameof(value));
        #endregion

        if (value.Length == 0) return "\"\"";

        // Add leading quotation mark if there are whitespaces
        bool containsWhitespace = value.ContainsWhitespace();
        StringBuilder result = containsWhitespace ? new("\"", value.Length + 2) : new(value.Length);

        // Split by quotation marks
        string[] parts = value.Split('"');
        for (int i = 0; i < parts.Length; i++)
        {
            // Count backslashes preceding the quotation mark
            int backslashCount = parts[i].Length - parts[i].TrimEnd('\\').Length;

            result.Append(parts[i]);
            if (i < parts.Length - 1)
            { // Not last part
                for (int j = 0; j < backslashCount; j++) result.Append('\\'); // Double number of backslashes
                result.Append("\\\""); // Escaped quotation mark
            }
            else if (containsWhitespace)
            { // Last part if there are whitespaces
                for (int j = 0; j < backslashCount; j++) result.Append('\\'); // Double number of backslashes
                result.Append('"'); // Non-escaped quotation mark
            }
        }

        return result.ToString();
    }

    /// <summary>
    /// Splits a string of arguments, without a leading program name, into individual arguments using the rules of the current platform.
    /// </summary>
    /// <param name="arguments">The arguments to be split.</param>
    /// <returns>An array of individual arguments.</returns>
    /// <remarks>
    /// On Windows this follows the rules of <c>CommandLineToArgvW</c>.
    /// On other platforms this follows POSIX shell quoting rules, without performing any expansions, so <c>\</c> and <c>'</c> have a special meaning there.
    /// </remarks>
    [Pure]
    public static string[] SplitArguments(string? arguments)
        => WindowsUtils.IsWindows
            ? WindowsUtils.SplitArgs($"_ {arguments}").Skip(1).ToArray() // Placeholder, because the first token follows different rules as a program name
            : SplitArgumentsPosix(arguments);

    /// <summary>
    /// Splits a command-line into individual arguments using POSIX shell quoting rules. Does not perform any expansions. An unclosed quotation mark ends with the string, like on Windows.
    /// </summary>
    [Pure]
    internal static string[] SplitArgumentsPosix(string? commandLine)
    {
        if (string.IsNullOrEmpty(commandLine)) return [];

        var args = new List<string>();
        var current = new StringBuilder();
        bool inArg = false;
        char? quote = null;

        for (int i = 0; i < commandLine.Length; i++)
        {
            char c = commandLine[i];
            if (quote == '\'')
            {
                if (c == '\'') quote = null;
                else current.Append(c);
            }
            else if (c == '\\' && i + 1 < commandLine.Length)
            {
                char next = commandLine[++i];
                if (next == '\n') continue; // Line continuation
                if (quote == '"' && next is not ('"' or '\\' or '$' or '`')) current.Append(c);
                current.Append(next);
                inArg = true;
            }
            else if (c == '"' && quote == '"') quote = null;
            else if (c is '"' or '\'' && quote == null)
            {
                quote = c;
                inArg = true;
            }
            else if (c is ' ' or '\t' or '\n' && quote == null)
            {
                if (inArg) args.Add(current.ToString());
                current.Clear();
                inArg = false;
            }
            else
            {
                current.Append(c);
                inArg = true;
            }
        }

        if (inArg) args.Add(current.ToString());
        return args.ToArray();
    }

    /// <summary>
    /// Splits <see cref="ProcessStartInfo.Arguments"/> into individual arguments the same way .NET does when starting a process on Unix-like systems.
    /// </summary>
    [Pure]
    internal static string[] SplitStartInfoArguments(string arguments)
    {
        var args = new List<string>();
        var current = new StringBuilder();
        bool inArg = false, inQuotes = false;

        for (int i = 0; i < arguments.Length; i++)
        {
            char c = arguments[i];
            if (c == '\\')
            {
                int backslashCount = 1;
                while (i + 1 < arguments.Length && arguments[i + 1] == '\\')
                {
                    backslashCount++;
                    i++;
                }

                bool beforeQuote = i + 1 < arguments.Length && arguments[i + 1] == '"';
                current.Append('\\', beforeQuote ? backslashCount / 2 : backslashCount);
                if (beforeQuote && backslashCount % 2 != 0)
                {
                    current.Append('"');
                    i++;
                }
                inArg = true;
            }
            else if (c == '"')
            {
                if (inQuotes && i + 1 < arguments.Length && arguments[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else inQuotes = !inQuotes;
                inArg = true;
            }
            else if (c is ' ' or '\t' && !inQuotes)
            {
                if (inArg) args.Add(current.ToString());
                current.Clear();
                inArg = false;
            }
            else
            {
                current.Append(c);
                inArg = true;
            }
        }

        if (inArg) args.Add(current.ToString());
        return args.ToArray();
    }

    /// <summary>
    /// Combines multiple strings into one for use as a command-line in a POSIX shell using <see cref="EscapeArgumentPosix"/>.
    /// </summary>
    /// <param name="parts">The strings to be combined. The first one is the command to run.</param>
    [Pure]
    public static string JoinEscapeArgumentsPosix(this IEnumerable<string> parts)
        => StringUtils.Join(" ", parts.Select((part, index) => index == 0 && part.Contains('=') ? QuotePosix(part) : part.EscapeArgumentPosix()));

    /// <summary>
    /// Escapes a string for use as an argument on a POSIX shell command-line, making sure it is encapsulated within <c>"</c> unless it consists solely of characters without a special meaning.
    /// </summary>
    /// <remarks>The result is a single shell word, which can be concatenated with other words without whitespace in between. Not suitable for the first word of a command-line, see <see cref="JoinEscapeArgumentsPosix"/>.</remarks>
    [Pure]
    public static string EscapeArgumentPosix(this string value)
        => value.Length != 0 && value.All(IsShellSafe)
            ? value
            : QuotePosix(value);

    /// <summary>
    /// Encapsulates a string within <c>"</c> for use on a POSIX shell command-line.
    /// </summary>
    [Pure]
    private static string QuotePosix(string value)
    {
        var result = new StringBuilder("\"", value.Length + 2);
        foreach (char c in value)
        {
            if (c is '"' or '\\' or '$' or '`') result.Append('\\');
            result.Append(c);
        }
        return result.Append('"').ToString();
    }

    /// <summary>
    /// Determines whether a character has no special meaning for a POSIX shell, regardless of its position within a word.
    /// </summary>
    [Pure]
    private static bool IsShellSafe(char c)
        => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '@' or '%' or '+' or '=' or ':' or ',' or '.' or '/' or '-'
        || (c > '\x7F' && !char.IsWhiteSpace(c));

    /// <summary>
    /// Converts a start info into a command-line using POSIX shell quoting rules.
    /// </summary>
    [Pure]
    internal static string ToCommandLinePosix(ProcessStartInfo startInfo)
        => Elevation.GetArguments(startInfo).Prepend(startInfo.FileName).JoinEscapeArgumentsPosix();

    /// <summary>
    /// Converts a command-line into a start info using the rules of the current platform.
    /// </summary>
    [Pure]
    public static ProcessStartInfo FromCommandLine(string commandLine)
    {
        #region Sanity checks
        if (commandLine == null) throw new ArgumentNullException(nameof(commandLine));
        #endregion

        return FromCommandLineParts(WindowsUtils.IsWindows
            ? WindowsUtils.SplitArgs(commandLine)
            : SplitArgumentsPosix(commandLine));
    }

    /// <summary>
    /// Converts a command-line that has been split into individual parts into a start info.
    /// </summary>
    [Pure]
    internal static ProcessStartInfo FromCommandLineParts(string[] parts)
        => new(parts.FirstOrDefault() ?? "", parts.Skip(1).JoinEscapeArguments()) {UseShellExecute = false};
}
