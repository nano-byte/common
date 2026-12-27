// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Runtime.Versioning;
using System.Security;
using Microsoft.Win32;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace NanoByte.Common.Native;

/// <summary>
/// Provides utility and extension methods for <see cref="Registry"/> access.
/// </summary>
[SupportedOSPlatform("windows")]
[SuppressMessage("Interoperability", "CA1416:Validate platform compatibility", Justification = "CsWin32 annotates exact Windows builds")]
public static class RegistryUtils
{
    #region DWORD
    /// <summary>
    /// Reads a DWORD value from the registry.
    /// </summary>
    /// <param name="keyName">The full path of the key to read from.</param>
    /// <param name="valueName">The name of the value to read.</param>
    /// <param name="defaultValue">The default value to return if the key or value does not exist or is not accessible.</param>
    [Pure]
    public static int GetDword([Localizable(false)] string keyName, [Localizable(false)] string? valueName, int defaultValue = 0)
    {
        #region Sanity checks
        if (string.IsNullOrEmpty(keyName)) throw new ArgumentNullException(nameof(keyName));
        #endregion

        try
        {
            return ExceptionUtils.Retry<SecurityException, int>(() => Registry.GetValue(keyName, valueName, defaultValue) as int? ?? defaultValue);
        }
        #region Error handling
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            Log.Warn($"Failed to read registry DWORD value from {keyName}\\{valueName}", ex);
            return defaultValue;
        }
        #endregion
    }

    /// <summary>
    /// Sets a DWORD value in the registry.
    /// </summary>
    /// <param name="keyName">The full path of the key to write to.</param>
    /// <param name="valueName">The name of the value to write.</param>
    /// <param name="value">The value to write.</param>
    /// <exception cref="UnauthorizedAccessException">Write access to the key is not permitted.</exception>
    public static void SetDword([Localizable(false)] string keyName, [Localizable(false)] string? valueName, int value)
    {
        #region Sanity checks
        if (string.IsNullOrEmpty(keyName)) throw new ArgumentNullException(nameof(keyName));
        #endregion

        try
        {
            ExceptionUtils.Retry<SecurityException>(() => Registry.SetValue(keyName, valueName, value, RegistryValueKind.DWord));
        }
        #region Error handling
        catch (SecurityException ex)
        {
            // Wrap exception since only certain exception types are allowed
            throw new UnauthorizedAccessException(ex.Message, ex);
        }
        #endregion
    }
    #endregion

    #region String
    /// <summary>
    /// Reads a string value from the registry.
    /// </summary>
    /// <param name="keyName">The full path of the key to read from.</param>
    /// <param name="valueName">The name of the value to read.</param>
    /// <param name="defaultValue">The default value to return if the key or value does not exist or is not accessible.</param>
    [Pure]
    [return: NotNullIfNotNull("defaultValue")]
    public static string? GetString([Localizable(false)] string keyName, [Localizable(false)] string? valueName, [Localizable(false)] string? defaultValue = null)
    {
        #region Sanity checks
        if (string.IsNullOrEmpty(keyName)) throw new ArgumentNullException(nameof(keyName));
        #endregion

        try
        {
            return ExceptionUtils.Retry<SecurityException, string?>(() => Registry.GetValue(keyName, valueName, defaultValue) as string ?? defaultValue);
        }
        #region Error handling
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            Log.Warn($"Failed to read registry string value from {keyName}\\{valueName}", ex);
            return defaultValue;
        }
        #endregion
    }

    /// <summary>
    /// Sets a string value in the registry.
    /// </summary>
    /// <param name="keyName">The full path of the key to write to.</param>
    /// <param name="valueName">The name of the value to write.</param>
    /// <param name="value">The value to write.</param>
    /// <exception cref="UnauthorizedAccessException">Write access to the key is not permitted.</exception>
    public static void SetString([Localizable(false)] string keyName, [Localizable(false)] string? valueName, [Localizable(false)] string value)
    {
        #region Sanity checks
        if (string.IsNullOrEmpty(keyName)) throw new ArgumentNullException(nameof(keyName));
        #endregion

        try
        {
            ExceptionUtils.Retry<SecurityException>(() => Registry.SetValue(keyName, valueName, value, RegistryValueKind.String));
        }
        #region Error handling
        catch (SecurityException ex)
        {
            // Wrap exception since only certain exception types are allowed
            throw new UnauthorizedAccessException(ex.Message, ex);
        }
        #endregion
    }
    #endregion

    #region Software
    private const string HklmSoftwareKey = @"HKEY_LOCAL_MACHINE\SOFTWARE\";
    private const string HklmWowSoftwareKey = @"HKEY_LOCAL_MACHINE\SOFTWARE\Wow6432Node\";
    private const string HkcuSoftwareKey = @"HKEY_CURRENT_USER\SOFTWARE\";

    /// <summary>
    /// Reads a string value from one of the SOFTWARE keys in the registry.
    /// </summary>
    /// <param name="subkeyName">The path of the key relative to the SOFTWARE key.</param>
    /// <param name="valueName">The name of the value to read.</param>
    /// <param name="machineWide"><c>true</c> to read from HKLM/SOFTWARE (falling back to HKLM/SOFTWARE/Wow6432Node); <c>false</c> to read from HCKU/SOFTWARE.</param>
    [Pure]
    public static string? GetSoftwareString([Localizable(false)] string subkeyName, [Localizable(false)] string? valueName, bool machineWide)
    {
        #region Sanity checks
        if (string.IsNullOrEmpty(subkeyName)) throw new ArgumentNullException(nameof(subkeyName));
        #endregion

        return machineWide
            ? GetString(HklmSoftwareKey + subkeyName, valueName)
           ?? GetString(HklmWowSoftwareKey + subkeyName, valueName)
            : GetString(HkcuSoftwareKey + subkeyName, valueName);
    }

    /// <summary>
    /// Sets a string value in one or more of the SOFTWARE keys in the registry.
    /// </summary>
    /// <param name="subkeyName">The path of the key relative to the SOFTWARE key.</param>
    /// <param name="valueName">The name of the value to write.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="machineWide"><c>true</c> to write to HKLM/SOFTWARE (and HKLM/SOFTWARE/Wow6432Node if in a 64-bit process); <c>false</c> to write to HCKU/SOFTWARE.</param>
    /// <exception cref="UnauthorizedAccessException">Write access to the key is not permitted.</exception>
    public static void SetSoftwareString([Localizable(false)] string subkeyName, [Localizable(false)] string? valueName, [Localizable(false)] string value, bool machineWide = false)
    {
        #region Sanity checks
        if (string.IsNullOrEmpty(subkeyName)) throw new ArgumentNullException(nameof(subkeyName));
        #endregion

        if (machineWide)
        {
            SetString(HklmSoftwareKey + subkeyName, valueName, value);
            if (Environment.Is64BitProcess) SetString(HklmWowSoftwareKey + subkeyName, valueName, value);
        }
        else SetString(HkcuSoftwareKey + subkeyName, valueName, value);
    }

    /// <summary>
    /// Deletes a value from one of the SOFTWARE keys in the registry.
    /// </summary>
    /// <remarks>Does not throw an exception for missing or inaccessible keys or values.</remarks>
    /// <param name="subkeyName">The path of the key relative to the SOFTWARE key.</param>
    /// <param name="valueName">The name of the value to delete.</param>
    /// <param name="machineWide"><c>true</c> to delete from HKLM/SOFTWARE (and HKLM/SOFTWARE/Wow6432Node if in a 64-bit process); <c>false</c> to delete from HCKU/SOFTWARE.</param>
    public static void DeleteSoftwareValue([Localizable(false)] string subkeyName, [Localizable(false)] string valueName, bool machineWide)
    {
        #region Sanity checks
        if (string.IsNullOrEmpty(subkeyName)) throw new ArgumentNullException(nameof(subkeyName));
        if (string.IsNullOrEmpty(valueName)) throw new ArgumentNullException(nameof(valueName));
        #endregion

        if (machineWide)
        {
            DeleteValue(Registry.LocalMachine, $@"SOFTWARE\{subkeyName}", valueName);
            if (Environment.Is64BitProcess) DeleteValue(Registry.LocalMachine, $@"SOFTWARE\Wow6432Node\{subkeyName}", valueName);
        }
        else
            DeleteValue(Registry.CurrentUser, $@"SOFTWARE\{subkeyName}", valueName);
    }

    private static void DeleteValue(RegistryKey root, string subkeyName, string valueName)
    {
        try
        {
            using var subkey = root.TryOpenSubKey(subkeyName, writable: true);
            subkey?.DeleteValue(valueName, throwOnMissingValue: false);
        }
        #region Error handling
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            Log.Warn($"Failed to delete {root.Name}\\{subkeyName}\\{valueName}", ex);
        }
        #endregion
    }
    #endregion

    #region Enumeration
    /// <param name="root">The root key to look within.</param>
    extension(RegistryKey root)
    {
        /// <summary>
        /// Retrieves the names of all values within a specific subkey of a registry root.
        /// </summary>
        /// <param name="subkeyName">The path of the subkey below <paramref name="root"/>.</param>
        /// <returns>A list of value names; an empty array if the key does not exist or is not accessible.</returns>
        [Pure]
        public string[] GetValueNames([Localizable(false)] string subkeyName)
        {
            #region Sanity checks
            if (root == null) throw new ArgumentNullException(nameof(root));
            if (string.IsNullOrEmpty(subkeyName)) throw new ArgumentNullException(nameof(subkeyName));
            #endregion

            try
            {
                using var subkey = root.TryOpenSubKey(subkeyName);
                return subkey?.GetValueNames() ?? [];
            }
            #region Error handling
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                Log.Warn($"Failed to get registry value names from {root.Name}\\{subkeyName}", ex);
                return [];
            }
            #endregion
        }

        /// <summary>
        /// Retrieves the names of all subkeys within a specific subkey of a registry root.
        /// </summary>
        /// <param name="subkeyName">The path of the subkey below <paramref name="root"/>.</param>
        /// <returns>A list of key names; an empty array if the key does not exist or is not accessible.</returns>
        [Pure]
        public string[] GetSubKeyNames([Localizable(false)] string subkeyName)
        {
            #region Sanity checks
            if (root == null) throw new ArgumentNullException(nameof(root));
            if (string.IsNullOrEmpty(subkeyName)) throw new ArgumentNullException(nameof(subkeyName));
            #endregion

            try
            {
                using var subkey = root.TryOpenSubKey(subkeyName);
                return subkey?.GetSubKeyNames() ?? [];
            }
            #region Error handling
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                Log.Warn($"Failed to get registry sub key names from {root.Name}\\{subkeyName}", ex);
                return [];
            }
            #endregion
        }
    }
    #endregion

    #region Keys
    /// <param name="key">The key to open a subkey in.</param>
    extension(RegistryKey key)
    {
        /// <summary>
        /// Trys to open a registry key with retries and mapping <see cref="SecurityException"/>s to <see cref="UnauthorizedAccessException"/>s.
        /// </summary>
        /// <param name="subkeyName">The name of the subkey to open.</param>
        /// <param name="writable"><c>true</c> for write-access to the key.</param>
        /// <returns>The opened subkey; <c>null</c> if it does not exist.</returns>
        /// <exception cref="UnauthorizedAccessException">The requested access to the key is not permitted.</exception>
        [MustDisposeResource]
        public RegistryKey? TryOpenSubKey([Localizable(false)] string subkeyName, bool writable = false)
        {
            #region Sanity checks
            if (key == null) throw new ArgumentNullException(nameof(key));
            if (string.IsNullOrEmpty(subkeyName)) throw new ArgumentNullException(nameof(subkeyName));
            #endregion

            try
            {
                return ExceptionUtils.Retry<SecurityException, RegistryKey?>(() => key.OpenSubKey(subkeyName, writable));
            }
            #region Error handling
            catch (SecurityException ex)
            {
                // Wrap exception since only certain exception types are allowed
                throw new UnauthorizedAccessException(ex.Message, ex);
            }
            #endregion
        }

        /// <summary>
        /// Opens a registry key with retries and mapping <see cref="SecurityException"/>s to <see cref="UnauthorizedAccessException"/>s.
        /// </summary>
        /// <param name="subkeyName">The name of the subkey to open.</param>
        /// <param name="writable"><c>true</c> for write-access to the key.</param>
        /// <returns>The opened subkey.</returns>
        /// <exception cref="IOException">The key does not exist.</exception>
        /// <exception cref="UnauthorizedAccessException">The requested access to the key is not permitted.</exception>
        [MustDisposeResource]
        public RegistryKey OpenSubKeyChecked([Localizable(false)] string subkeyName, bool writable = false)
            => ExceptionUtils.Retry<IOException, RegistryKey?>(() => key.TryOpenSubKey(subkeyName, writable))
            ?? throw new IOException(string.Format(Resources.FailedToOpenRegistrySubkey, subkeyName, key));

        /// <summary>
        /// Creates a registry key with retries and mapping <see cref="SecurityException"/>s to <see cref="UnauthorizedAccessException"/>s.
        /// </summary>
        /// <param name="subkeyName">The name of the subkey to create.</param>
        /// <returns>The newly created subkey.</returns>
        /// <exception cref="IOException">Failed to create the key.</exception>
        /// <exception cref="UnauthorizedAccessException">Write access to the key is not permitted.</exception>
        [MustDisposeResource]
        public RegistryKey CreateSubKeyChecked([Localizable(false)] string subkeyName)
        {
            #region Sanity checks
            if (key == null) throw new ArgumentNullException(nameof(key));
            if (string.IsNullOrEmpty(subkeyName)) throw new ArgumentNullException(nameof(subkeyName));
            #endregion

            try
            {
                return ExceptionUtils.Retry<IOException, RegistryKey?>(() =>
                           ExceptionUtils.Retry<SecurityException, RegistryKey?>(() => key.CreateSubKey(subkeyName)))
                    ?? throw new IOException(string.Format(Resources.FailedToOpenRegistrySubkey, subkeyName, key));
            }
            #region Error handling
            catch (SecurityException ex)
            {
                // Wrap exception since only certain exception types are allowed
                throw new UnauthorizedAccessException(ex.Message, ex);
            }
            #endregion
        }

        /// <summary>
        /// Recursively deletes a registry key. Does not throw exceptions.
        /// </summary>
        /// <param name="subkeyName">The name of the subkey to delete.</param>
        /// <returns><c>true</c> if the key was deleted or didn't exist; <c>false</c> if the deletion failed.</returns>
        public bool TryDeleteSubKey([Localizable(false)] string subkeyName)
        {
            #region Sanity checks
            if (key == null) throw new ArgumentNullException(nameof(key));
            if (string.IsNullOrEmpty(subkeyName)) throw new ArgumentNullException(nameof(subkeyName));
            #endregion

            try
            {
                key.DeleteSubKeyTree(subkeyName, throwOnMissingSubKey: false);
                return true;
            }
            #region Error handling
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                Log.Warn($"Failed to delete {key.Name}\\{subkeyName}", ex);
                return false;
            }
            #endregion
        }

        /// <summary>
        /// Returns the last write time of the registry key.
        /// </summary>
        /// <exception cref="IOException">There was an IO problem reading the key.</exception>
        /// <exception cref="UnauthorizedAccessException">Read access to the key is not permitted.</exception>
        /// <exception cref="Win32Exception">Reading the key information failed.</exception>
        public DateTime GetLastWriteTime()
        {
            uint classLength = 0;
            var ret = PInvoke.RegQueryInfoKey(key.Handle, default, ref classLength, out _, out _, out _, out _, out _, out _, out _, out var lastWriteTime);
            if (ret != WIN32_ERROR.NO_ERROR) throw WindowsUtils.BuildException((int)ret);
            return DateTime.FromFileTime(((long)lastWriteTime.dwHighDateTime << 32) | (uint)lastWriteTime.dwLowDateTime);
        }
    }

    /// <summary>
    /// Opens a HKEY_LOCAL_MACHINE key in the registry for reading, first trying to find the 64-bit version of it, then falling back to the 32-bit version.
    /// </summary>
    /// <param name="subkeyName">The path to the key below HKEY_LOCAL_MACHINE.</param>
    /// <param name="x64">Indicates whether a 64-bit key was opened.</param>
    /// <returns>The opened registry key.</returns>
    /// <exception cref="IOException">The key does not exist.</exception>
    /// <exception cref="UnauthorizedAccessException">Read access to the key is not permitted.</exception>
    [MustDisposeResource]
    public static RegistryKey OpenHklmKey([Localizable(false)] string subkeyName, out bool x64)
    {
        #region Sanity checks
        if (string.IsNullOrEmpty(subkeyName)) throw new ArgumentNullException(nameof(subkeyName));
        #endregion

        if (Environment.Is64BitProcess)
        {
            if (Registry.LocalMachine.TryOpenSubKey(subkeyName) is {} result)
            {
                x64 = true;
                return result;
            }
            else
            {
                x64 = false;
                using var hklm32 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
                return hklm32.OpenSubKeyChecked(subkeyName);
            }
        }
        else
        {
            x64 = false;
            return Registry.LocalMachine.OpenSubKeyChecked(subkeyName);
        }
    }
    #endregion
}
