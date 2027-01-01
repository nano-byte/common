// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;
using NanoByte.Common.Storage;
using WdkPInvoke = Windows.Wdk.PInvoke;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;
using Windows.Win32.System.IO;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;
using static System.Environment;
using static System.Environment.SpecialFolder;
using static System.IO.Path;
using Resources = NanoByte.Common.Properties.Resources;

namespace NanoByte.Common.Native;

/// <summary>
/// Provides helper methods and API calls specific to the Windows platform.
/// </summary>
[SupportedOSPlatform("windows")]
[SuppressMessage("Interoperability", "CA1416:Validate platform compatibility", Justification = "CsWin32 annotates exact Windows builds, versions are checked at runtime with IsWindows*")]
public static class WindowsUtils
{
    #region Win32 Error Codes
    /// <summary>
    /// Builds a suitable <see cref="Exception"/> for a given <see cref="Win32Exception.NativeErrorCode"/>.
    /// </summary>
    internal static Exception BuildException(int error)
    {
        var ex = new Win32Exception(error);
        return error switch
        {
            (int)WIN32_ERROR.ERROR_ALREADY_EXISTS or (int)WIN32_ERROR.ERROR_WRITE_FAULT => new IOException(ex.Message, ex),
            (int)WIN32_ERROR.ERROR_FILE_NOT_FOUND => new FileNotFoundException(ex.Message, ex),
            (int)WIN32_ERROR.ERROR_PATH_NOT_FOUND => new DirectoryNotFoundException(ex.Message, ex),
            (int)WIN32_ERROR.ERROR_ACCESS_DENIED => new UnauthorizedAccessException(ex.Message, ex),
            (int)WIN32_ERROR.ERROR_ELEVATION_REQUIRED or (int)WIN32_ERROR.ERROR_PRIVILEGE_NOT_HELD => new NotAdminException(ex.Message, ex),
            (int)WIN32_ERROR.ERROR_SEM_TIMEOUT => new TimeoutException(),
            (int)WIN32_ERROR.ERROR_CANCELLED => new OperationCanceledException(),
            _ => ex
        };
    }
    #endregion

    #region OS
    /// <summary>
    /// <c>true</c> if the current operating system is Windows (9x- or NT-based); <c>false</c> otherwise.
    /// </summary>
    [SupportedOSPlatformGuard("windows")]
    public static bool IsWindows
#if NET
        => OperatingSystem.IsWindows();
#else
        => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
#endif

    /// <summary>
    /// <c>true</c> if the current operating system is a modern Windows version (NT-based); <c>false</c> otherwise.
    /// </summary>
    [SupportedOSPlatformGuard("windows")]
    public static bool IsWindowsNT
        => IsWindows;

    [SupportedOSPlatformGuard("windows")]
    private static bool IsWindowsNTVersion(Version version)
#if NET
        => OperatingSystem.IsWindowsVersionAtLeast(version.Major, version.Minor, version.Build, version.Revision);
#else
        => IsWindowsNT && OSVersion.Version >= version;
#endif

    /// <summary>
    /// <c>true</c> if the current operating system is Windows XP or newer; <c>false</c> otherwise.
    /// </summary>
    [SupportedOSPlatformGuard("windows5.1")]
    public static bool IsWindowsXP => IsWindows && IsWindowsNTVersion(new(5, 1));

    /// <summary>
    /// <c>true</c> if the current operating system is Windows Vista or newer; <c>false</c> otherwise.
    /// </summary>
    [SupportedOSPlatformGuard("windows6.0")]
    public static bool IsWindowsVista => IsWindows && IsWindowsNTVersion(new(6, 0));

    /// <summary>
    /// <c>true</c> if the current operating system is Windows 7 or newer; <c>false</c> otherwise.
    /// </summary>
    [SupportedOSPlatformGuard("windows6.1")]
    public static bool IsWindows7 => IsWindows && IsWindowsNTVersion(new(6, 1));

    /// <summary>
    /// <c>true</c> if the current operating system is Windows 8 or newer; <c>false</c> otherwise.
    /// </summary>
    [SupportedOSPlatformGuard("windows6.2")]
    public static bool IsWindows8 => IsWindows && IsWindowsNTVersion(new(6, 2));

    /// <summary>
    /// <c>true</c> if the current operating system is Windows 10 or newer; <c>false</c> otherwise.
    /// </summary>
    [SupportedOSPlatformGuard("windows10.0")]
    public static bool IsWindows10 => IsWindows && IsWindowsNTVersion(new(10, 0));

    /// <summary>
    /// <c>true</c> if the current operating system is Windows 10 Anniversary Update (Redstone 1) or newer; <c>false</c> otherwise.
    /// </summary>
    [SupportedOSPlatformGuard("windows10.0.14393")]
    public static bool IsWindows10Redstone => IsWindows && IsWindowsNTVersion(new(10, 0, 14393));

    /// <summary>
    /// <c>true</c> if the current operating system is Windows 10, Version 2004 or newer; <c>false</c> otherwise.
    /// </summary>
    [SupportedOSPlatformGuard("windows10.0.19041")]
    public static bool IsWindows102004 => IsWindows && IsWindowsNTVersion(new(10, 0, 19041));

    /// <summary>
    /// <c>true</c> if the current operating system is Windows 11 or newer; <c>false</c> otherwise.
    /// </summary>
    [SupportedOSPlatformGuard("windows10.0.22000")]
    public static bool IsWindows11 => IsWindows && IsWindowsNTVersion(new(10, 0, 22000));

