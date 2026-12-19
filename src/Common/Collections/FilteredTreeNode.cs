// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.Collections;

/// <summary>
/// A single node in a <see cref="FilteredTreeModel{T}"/>.
/// </summary>
/// <typeparam name="T">The type of <see cref="INamed"/> object listed.</typeparam>
public sealed class FilteredTreeNode<T>(string key, string text, FilteredTreeNode<T>? parent)
    where T : INamed
{
    /// <summary>
    /// The accumulated full name, which uniquely identifies the node (case-insensitive).
    /// </summary>
    public string Key { get; } = key;

    /// <summary>
    /// The text to display for this node: the last part of the <see cref="Key"/>.
    /// </summary>
    public string Text { get; } = text;

    /// <summary>
    /// Indicates whether this node represents an entry rather than only being an intermediate hierarchy level.
    /// </summary>
    public bool IsEntry { get; private set; }

    /// <summary>
    /// The entry this node represents; <c>null</c> or <c>default</c> for intermediate hierarchy nodes.
    /// </summary>
    /// <seealso cref="IsEntry"/>
    public T? Entry { get; private set; }

    internal void SetEntry(T entry)
    {
        Entry = entry;
        IsEntry = true;
    }

    /// <summary>
    /// The parent node; <c>null</c> for top-level nodes.
    /// </summary>
    public FilteredTreeNode<T>? Parent { get; } = parent;

    internal List<FilteredTreeNode<T>> ChildList { get; } = [];

    /// <summary>
    /// The child nodes.
    /// </summary>
    public IReadOnlyList<FilteredTreeNode<T>> Children => ChildList;

    /// <summary>
    /// Indicates whether this node's check box is checked.
    /// </summary>
    public bool Checked { get; internal set; }

    /// <summary>
    /// Indicates whether this node should be expanded, to restore the previous state or to show matches for the <see cref="FilteredTreeModel{T}.Filter"/>.
    /// </summary>
    public bool Expanded { get; internal set; }

    /// <inheritdoc/>
    public override string ToString() => Key;
}
