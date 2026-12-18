// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.EtoControls;

/// <summary>
/// Cross-platform implementation of <see cref="FilteredTreeView{T}"/> based on a <see cref="TreeGridView"/>.
/// </summary>
/// <typeparam name="T">The type of <see cref="INamed"/> object to list.</typeparam>
internal sealed class TreeGridFilteredTreeView<T> : IFilteredTreeView<T> where T : INamed
{
    #region Events
    /// <inheritdoc/>
    public event EventHandler? SelectedEntryChanged;

    private void OnSelectedEntryChanged()
    {
        if (!_suppressEvents) SelectedEntryChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc/>
    public event EventHandler? SelectionConfirmed;

    private void OnSelectionConfirmed()
    {
        // Only confirm if the user actually selected something
        if (!_suppressEvents && SelectionConfirmed != null && _selectedEntry != null) SelectionConfirmed(this, EventArgs.Empty);
    }

    /// <inheritdoc/>
    public event EventHandler? CheckedEntriesChanged;

    private void OnCheckedEntriesChanged()
    {
        if (!_suppressEvents) CheckedEntriesChanged?.Invoke(this, EventArgs.Empty);
    }
    #endregion

    #region Variables
    /// <summary>Suppress the execution of <see cref="SelectedEntryChanged"/>.</summary>
    private bool _suppressEvents;

    private readonly SearchBox _searchBox;
    private readonly TreeGridView _treeView;

    /// <summary>Maps accumulated partial names to tree nodes within the current <see cref="UpdateList"/> pass.</summary>
    private readonly Dictionary<string, Node> _lookup = [];

    private Font? _boldFont;
    #endregion

    #region Properties
    /// <inheritdoc/>
    public Control Control { get; }

    /// <inheritdoc/>
    public bool ShowSearchBox { get => _searchBox.Visible; set => _searchBox.Visible = value; }

    private NamedCollection<T>? _nodes;

    /// <inheritdoc/>
    public NamedCollection<T>? Nodes
    {
        get => _nodes;
        set
        {
            // Keep track of any changes within the collection
            _nodes?.CollectionChanged -= OnCollectionChanged;
            _nodes = value;
            _nodes?.CollectionChanged += OnCollectionChanged;

            _checkedEntries.Clear();
            UpdateList();
        }
    }

    private T? _selectedEntry;

    /// <inheritdoc/>
    public T? SelectedEntry
    {
        get => _selectedEntry;
        set
        {
            _selectedEntry = value;
            RebuildTree(keepScrollPosition: false); // Let the tree scroll to the new selection
            OnSelectedEntryChanged();
        }
    }

    private readonly HashSet<T> _checkedEntries = [];

    /// <inheritdoc/>
    public ICollection<T> CheckedEntries => _checkedEntries;

    private char _separator = Named.TreeSeparator;

    /// <inheritdoc/>
    public char Separator
    {
        get => _separator;
        set
        {
            _separator = value;
            UpdateList();
        }
    }

    private bool _checkBoxes;

    /// <inheritdoc/>
    public bool CheckBoxes
    {
        get => _checkBoxes;
        set
        {
            if (_checkBoxes == value) return;
            _checkBoxes = value;
            if (_treeView.Columns.Count != 0)
            {
                SetupColumns();
                UpdateList(); // Rebind the nodes to the new columns
            }
        }
    }
    #endregion

    #region Constructor
    public TreeGridFilteredTreeView()
    {
        _searchBox = new SearchBox {PlaceholderText = Resources.Search};
        _searchBox.TextChanged += (_, _) => UpdateList();

        // Small preferred size, since the grid otherwise asks for the width of its longest entry and the height of all rows, growing its window
        // It still fills the space it is given
        _treeView = new TreeGridView {ShowHeader = false, Size = new(100, 100)};
        _treeView.SelectedItemChanged += OnSelectedItemChanged;
        _treeView.Activated += (_, _) => OnSelectionConfirmed();
        _treeView.CellEdited += OnCellEdited;
        _treeView.CellFormatting += OnCellFormatting;
        _treeView.MouseDown += OnMouseDown;
        _treeView.PreLoad += OnPreLoad;

        Control = new TableLayout
        {
            Spacing = new(0, 2),
            Rows =
            {
                new TableRow(_searchBox),
                new TableRow(_treeView) {ScaleHeight = true}
            }
        };
    }
    #endregion

    //--------------------//

    #region Columns
    private void OnPreLoad(object? sender, EventArgs e)
    {
        if (_treeView.Columns.Count == 0)
        {
            SetupColumns();
            UpdateList(); // Rebind any nodes set before the columns existed
        }
    }

    private void SetupColumns()
    {
        _treeView.Columns.Clear();

        if (_checkBoxes && CheckBoxTextCell.IsSupported)
        {
            // Single column, so that the check box and the text are indented together
            _treeView.Columns.Add(new GridColumn
            {
                Editable = true,
                Expand = true,
                AutoSize = false, // Otherwise the first column would be sized to its content instead of filling the width
                DataCell = new CheckBoxTextCell
                {
                    Binding = Binding.Property((Node n) => n.Checked),
                    TextBinding = Binding.Property((Node n) => n.Text)
                }
            });
            return;
        }

        if (_checkBoxes)
        {
            // Only the first column is indented, so nested texts line up with their parents
            _treeView.Columns.Add(new GridColumn
            {
                Editable = true,
                DataCell = new CheckBoxCell {Binding = Binding.Property((Node n) => n.Checked)}
            });
        }

        _treeView.Columns.Add(new GridColumn
        {
            Expand = true,
            DataCell = new TextBoxCell {Binding = Binding.Property((Node n) => n.Text)}
        });
    }
    #endregion

    #region Selection
    private void OnSelectedItemChanged(object? sender, EventArgs e)
    {
        // Don't use the property, to prevent a loop
        _selectedEntry = _treeView.SelectedItem is Node node ? node.Entry : default;
        OnSelectedEntryChanged();
    }
    #endregion

    #region Update
    private void OnCollectionChanged(object sender) => UpdateList();

    /// <inheritdoc/>
    public void UpdateList() => RebuildTree(keepScrollPosition: true);

    /// <summary>
    /// Updates the filtered tree representation of <see cref="Nodes"/>.
    /// </summary>
    /// <param name="keepScrollPosition"><c>true</c> to keep the same node at the top of the view; <c>false</c> to keep the selected node visible instead.</param>
    private void RebuildTree(bool keepScrollPosition)
    {
        // Suppress events to prevent infinite loops
        _suppressEvents = true;
        try
        {
            // Remember the view state so that rebuilding the tree does not disturb the user
            var expandedKeys = new HashSet<string>();
            if (_treeView.DataStore is TreeGridItemCollection oldRoot) GetExpandedKeys(oldRoot, expandedKeys);
            string? topKey = keepScrollPosition ? GetTopKey() : null;

            var root = new TreeGridItemCollection();
            _lookup.Clear();
            Node? selectedNode = null;

            if (_nodes != null)
            {
                foreach (T entry in _nodes)
                {
                    // The currently selected entry is always visible
                    // Note: Compare name to handle cloned entries
                    if (_selectedEntry != null && entry.Name == _selectedEntry.Name)
                    {
                        _selectedEntry = entry; // Fix problems that might arise from using clones
                        selectedNode = AddTreeNode(root, entry);
                    }
                    // Checked entries are always visible, others only if they match the filter (if any)
                    else if (_checkedEntries.Contains(entry) || string.IsNullOrEmpty(_searchBox.Text) || entry.Name.ContainsIgnoreCase(_searchBox.Text))
                        AddTreeNode(root, entry);
                }

                CheckFullyCheckedParents(root);
                RestoreExpandedKeys(expandedKeys);

                // Automatically expand nodes based on the filtering
                if (!string.IsNullOrEmpty(_searchBox.Text))
                    ExpandNodes(root, fullNameExpand: true);
            }

            _treeView.DataStore = root;
            if (selectedNode != null) _treeView.SelectedItem = selectedNode;
            if (topKey != null) RestoreTopRow(root, topKey);
        }
        finally
        {
            // Restore events at the end
            _suppressEvents = false;
        }
    }
    #endregion

    #region Tree node helper
    /// <summary>
    /// Adds a new node to the tree.
    /// </summary>
    /// <param name="root">The root collection to add top-level nodes to.</param>
    /// <param name="entry">The <typeparamref name="T"/> to create the entry for.</param>
    /// <returns>The newly created <see cref="Node"/>.</returns>
    private Node AddTreeNode(TreeGridItemCollection root, T entry)
    {
        // Split into hierarchy levels
        string[] nameSplit = entry.Name.Split(_separator);

        // Start off at the top-level
        var subTree = root;
        Node? parentNode = null;

        // Try to use existing nodes for parents, create new ones if missing
        string partialName = "";
        for (int i = 0; i < nameSplit.Length - 1; i++)
        {
            partialName += nameSplit[i];
            if (!_lookup.TryGetValue(partialName, out var node))
            {
                node = new Node {Key = partialName, Text = nameSplit[i], ParentNode = parentNode};
                subTree.Add(node);
                _lookup[partialName] = node;
            }
            parentNode = node;
            subTree = node.Children;
            partialName += _separator;
        }

        // Create node for actual entry using last part as visible text
        var finalNode = new Node {Key = entry.Name, Text = nameSplit[^1], Entry = entry, ParentNode = parentNode};
        if (_checkedEntries.Contains(entry)) finalNode.Checked = finalNode.AppliedCheck = true;
        subTree.Add(finalNode);
        _lookup[entry.Name] = finalNode;
        return finalNode;
    }
    #endregion

    #region Expand node helper
    /// <summary>
    /// Automatically expand nodes based on the <see cref="_searchBox"/> filtering.
    /// </summary>
    /// <param name="subTree">The current collection used in recursion.</param>
    /// <param name="fullNameExpand">Shall a search for the full name of a tag allow it to be expanded?</param>
    private void ExpandNodes(TreeGridItemCollection subTree, bool fullNameExpand)
    {
        foreach (var node in subTree.OfType<Node>())
        {
            // Checked nodes and nodes with matches in the last part of their name (the displayed text) shall always be visible
            if ((node.Checked ?? false) || node.Text.ContainsIgnoreCase(_searchBox.Text)) EnsureVisible(node);

            // Parent nodes with full name match shall be expanded
            if (fullNameExpand && node.Key.ContainsIgnoreCase(_searchBox.Text))
            {
                EnsureVisible(node);
                node.Expanded = true;

                // ... but not beyond the first recursion level
                ExpandNodes(node.Children, fullNameExpand: false);
            }
            else ExpandNodes(node.Children, fullNameExpand: fullNameExpand);
        }
    }

    /// <summary>
    /// Expands all ancestors of a node so that it becomes visible.
    /// </summary>
    private static void EnsureVisible(Node node)
    {
        for (var parent = node.ParentNode; parent != null; parent = parent.ParentNode)
            parent.Expanded = true;
    }

    /// <summary>
    /// Collects the keys of all expanded nodes.
    /// </summary>
    /// <param name="subTree">The current collection used in recursion.</param>
    /// <param name="keys">The collection to add the keys to.</param>
    private static void GetExpandedKeys(TreeGridItemCollection subTree, ICollection<string> keys)
    {
        foreach (var node in subTree.OfType<Node>())
        {
            if (!node.Expanded) continue;

            keys.Add(node.Key);
            GetExpandedKeys(node.Children, keys);
        }
    }

    /// <summary>
    /// Expands all nodes whose keys were collected by <see cref="GetExpandedKeys"/>.
    /// </summary>
    private void RestoreExpandedKeys(IEnumerable<string> keys)
    {
        foreach (string key in keys)
        {
            if (_lookup.TryGetValue(key, out var node))
                node.Expanded = true;
        }
    }
    #endregion

    #region Scroll position helper
    /// <summary>
    /// Returns the key of the node displayed in the topmost visible row; <c>null</c> if there is none.
    /// </summary>
    private string? GetTopKey()
        => _treeView.Loaded && _treeView.GetCellAt(new PointF(1, 1)).Item is Node node ? node.Key : null;

    /// <summary>
    /// Scrolls the tree so that the node with the specified key is displayed in the topmost visible row again.
    /// </summary>
    private void RestoreTopRow(TreeGridItemCollection root, string topKey)
    {
        if (!_lookup.TryGetValue(topKey, out var topNode)) return;

        // Defer, since the grid may not have processed the new data yet
        Application.Instance.AsyncInvoke(() =>
        {
            if (_treeView.DataStore != root) return; // Superseded by a later update

            int rowCount = 0, topRow = -1;
            CountRows(root, topNode, ref rowCount, ref topRow);
            if (topRow < 0) return; // Hidden in a collapsed parent

            // Scrolling to a row only scrolls as far as needed to make it visible, so approach it from below to place it at the top
            _treeView.ScrollToRow(rowCount - 1);
            _treeView.ScrollToRow(topRow);
        });
    }

    /// <summary>
    /// Counts the visible rows in a tree and determines the row index of a specific node.
    /// </summary>
    /// <param name="subTree">The current collection used in recursion.</param>
    /// <param name="target">The node to determine the row index of.</param>
    /// <param name="count">The number of visible rows counted so far.</param>
    /// <param name="targetRow">Set to the row index of <paramref name="target"/> once found.</param>
    private static void CountRows(TreeGridItemCollection subTree, Node target, ref int count, ref int targetRow)
    {
        foreach (var node in subTree.OfType<Node>())
        {
            if (node == target) targetRow = count;
            count++;
            if (node.Expanded) CountRows(node.Children, target, ref count, ref targetRow);
        }
    }
    #endregion

    #region Checkbox control
    /// <summary>
    /// Checks intermediate nodes whose children are all checked, since only the entries themselves are remembered in <see cref="_checkedEntries"/>.
    /// </summary>
    /// <param name="subTree">The current collection used in recursion.</param>
    /// <returns><c>true</c> if all nodes in <paramref name="subTree"/> are checked.</returns>
    private static bool CheckFullyCheckedParents(TreeGridItemCollection subTree)
    {
        bool allChecked = true;
        foreach (var node in subTree.OfType<Node>())
        {
            bool childrenChecked = node.Children.Count != 0 && CheckFullyCheckedParents(node.Children);
            if (childrenChecked && node.Entry == null) node.Checked = node.AppliedCheck = true;
            allChecked &= node.Checked ?? false;
        }
        return allChecked;
    }

    private void OnCellEdited(object? sender, GridViewCellEventArgs e)
    {
        if (e.Item is not Node node) return;

        // Edits also end when the user merely moves to another cell, without changing the check state
        bool value = node.Checked ?? false;
        if (value == node.AppliedCheck) return;

        // Checking a parent will check all its children
        ApplyCheck(node, value);

        // Defer, since the grid may still be in the middle of changing the current cell, which does not allow reentrant calls (e.g., ReloadItem() reselecting rows)
        Application.Instance.AsyncInvoke(() =>
        {
            if (node.Children.Count != 0) _treeView.ReloadItem(node);
            OnCheckedEntriesChanged();
        });
    }

    /// <summary>
    /// Applies a check state to a node and all its descendants, maintaining <see cref="_checkedEntries"/>.
    /// </summary>
    private void ApplyCheck(Node node, bool value)
    {
        node.Checked = value;
        node.AppliedCheck = value;

        // Maintain a list of currently checked bottom-level entries
        if (node.Entry != null)
        {
            if (value) _checkedEntries.Add(node.Entry);
            else _checkedEntries.Remove(node.Entry);
        }

        foreach (var child in node.Children.OfType<Node>())
            ApplyCheck(child, value);
    }
    #endregion

    #region Highlight color
    private void OnCellFormatting(object? sender, GridCellFormatEventArgs e)
    {
        if (e.Item is not Node {Entry: IHighlightColor highlight}) return;

        var color = highlight.HighlightColor;
        if (color != default)
        {
            e.ForegroundColor = Color.FromArgb(color.R, color.G, color.B, color.A);
            e.Font = _boldFont ??= SystemFonts.Bold();
        }
    }
    #endregion

    #region Context menu
    private void OnMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Buttons != MouseButtons.Alternate) return;
        if (_treeView.GetCellAt(e.Location).Item is not Node {Entry: IContextMenu provider} node) return;

