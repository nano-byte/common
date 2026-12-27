// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Security;
using NanoByte.Common.Tasks;

namespace NanoByte.Common.Storage;

/// <summary>
/// Recursively iterates over all elements in a directory.
/// </summary>
/// <param name="path">The path of the directory to read.</param>
public abstract class ReadDirectoryBase([Localizable(false)] string path) : TaskBase
{
    /// <summary>
    /// The directory to read.
    /// </summary>
    protected readonly DirectoryInfo Source = new(Paths.Absolute(path));

    /// <inheritdoc/>
    protected override bool UnitsByte => true;

    /// <summary>
    /// Controls whether to follow symlinks.
    /// </summary>
    public bool FollowSymlinks { get; init; }

    /// <inheritdoc/>
    protected override void Execute()
    {
        var files = new List<FileInfo>();
        var directories = new List<DirectoryInfo>();

        State = TaskState.Header;
        try
        {
            EnumerateElements(Source, files, directories);
        }
        #region Error handling
        catch (ArgumentException ex)
        {
            // Wrap exception since only certain exception types are allowed
            throw new IOException(ex.Message, ex);
        }
        catch (SecurityException ex)
        {
            // Wrap exception since only certain exception types are allowed
            throw new UnauthorizedAccessException(ex.Message, ex);
        }
        #endregion
        UnitsTotal = files.Sum(file => file.Length);

        State = TaskState.Data;

        foreach (var directory in directories)
        {
            CancellationToken.ThrowIfCancellationRequested();
            HandleDirectory(directory);
        }

        var knownFiles = new Dictionary<(ulong Device, long FileID), FileInfo>();
        foreach (var file in files)
        {
            CancellationToken.ThrowIfCancellationRequested();
            HandleFile(file, TryFindHardlink(file, knownFiles));
            UnitsProcessed += file.Length;
        }

        State = TaskState.Complete;
    }

    private static FileInfo? TryFindHardlink(FileInfo file, IDictionary<(ulong Device, long FileID), FileInfo> knownFiles)
    {
        // Getting the file ID of a symlink would follow it and return the ID of its target (or fail if it points to a directory)
        if (file.Attributes.HasFlag(FileAttributes.ReparsePoint)) return null;

        (ulong Device, long FileID) identity;
        try
        {
            identity = FileUtils.GetFileIdentity(file.FullName);
        }
        catch (IOException)
        {
            return null;
        }

        if (knownFiles.TryGetValue(identity, out var existingFile))
            return existingFile;
        else
        {
            knownFiles.Add(identity, file);
            return null;
        }
    }

    private void EnumerateElements(DirectoryInfo directory, List<FileInfo> files, ICollection<DirectoryInfo> directories)
    {
        CancellationToken.ThrowIfCancellationRequested();

        files.AddRange(directory.GetFiles());
        foreach (var subDir in directory.GetDirectories())
        {
            directories.Add(subDir);
            if (FollowSymlinks || !FileUtils.IsSymlink(subDir.FullName))
                EnumerateElements(subDir, files, directories);
        }
    }

    /// <summary>
    /// Called once for every sub-directory below <see cref="Source"/>.
    /// </summary>
    /// <param name="directory">The directory to handle.</param>
    protected abstract void HandleDirectory(DirectoryInfo directory);

    /// <summary>
    /// Called once for every file below <see cref="Source"/>.
    /// </summary>
    /// <param name="file">The file to handle.</param>
    /// <param name="hardlinkTarget">A previously handled file that is hardlinked to <paramref name="file"/>. May be <c>null</c>.</param>
    protected abstract void HandleFile(FileInfo file, FileInfo? hardlinkTarget = null);
}
