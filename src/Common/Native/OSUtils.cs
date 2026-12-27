// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Collections.Specialized;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using Windows.Win32;
using Windows.Win32.System.Power;

#if NET
using NanoByte.Common.Info;
using NanoByte.Common.Native.DBus;
using Tmds.DBus.Protocol;
#endif

namespace NanoByte.Common.Native;

/// <summary>
/// Provides helper methods related to operating system functionality across multiple platforms.
/// </summary>
public static partial class OSUtils
{
    /// <summary>
    /// Indicates whether the current user is an administrator on Windows or root on Unix.
    /// </summary>
    public static bool IsAdmin
#if NET
        => Environment.IsPrivilegedProcess;
#else
        => WindowsUtils.IsAdministrator;
#endif

    /// <summary>
    /// Indicates whether the operating system can prompt the user to elevate a process to administrator/root.
    /// </summary>
    /// <param name="gui"><c>true</c> if the calling process is a graphical interface.</param>
    /// <seealso cref="ProcessUtils.AsAdmin"/>
    /// <remarks>Does not take into account whether the current process already has admin rights.</remarks>
    public static bool CanElevate(bool gui = false)
        => WindowsUtils.IsWindows
            ? WindowsUtils.HasUac
            : ProcessUtils.Elevation.Find(gui) != null;

    private const string EnvVariablePattern = @"\$(\$?)(?:{([^{}]+)}|([^{}\$\s\\/-]+))";
#if NET
    [GeneratedRegex(EnvVariablePattern)]
    private static partial Regex EnvVariableRegex();
#else
    private static readonly Regex _envVariableRegex = new(EnvVariablePattern);
    private static Regex EnvVariableRegex() => _envVariableRegex;
#endif

    /// <summary>
    /// Expands/substitutes any Unix-style environment variables in the string.
    /// </summary>
    /// <param name="value">The string containing variables to be expanded.</param>
    /// <param name="variables">The list of variables available for expansion.</param>
    /// <remarks>
    /// <para>Supports default values for unset variables (<c>${VAR-default}</c>) and for unset or empty variables (<c>${VAR:-default}</c>). Default values may contain short-style variables (<c>$VAR</c>).</para>
    /// <para>Use <c>$$</c> to escape variables. The values of variables are inserted as is, without expanding any variables they contain.</para>
    /// </remarks>
    public static string ExpandVariables(string value, IDictionary<string, string?> variables)
    {
        if (value == null) throw new ArgumentNullException(nameof(value));
        if (variables == null) throw new ArgumentNullException(nameof(variables));

        return EnvVariableRegex().Replace(value, match =>
        {
            if (match.Groups[1].Length != 0) return match.Value.Substring(1); // Treat $$ as escaping

            string expression = match.Groups[2].Value + match.Groups[3].Value;
            if (expression.IndexOf(":-", StringComparison.Ordinal) is var colonDash and >= 0)
                return Get(expression.Substring(0, colonDash)).EmptyAsNull() ?? ExpandVariables(expression.Substring(colonDash + 2), variables);
            if (expression.IndexOf('-') is var dash and >= 0)
                return Get(expression.Substring(0, dash)) ?? ExpandVariables(expression.Substring(dash + 1), variables);
            if (Get(expression) is {} result) return result;

            Log.Info($"Variable '{expression}' not set. Defaulting to empty string.");
            return "";
        });

        string? Get(string name) => variables.TryGetValue(name, out string? result) ? result : null;
    }

    /// <summary>
    /// Expands/substitutes any Unix-style environment variables in the string.
    /// </summary>
    /// <param name="value">The string containing variables to be expanded.</param>
    /// <param name="variables">The list of variables available for expansion.</param>
    /// <remarks>
    /// <para>Supports default values for unset variables (<c>${VAR-default}</c>) and for unset or empty variables (<c>${VAR:-default}</c>). Default values may contain short-style variables (<c>$VAR</c>).</para>
    /// <para>Use <c>$$</c> to escape variables. The values of variables are inserted as is, without expanding any variables they contain.</para>
    /// </remarks>
    public static string ExpandVariables(string value, StringDictionary variables)
    {
        if (value == null) throw new ArgumentNullException(nameof(value));
        if (variables == null) throw new ArgumentNullException(nameof(variables));

        var dictionary = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (string key in variables.Keys)
            dictionary[key] = variables[key]!;

        return ExpandVariables(value, dictionary);
    }

    /// <summary>
    /// Asks the operating system not to enter idle mode.
    /// Useful to avoid standby or hibernation during a long-running task.
    /// </summary>
    /// <param name="reason">Why the system should not enter idle mode.</param>
    /// <returns>Call <see cref="IDisposable.Dispose"/> to restore the original state.</returns>
    [MustDisposeResource]
    public static IDisposable? PreventIdle(string reason)
    {
        try
        {
            if (WindowsUtils.IsWindowsNT) return KeepAwakeWindows(EXECUTION_STATE.ES_SYSTEM_REQUIRED);

#if NET
            if (UnixUtils.IsLinux)
            {
                var login = new Manager(DBusConnection.System, "org.freedesktop.login1", "/org/freedesktop/login1");
                return login.InhibitAsync("idle", AppInfo.Current.Name ?? "App", reason, "block").Result;
            }
#endif
        }
        #region Error handling
        catch (Exception ex)
        {
            Log.Debug("Problem keeping system awake", ex);
        }
        #endregion

        return null;
    }

    /// <summary>
    /// Asks the operating system not to turn off the display.
    /// </summary>
    /// <param name="reason">Why the display should not be turned off.</param>
    /// <returns>Call <see cref="IDisposable.Dispose"/> to restore the original state.</returns>
    [MustDisposeResource]
    public static IDisposable? PreventDisplayOff(string reason)
    {
        try
        {
            if (WindowsUtils.IsWindowsNT) return KeepAwakeWindows(EXECUTION_STATE.ES_DISPLAY_REQUIRED);

#if NET
            if (UnixUtils.IsLinux)
            {
                var screenSaver = new ScreenSaver(DBusConnection.Session, "org.freedesktop.ScreenSaver", "/org/freedesktop/ScreenSaver");
                uint cookie = screenSaver.InhibitAsync(AppInfo.Current.Name ?? "App", reason).Result;
                return new Disposable(() => screenSaver.UnInhibitAsync(cookie));
            }
#endif
        }
        #region Error handling
        catch (Exception ex)
        {
            Log.Debug("Problem keeping display awake", ex);
        }
        #endregion

        return null;
    }

    [SupportedOSPlatform("windows")]
    [SuppressMessage("Interoperability", "CA1416:Validate platform compatibility", Justification = "CsWin32 annotates exact Windows builds")]
    [MustDisposeResource]
    private static IDisposable? KeepAwakeWindows(EXECUTION_STATE state)
    {
        var previous = PInvoke.SetThreadExecutionState(EXECUTION_STATE.ES_CONTINUOUS | state);
        return previous != 0 ? new Disposable(() => PInvoke.SetThreadExecutionState(previous)) : null;
    }

}
