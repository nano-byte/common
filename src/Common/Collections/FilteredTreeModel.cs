// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.Collections;

/// <summary>
/// GUI toolkit-neutral logic for displaying <see cref="INamed"/> objects in a tree with incremental search.
/// An automatic hierarchy is generated based on a <see cref="Separator"/> character.
/// </summary>
/// <typeparam name="T">The type of <see cref="INamed"/> object to list.</typeparam>
public sealed class FilteredTreeModel<T> where T : INamed
{
    /// <summary>
    /// Raised when the tree needs to be rebuilt via <see cref="Build"/>, e.g., because <see cref="Entries"/> or <see cref="Filter"/> changed.
    /// </summary>
    public event Action? Changed;

    private void OnChanged() => Changed?.Invoke();

    /// <summary>
    /// Raised after <see cref="Changed"/> when a change to <see cref="Entries"/> caused <see cref="SelectedEntry"/> to be cleared.
    /// </summary>
    /// <remarks>Not raised for changes made via <see cref="SelectedEntry"/> or <see cref="Select"/>.</remarks>
    public event Action? SelectedEntryChanged;

    /// <summary>
    /// Raised after <see cref="Changed"/> when a change to <see cref="Entries"/> caused the content of <see cref="CheckedEntries"/> to change.
    /// </summary>
    /// <remarks>Not raised for changes made via <see cref="CheckedEntries"/> or <see cref="SetChecked"/>.</remarks>
    public event Action? CheckedEntriesChanged;

    private NamedCollection<T>? _entries;

    /// <summary>
    /// The objects to be listed in the tree.
    /// </summary>
    /// <remarks>Changes within the collection raise <see cref="Changed"/>, unless <see cref="TrackChanges"/> is <c>false</c>. Setting this clears <see cref="CheckedEntries"/>, but keeps <see cref="SelectedEntry"/> if the new collection contains an entry with the same name.</remarks>
    [SuppressMessage("Microsoft.Usage", "CA2227:CollectionPropertiesShouldBeReadOnly", Justification = "This model is supposed to represent a live and mutable collection")]
    public NamedCollection<T>? Entries
    {
        get => _entries;
        set
        {
            // Keep track of any changes within the collection
            _entries?.CollectionChanged -= OnCollectionChanged;
            _entries = value;
            if (TrackChanges) _entries?.CollectionChanged += OnCollectionChanged;

            OnEntriesChanged(checkedEntries: []);
        }
    }

    /// <summary>
    /// Controls whether changes within <see cref="Entries"/> are tracked.
    /// </summary>
    /// <remarks>Turn this off once the frontend is no longer in use, since <see cref="Entries"/> would otherwise keep it alive. Turning it on again catches up with any changes made in the meantime.</remarks>
    public bool TrackChanges
    {
        get;
        set
        {
            if (field == value) return;
            field = value;

            if (value)
            {
                _entries?.CollectionChanged += OnCollectionChanged;
                SyncEntries();
            }
            else _entries?.CollectionChanged -= OnCollectionChanged;
        }
    } = true;

    private void OnCollectionChanged(object sender) => SyncEntries();

    private void SyncEntries()
    {
        // Look up by name to handle cloned entries
        var checkedNames = new HashSet<string>(_checkedEntries.Select(x => x.Name));
        OnEntriesChanged([..(_entries ?? []).Where(x => checkedNames.Contains(x.Name))]);
    }

    private void OnEntriesChanged(HashSet<T> checkedEntries)
    {
        // Callers may still be enumerating the old set
        bool checkedEntriesChanged = !checkedEntries.SetEquals(_checkedEntries);
        _checkedEntries = checkedEntries;

        string? selectedName = SelectedEntry?.Name;
        SelectedEntry = (_entries ?? []).FirstOrDefault(x => x.Name == selectedName);
        bool selectedEntryChanged = SelectedEntry?.Name != selectedName;

        OnChanged();
        if (selectedEntryChanged) SelectedEntryChanged?.Invoke();
        if (checkedEntriesChanged) CheckedEntriesChanged?.Invoke();
    }

