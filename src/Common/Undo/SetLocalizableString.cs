// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.Undo;

/// <summary>
/// An undo command that sets a <see cref="LocalizableString"/> in a <see cref="LocalizableStringCollection"/>.
/// </summary>
/// <param name="collection">The collection to be modified.</param>
/// <param name="element">The entry to be set in the <paramref name="collection"/>.</param>
public sealed class SetLocalizableString(LocalizableStringCollection collection, LocalizableString element) : SimpleCommand
{
    /// <summary>
    /// The collection to be modified.
    /// </summary>
    private readonly LocalizableStringCollection _collection = collection;

    /// <summary>
    /// The element to be added or removed from <see cref="_collection"/>.
    /// </summary>
    private readonly LocalizableString _entry = element;

    /// <summary>
    /// The entries replaced by <see cref="OnExecute"/> with their original positions, in ascending order.
    /// </summary>
    private readonly List<(int Index, LocalizableString Entry)> _previousEntries = [];

    /// <summary>
    /// Sets the entry in the collection.
    /// </summary>
    protected override void OnExecute()
    {
        _previousEntries.Clear();
        for (int i = 0; i < _collection.Count; i++)
        {
            if (_entry.Language.Equals(_collection[i].Language))
                _previousEntries.Add((i, _collection[i]));
        }

        _collection.Set(_entry.Language, _entry.Value);
    }

    /// <summary>
    /// Restores the original entries in the collection.
    /// </summary>
    protected override void OnUndo()
    {
        _collection.Set(_entry.Language, null);
        foreach (var (index, entry) in _previousEntries)
            _collection.Insert(index, entry);
    }
}