    /// <summary>
    /// <c>true</c> if the current operating system supports UAC and it is enabled; <c>false</c> otherwise.
    /// </summary>
    [SupportedOSPlatformGuard("windows6.0")]
    public static bool HasUac => IsWindowsVista && RegistryUtils.GetDword(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA", defaultValue: 1) == 1;

    /// <summary>
    /// Indicates whether the current user is an administrator. Always returns <c>true</c> on non-Windows NT systems.
    /// </summary>
    public static bool IsAdministrator
    {
        get
        {
            if (!IsWindowsNT) return true;
            try
            {
                return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Indicates whether the current process is running in a GUI session (rather than, e.g., as a service or in an SSH session).
    /// </summary>
    public static bool IsGuiSession { get; } = DetectGuiSession();

    private static bool DetectGuiSession()
    {
        try
        {
            return new WindowsPrincipal(WindowsIdentity.GetCurrent())
               .IsInRole(new SecurityIdentifier(WellKnownSidType.InteractiveSid, null));
        }
        catch
        {
            return true;
        }
    }

    /// <summary>
    /// Indicates whether the current process is running in Wine rather than on actual Windows.
    /// </summary>
    public static bool IsWine { get; } = DetectWine();

    private static unsafe bool DetectWine()
    {
        if (!IsWindows) return false;
        try
        {
            HMODULE ntdll;
            fixed (char* moduleName = "ntdll.dll")
                ntdll = PInvoke.GetModuleHandle(new PCWSTR(moduleName));
            if (ntdll.IsNull) return false;

            fixed (byte* procName = "wine_get_version\0"u8)
                return !PInvoke.GetProcAddress(ntdll, new PCSTR(procName)).IsNull;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Determines the path of the executable the current process was launched from.
    /// </summary>
    public static unsafe string CurrentProcessPath
    {
        get
        {
            for (uint size = 260; ; size *= 2)
            {
                fixed (char* buffer = new char[size])
                {
                    uint length = PInvoke.GetModuleFileName(default, buffer, size);
                    if (length < size) return new string(buffer, 0, (int)length);
                }
            }
        }
    }
    #endregion

    #region .NET Framework
    /// <summary>The directory version number for .NET Framework 2.0. This release includes the C# 2.0 compiler and the CLR 2.0 runtime.</summary>
    public const string NetFx20 = "v2.0.50727";

    /// <summary>The directory version number for .NET Framework 3.0.</summary>
    public const string NetFx30 = "v3.0";

    /// <summary>The directory version number for .NET Framework 3.5. This release includes the C# 3.0 compiler.</summary>
    public const string NetFx35 = "v3.5";

    /// <summary>The directory version number for .NET Framework 4.x.  This release includes a C# 4.0+ compiler and the CLR 4.0 runtime.</summary>
    public const string NetFx40 = "v4.0.30319";

    /// <summary>
    /// Returns the .NET Framework root directory for a specific version of the .NET Framework. Does not verify the directory actually exists!
    /// </summary>
    /// <param name="version">The full .NET version number including the leading "v". Use predefined constants when possible.</param>
    /// <returns>The path to the .NET Framework root directory.</returns>
    /// <remarks>Returns 64-bit directories if on 64-bit Windows is <c>true</c>.</remarks>
    public static string GetNetFxDirectory(string version)
    {
        #region Sanity checks
        if (string.IsNullOrEmpty(version)) throw new ArgumentNullException(nameof(version));
        #endregion

        string microsoftDotNetDir = Combine(
            GetEnvironmentVariable("windir") ?? @"C:\Windows",
            "Microsoft.NET");
        string framework32Dir = Combine(microsoftDotNetDir, "Framework");
        string framework64Dir = Combine(microsoftDotNetDir, "Framework64");
        return Combine(
            Directory.Exists(framework64Dir) ? framework64Dir : framework32Dir,
            version);
    }
    #endregion

    #region Command-line
    /// <summary>
    /// Tries to split a command-line into individual arguments.
    /// </summary>
    /// <param name="commandLine">The command-line to be split.</param>
    /// <returns>
    /// An array of individual arguments.
    /// Will return the entire command-line as one argument when not running on Windows or if splitting failed for some other reason.
    /// </returns>
    public static unsafe string[] SplitArgs(string? commandLine)
    {
        if (string.IsNullOrEmpty(commandLine)) return [];
        if (!IsWindows) return [commandLine];

        var splitArgsPtr = PInvoke.CommandLineToArgv(commandLine, out int numberOfArgs);
        if (splitArgsPtr == null) return [commandLine];

        try
        {
            // Copy result to managed array
            var splitArgs = new string[numberOfArgs];
            for (int i = 0; i < numberOfArgs; i++)
                splitArgs[i] = splitArgsPtr[i].ToString();
            return splitArgs;
        }
        finally
        {
            PInvoke.LocalFree((HLOCAL)splitArgsPtr);
        }
    }

    /// <summary>
    /// Tries to attach to a command-line console owned by the parent process.
    /// </summary>
    /// <returns><c>true</c> if the console was successfully attached; <c>false</c> if the parent process did not own a console.</returns>
    public static bool AttachConsole() => IsWindowsNT && PInvoke.AttachConsole(PInvoke.ATTACH_PARENT_PROCESS);
    #endregion

    #region Performance counter
    private static long _performanceFrequency;

    /// <summary>
    /// A time index in seconds that continuously increases.
    /// </summary>
    /// <remarks>Depending on the operating system this may be the time of the system clock or the time since the system booted.</remarks>
    public static double AbsoluteTime
    {
        get
        {
            if (IsWindowsNT)
            {
                if (_performanceFrequency == 0)
                    PInvoke.QueryPerformanceFrequency(out _performanceFrequency);

                PInvoke.QueryPerformanceCounter(out long time);
                return time / (double)_performanceFrequency;
            }
            else return TickCount / 1000f;
        }
    }
    #endregion

    #region File system
    /// <summary>
    /// Gets the path to the specified system folder.
    /// Uses well-known environment variables and hard-coded paths as fallbacks when necessary.
    /// </summary>
    /// <exception cref="IOException">The folder could not be resolved to a path.</exception>
    public static string GetFolderPath(SpecialFolder folder)
    {
        try
        {
            if (Environment.GetFolderPath(folder, SpecialFolderOption.DoNotVerify).EmptyAsNull() is {} path)
                return path;
        }
        #region Error handling
        catch (ArgumentException)
        {
            // Environment.GetFolderPath() internally tries to validate some ACLs, which can sometimes fail with ArgumentException
        }
        #endregion

        // Fallback rules
        return folder switch
        {
            ProgramFiles => GetEnvironmentVariable("ProgramFiles") ?? @"C:\Program Files",
            ProgramFilesX86 => Is64BitProcess
                ? GetEnvironmentVariable("ProgramFiles(x86)") ?? @"C:\Program Files (x86)"
                : GetFolderPath(ProgramFiles),
            System.Environment.SpecialFolder.Windows => GetEnvironmentVariable("windir") ?? @"C:\Windows",
            CommonDesktopDirectory => Combine(GetEnvironmentVariable("PUBLIC") ?? @"C:\Users\Public", "Desktop"),
            CommonApplicationData => GetEnvironmentVariable("ProgramData") ?? @"C:\ProgramData",
            CommonStartMenu => Combine(GetFolderPath(CommonApplicationData), @"Microsoft\Windows\Start Menu"),
            CommonPrograms => Combine(GetFolderPath(CommonStartMenu), "Programs"),
            CommonStartup => Combine(GetFolderPath(CommonPrograms), "Startup"),
            UserProfile => Locations.HomeDir,
            DesktopDirectory or Desktop => Combine(Locations.HomeDir, "Desktop"),
            LocalApplicationData => GetEnvironmentVariable("LOCALAPPDATA") ?? Combine(Locations.HomeDir, @"AppData\Local"),
            ApplicationData => GetEnvironmentVariable("APPDATA") ?? Combine(Locations.HomeDir, @"AppData\Roaming"),
            StartMenu => Combine(GetFolderPath(ApplicationData), @"Microsoft\Windows\Start Menu"),
            Programs => Combine(GetFolderPath(StartMenu), "Programs"),
            Startup => Combine(GetFolderPath(Programs), "Startup"),
            SendTo => Combine(GetFolderPath(ApplicationData), @"Microsoft\SendTo"),
            _ => throw new IOException($"Unable to resolve {folder} to a path.")
        };
    }

    /// <summary>
    /// Reads the entire contents of a file using the Win32 API.
    /// </summary>
    /// <param name="path">The path of the file to read.</param>
    /// <returns>The contents of the file as a byte array; <c>null</c> if the file does not exist or the file system does not support this kind of path (e.g., NTFS Alternate Data Streams).</returns>
    /// <exception cref="IOException">There was an IO problem reading the file.</exception>
    /// <exception cref="UnauthorizedAccessException">Read access to the file was denied.</exception>
    /// <exception cref="Win32Exception">There was a problem reading the file (e.g., it is locked by another process).</exception>
    /// <exception cref="PlatformNotSupportedException">This method is called on a platform other than Windows.</exception>
    /// <remarks>This method works like <see cref="File.ReadAllBytes"/>, but bypasses .NET's file path validation logic.</remarks>
    public static byte[]? ReadAllBytes([Localizable(false)] string path)
    {
        #region Sanity checks
        if (string.IsNullOrEmpty(path)) throw new ArgumentNullException(nameof(path));
        #endregion

        if (!IsWindows) throw new PlatformNotSupportedException(Resources.OnlyAvailableOnWindows);

        // Share delete access to support reading streams of files that are deleted on close
        using var handle = PInvoke.CreateFile(path, (uint)FILE_ACCESS_RIGHTS.FILE_READ_DATA, FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_DELETE, null, FILE_CREATION_DISPOSITION.OPEN_EXISTING, FILE_FLAGS_AND_ATTRIBUTES.FILE_ATTRIBUTE_NORMAL);
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            return (WIN32_ERROR)error switch
            {
                WIN32_ERROR.ERROR_FILE_NOT_FOUND or WIN32_ERROR.ERROR_PATH_NOT_FOUND => null,
                WIN32_ERROR.ERROR_INVALID_NAME or WIN32_ERROR.ERROR_INVALID_FUNCTION or WIN32_ERROR.ERROR_NOT_SUPPORTED => null, // File system does not support streams
                _ => throw BuildException(error)
            };
        }

        uint size = PInvoke.GetFileSize(handle);
        byte[] buffer = new byte[size];
        var lpOverlapped = new NativeOverlapped();
        return PInvoke.ReadFile(handle, buffer, out _, ref lpOverlapped)
            ? buffer
            : throw BuildException(Marshal.GetLastWin32Error());
    }

    /// <summary>
    /// Writes the entire contents of a byte array to a file using the Win32 API. Existing files with the same name are overwritten.
    /// </summary>
    /// <param name="path">The path of the file to write to.</param>
    /// <param name="data">The data to write to the file.</param>
    /// <exception cref="IOException">There was an IO problem writing the file.</exception>
    /// <exception cref="UnauthorizedAccessException">Write access to the file was denied.</exception>
    /// <exception cref="Win32Exception">There was a problem writing the file.</exception>
    /// <exception cref="PlatformNotSupportedException">This method is called on a platform other than Windows.</exception>
    /// <remarks>This method works like <see cref="File.WriteAllBytes(string,byte[])"/>, but bypasses .NET's file path validation logic.</remarks>
    public static void WriteAllBytes([Localizable(false)] string path, byte[] data)
    {
        #region Sanity checks
        if (string.IsNullOrEmpty(path)) throw new ArgumentNullException(nameof(path));
        if (data == null) throw new ArgumentNullException(nameof(data));
        #endregion

        if (!IsWindows) throw new PlatformNotSupportedException(Resources.OnlyAvailableOnWindows);

        using var handle = PInvoke.CreateFile(path, (uint)FILE_ACCESS_RIGHTS.FILE_WRITE_DATA, FILE_SHARE_MODE.FILE_SHARE_WRITE, null, FILE_CREATION_DISPOSITION.CREATE_ALWAYS, 0);
        if (handle.IsInvalid) throw BuildException(Marshal.GetLastWin32Error());

        var lpOverlapped = new NativeOverlapped();
        if (!PInvoke.WriteFile(handle, data, out _, ref lpOverlapped))
            throw BuildException(Marshal.GetLastWin32Error());
    }

    /// <summary>
    /// Reads an NTFS extended attribute (EA) of a file or directory. Follows symbolic links.
    /// </summary>
    /// <param name="path">The path of the file or directory to read from.</param>
    /// <param name="name">The name of the extended attribute. Case-insensitive, ASCII only.</param>
    /// <returns>The value of the extended attribute; <c>null</c> if the attribute is not set or the file system does not support extended attributes.</returns>
    /// <exception cref="FileNotFoundException"><paramref name="path"/> does not exist.</exception>
    /// <exception cref="IOException">There was an IO problem reading the extended attribute.</exception>
    /// <exception cref="UnauthorizedAccessException">You have insufficient rights to read the extended attribute.</exception>
    /// <exception cref="Win32Exception">Reading the extended attribute failed.</exception>
    /// <exception cref="PlatformNotSupportedException">This method is called on a platform other than Windows NT.</exception>
    public static unsafe byte[]? ReadExtendedAttribute([Localizable(false)] string path, [Localizable(false)] string name)
    {
        #region Sanity checks
        if (string.IsNullOrEmpty(path)) throw new ArgumentNullException(nameof(path));
        #endregion

        byte[] nameBytes = GetExtendedAttributeName(name);
        if (!IsWindowsNT) throw new PlatformNotSupportedException(Resources.OnlyAvailableOnWindows);

        using var handle = OpenForExtendedAttributes(path, FILE_ACCESS_RIGHTS.FILE_READ_EA);

        // FILE_GET_EA_INFORMATION: NextEntryOffset (4), EaNameLength (1), EaName (null-terminated)
        // The SMB client rejects queries smaller than the aligned size of the struct (8)
        byte[] query = new byte[Math.Max(8, 5 + nameBytes.Length + 1)];
        query[4] = (byte)nameBytes.Length;
        nameBytes.CopyTo(query, 5);

        // NTFS limits all extended attributes of a file to less than 64 KiB in total and the SMB client rejects larger buffers
        byte[] buffer = new byte[ushort.MaxValue];

        NTSTATUS status;
        IO_STATUS_BLOCK ioStatus;
        fixed (byte* queryPtr = query)
        fixed (byte* bufferPtr = buffer)
        {
            status = WdkPInvoke.NtQueryEaFile(
                (HANDLE)handle.DangerousGetHandle(), &ioStatus,
                bufferPtr, (uint)buffer.Length, ReturnSingleEntry: false,
                queryPtr, (uint)query.Length, EaIndex: null, RestartScan: true);
        }

        if (status == NTSTATUS.STATUS_NO_EAS_ON_FILE || IsExtendedAttributesNotSupported(status)) return null;
        if (status.SeverityCode != NTSTATUS.Severity.Success) throw BuildException(status);

        // Some SMB servers ignore the requested name and return all attributes
        int offset = 0;
        while (!name.Equals(Encoding.ASCII.GetString(buffer, offset + ExtendedAttributeHeaderSize, buffer[offset + 5]), StringComparison.OrdinalIgnoreCase))
        {
            int nextEntryOffset = BitConverter.ToInt32(buffer, offset);
            if (nextEntryOffset <= 0) return null;
            offset += nextEntryOffset;
        }

        // Attributes that are not set are reported with an empty value
        int valueLength = BitConverter.ToUInt16(buffer, offset + 6);
        if (valueLength == 0) return null;

        byte[] value = new byte[valueLength];
        Buffer.BlockCopy(buffer, offset + ExtendedAttributeHeaderSize + nameBytes.Length + 1, value, 0, valueLength);
        return value;
    }

    /// <summary>
    /// Writes an NTFS extended attribute (EA) of a file or directory. Overwrites existing attributes with the same name. Follows symbolic links.
    /// </summary>
    /// <param name="path">The path of the file or directory to write to.</param>
    /// <param name="name">The name of the extended attribute. Case-insensitive, ASCII only.</param>
    /// <param name="value">The value of the extended attribute. An empty array removes the attribute.</param>
    /// <exception cref="FileNotFoundException"><paramref name="path"/> does not exist.</exception>
    /// <exception cref="IOException">There was an IO problem writing the extended attribute.</exception>
    /// <exception cref="UnauthorizedAccessException">You have insufficient rights to write the extended attribute.</exception>
    /// <exception cref="Win32Exception">Writing the extended attribute failed.</exception>
    /// <exception cref="PlatformNotSupportedException">This method is called on a platform other than Windows NT or the file system does not support extended attributes.</exception>
    /// <remarks>Extended attributes are not the same as NTFS Alternate Data Streams. For those, see <see cref="FileUtils.WriteExtendedMetadata"/>.</remarks>
    public static unsafe void WriteExtendedAttribute([Localizable(false)] string path, [Localizable(false)] string name, byte[] value)
    {
        #region Sanity checks
        if (string.IsNullOrEmpty(path)) throw new ArgumentNullException(nameof(path));
        if (value == null) throw new ArgumentNullException(nameof(value));
        if (value.Length > ushort.MaxValue) throw new ArgumentOutOfRangeException(nameof(value));
        #endregion

        byte[] nameBytes = GetExtendedAttributeName(name);
        if (!IsWindowsNT) throw new PlatformNotSupportedException(Resources.OnlyAvailableOnWindows);

        using var handle = OpenForExtendedAttributes(path, FILE_ACCESS_RIGHTS.FILE_WRITE_EA);

        int valueOffset = ExtendedAttributeHeaderSize + nameBytes.Length + 1;
        byte[] buffer = new byte[valueOffset + value.Length];
        buffer[5] = (byte)nameBytes.Length;
        BitConverter.GetBytes((ushort)value.Length).CopyTo(buffer, 6);
        nameBytes.CopyTo(buffer, ExtendedAttributeHeaderSize);
        value.CopyTo(buffer, valueOffset);

        NTSTATUS status;
        IO_STATUS_BLOCK ioStatus;
        fixed (byte* bufferPtr = buffer)
            status = WdkPInvoke.NtSetEaFile((HANDLE)handle.DangerousGetHandle(), &ioStatus, bufferPtr, (uint)buffer.Length);

        if (IsExtendedAttributesNotSupported(status)) throw new PlatformNotSupportedException(BuildException(status).Message);
        if (status.SeverityCode != NTSTATUS.Severity.Success) throw BuildException(status);
    }

    /// <summary>
    /// The size of the fixed part of <c>FILE_FULL_EA_INFORMATION</c>: NextEntryOffset (4), Flags (1), EaNameLength (1), EaValueLength (2).
    /// This is followed by the null-terminated name and then the value.
    /// </summary>
    private const int ExtendedAttributeHeaderSize = 8;

    private static byte[] GetExtendedAttributeName(string name)
    {
        if (string.IsNullOrEmpty(name)) throw new ArgumentNullException(nameof(name));
        if (name.Length > byte.MaxValue || name.Any(c => c is '\0' or > '\x7F')) throw new ArgumentException("Extended attribute names must be ASCII and no longer than 255 characters.", nameof(name));

        return Encoding.ASCII.GetBytes(name);
    }

    private static SafeFileHandle OpenForExtendedAttributes(string path, FILE_ACCESS_RIGHTS access)
    {
        var handle = PInvoke.CreateFile(ToExtendedPath(GetFullPath(path)), (uint)access, FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE | FILE_SHARE_MODE.FILE_SHARE_DELETE, null, FILE_CREATION_DISPOSITION.OPEN_EXISTING, FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_BACKUP_SEMANTICS);
        if (!handle.IsInvalid) return handle;

        int error = Marshal.GetLastWin32Error();
        handle.Dispose();
        throw BuildException(error);
    }

    private static bool IsExtendedAttributesNotSupported(NTSTATUS status)
        => status == NTSTATUS.STATUS_EAS_NOT_SUPPORTED
        || status == NTSTATUS.STATUS_NOT_SUPPORTED
        || status == NTSTATUS.STATUS_INVALID_DEVICE_REQUEST;

    private static Exception BuildException(NTSTATUS status)
        => BuildException((int)PInvoke.RtlNtStatusToDosError(status));

    /// <summary>
    /// Creates a symbolic link for a file or directory.
    /// </summary>
    /// <param name="sourcePath">The path of the link to create.</param>
    /// <param name="targetPath">The path of the existing file or directory to point to (relative to <paramref name="sourcePath"/>). Slashes are converted to backslashes.</param>
    /// <exception cref="IOException">There was an IO problem creating the symlink.</exception>
    /// <exception cref="NotAdminException">You lack the privilege for creating symbolic links.</exception>
    /// <exception cref="UnauthorizedAccessException">You have insufficient rights to create the symbolic link.</exception>
    /// <exception cref="Win32Exception">The symbolic link creation failed.</exception>
    /// <exception cref="PlatformNotSupportedException">This method is called on a platform other than Windows NT 6.0 (Vista) or newer.</exception>
    public static void CreateSymlink([Localizable(false)] string sourcePath, [Localizable(false)] string targetPath)
    {
        #region Sanity checks
        if (string.IsNullOrEmpty(sourcePath)) throw new ArgumentNullException(nameof(sourcePath));
        if (string.IsNullOrEmpty(targetPath)) throw new ArgumentNullException(nameof(targetPath));
        #endregion

        CreateSymlink(sourcePath, targetPath,
            directory: Directory.Exists(Combine(GetLinkBaseDirectory(sourcePath), targetPath)));
    }

    /// <summary>
    /// Returns the directory relative link targets are resolved against.
    /// </summary>
    private static string GetLinkBaseDirectory(string sourcePath)
        => GetDirectoryName(sourcePath.TrimEnd(DirectorySeparatorChar, AltDirectorySeparatorChar)) ?? Directory.GetCurrentDirectory();

    /// <summary>
    /// Creates a symbolic link for a file or directory.
    /// </summary>
    /// <param name="sourcePath">The path of the link to create.</param>
    /// <param name="targetPath">The path of the file or directory to point to (relative to <paramref name="sourcePath"/>). Does not need to exist. Slashes are converted to backslashes.</param>
    /// <param name="directory"><c>true</c> to create a directory symbolic link; <c>false</c> to create a file symbolic link.</param>
    /// <exception cref="IOException">There was an IO problem creating the symlink.</exception>
    /// <exception cref="NotAdminException">You lack the privilege for creating symbolic links.</exception>
    /// <exception cref="UnauthorizedAccessException">You have insufficient rights to create the symbolic link.</exception>
    /// <exception cref="Win32Exception">The symbolic link creation failed.</exception>
    /// <exception cref="PlatformNotSupportedException">This method is called on a platform other than Windows NT 6.0 (Vista) or newer.</exception>
    public static void CreateSymlink([Localizable(false)] string sourcePath, [Localizable(false)] string targetPath, bool directory)
    {
        #region Sanity checks
        if (string.IsNullOrEmpty(sourcePath)) throw new ArgumentNullException(nameof(sourcePath));
        if (string.IsNullOrEmpty(targetPath)) throw new ArgumentNullException(nameof(targetPath));
        #endregion

        if (!IsWindowsVista) throw new PlatformNotSupportedException(Resources.OnlyAvailableOnWindows);

        // Windows stores relative targets verbatim but only accepts backslashes when following links
        targetPath = Paths.ToNative(targetPath);

        var flags = directory ? SYMBOLIC_LINK_FLAGS.SYMBOLIC_LINK_FLAG_DIRECTORY : 0;

        if (IsWindows10)
        {
            // Use unpriveliged symlink creation if supported
            if (PInvoke.CreateSymbolicLink(sourcePath, targetPath, flags | SYMBOLIC_LINK_FLAGS.SYMBOLIC_LINK_FLAG_ALLOW_UNPRIVILEGED_CREATE)) return;
            int error = Marshal.GetLastWin32Error();
            if (error != (int)WIN32_ERROR.ERROR_INVALID_PARAMETER) throw BuildException(error);
        }

        if (!PInvoke.CreateSymbolicLink(sourcePath, targetPath, flags))
            throw BuildException(Marshal.GetLastWin32Error());
    }

    /// <summary>
    /// Checks whether a file is an NTFS symbolic link.
    /// </summary>
    /// <param name="path">The path of the file to check.</param>
    /// <returns><c>true</c> if <paramref name="path"/> points to a symbolic link; <c>false</c> otherwise.</returns>
    /// <exception cref="FileNotFoundException"><paramref name="path"/> does not exist.</exception>
    /// <exception cref="IOException">There was an IO problem getting link information.</exception>
    /// <exception cref="UnauthorizedAccessException">You have insufficient rights to get link information.</exception>
    /// <exception cref="Win32Exception">Getting link information failed.</exception>
    /// <exception cref="PlatformNotSupportedException">This method is called on a platform other than Windows NT 6.0 (Vista) or newer.</exception>
    public static bool IsSymlink([Localizable(false)] string path)
        => IsSymlink(path, out _);

    /// <summary>
    /// Checks whether a file is an NTFS symbolic link.
    /// </summary>
    /// <param name="path">The path of the file to check.</param>
    /// <param name="target">Returns the target the symbolic link points to if it exists.</param>
    /// <returns><c>true</c> if <paramref name="path"/> points to a symbolic link; <c>false</c> otherwise.</returns>
    /// <exception cref="FileNotFoundException"><paramref name="path"/> does not exist.</exception>
    /// <exception cref="IOException">There was an IO problem getting link information.</exception>
    /// <exception cref="UnauthorizedAccessException">You have insufficient rights to get link information.</exception>
    /// <exception cref="Win32Exception">Getting link information failed.</exception>
    /// <exception cref="PlatformNotSupportedException">This method is called on a platform other than Windows NT 6.0 (Vista) or newer.</exception>
    [SupportedOSPlatformGuard("windows6.0")]
    public static unsafe bool IsSymlink(
        [Localizable(false)] string path,
        [MaybeNullWhen(false)] out string target)
    {
        #region Sanity checks
        if (string.IsNullOrEmpty(path)) throw new ArgumentNullException(nameof(path));
        #endregion

        if (!IsWindowsVista) throw new PlatformNotSupportedException(Resources.OnlyAvailableOnWindows);

        if (ReadReparsePoint(path) is {} buffer && BitConverter.ToUInt32(buffer, 0) == PInvoke.IO_REPARSE_TAG_SYMLINK)
        {
            target = GetReparseTarget(buffer, pathBufferOffset: 20);
            return true;
        }

        target = null;
        return false;
    }

    /// <summary>
    /// Checks whether a directory is an NTFS junction (directory mount point). Does not match volume mount points.
    /// </summary>
    /// <param name="path">The path of the directory to check.</param>
    /// <returns><c>true</c> if <paramref name="path"/> points to a junction; <c>false</c> otherwise.</returns>
    /// <exception cref="FileNotFoundException"><paramref name="path"/> does not exist.</exception>
    /// <exception cref="IOException">There was an IO problem getting junction information.</exception>
    /// <exception cref="UnauthorizedAccessException">You have insufficient rights to get junction information.</exception>
    /// <exception cref="Win32Exception">Getting junction information failed.</exception>
    /// <exception cref="PlatformNotSupportedException">This method is called on a platform other than Windows NT.</exception>
    public static bool IsJunction([Localizable(false)] string path)
        => IsJunction(path, out _);

    /// <summary>
    /// Checks whether a directory is an NTFS junction (directory mount point). Does not match volume mount points.
    /// </summary>
    /// <param name="path">The path of the directory to check.</param>
    /// <param name="target">Returns the absolute path the junction points to.</param>
    /// <returns><c>true</c> if <paramref name="path"/> points to a junction; <c>false</c> otherwise.</returns>
    /// <exception cref="FileNotFoundException"><paramref name="path"/> does not exist.</exception>
    /// <exception cref="IOException">There was an IO problem getting junction information.</exception>
    /// <exception cref="UnauthorizedAccessException">You have insufficient rights to get junction information.</exception>
    /// <exception cref="Win32Exception">Getting junction information failed.</exception>
    /// <exception cref="PlatformNotSupportedException">This method is called on a platform other than Windows NT.</exception>
    public static bool IsJunction(
        [Localizable(false)] string path,
        [MaybeNullWhen(false)] out string target)
    {
        #region Sanity checks
        if (string.IsNullOrEmpty(path)) throw new ArgumentNullException(nameof(path));
        #endregion

        if (!IsWindowsNT) throw new PlatformNotSupportedException(Resources.OnlyAvailableOnWindows);

        if (ReadReparsePoint(path) is {} buffer && IsJunctionBuffer(buffer))
        {
            target = GetReparseTarget(buffer, pathBufferOffset: 16);
            return true;
        }

        target = null;
        return false;
    }

    /// <summary>
    /// Checks whether a directory is a symbolic link or an NTFS junction.
    /// </summary>
    /// <param name="path">The path of the directory to check.</param>
    /// <exception cref="IOException">There was an IO problem getting link information.</exception>
    /// <exception cref="UnauthorizedAccessException">You have insufficient rights to get link information.</exception>
    /// <exception cref="Win32Exception">Getting link information failed.</exception>
    internal static bool IsDirectoryLink([Localizable(false)] string path)
        => ReadReparsePoint(path) is {} buffer
        && (BitConverter.ToUInt32(buffer, 0) == PInvoke.IO_REPARSE_TAG_SYMLINK || IsJunctionBuffer(buffer));

    /// <summary>
    /// Checks whether a <c>REPARSE_DATA_BUFFER</c> describes a junction rather than, e.g., a volume mount point.
    /// </summary>
    private static bool IsJunctionBuffer(byte[] buffer)
        => BitConverter.ToUInt32(buffer, 0) == PInvoke.IO_REPARSE_TAG_MOUNT_POINT
           // Volume mount points share the reparse tag with junctions but point to a volume GUID path
        && !GetSubstituteName(buffer, pathBufferOffset: 16).StartsWith(@"\??\Volume{", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Reads the raw <c>REPARSE_DATA_BUFFER</c> of a file or directory.
    /// </summary>
    /// <returns>The buffer; <c>null</c> if <paramref name="path"/> is not a reparse point.</returns>
    private static unsafe byte[]? ReadReparsePoint(string path)
    {
        using var handle = PInvoke.CreateFile(GetFullPath(path), 0, 0, null, FILE_CREATION_DISPOSITION.OPEN_EXISTING, FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_OPEN_REPARSE_POINT | FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_BACKUP_SEMANTICS);
        if (handle.IsInvalid) throw BuildException(Marshal.GetLastWin32Error());

        var buffer = new byte[PInvoke.MAXIMUM_REPARSE_DATA_BUFFER_SIZE];
        if (PInvoke.DeviceIoControl(handle, PInvoke.FSCTL_GET_REPARSE_POINT, default, buffer, out _, null)) return buffer;

        int error = Marshal.GetLastWin32Error();
        return error switch
        {
            (int)WIN32_ERROR.ERROR_NOT_A_REPARSE_POINT => null,
            (int)WIN32_ERROR.ERROR_INVALID_FUNCTION or (int)WIN32_ERROR.ERROR_NOT_SUPPORTED => null, // File system does not support reparse points
            _ => throw BuildException(error)
        };
    }

    // Offsets and lengths in REPARSE_DATA_BUFFER are in bytes relative to PathBuffer
    private static string GetSubstituteName(byte[] buffer, int pathBufferOffset)
        => Encoding.Unicode.GetString(buffer, pathBufferOffset + BitConverter.ToUInt16(buffer, 8), BitConverter.ToUInt16(buffer, 10));

    // The print name is only meant for display and may differ from the path the file system actually follows
    private static string GetReparseTarget(byte[] buffer, int pathBufferOffset)
        => FromNtPath(GetSubstituteName(buffer, pathBufferOffset));

    /// <summary>
    /// Creates an NTFS junction (directory mount point). Unlike symbolic links, this does not require any special privileges.
    /// </summary>
    /// <param name="sourcePath">The path of the junction to create. Must not exist yet. The parent directory must already exist.</param>
    /// <param name="targetPath">The path of the directory to point to (relative to <paramref name="sourcePath"/>). Is stored as an absolute path. Must be on a local drive. Does not need to exist.</param>
    /// <exception cref="IOException">There was an IO problem creating the junction or <paramref name="targetPath"/> is not on a local drive (e.g., a network path or mapped network drive) or is a file.</exception>
    /// <exception cref="UnauthorizedAccessException">You have insufficient rights to create the junction.</exception>
    /// <exception cref="Win32Exception">The junction creation failed.</exception>
    /// <exception cref="PlatformNotSupportedException">This method is called on a platform other than Windows NT.</exception>
    public static unsafe void CreateJunction([Localizable(false)] string sourcePath, [Localizable(false)] string targetPath)
    {
        #region Sanity checks
        if (string.IsNullOrEmpty(sourcePath)) throw new ArgumentNullException(nameof(sourcePath));
        if (string.IsNullOrEmpty(targetPath)) throw new ArgumentNullException(nameof(targetPath));
        #endregion

        if (!IsWindowsNT) throw new PlatformNotSupportedException(Resources.OnlyAvailableOnWindows);

        string fullSourcePath = GetFullPath(sourcePath);
        string fullTargetPath = ResolveJunctionTarget(fullSourcePath, targetPath);
        if (!IsLocalDrivePath(fullTargetPath)) throw new IOException($"Junctions can only point to directories on local drives: {fullTargetPath}");
        if (File.Exists(fullTargetPath)) throw new IOException($"Junctions cannot point to files: {fullTargetPath}");

        var buffer = BuildMountPointBuffer(substituteName: @"\??\" + fullTargetPath, printName: fullTargetPath);

        // Unlike Directory.CreateDirectory() this fails if the directory already exists and does not create missing parent directories
        if (!PInvoke.CreateDirectory(fullSourcePath, null))
            throw BuildException(Marshal.GetLastWin32Error());

        try
        {
            using var handle = PInvoke.CreateFile(fullSourcePath, (uint)FILE_ACCESS_RIGHTS.FILE_GENERIC_WRITE, 0, null, FILE_CREATION_DISPOSITION.OPEN_EXISTING, FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_OPEN_REPARSE_POINT | FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_BACKUP_SEMANTICS);
            if (handle.IsInvalid || !PInvoke.DeviceIoControl(handle, PInvoke.FSCTL_SET_REPARSE_POINT, buffer, default, out _, null))
                throw BuildException(Marshal.GetLastWin32Error());
        }
        catch
        {
            try
            {
                Directory.Delete(fullSourcePath);
            }
            #region Error handling
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warn($"Unable to remove directory left over from failed junction creation: {fullSourcePath}", ex);
            }
            #endregion
            throw;
        }
    }

    /// <summary>
    /// Determines whether <see cref="CreateJunction"/> can create a junction pointing to a specific target. Does not check whether the target exists.
    /// </summary>
    /// <param name="sourcePath">The path of the junction to create.</param>
    /// <param name="targetPath">The path of the directory to point to (relative to <paramref name="sourcePath"/>).</param>
    internal static bool SupportsJunctionTo([Localizable(false)] string sourcePath, [Localizable(false)] string targetPath)
        => IsLocalDrivePath(ResolveJunctionTarget(GetFullPath(sourcePath), targetPath));

    private static string ResolveJunctionTarget(string fullSourcePath, string targetPath)
    {
        string path = GetFullPath(Combine(GetLinkBaseDirectory(fullSourcePath), targetPath));

        // Extended-length paths to drives (e.g., \\?\C:\dir) can be stored like regular paths
        return path.StartsWith(@"\\?\", StringComparison.Ordinal) && path.Length >= 6 && path[5] == ':'
            ? path[4..]
            : path;
    }

    /// <summary>
    /// Determines whether a path starts with a drive letter that is not mapped to a network share.
    /// </summary>
    private static bool IsLocalDrivePath(string fullPath)
        => !fullPath.StartsWith(@"\\", StringComparison.Ordinal) // UNC and device paths
        && GetPathRoot(fullPath) is {Length: > 0} root
        && new DriveInfo(root).DriveType != DriveType.Network;

    /// <summary>
    /// Builds a <c>REPARSE_DATA_BUFFER</c> with a <c>MountPointReparseBuffer</c>.
    /// </summary>
    private static byte[] BuildMountPointBuffer(string substituteName, string printName)
    {
        byte[] substituteNameBytes = Encoding.Unicode.GetBytes(substituteName),
               printNameBytes = Encoding.Unicode.GetBytes(printName);
        const int headerLength = 8, mountPointHeaderLength = 8, nullTerminatorLength = 2;
        int pathBufferLength = substituteNameBytes.Length + nullTerminatorLength + printNameBytes.Length + nullTerminatorLength;

        int bufferLength = headerLength + mountPointHeaderLength + pathBufferLength;
        if (bufferLength > PInvoke.MAXIMUM_REPARSE_DATA_BUFFER_SIZE) throw new PathTooLongException(printName);
        var buffer = new byte[bufferLength];

        using var writer = new BinaryWriter(new MemoryStream(buffer));
        writer.Write(PInvoke.IO_REPARSE_TAG_MOUNT_POINT);
        writer.Write((ushort)(mountPointHeaderLength + pathBufferLength)); // ReparseDataLength
        writer.Write((ushort)0); // Reserved
        writer.Write((ushort)0); // SubstituteNameOffset
        writer.Write((ushort)substituteNameBytes.Length);
        writer.Write((ushort)(substituteNameBytes.Length + nullTerminatorLength)); // PrintNameOffset
        writer.Write((ushort)printNameBytes.Length);
        writer.Write(substituteNameBytes);
        writer.Write((ushort)0);
        writer.Write(printNameBytes);
        writer.Write((ushort)0);
        return buffer;
    }

    /// <summary>
    /// Converts an NT path (e.g., <c>\??\C:\dir</c> or <c>\??\UNC\server\share</c>) to a Win32 path. Returns other paths unchanged.
    /// </summary>
    private static string FromNtPath(string path)
    {
        const string prefix = @"\??\", uncPrefix = @"\??\UNC\";
        if (!path.StartsWith(prefix, StringComparison.Ordinal)) return path;
        if (path.StartsWith(uncPrefix, StringComparison.OrdinalIgnoreCase)) return @"\\" + path[uncPrefix.Length..];

        string rest = path[prefix.Length..];
        return rest.Length >= 2 && rest[1] == ':'
            ? rest
            : @"\\?\" + rest; // Devices without a drive letter
    }

    /// <summary>
    /// Creates a hard link between two files.
    /// </summary>
    /// <param name="sourcePath">The path of the link to create.</param>
    /// <param name="targetPath">The absolute path of the existing file to point to.</param>
    /// <remarks>Only available on Windows 2000 or newer.</remarks>
    /// <exception cref="IOException">There was an IO problem creating the hard link.</exception>
    /// <exception cref="UnauthorizedAccessException">You have insufficient rights to create the hard link.</exception>
    /// <exception cref="Win32Exception">The hard link creation failed.</exception>
    /// <exception cref="PlatformNotSupportedException">This method is called on a platform other than Windows NT.</exception>
    public static void CreateHardlink([Localizable(false)] string sourcePath, [Localizable(false)] string targetPath)
    {
        #region Sanity checks
        if (string.IsNullOrEmpty(sourcePath)) throw new ArgumentNullException(nameof(sourcePath));
        if (string.IsNullOrEmpty(targetPath)) throw new ArgumentNullException(nameof(targetPath));
        #endregion

        if (!IsWindowsNT) throw new PlatformNotSupportedException(Resources.OnlyAvailableOnWindows);
        if (!PInvoke.CreateHardLink(sourcePath, targetPath))
            throw BuildException(Marshal.GetLastWin32Error());
    }

    /// <summary>
    /// Looks up a directory entry the way Windows resolves names: case-insensitively and including 8.3 short names. Does not follow links.
    /// </summary>
    /// <param name="fullPath">The fully qualified, normalized path of the entry. Must not contain wildcards.</param>
    /// <returns>The long name as stored on disk and the attributes; <c>null</c> if the entry does not exist.</returns>
    /// <exception cref="IOException">The lookup failed.</exception>
    public static unsafe (string Name, FileAttributes Attributes)? TryGetDirectoryEntry([Localizable(false)] string fullPath)
    {
        if (string.IsNullOrEmpty(fullPath)) throw new ArgumentNullException(nameof(fullPath));

        WIN32_FIND_DATAW data;
        using var handle = PInvoke.FindFirstFileEx(ToExtendedPath(fullPath), FINDEX_INFO_LEVELS.FindExInfoBasic, &data, FINDEX_SEARCH_OPS.FindExSearchNameMatch, 0);
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            if (error is (int)WIN32_ERROR.ERROR_FILE_NOT_FOUND or (int)WIN32_ERROR.ERROR_PATH_NOT_FOUND) return null;
            throw new IOException(new Win32Exception(error).Message + " " + fullPath);
        }

        return (data.cFileName.ToString(), (FileAttributes)data.dwFileAttributes);
    }

    /// <summary>
    /// Adds the <c>\\?\</c> prefix, so lookups work beyond <c>MAX_PATH</c> and Windows does not normalize the path again. Leaves device paths (<c>\\.\</c>) unchanged.
    /// </summary>
    private static string ToExtendedPath(string fullPath)
        => fullPath.StartsWith(@"\\?\", StringComparison.Ordinal) || fullPath.StartsWith(@"\\.\", StringComparison.Ordinal) ? fullPath
            : fullPath.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + fullPath[2..]
            : @"\\?\" + fullPath;

    /// <summary>
    /// Returns the file ID of a file.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <remarks>File IDs are only unique within a single volume.</remarks>
    /// <exception cref="IOException">There was an IO problem checking the file.</exception>
    /// <exception cref="UnauthorizedAccessException">You have insufficient rights to check the files.</exception>
    /// <exception cref="Win32Exception">Checking the file failed.</exception>
    /// <exception cref="PlatformNotSupportedException">This method is called on a platform other than Windows NT.</exception>
    public static long GetFileID([Localizable(false)] string path)
        => GetVolumeAndFileID(path).FileID;

    /// <summary>
    /// Returns the serial number of the volume a file is stored on and its file ID. Together these uniquely identify the file.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <exception cref="IOException">There was an IO problem checking the file.</exception>
    /// <exception cref="UnauthorizedAccessException">You have insufficient rights to check the files.</exception>
    /// <exception cref="Win32Exception">Checking the file failed.</exception>
    /// <exception cref="PlatformNotSupportedException">This method is called on a platform other than Windows NT.</exception>
    internal static (uint Volume, long FileID) GetVolumeAndFileID([Localizable(false)] string path)
    {
        using var handle = PInvoke.CreateFile(
            path ?? throw new ArgumentNullException(nameof(path)),
            0 /* no read access required */, FILE_SHARE_MODE.FILE_SHARE_READ, null, FILE_CREATION_DISPOSITION.OPEN_EXISTING, FILE_FLAGS_AND_ATTRIBUTES.FILE_ATTRIBUTE_ARCHIVE);
        if (handle.IsInvalid) throw BuildException(Marshal.GetLastWin32Error());

        if (!PInvoke.GetFileInformationByHandle(handle, out var fileInfo))
            throw BuildException(Marshal.GetLastWin32Error());

        if ((fileInfo.nFileIndexLow, fileInfo.nFileIndexHigh) is (0, 0) or (uint.MaxValue, uint.MaxValue))
            throw new IOException($"The file system cannot provide a unique ID for '{path}'.");

        unchecked
        {
            return (fileInfo.dwVolumeSerialNumber, fileInfo.nFileIndexLow + ((long)fileInfo.nFileIndexHigh << 32));
        }
    }

    /// <summary>
    /// Moves a file on the next reboot of the OS. Replaces existing files.
    /// </summary>
    /// <param name="sourcePath">The source path to move the file from.</param>
    /// <param name="destinationPath">The destination path to move the file to. <c>null</c> to delete the file instead of moving it.</param>
    /// <remarks>Useful for replacing in-use files.</remarks>
    public static void MoveFileOnReboot(string sourcePath, string? destinationPath)
    {
        #region Sanity checks
        if (string.IsNullOrEmpty(sourcePath)) throw new ArgumentNullException(nameof(sourcePath));
        #endregion

        if (!PInvoke.MoveFileEx(sourcePath, destinationPath, MOVE_FILE_FLAGS.MOVEFILE_REPLACE_EXISTING | MOVE_FILE_FLAGS.MOVEFILE_DELAY_UNTIL_REBOOT))
            throw BuildException(Marshal.GetLastWin32Error());
    }
    #endregion

    #region Shell
    /// <summary>
    /// Sets the current process' explicit application user model ID.
    /// </summary>
    /// <param name="appID">The application ID to set.</param>
    /// <remarks>The application ID is used to group related windows in the taskbar.</remarks>
    public static void SetCurrentProcessAppID(string appID)
    {
        #region Sanity checks
        if (string.IsNullOrEmpty(appID)) throw new ArgumentNullException(nameof(appID));
        #endregion

        if (!IsWindows7) return;

        var ret = PInvoke.SetCurrentProcessExplicitAppUserModelID(appID);
        if (ret.Failed) Log.Warn($"Failed to set application user model ID: {appID}", Marshal.GetExceptionForHR(ret));
    }

    /// <summary>
    /// Informs the Windows shell that changes were made to the file association data in the registry.
    /// </summary>
    /// <remarks>This should be called immediately after the changes in order to trigger a refresh of the Explorer UI.</remarks>
    [SuppressMessage("ReSharper", "InconsistentNaming")]
    public static unsafe void NotifyAssocChanged()
    {
        if (!IsWindows) return;

        PInvoke.SHChangeNotify(SHCNE_ID.SHCNE_ASSOCCHANGED, SHCNF_FLAGS.SHCNF_IDLIST, null, null);
    }

    /// <summary>
    /// Informs all GUI applications that changes where made to the environment variables (e.g. PATH) and that they should re-pull them.
    /// </summary>
    [SuppressMessage("ReSharper", "InconsistentNaming")]
    public static unsafe void NotifyEnvironmentChanged()
    {
        if (!IsWindows) return;

        fixed (char* area = "Environment")
            PInvoke.SendMessageTimeout(HWND.HWND_BROADCAST, PInvoke.WM_SETTINGCHANGE, default, (nint)area, SEND_MESSAGE_TIMEOUT_FLAGS.SMTO_ABORTIFHUNG, 5000, out _);
    }
    #endregion

    #region Window messages
    /// <summary>
    /// Registers a new message type that can be sent to windows.
    /// </summary>
    /// <param name="message">A unique string used to identify the message type session-wide.</param>
    /// <returns>A unique ID number used to identify the message type session-wide.</returns>
    public static int RegisterWindowMessage([Localizable(false)] string message) => IsWindows ? (int)PInvoke.RegisterWindowMessage(message) : 0;

    /// <summary>
    /// Sends a message of a specific type to all windows in the current session.
    /// </summary>
    /// <param name="messageID">A unique ID number used to identify the message type session-wide.</param>
    public static void BroadcastMessage(int messageID)
    {
        if (!IsWindows) return;

        PInvoke.PostMessage(HWND.HWND_BROADCAST, (uint)messageID, default, default);
    }
    #endregion

    #region Restart Manager
    /// <summary>
    /// Registers the current application for automatic restart after updates or crashes.
    /// </summary>
    /// <param name="arguments">The command-line arguments to pass to the application on restart. Must not be empty!</param>
    public static void RegisterApplicationRestart(string arguments)
    {
        #region Sanity checks
        if (string.IsNullOrEmpty(arguments)) throw new ArgumentNullException(nameof(arguments));
        #endregion

        if (!IsWindowsVista) return;

        var ret = PInvoke.RegisterApplicationRestart(arguments, 0);
        if (ret.Failed) Log.Warn($"Failed to register application for restart with arguments: {arguments}");
    }

    /// <summary>
    /// Unregisters the current application for automatic restart after updates or crashes.
    /// </summary>
    public static void UnregisterApplicationRestart()
    {
        if (!IsWindowsVista) return;

        PInvoke.UnregisterApplicationRestart();
    }
    #endregion
}