    /// <summary>
    /// The object currently selected; <c>null</c> for no selection.
    /// </summary>
    /// <remarks>
    /// Always included in the tree, even if it does not match the <see cref="Filter"/>. Does not raise <see cref="Changed"/>, since the frontend may want to scroll to the new selection when rebuilding.
    /// Cleared when the object is removed from <see cref="Entries"/>.
    /// </remarks>
    public T? SelectedEntry { get; set; }

    private HashSet<T> _checkedEntries = [];

    /// <summary>
    /// All objects currently marked with a check box.
    /// </summary>
    /// <remarks>
    /// Always included in the tree, even if they do not match the <see cref="Filter"/>. Does NOT create a defensive copy. Take care to only add valid elements when modifying. Rebuild the tree after changing.
    /// Objects removed from <see cref="Entries"/> are also removed here. Do not hold on to this collection, since changing <see cref="Entries"/> replaces it.
    /// </remarks>
    public ICollection<T> CheckedEntries => _checkedEntries;

    /// <summary>
    /// The character used to split <see cref="INamed.Name"/>s into tree levels.
    /// </summary>
    public char Separator
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            OnChanged();
        }
    } = Named.TreeSeparator;

    /// <summary>
    /// Text to search for in <see cref="INamed.Name"/>s; empty to show all entries.
    /// </summary>
    public string Filter
    {
        get;
        set
        {
            value ??= "";
            if (field == value) return;
            field = value;
            OnChanged();
        }
    } = "";

    /// <summary>Maps <see cref="FilteredTreeNode{T}.Key"/>s to nodes from the last <see cref="Build"/>.</summary>
    private readonly Dictionary<string, FilteredTreeNode<T>> _lookup = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The node representing <see cref="SelectedEntry"/>; <c>null</c> if there is none.
    /// </summary>
    /// <remarks>Determined by <see cref="Build"/> and updated by <see cref="Select"/>.</remarks>
    public FilteredTreeNode<T>? SelectedNode { get; private set; }

    /// <summary>
    /// Builds the filtered tree representation of <see cref="Entries"/>.
    /// </summary>
    /// <param name="expandedKeys">The <see cref="FilteredTreeNode{T}.Key"/>s of nodes expanded in the previous tree, to be expanded again.</param>
    /// <returns>The top-level nodes.</returns>
    public IReadOnlyList<FilteredTreeNode<T>> Build(IEnumerable<string>? expandedKeys = null)
    {
        _lookup.Clear();
        SelectedNode = null;
        var roots = new List<FilteredTreeNode<T>>();
        if (_entries == null) return roots;

        foreach (T entry in _entries)
        {
            // The currently selected entry is always visible
            // Note: Compare name to handle cloned entries
            if (SelectedEntry != null && entry.Name == SelectedEntry.Name)
            {
                SelectedEntry = entry; // Fix problems that might arise from using clones
                SelectedNode = Add(roots, entry);
            }
            // Checked entries are always visible, others only if they match the filter (if any)
            else if (_checkedEntries.Contains(entry) || Filter.Length == 0 || entry.Name.ContainsIgnoreCase(Filter))
                Add(roots, entry);
        }

        CheckFullyCheckedParents(roots);

        if (expandedKeys != null)
        {
            foreach (string key in expandedKeys)
                Find(key)?.Expanded = true;
        }

        // Automatically expand nodes based on the filtering
        if (Filter.Length != 0) ExpandMatches(roots, fullNameExpand: true);

        return roots;
    }

    /// <summary>
    /// Returns the node with a specific <see cref="FilteredTreeNode{T}.Key"/> from the last <see cref="Build"/>; <c>null</c> if there is none.
    /// </summary>
    public FilteredTreeNode<T>? Find(string key)
        => _lookup.TryGetValue(key, out var node) ? node : null;

    /// <summary>
    /// Adds a node for an entry, creating nodes for its parents if missing.
    /// </summary>
    private FilteredTreeNode<T> Add(List<FilteredTreeNode<T>> roots, T entry)
    {
        // Split into hierarchy levels
        string[] nameSplit = entry.Name.Split(Separator);

        // Start off at the top-level
        var subTree = roots;
        FilteredTreeNode<T>? parent = null;

        // Try to use existing nodes for parents, create new ones if missing
        string partialName = "";
        for (int i = 0; i < nameSplit.Length - 1; i++)
        {
            partialName += nameSplit[i];
            parent = GetOrAdd(subTree, partialName, nameSplit[i], parent);
            subTree = parent.ChildList;
            partialName += Separator;
        }

        // Create node for actual entry using last part as visible text
        var node = GetOrAdd(subTree, entry.Name, nameSplit[^1], parent);
        node.SetEntry(entry);
        if (_checkedEntries.Contains(entry)) node.Checked = true;
        return node;
    }

    private FilteredTreeNode<T> GetOrAdd(List<FilteredTreeNode<T>> subTree, string key, string text, FilteredTreeNode<T>? parent)
    {
        if (_lookup.TryGetValue(key, out var node)) return node;

        node = new(key, text, parent);
        subTree.Add(node);
        _lookup.Add(key, node);
        return node;
    }

    /// <summary>
    /// Checks intermediate nodes whose children are all checked, since only the entries themselves are remembered in <see cref="CheckedEntries"/>.
    /// </summary>
    /// <returns><c>true</c> if all nodes in <paramref name="subTree"/> are checked.</returns>
    private static bool CheckFullyCheckedParents(IEnumerable<FilteredTreeNode<T>> subTree)
    {
        bool allChecked = true;
        foreach (var node in subTree)
        {
            bool childrenChecked = node.Children.Count != 0 && CheckFullyCheckedParents(node.Children);
            if (childrenChecked && !node.IsEntry) node.Checked = true;
            allChecked &= node.Checked;
        }
        return allChecked;
    }

    /// <summary>
    /// Automatically expands nodes based on the <see cref="Filter"/>.
    /// </summary>
    /// <param name="subTree">The current nodes used in recursion.</param>
    /// <param name="fullNameExpand">Shall a search for the full name of a node allow it to be expanded?</param>
    private void ExpandMatches(IEnumerable<FilteredTreeNode<T>> subTree, bool fullNameExpand)
    {
        foreach (var node in subTree)
        {
            // Checked nodes and nodes with matches in the last part of their name (the displayed text) shall always be visible
            if (node.Checked || node.Text.ContainsIgnoreCase(Filter)) ExpandAncestors(node);

            // Parent nodes with full name match shall be expanded
            if (fullNameExpand && node.Key.ContainsIgnoreCase(Filter))
            {
                ExpandAncestors(node);
                node.Expanded = true;

                // ... but not beyond the first recursion level
                ExpandMatches(node.Children, fullNameExpand: false);
            }
            else ExpandMatches(node.Children, fullNameExpand);
        }
    }

    private static void ExpandAncestors(FilteredTreeNode<T> node)
    {
        for (var parent = node.Parent; parent != null; parent = parent.Parent)
            parent.Expanded = true;
    }

    /// <summary>
    /// Reports that the user has selected a different node.
    /// </summary>
    /// <param name="node">The newly selected node; <c>null</c> if nothing is selected.</param>
    /// <remarks>Sets <see cref="SelectedEntry"/> to <c>null</c> if <paramref name="node"/> is an intermediate node.</remarks>
    public void Select(FilteredTreeNode<T>? node)
    {
        SelectedNode = node;
        SelectedEntry = node is {IsEntry: true} ? node.Entry : default;
    }

    /// <summary>
    /// Reports that the user has checked or unchecked a node. Applies the same state to all its descendants and updates <see cref="CheckedEntries"/>.
    /// </summary>
    /// <remarks>The frontend needs to update the check boxes of the node's descendants to their new <see cref="FilteredTreeNode{T}.Checked"/> state.</remarks>
    public void SetChecked(FilteredTreeNode<T> node, bool value)
    {
        if (node == null) throw new ArgumentNullException(nameof(node));

        node.Checked = value;

        // Maintain a list of currently checked bottom-level entries
        if (node.IsEntry)
        {
            if (value) _checkedEntries.Add(node.Entry!);
            else _checkedEntries.Remove(node.Entry!);
        }

        // Checking a parent will check all its children
        foreach (var child in node.Children)
            SetChecked(child, value);
    }
}
