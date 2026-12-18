// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Runtime.InteropServices;

namespace NanoByte.Common.Controls;

/// <summary>
/// Displays a list of <see cref="INamed"/>s objects in a <see cref="TreeView"/> with incremental search.
/// An automatic hierarchy is generated based on a <see cref="Separator"/> character.
/// </summary>
/// <typeparam name="T">The type of <see cref="INamed"/> object to list.
/// Special support for types implementing <see cref="IHighlightColor"/> and/or <see cref="IContextMenu"/>.</typeparam>
[Description("Displays a list of INamed in a TreeView with incremental search."), Guid("5065F310-D0B3-4AD3-BBE5-B41D00D5F036")]
public sealed partial class FilteredTreeView<T> : UserControl where T : INamed
{
    #region Events
    /// <summary>
    /// Occurs whenever <see cref="SelectedEntry"/> has been changed.
    /// </summary>
    [Description("Occurs whenever SelectedEntry has been changed.")]
    public event EventHandler? SelectedEntryChanged;

    private void OnSelectedEntryChanged()
    {
        if (!_suppressEvents) SelectedEntryChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Occurs when the user has confirmed the <see cref="SelectedEntry"/> via double-clicking or pressing Enter.
    /// </summary>
    [Description("Occurs when the user has confirmed the current selection via double-clicking or pressing Enter.")]
    public event EventHandler? SelectionConfirmed;

    private void OnSelectionConfirmed()
    {
        // Only confirm if the user actually selected something
        if (!_suppressEvents && SelectionConfirmed != null && _selectedEntry != null) SelectionConfirmed(this, EventArgs.Empty);
    }

    /// <summary>
    /// Occurs whenever the content of <see cref="CheckedEntries"/> has changed.
    /// </summary>
    [Description("Occurs whenever the content of CheckedEntries has changed.")]
    public event EventHandler? CheckedEntriesChanged;

    private void OnCheckedEntriesChanged()
    {
        if (!_suppressEvents) CheckedEntriesChanged?.Invoke(this, EventArgs.Empty);
    }
    #endregion

    #region Variables
    /// <summary>Suppress the execution of <see cref="SelectedEntryChanged"/>.</summary>
    private bool _suppressEvents;
    #endregion

    #region Properties
    /// <summary>
    /// Toggle the visibility of the search box.
    /// </summary>
    [DefaultValue(true), Description("Toggle the visibility of the search box."), Category("Appearance")]
    public bool ShowSearchBox { get => textSearch.Visible; set => textSearch.Visible = value; }

    private NamedCollection<T>? _nodes;

    /// <summary>
    /// The <see cref="INamed"/> (and optionally <see cref="IContextMenu"/>) objects to be listed in the tree.
    /// </summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SuppressMessage("Microsoft.Usage", "CA2227:CollectionPropertiesShouldBeReadOnly", Justification = "This control is supposed to represent a live and mutable collection")]
    public NamedCollection<T>? Nodes
    {
        get => _nodes;
        set
        {
            // Keep track of any changes within the collection
            _nodes?.CollectionChanged -= UpdateList;
            _nodes = value;
            _nodes?.CollectionChanged += UpdateList;

            _checkedEntries.Clear();
            UpdateList();
        }
    }

    private T? _selectedEntry;

    /// <summary>
    /// The <see cref="INamed"/> object currently selected in the <see cref="TreeView"/>; <c>null</c> for no selection.
    /// </summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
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

    /// <summary>
    /// Returns a list of all <see cref="INamed"/> objects currently marked with a check box.
    /// </summary>
    /// <remarks>Does NOT create a defensive copy. Take care to only add valid elements when modifying. Call <see cref="UpdateList"/> after changing.</remarks>
    /// <see cref="CheckBoxes"/>
    public ICollection<T> CheckedEntries => _checkedEntries;

    private char _separator = Named.TreeSeparator;

    private Font? _boldFont;

    /// <summary>
    /// The character used to split <see cref="INamed.Name"/>s into tree levels.
    /// </summary>
    [DefaultValue(Named.TreeSeparator), Description("The character used to split names into tree levels.")]
    public char Separator
    {
        get => _separator;
        set
        {
            _separator = value;
            UpdateList();
        }
    }

    /// <summary>
    /// Controls whether check boxes are displayed for every entry.
    /// </summary>
    /// <see cref="CheckedEntries"/>
    [DefaultValue(false), Description("Controls whether check boxes are displayed for every entry.")]
    public bool CheckBoxes { get => treeView.CheckBoxes; set => treeView.CheckBoxes = value; }

    private Func<T, ContextMenuStrip?>? _contextMenuProvider;

    /// <summary>
    /// Provides the context menus for entries; <c>null</c> to use <see cref="IContextMenu"/>.
    /// </summary>
    /// <remarks>The control disposes the menus when it rebuilds the tree, so return a new instance each time.</remarks>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<T, ContextMenuStrip?>? ContextMenuProvider
    {
        get => _contextMenuProvider;
        set
        {
            _contextMenuProvider = value;
            UpdateList(); // Discard menus already attached by the previous provider
        }
    }
    #endregion

    #region Constructor
    public FilteredTreeView()
    {
        InitializeComponent();
        textSearch.HintText = Resources.Search;
        treeView.NodeMouseClick += treeView_NodeMouseClick;
    }
    #endregion

    //--------------------//

    #region Search control
    private void textSearch_TextChanged(object? sender, EventArgs e) => UpdateList();
    #endregion

    #region TreeView control
    private void treeView_DoubleClick(object? sender, EventArgs e) => OnSelectionConfirmed();

    private void treeView_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter) OnSelectionConfirmed();
    }

    private void treeView_NodeMouseClick(object? sender, TreeNodeMouseClickEventArgs e)
    {
        // Select the node on right-click too, so that context menu actions apply to it
        // This also attaches the context menu, since the TreeView only checks for one after raising this event
        if (e.Button == MouseButtons.Right && e.Node != null) treeView.SelectedNode = e.Node;
    }

    /// <summary>Nodes for which <see cref="AttachContextMenu"/> has already requested a context menu.</summary>
    private readonly HashSet<TreeNode> _contextMenuNodes = [];

    /// <summary>
    /// Attaches the context menu for the entry represented by a node, if it has one, so that the <see cref="TreeView"/> can show it.
    /// </summary>
    [SuppressMessage("ReSharper", "SuspiciousTypeConversion.Global")]
    private void AttachContextMenu(TreeNode? node)
    {
        if (node == null || _nodes == null || !_nodes.Contains(node.Name)) return;
        if (!_contextMenuNodes.Add(node)) return;

        var entry = _nodes[node.Name];
        node.ContextMenuStrip = _contextMenuProvider is {} provider
            ? provider(entry)
            : (entry as IContextMenu)?.GetContextMenu();
    }

    /// <summary>
    /// Disposes the context menus attached by <see cref="AttachContextMenu"/>.
    /// </summary>
    /// <param name="deferred"><c>true</c> to dispose them once pending messages have been processed, since one of the menus may currently be running an action (that caused a rebuild).</param>
    private void DisposeContextMenus(bool deferred)
    {
        foreach (var node in _contextMenuNodes)
        {
            if (node.ContextMenuStrip is not {} menu) continue;
            node.ContextMenuStrip = null;
            if (deferred && IsHandleCreated) BeginInvoke(menu.Dispose);
            else menu.Dispose();
        }
        _contextMenuNodes.Clear();
    }

    private void treeView_AfterSelect(object? sender, TreeViewEventArgs e)
    {
        AttachContextMenu(treeView.SelectedNode);

        string? name = treeView.SelectedNode?.Name;

        // Don't use the property, to prevent a loop
        _selectedEntry = _nodes != null && name != null && _nodes.Contains(name) ? _nodes[name] : default;
        OnSelectedEntryChanged();
    }

    /// <summary>
    /// Updates the filtered <see cref="TreeView"/> representation of <see cref="Nodes"/>.
    /// </summary>
    /// <remarks>Called automatically internally.</remarks>
    public void UpdateList(object? sender = null) => RebuildTree(keepScrollPosition: true);

    /// <summary>
    /// Updates the filtered <see cref="TreeView"/> representation of <see cref="Nodes"/>.
    /// </summary>
    /// <param name="keepScrollPosition"><c>true</c> to keep the same node at the top of the view; <c>false</c> to keep the selected node visible instead.</param>
    private void RebuildTree(bool keepScrollPosition)
    {
        // Suppress events to prevent infinite loops
        _suppressEvents = true;
        treeView.BeginUpdate();
        try
        {
            // Remember the view state so that rebuilding the tree does not disturb the user
            var expandedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            GetExpandedKeys(treeView.Nodes, expandedKeys);
            string? topKey = keepScrollPosition ? treeView.TopNode?.Name : null;

            DisposeContextMenus(deferred: true);
            treeView.Nodes.Clear();
            if (_nodes != null)
            {
                TreeNode? selectedNode = null;
                foreach (T entry in _nodes)
                {
                    // The currently selected entry is always visible
                    // Note: Compare name to handle cloned entries
                    if (_selectedEntry != null && entry.Name == _selectedEntry.Name)
                    {
                        _selectedEntry = entry; // Fix problems that might arise from using clones
                        selectedNode = AddTreeNode(entry);
                    }
                    // Checked entries are always visible, others only if they match the filter (if any)
                    else if (_checkedEntries.Contains(entry) || string.IsNullOrEmpty(textSearch.Text) || entry.Name.ContainsIgnoreCase(textSearch.Text))
                        AddTreeNode(entry);
                }

                CheckFullyCheckedParents(treeView.Nodes);
                RestoreExpandedKeys(treeView.Nodes, expandedKeys);

                // Automatically expand nodes based on the filtering
                if (!string.IsNullOrEmpty(textSearch.Text))
                    ExpandNodes(treeView.Nodes, fullNameExpand: true);

                // Select only after expanding, since expanding nodes above the selection could push it out of view again
                if (selectedNode != null) treeView.SelectedNode = selectedNode;

                if (topKey != null)
                {
                    var topNodes = treeView.Nodes.Find(topKey, searchAllChildren: true);
                    if (topNodes.Length != 0) treeView.TopNode = topNodes[0];
                }
            }
        }
        finally
        {
            // Restore events at the end
            treeView.EndUpdate();
            _suppressEvents = false;
        }
    }
    #endregion

    #region TreeView node helper
    /// <summary>
    /// Adds a new node to <see cref="treeView"/>.
    /// </summary>
    /// <param name="entry">The <typeparamref name="T"/> to create the entry for.</param>
    /// <returns>The newly created <see cref="TreeNode"/>.</returns>
    [SuppressMessage("ReSharper", "SuspiciousTypeConversion.Global")]
    private TreeNode AddTreeNode(T entry)
    {
        // Split into hierarchy levels
        string[] nameSplit = entry.Name.Split(_separator);

        // Start off at the top-level
        TreeNodeCollection subTree = treeView.Nodes;

        // Try to use existing nodes for parents, create new ones if missing
        string partialName = "";
        for (int i = 0; i < nameSplit.Length - 1; i++)
        {
            partialName += nameSplit[i];
            TreeNode node = subTree[partialName] ?? subTree.Add(partialName, nameSplit[i]);
            subTree = node.Nodes;
            partialName += _separator;
        }

        // Create node for actual entry using last part as visible text
        TreeNode finalNode = subTree.Add(entry.Name, nameSplit.Last());
        if (_checkedEntries.Contains(entry)) finalNode.Checked = true;

        // Apply the highlighting color if one is set
        var color = (entry as IHighlightColor)?.HighlightColor ?? default;
        if (color != default)
        {
            finalNode.ForeColor = color;
            finalNode.NodeFont = _boldFont ??= new Font(treeView.Font, FontStyle.Bold);
        }

        return finalNode;
    }
    #endregion

    #region TreeView expand node helper
    /// <summary>
    /// Automatically expand nodes based on the <see cref="textSearch"/> filtering
    /// </summary>
    /// <param name="subTree">The current <see cref="TreeNodeCollection"/> used in recursion</param>
    /// <param name="fullNameExpand">Shall a search for the full name of a tag allow it to be expanded?</param>
    private void ExpandNodes(TreeNodeCollection subTree, bool fullNameExpand)
    {
        foreach (var node in subTree.OfType<TreeNode>())
        {
            // Checked nodes and nodes with matches in the last part of their name (the displayed text) shall always be visible
            if (node.Checked || node.Text.ContainsIgnoreCase(textSearch.Text)) node.EnsureVisible();

            // Parent nodes with full name match shall be expanded
            if (fullNameExpand && node.Name.ContainsIgnoreCase(textSearch.Text))
            {
                node.EnsureVisible();
                node.Expand();

                // ... but not beyond the first recursion level
                ExpandNodes(node.Nodes, fullNameExpand: false);
            }
            else ExpandNodes(node.Nodes, fullNameExpand: fullNameExpand);
        }
    }

    /// <summary>
    /// Collects the keys of all expanded nodes.
    /// </summary>
    /// <param name="subTree">The current <see cref="TreeNodeCollection"/> used in recursion</param>
    /// <param name="keys">The collection to add the keys to.</param>
    private static void GetExpandedKeys(TreeNodeCollection subTree, ICollection<string> keys)
    {
        foreach (var node in subTree.OfType<TreeNode>())
        {
            if (!node.IsExpanded) continue;

            keys.Add(node.Name);
            GetExpandedKeys(node.Nodes, keys);
        }
    }

    /// <summary>
    /// Expands all nodes whose keys were collected by <see cref="GetExpandedKeys"/>.
    /// </summary>
    /// <param name="subTree">The current <see cref="TreeNodeCollection"/> used in recursion</param>
    /// <param name="keys">The keys of the nodes to expand.</param>
    private static void RestoreExpandedKeys(TreeNodeCollection subTree, ICollection<string> keys)
    {
        foreach (var node in subTree.OfType<TreeNode>())
        {
            if (!keys.Contains(node.Name)) continue;

            node.Expand();
            RestoreExpandedKeys(node.Nodes, keys);
        }
    }
    #endregion

    #region Checkbox control
    /// <summary>
    /// Checks intermediate nodes whose children are all checked, since only the entries themselves are remembered in <see cref="CheckedEntries"/>.
    /// </summary>
    /// <param name="subTree">The current <see cref="TreeNodeCollection"/> used in recursion</param>
    /// <returns><c>true</c> if all nodes in <paramref name="subTree"/> are checked.</returns>
    private bool CheckFullyCheckedParents(TreeNodeCollection subTree)
    {
        bool allChecked = true;
        foreach (var node in subTree.OfType<TreeNode>())
        {
            bool childrenChecked = node.Nodes.Count != 0 && CheckFullyCheckedParents(node.Nodes);
            if (childrenChecked && !node.Checked && _nodes?.Contains(node.Name) != true) node.Checked = true;
            allChecked &= node.Checked;
        }
        return allChecked;
    }

    private void treeView_AfterCheck(object? sender, TreeViewEventArgs e)
    {
        // Checking a parent will check all its children
        foreach (var node in e.Node!.Nodes.OfType<TreeNode>())
            node.Checked = e.Node.Checked;

        // Maintain a list of currently checked bottom-level entries
        if (Nodes != null && Nodes.Contains(e.Node.Name))
        {
            T entry = Nodes[e.Node.Name];
            if (e.Node.Checked) _checkedEntries.Add(entry);
            else _checkedEntries.Remove(entry);
        }

        // Raise the event only once for the node the user checked, not for every descendant checked programmatically
        if (e.Action != TreeViewAction.Unknown) OnCheckedEntriesChanged();
    }
    #endregion
}
