// Copyright Bastian Eicher
// Licensed under the MIT License

using NanoByte.Common.Native;

namespace NanoByte.Common.Storage;

/// <summary>
/// Copies the content of a directory to a new location preserving file timestamps, symlinks and hard links.
/// </summary>
/// <param name="sourcePath">The path of source directory. Must exist!</param>
/// <param name="destinationPath">The path of the target directory. Must not be the same as <paramref name="sourcePath"/>. May be a subdirectory of <paramref name="sourcePath"/>.</param>
/// <exception cref="ArgumentException"><paramref name="sourcePath"/> and <paramref name="destinationPath"/> are equal.</exception>
public class CopyDirectory(
    [Localizable(false)] string sourcePath,
    [Localizable(false)] string destinationPath)
    : ReadDirectoryBase(sourcePath)
{
    /// <summary>
    /// The directory to copy to.
    /// </summary>
    private protected readonly DirectoryInfo Destination = new(Paths.AreEqual(sourcePath, destinationPath)
        ? throw new ArgumentException(Resources.SourceDestinationEqual)
        : destinationPath);

    /// <inheritdoc/>
    public override string Name => Resources.CopyFiles;

    /// <inheritdoc/>
    protected override bool UnitsByte => true;

    /// <summary>
    /// Overwrite existing files and directories at the destination path. This will even replace read-only files!
    /// </summary>
    public bool Overwrite { get; init; }

    /// <inheritdoc />
    protected override void Execute()
    {
        if (Destination.Exists)
        { // Fail if overwrite is off but the target directory already exists and contains elements
            if (!Overwrite && Destination.GetFileSystemInfos().Length > 0)
                throw new IOException(Resources.DestinationDirExist);
        }
        else Destination.Create();

        base.Execute();
    }

    /// <inheritdoc/>
    protected override void HandleDirectory(DirectoryInfo directory)
    {
        if (!FollowSymlinks && directory.IsSymlink(out string? symlinkTarget))
            CreateSymlink(PathInDestination(directory), symlinkTarget, directory: true); // The target may not exist at the destination yet
        else
            Directory.CreateDirectory(PathInDestination(directory));
    }

    /// <inheritdoc/>
    protected override void HandleFile(FileInfo file, FileInfo? hardlinkTarget = null)
    {
        var destinationFile = new FileInfo(PathInDestination(file));
        if (destinationFile.Exists)
        {
            if (!Overwrite)
            {
                HandleCollision(file, destinationFile);
                return;
            }
            try
            {
                destinationFile.Attributes &= ~(FileAttributes.ReadOnly | FileAttributes.Hidden);
            }
            #region Error handling
            catch (ArgumentException ex)
            {
                // The .NET BCL implementation of FileSystemInfo.Attributes_set raises ArgumentException instead of UnauthorizedAccessException for ERROR_ACCESS_DENIED
                throw new UnauthorizedAccessException(ex.Message, ex);
            }
            #endregion
        }

        if (hardlinkTarget != null)
        {
            if (Overwrite) DeleteFileOrLink(destinationFile.FullName);
            FileUtils.CreateHardlink(destinationFile.FullName, PathInDestination(hardlinkTarget));
        }
        else
        {
            if (!FollowSymlinks && file.IsSymlink(out string? symlinkTarget))
                CreateSymlink(destinationFile.FullName, symlinkTarget);
            else
                CopyFile(file, destinationFile);
        }
    }

    /// <summary>
    /// Called when <see cref="Overwrite"/> is <c>false</c> and a file already exists at the destination, e.g., because names collide on a case-insensitive file system. The file is skipped after this returns.
    /// </summary>
    private protected virtual void HandleCollision(FileInfo sourceFile, FileInfo destinationFile) {}

    /// <summary>
    /// Copies a single file from one location to another. Can be overridden to modify the copying behavior.
    /// </summary>
    /// <exception cref="IOException">A problem occurred while copying the file.</exception>
    /// <exception cref="UnauthorizedAccessException">Read access to the <paramref name="sourceFile"/> or write access to the <paramref name="destinationFile"/> is not permitted.</exception>
    protected virtual void CopyFile(FileInfo sourceFile, FileInfo destinationFile)
    {
        sourceFile.CopyTo(destinationFile.FullName, Overwrite);

        destinationFile.Refresh();
        destinationFile.Attributes &= ~(FileAttributes.ReadOnly | FileAttributes.Hidden);
        destinationFile.LastWriteTimeUtc = sourceFile.LastWriteTimeUtc;
    }

    /// <summary>
    /// Creates a symbolic link.
    /// </summary>
    /// <param name="linkPath">The path of the link to create.</param>
    /// <param name="linkTarget">The path of the existing file or directory to point to (relative to <paramref name="linkPath"/>).</param>
    /// <param name="directory"><c>true</c> for a directory symlink; <c>null</c> to auto-detect.</param>
    /// <exception cref="IOException">A problem occurred while creating the symlink.</exception>
    /// <exception cref="UnauthorizedAccessException">Write access to the <paramref name="linkPath"/> is not permitted.</exception>
    private void CreateSymlink([Localizable(false)] string linkPath, [Localizable(false)] string linkTarget, bool? directory = null)
    {
        if (Overwrite) DeleteFileOrLink(linkPath);
        FileUtils.CreateSymlink(linkPath, linkTarget, directory);
    }

    /// <summary>
    /// Deletes a file, symlink or junction without touching the target of links. Does nothing for missing files.
    /// </summary>
    /// <exception cref="IOException">A problem occurred while deleting the file.</exception>
    /// <exception cref="UnauthorizedAccessException">Write access to the <paramref name="path"/> is not permitted or it is an actual directory.</exception>
    private static void DeleteFileOrLink([Localizable(false)] string path)
    {
        if (WindowsUtils.IsWindowsNT && Directory.Exists(path) && new DirectoryInfo(path).IsDirectoryLink())
            Directory.Delete(path, recursive: false);
        else
            File.Delete(path);
    }

    private string PathInDestination(FileSystemInfo element)
        => Paths.Combine(Destination.FullName, element.RelativeTo(Source));
}