        _treeView.SelectedItem = node;
        var menu = provider.GetContextMenu();
        if (menu != null)
        {
            e.Handled = true;
            menu.Closed += delegate { Application.Instance.AsyncInvoke(menu.Dispose); };
            menu.Show(_treeView);
        }
    }
    #endregion

    #region Disposal
    /// <inheritdoc/>
    public void Dispose() => _boldFont?.Dispose();
    #endregion

    #region Node
    /// <summary>
    /// A single item in the <see cref="TreeGridView"/>.
    /// </summary>
    private sealed class Node : TreeGridItem
    {
        /// <summary>The accumulated full name used as a unique key.</summary>
        public string Key { get; init; } = "";

        /// <summary>The text displayed for this node.</summary>
        public string Text { get; set; } = "";

        /// <summary>The collection entry this node represents; <c>null</c> for intermediate hierarchy nodes.</summary>
        public T? Entry { get; init; }

        /// <summary>Whether this node's check box is checked.</summary>
        public bool? Checked { get; set; }

        /// <summary>The check state last applied to this node and its descendants; used to detect actual changes to <see cref="Checked"/>.</summary>
        public bool AppliedCheck { get; set; }

        /// <summary>The parent node; <c>null</c> for top-level nodes.</summary>
        public Node? ParentNode { get; init; }
    }
    #endregion
}
