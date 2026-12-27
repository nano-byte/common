// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.Storage;

/// <summary>
/// Moves the content of a directory to a new location preserving file timestamps, symlinks and hard links.
/// </summary>
/// <param name="sourcePath">The path of source directory. Must exist!</param>
/// <param name="destinationPath">The path of the target directory. May exist. Must not be the same as or inside <paramref name="sourcePath"/>.</param>
/// <exception cref="ArgumentException"><paramref name="sourcePath"/> and <paramref name="destinationPath"/> are equal.</exception>
public class MoveDirectory([Localizable(false)] string sourcePath, [Localizable(false)] string destinationPath)
    : CopyDirectory(sourcePath, destinationPath)
{
    /// <inheritdoc/>
    protected override void Execute()
    {
        RejectMoveIntoSource();

        base.Execute();

        Source.Delete(recursive: true);
    }

    /// <summary>
    /// Ensures that no files would be moved to a location inside the source, because they would then be deleted together with the source.
    /// </summary>
    /// <exception cref="IOException">Files would be moved to a location inside the source.</exception>
    private void RejectMoveIntoSource()
    {
        // Only compares paths, does not detect links leading into the source
        if (!Paths.IsBreakout(Destination.RelativeTo(Source)))
            throw new IOException($"Cannot move directory '{Source.FullName}' into itself: {Destination.FullName}");

        // When moving to a parent directory the source may contain a directory that would end up at the location of the source itself
        string sourceInDestination = Source.RelativeTo(Destination);
        if (!Paths.IsBreakout(sourceInDestination) && Directory.Exists(Paths.Combine(Source.FullName, sourceInDestination)))
            throw new IOException($"Cannot move contents of directory '{Source.FullName}' to '{Destination.FullName}' because it contains a directory with its own name: {sourceInDestination}");
    }

    /// <inheritdoc/>
    private protected override void HandleCollision(FileInfo sourceFile, FileInfo destinationFile)
        => throw new IOException($"Cannot move file '{sourceFile.FullName}' because '{destinationFile.FullName}' already exists"); // Skipping the file would cause it to be deleted together with the source

    /// <inheritdoc/>
    protected override void CopyFile(FileInfo sourceFile, FileInfo destinationFile)
    {
        if (Overwrite && destinationFile.Exists) destinationFile.Delete();
        sourceFile.MoveTo(destinationFile.FullName);
    }
}
