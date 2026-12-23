// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.Undo;

/// <summary>
/// An undo command that removes an element from a collection.
/// </summary>
/// <param name="collection">The collection to be modified.</param>
/// <param name="element">The element to be removed from <paramref name="collection"/>.</param>
/// <typeparam name="T">The type of elements the collection contains.</typeparam>
[SuppressMessage("Microsoft.Naming", "CA1711:IdentifiersShouldNotHaveIncorrectSuffix", Justification = "The complete name is not ambiguous.")]
public sealed class RemoveFromCollection<T>(ICollection<T> collection, T element) : CollectionCommand<T>(collection, element)
    where T : notnull
{
    private int _index = -1;
    private bool _removed;
    private T _removedElement = element;

    /// <summary>
    /// Removes the element from the collection.
    /// </summary>
    protected override void OnExecute()
    {
        // Remember the position so OnUndo can restore the element to its original index
        // instead of appending it to the end.
        if (Collection is IList<T> list)
        {
            if (_index < 0) _index = list.IndexOfByReference(Element);
            if (_index < 0) _index = list.IndexOf(Element); // Fall back to an element that is equal by value
            if (_index >= 0)
            {
                _removedElement = list[_index];
                list.RemoveAt(_index);
                _removed = true;
                return;
            }
        }

        _removed = Collection.Remove(Element);
    }

    /// <summary>
    /// Adds the element back to the collection.
    /// </summary>
    protected override void OnUndo()
    {
        if (!_removed) return;

        if (_index >= 0 && Collection is IList<T> list) list.Insert(_index, _removedElement);
        else Collection.Add(_removedElement);
    }
}

/// <summary>
/// Factory methods for <see cref="RemoveFromCollection{T}"/>.
/// </summary>
public static class RemoveFromCollection
{
    /// <summary>
    /// Creates a new remove from collection command.
    /// </summary>
    /// <param name="collection">The collection to be modified.</param>
    /// <param name="element">The element to be removed from <paramref name="collection"/>.</param>
    /// <typeparam name="T">The type of elements the collection contains.</typeparam>
    public static RemoveFromCollection<T> For<T>(ICollection<T> collection, T element)
        where T : notnull
        => new(collection, element);
}
