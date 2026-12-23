// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.Undo;

/// <summary>
/// An undo command that adds an element to a collection.
/// </summary>
/// <param name="collection">The collection to be modified.</param>
/// <param name="element">The element to be added to <paramref name="collection"/>.</param>
/// <typeparam name="T">The type of elements the collection contains.</typeparam>
[SuppressMessage("Microsoft.Naming", "CA1711:IdentifiersShouldNotHaveIncorrectSuffix", Justification = "The complete name is not ambiguous.")]
public sealed class AddToCollection<T>(ICollection<T> collection, T element) : CollectionCommand<T>(collection, element)
    where T : notnull
{
    private bool _added;

    /// <summary>
    /// Adds the element to the collection.
    /// </summary>
    protected override void OnExecute()
    {
        // Some collections (e.g., sets) silently ignore duplicates, in which case there is nothing to undo
        int previousCount = Collection.Count;
        Collection.Add(Element);
        _added = Collection.Count != previousCount;
    }

    /// <summary>
    /// Removes the element from the collection.
    /// </summary>
    protected override void OnUndo()
    {
        if (!_added) return;

        // Remove the instance that was added, rather than an earlier element that is equal by value
        if (Collection is IList<T> list)
        {
            // Search backwards, because new elements are usually added at the end
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (IsElement(list[i]))
                {
                    list.RemoveAt(i);
                    return;
                }
            }
        }

        Collection.Remove(Element);
    }

    private bool IsElement(T other)
        => typeof(T).IsValueType
            ? EqualityComparer<T>.Default.Equals(other, Element)
            : ReferenceEquals(other, Element);
}

/// <summary>
/// Factory methods for <see cref="AddToCollection{T}"/>.
/// </summary>
public static class AddToCollection
{
    /// <summary>
    /// Creates a new add to collection command.
    /// </summary>
    /// <param name="collection">The collection to be modified.</param>
    /// <param name="element">The element to be added to <paramref name="collection"/>.</param>
    /// <typeparam name="T">The type of elements the collection contains.</typeparam>
    public static AddToCollection<T> For<T>(ICollection<T> collection, T element)
        where T : notnull
        => new(collection, element);
}
