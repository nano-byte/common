// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Runtime.Versioning;
using NanoByte.Common.Native;
using NanoByte.Common.Threading;

namespace NanoByte.Common.Storage;

/// <summary>
/// Provides a temporary path to write to and atomically inserts it at the destination location on disposal (if <see cref="Commit"/> was called).
/// </summary>
/// <example><code>
/// using (var atomic = new AtomicWrite(filePath))
/// {
///     File.WriteAllBytes(atomic.WritePath, fileData);
///     atomic.Commit();
/// }
/// </code></example>
/// <remarks>On Unixoid systems, the permissions of an existing file at the destination are kept. Executable bits set on <see cref="WritePath"/> are added.</remarks>
/// <seealso cref="AtomicRead"/>
[MustDisposeResource]
public sealed class AtomicWrite : IDisposable
{
    /// <summary>
    /// The file path of the final destination.
    /// </summary>
    public string DestinationPath { get; }

    /// <summary>
    /// The temporary file path to write to.
    /// </summary>
    public string WritePath { get; }

    /// <summary>
    /// <c>true</c> if <see cref="Commit"/> has been called.
    /// </summary>
    public bool IsCommitted { get; private set; }

    /// <summary>
    /// Prepares an atomic write operation.
    /// </summary>
    /// <param name="path">The file path of the final destination.</param>
    public AtomicWrite([Localizable(false)] string path)
    {
        DestinationPath = path ?? throw new ArgumentNullException(nameof(path));

        // Make sure the containing directory exists
        string directory = Paths.Parent(path);
        if (!Directory.Exists(directory)) Directory.CreateDirectory(directory);

        // Prepend random string for temp file name
        WritePath = $"{directory}{Path.DirectorySeparatorChar}temp.{Path.GetRandomFileName()}.{Paths.FileName(path)}";
    }

    /// <summary>
    /// Allows the new file to be deployed upon <see cref="Dispose"/>.
    /// </summary>
    public void Commit() => IsCommitted = true;

    /// <summary>
    /// Replaces <see cref="DestinationPath"/> with the contents of <see cref="WritePath"/>.
    /// </summary>
    public void Dispose()
    {
        if (!File.Exists(WritePath)) return;

        try
        {
            if (!IsCommitted) return;
#if NET
            if (UnixUtils.IsUnix && File.Exists(DestinationPath)) CopyPermissions();
#endif

            using (Lock(DestinationPath))
                FileUtils.Replace(WritePath, DestinationPath);
        }
        finally
        {
            File.Delete(WritePath);
        }
    }

#if NET
    /// <summary>
    /// Applies the permissions of the existing file at <see cref="DestinationPath"/> to <see cref="WritePath"/>.
    /// </summary>
    [SupportedOSPlatform("linux"), SupportedOSPlatform("freebsd"), SupportedOSPlatform("macos")]
    private void CopyPermissions()
    {
        const UnixFileMode executable = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
        try
        {
            var existingMode = File.GetUnixFileMode(DestinationPath) & (UnixFileMode)0b111_111_111;
            File.SetUnixFileMode(WritePath, existingMode | (File.GetUnixFileMode(WritePath) & executable));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Debug($"Unable to set permissions for '{WritePath}'. Probably not supported by the file system.", ex);
        }
    }
#endif

    [MustDisposeResource]
    internal static IDisposable Lock(string path)
        => UnixUtils.IsUnix
            ? new Disposable(() => {})
            : new MutexLock(GetMutexName(path));

    /// <summary>
    /// Gets the name of the mutex used to synchronize access to a file on Windows. Independent of how the path is spelled.
    /// </summary>
    /// <exception cref="IOException">The <paramref name="path"/> contains invalid characters.</exception>
    internal static string GetMutexName(string path)
        => "atomic-file-" + Paths.Absolute(path).ToUpperInvariant().GetStableHashCode();
}

