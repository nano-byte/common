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
        if (!_suppressEvents && SelectionConfirmed != null && _model.SelectedEntry != null) SelectionConfirmed(this, EventArgs.Empty);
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

    /// <summary>Holds the state and builds the tree independently of the GUI toolkit.</summary>
    private readonly FilteredTreeModel<T> _model = new();

    private readonly SearchBox _searchBox;
    private readonly TreeGridView _treeView;

    private Font? _boldFont;
    #endregion

    #region Properties
    /// <inheritdoc/>
    public Control Control { get; }

    /// <inheritdoc/>
    public bool ShowSearchBox { get => _searchBox.Visible; set => _searchBox.Visible = value; }

    /// <inheritdoc/>
    public NamedCollection<T>? Nodes { get => _model.Entries; set => _model.Entries = value; }

    /// <inheritdoc/>
    public T? SelectedEntry
    {
        get => _model.SelectedEntry;
        set
        {
            _model.SelectedEntry = value;
            RebuildTree(keepScrollPosition: false); // Let the tree scroll to the new selection
            OnSelectedEntryChanged();
        }
    }

    /// <inheritdoc/>
    public ICollection<T> CheckedEntries => _model.CheckedEntries;

    /// <inheritdoc/>
    public char Separator { get => _model.Separator; set => _model.Separator = value; }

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
        _searchBox.TextChanged += (_, _) => _model.Filter = _searchBox.Text;

        // Small preferred size, since the grid otherwise asks for the width of its longest entry and the height of all rows, growing its window
        // It still fills the space it is given
        _treeView = new TreeGridView {ShowHeader = false, Size = new(100, 100)};
        _treeView.SelectedItemChanged += OnSelectedItemChanged;
        _treeView.Activated += (_, _) => OnSelectionConfirmed();
        _treeView.CellEdited += OnCellEdited;
        _treeView.CellFormatting += OnCellFormatting;
        _treeView.MouseDown += OnMouseDown;
        _treeView.PreLoad += OnPreLoad;

        // Do not let the collection keep the control alive after its window was closed
        _treeView.Load += (_, _) => _model.TrackChanges = true;
        _treeView.UnLoad += (_, _) => _model.TrackChanges = false;

        _model.Changed += UpdateList;
        _model.SelectedEntryChanged += OnSelectedEntryChanged;
        _model.CheckedEntriesChanged += OnCheckedEntriesChanged;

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
        _model.Select((_treeView.SelectedItem as Node)?.Model);
        OnSelectedEntryChanged();
    }
    #endregion

    #region Update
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
            var expandedKeys = new List<string>();
            if (_treeView.DataStore is TreeGridItemCollection oldRoot) GetExpandedKeys(oldRoot, expandedKeys);
            string? topKey = keepScrollPosition ? GetTopKey() : null;

            Node? selectedNode = null;
            Node CreateNode(FilteredTreeNode<T> model)
            {
                var node = new Node(model) {Expanded = model.Expanded};
                foreach (var child in model.Children)
                    node.Children.Add(CreateNode(child));
                if (model == _model.SelectedNode) selectedNode = node;
                return node;
            }

            var root = new TreeGridItemCollection(_model.Build(expandedKeys).Select(CreateNode));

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

            keys.Add(node.Model.Key);
            GetExpandedKeys(node.Children, keys);
        }
    }
    #endregion

    #region Scroll position helper
    /// <summary>
    /// Returns the key of the node displayed in the topmost visible row; <c>null</c> if there is none.
    /// </summary>
    private string? GetTopKey()
        => _treeView.Loaded && _treeView.GetCellAt(new PointF(1, 1)).Item is Node node ? node.Model.Key : null;

    /// <summary>
    /// Scrolls the tree so that the node with the specified key is displayed in the topmost visible row again.
    /// </summary>
    private void RestoreTopRow(TreeGridItemCollection root, string topKey)
    {
        if (_model.Find(topKey) is not {} target) return;

        // Defer, since the grid may not have processed the new data yet
        Application.Instance.AsyncInvoke(() =>
        {
            if (!_treeView.Loaded || _treeView.DataStore != root) return; // Superseded by a later update

            int rowCount = 0, topRow = -1;
            CountRows(root, target, ref rowCount, ref topRow);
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
    private static void CountRows(TreeGridItemCollection subTree, FilteredTreeNode<T> target, ref int count, ref int targetRow)
    {
        foreach (var node in subTree.OfType<Node>())
        {
            if (node.Model == target) targetRow = count;
            count++;
            if (node.Expanded) CountRows(node.Children, target, ref count, ref targetRow);
        }
    }
    #endregion

    #region Checkbox control
    private void OnCellEdited(object? sender, GridViewCellEventArgs e)
    {
        if (e.Item is not Node node) return;

        // Edits also end when the user merely moves to another cell, without changing the check state
        bool value = node.Checked ?? false;
        if (value == node.Model.Checked) return;

        // Checking a parent will check all its children
        _model.SetChecked(node.Model, value);
        SyncChecked(node.Children);

        // Defer, since the grid may still be in the middle of changing the current cell, which does not allow reentrant calls (e.g., ReloadItem() reselecting rows)
        Application.Instance.AsyncInvoke(() =>
        {
            if (_treeView.Loaded && node.Children.Count != 0) _treeView.ReloadItem(node);
            OnCheckedEntriesChanged();
        });
    }

    /// <summary>
    /// Updates check boxes to reflect <see cref="FilteredTreeNode{T}.Checked"/>.
    /// </summary>
    /// <param name="subTree">The current collection used in recursion.</param>
    private static void SyncChecked(TreeGridItemCollection subTree)
    {
        foreach (var node in subTree.OfType<Node>())
        {
            node.Checked = node.Model.Checked;
            SyncChecked(node.Children);
        }
    }
    #endregion

    #region Highlight color
    private void OnCellFormatting(object? sender, GridCellFormatEventArgs e)
    {
        if (e.Item is not Node {Model.Entry: IHighlightColor highlight}) return;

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
        if (_treeView.GetCellAt(e.Location).Item is not Node {Model.Entry: IContextMenu provider} node) return;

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
    public void Dispose()
    {
        _model.TrackChanges = false;
        _boldFont?.Dispose();
    }
    #endregion

    #region Node
    /// <summary>
    /// A single item in the <see cref="TreeGridView"/>.
    /// </summary>
    /// <param name="model">The node from the <see cref="FilteredTreeModel{T}"/> this item represents.</param>
    private sealed class Node(FilteredTreeNode<T> model) : TreeGridItem
    {
        /// <summary>The node from the <see cref="FilteredTreeModel{T}"/> this item represents.</summary>
        public FilteredTreeNode<T> Model => model;

        /// <summary>The text displayed for this node.</summary>
        public string Text { get; set; } = model.Text;

        /// <summary>Whether this node's check box is checked. Bound to the grid, so it may differ from <see cref="FilteredTreeNode{T}.Checked"/> until <see cref="OnCellEdited"/> has applied it.</summary>
        public bool? Checked { get; set; } = model.Checked;
    }
    #endregion
}
