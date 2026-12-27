// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.Storage;

/// <summary>
/// Contains test methods for <see cref="MoveDirectory"/>.
/// </summary>
public class MoveDirectoryTest
{
    /// <summary>
    /// Ensures <see cref="MoveDirectory"/> correctly moves a directories from one location to another.
    /// </summary>
    [Fact]
    public void Normal()
    {
        using var source = CopyDirectoryTest.CreateTestDir();

        using var destination = new TemporaryDirectory("unit-tests");
        Directory.Delete(destination);

        new MoveDirectory(source, destination).Run(TestContext.Current.CancellationToken);
        File.Exists(Path.Combine(destination, "subdir", "file")).Should().BeTrue();
        File.GetLastWriteTimeUtc(Path.Combine(destination, "subdir", "file"))
            .Should().Be(new DateTime(2000, 1, 1), because: "Last-write time for copied file");

        Directory.Exists(source).Should().BeFalse(because: "Original directory should be gone after move");
    }

    /// <summary>
    /// Ensures <see cref="MoveDirectory"/> refuses to move a directory into itself.
    /// </summary>
    [Theory]
    [InlineData("subdir", false)]
    [InlineData("subdir", true)]
    [InlineData("new", false)]
    [InlineData("new/nested", true)]
    public void RejectDestinationInsideSource(string destination, bool overwrite)
    {
        using var source = CopyDirectoryTest.CreateTestDir();

        new MoveDirectory(source, Path.Combine(source, destination)) {Overwrite = overwrite}
           .Invoking(x => x.Run(TestContext.Current.CancellationToken))
           .Should().Throw<IOException>();

        AssertUntouched(source);
    }

    /// <summary>
    /// Ensures <see cref="MoveDirectory"/> can move the contents of a directory to its parent directory.
    /// </summary>
    [Fact]
    public void MoveToParent()
    {
        using var tempDir = CopyDirectoryTest.CreateTestDir();

        new MoveDirectory(Path.Combine(tempDir, "subdir"), tempDir) {Overwrite = true}.Run(TestContext.Current.CancellationToken);

        Directory.GetFileSystemEntries(tempDir).Should().Equal(Path.Combine(tempDir, "file"));
    }

    /// <summary>
    /// Ensures <see cref="MoveDirectory"/> refuses to move contents to a parent directory if they would end up in the source again.
    /// </summary>
    [Fact]
    public void RejectMoveToParentWithSameName()
    {
        using var tempDir = CopyDirectoryTest.CreateTestDir();
        string nestedFile = Path.Combine(tempDir, "subdir", "subdir", "file2");
        Directory.CreateDirectory(Path.GetDirectoryName(nestedFile)!);
        File.WriteAllText(nestedFile, "B");

        new MoveDirectory(Path.Combine(tempDir, "subdir"), tempDir) {Overwrite = true}
           .Invoking(x => x.Run(TestContext.Current.CancellationToken))
           .Should().Throw<IOException>();

        File.ReadAllText(Path.Combine(tempDir, "subdir", "file")).Should().Be("A");
        File.ReadAllText(nestedFile).Should().Be("B");
    }

    private static void AssertUntouched(string source)
    {
        Directory.GetFileSystemEntries(source, "*", SearchOption.AllDirectories)
                 .Should().BeEquivalentTo(Path.Combine(source, "subdir"), Path.Combine(source, "subdir", "file"));
        File.ReadAllText(Path.Combine(source, "subdir", "file")).Should().Be("A");
    }

    /// <summary>
    /// Ensures <see cref="MoveDirectory"/> keeps the source if file names collide at the destination, e.g., when moving to a case-insensitive file system.
    /// </summary>
    [Fact]
    public void KeepSourceOnCollision()
    {
        using var source = new TemporaryDirectory("unit-tests");
        File.WriteAllText(Path.Combine(source, "file1"), "A");
        File.WriteAllText(Path.Combine(source, "file2"), "B");

        using var destination = new TemporaryDirectory("unit-tests");

        new CollidingMoveDirectory(source, destination)
           .Invoking(x => x.Run(TestContext.Current.CancellationToken))
           .Should().Throw<IOException>();

        new[] {source.Path, destination.Path}
           .SelectMany(Directory.GetFiles).Select(File.ReadAllText)
           .Should().Contain(["A", "B"], because: "Should not lose any files");
    }

    /// <summary>
    /// Simulates a file system where the file names <c>file1</c> and <c>file2</c> collide with each other.
    /// </summary>
    private class CollidingMoveDirectory(string sourcePath, string destinationPath) : MoveDirectory(sourcePath, destinationPath)
    {
        protected override void CopyFile(FileInfo sourceFile, FileInfo destinationFile)
        {
            string directory = destinationFile.DirectoryName!;
            base.CopyFile(sourceFile, destinationFile);
            foreach (string name in new[] {"file1", "file2"})
            {
                string path = Path.Combine(directory, name);
                if (!File.Exists(path)) File.WriteAllText(path, "collision");
            }
        }
    }
}
