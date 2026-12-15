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

    private const string
        EnvVariableLongStylePattern = @"\${([^{}]+)}",
        EnvVariableShortStylePattern = @"\$([^{}\$\s\\/-]+)";
#if NET
    [GeneratedRegex(EnvVariableLongStylePattern)]
    private static partial Regex EnvVariableLongStyleRegex();
    [GeneratedRegex(EnvVariableShortStylePattern)]
    private static partial Regex EnvVariableShortStyleRegex();
#else
    private static readonly Regex
        _envVariableLongStyleRegex = new(EnvVariableLongStylePattern),
        _envVariableShortStyleRegex = new(EnvVariableShortStylePattern);
    private static Regex EnvVariableLongStyleRegex() => _envVariableLongStyleRegex;
    private static Regex EnvVariableShortStyleRegex() => _envVariableShortStyleRegex;
#endif

    /// <summary>
    /// Expands/substitutes any Unix-style environment variables in the string.
    /// </summary>
    /// <param name="value">The string containing variables to be expanded.</param>
    /// <param name="variables">The list of variables available for expansion.</param>
    /// <remarks>Supports default values for unset variables (<c>${VAR-default}</c>) and for unset or empty variables (<c>${VAR:-default}</c>).</remarks>
    public static string ExpandVariables(string value, IDictionary<string, string?> variables)
    {
        if (value == null) throw new ArgumentNullException(nameof(value));
        if (variables == null) throw new ArgumentNullException(nameof(variables));

        string intermediate = EnvVariableLongStyleRegex().Replace(value, x =>
        {
            if (x.Index >= 1 && value[x.Index - 1] == '$') // Treat $$ as escaping
                return "{" + x.Groups[1].Value + "}";

            var parts = x.Groups[1].Value.Split([":-"], StringSplitOptions.None);
            if (variables.TryGetValue(parts[0], out string? ret) && !string.IsNullOrEmpty(ret))
                return ret;
            else if (parts.Length > 1)
                return StringUtils.Join(":-", parts.Skip(1));
            else
            {
                parts = x.Groups[1].Value.Split('-');
                if (variables.TryGetValue(parts[0], out ret) && ret != null)
                    return ret;
                else if (parts.Length > 1)
                    return StringUtils.Join("-", parts.Skip(1));
                else
                {
                    Log.Info($"Variable '{parts[0]}' not set. Defaulting to empty string.");
                    return "";
                }
            }
        });

        return EnvVariableShortStyleRegex().Replace(intermediate, x =>
        {
            if (x.Index >= 1 && value[x.Index - 1] == '$') // Treat $$ as escaping
                return x.Groups[1].Value;

            string key = x.Groups[1].Value;
            if (variables.TryGetValue(key, out string? ret) && ret != null)
                return ret;
            else
            {
                Log.Info($"Variable '{key}' not set. Defaulting to empty string.");
                return "";
            }
        });
    }

    /// <summary>
    /// Expands/substitutes any Unix-style environment variables in the string.
    /// </summary>
    /// <param name="value">The string containing variables to be expanded.</param>
    /// <param name="variables">The list of variables available for expansion.</param>
    /// <remarks>Supports default values for unset variables (<c>${VAR-default}</c>) and for unset or empty variables (<c>${VAR:-default}</c>).</remarks>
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
