// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.Undo;

/// <summary>
/// Contains test methods for <see cref="AddToCollection{T}"/> and <see cref="RemoveFromCollection{T}"/>.
/// </summary>
public class CollectionTest
{
    [Fact]
    public void TestAddToCollection()
    {
        var collection = new List<string> {"a", "b", "c"};
        var command = new AddToCollection<string>(collection, "d");

        command.Execute();
        collection.Should().Contain("d");

        command.Undo();
        collection.Should().NotContain("d");
    }

    [Fact]
    public void TestRemoveFromCollection()
    {
        var collection = new List<string> {"a", "b", "c"};
        var command = new RemoveFromCollection<string>(collection, "b");

        command.Execute();
        collection.Should().Contain("a");
        collection.Should().NotContain("b");
        collection.Should().Contain("c");

        command.Undo();
        collection.Should().Contain("a");
        collection.Should().Contain("b");
        collection.Should().Contain("c");
    }

    /// <summary>
    /// Makes sure <see cref="RemoveFromCollection{T}"/> restores the original position when undoing.
    /// </summary>
    [Fact]
    public void TestRemoveFromCollectionRestoresPosition()
    {
        var collection = new List<string> {"a", "b", "c"};
        var command = new RemoveFromCollection<string>(collection, "b");

        command.Execute();
        collection.Should().Equal("a", "c");

        command.Undo();
        collection.Should().Equal("a", "b", "c");

        command.Execute();
        collection.Should().Equal("a", "c");
    }

    /// <summary>
    /// Makes sure undoing <see cref="AddToCollection{T}"/> removes the added instance rather than an earlier one that is equal by value.
    /// </summary>
    [Fact]
    public void TestAddToCollectionUndoRemovesSpecificInstance()
    {
        var existing = new LocalizableString {Value = "x"};
        var other = new LocalizableString {Value = "y"};
        var added = new LocalizableString {Value = "x"};
        var collection = new List<LocalizableString> {existing, other};
        var command = new AddToCollection<LocalizableString>(collection, added);

        for (int i = 0; i < 2; i++) // Undo and redo
        {
            command.Execute();
            collection.Should().HaveCount(3);
            collection[0].Should().BeSameAs(existing);
            collection[2].Should().BeSameAs(added);

            command.Undo();
            collection.Should().HaveCount(2);
            collection[0].Should().BeSameAs(existing);
            collection[1].Should().BeSameAs(other);
        }
    }

    /// <summary>
    /// Makes sure undoing <see cref="AddToCollection{T}"/> preserves the order when the same instance was already in the list.
    /// </summary>
    [Fact]
    public void TestAddToCollectionUndoSameInstance()
    {
        var collection = new List<string> {"a", "b"};
        var command = new AddToCollection<string>(collection, "a");

        command.Execute();
        collection.Should().Equal("a", "b", "a");

        command.Undo();
        collection.Should().Equal("a", "b");
    }

    /// <summary>
    /// Makes sure undoing <see cref="AddToCollection{T}"/> preserves the order when the list already contained the same value.
    /// </summary>
    [Fact]
    public void TestAddToCollectionUndoValueType()
    {
        var collection = new List<int> {1, 2};
        var command = new AddToCollection<int>(collection, 1);

        command.Execute();
        collection.Should().Equal(1, 2, 1);

        command.Undo();
        collection.Should().Equal(1, 2);
    }

    /// <summary>
    /// Makes sure <see cref="AddToCollection{T}"/> works with collections that are not lists.
    /// </summary>
    [Fact]
    public void TestAddToCollectionSet()
    {
        var collection = new HashSet<string> {"a"};
        var command = new AddToCollection<string>(collection, "b");

        command.Execute();
        collection.Should().BeEquivalentTo("a", "b");

        command.Undo();
        collection.Should().BeEquivalentTo("a");
    }

    /// <summary>
    /// Makes sure undoing <see cref="AddToCollection{T}"/> does not remove a preexisting element if a set ignored the added duplicate.
    /// </summary>
    [Fact]
    public void TestAddToCollectionSetDuplicate()
    {
        var collection = new HashSet<string> {"a"};
        var command = new AddToCollection<string>(collection, "a");

        command.Execute();
        command.Undo();
        collection.Should().BeEquivalentTo("a");
    }

    /// <summary>
    /// Makes sure <see cref="RemoveFromCollection{T}"/> targets the specific instance passed to it, even when the list contains another element that is equal by value.
    /// </summary>
    [Fact]
    public void TestRemoveFromCollectionSpecificInstance()
    {
        var first = new LocalizableString {Value = "x"};
        var second = new LocalizableString {Value = "x"};
        var collection = new List<LocalizableString> {first, second};
        var command = new RemoveFromCollection<LocalizableString>(collection, second);

        for (int i = 0; i < 2; i++) // Undo and redo
        {
            command.Execute();
            collection.Should().ContainSingle().Which.Should().BeSameAs(first);

            command.Undo();
            collection.Should().HaveCount(2);
            collection[0].Should().BeSameAs(first);
            collection[1].Should().BeSameAs(second);
        }
    }

    /// <summary>
    /// Makes sure undoing <see cref="RemoveFromCollection{T}"/> restores the original instance and position when the element was only matched by value.
    /// </summary>
    [Fact]
    public void TestRemoveFromCollectionMatchedByValue()
    {
        var existing = new LocalizableString {Value = "x"};
        var other = new LocalizableString {Value = "y"};
        var collection = new List<LocalizableString> {existing, other};
        var command = new RemoveFromCollection<LocalizableString>(collection, new LocalizableString {Value = "x"});

        command.Execute();
        collection.Should().ContainSingle().Which.Should().BeSameAs(other);

        command.Undo();
        collection.Should().HaveCount(2);
        collection[0].Should().BeSameAs(existing);
        collection[1].Should().BeSameAs(other);
    }

    /// <summary>
    /// Makes sure undoing <see cref="RemoveFromCollection{T}"/> does not add an element that was not there to begin with.
    /// </summary>
    [Fact]
    public void TestRemoveFromCollectionMissing()
    {
        foreach (var collection in new ICollection<string>[] {new List<string> {"a"}, new HashSet<string> {"a"}})
        {
            var command = new RemoveFromCollection<string>(collection, "b");

            command.Execute();
            command.Undo();
            collection.Should().Equal("a");
        }
    }
}
