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
        if (!_suppressEvents && SelectionConfirmed != null && _model.SelectedEntry != null) SelectionConfirmed(this, EventArgs.Empty);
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

    /// <summary>Holds the state and builds the tree independently of the GUI toolkit.</summary>
    private readonly FilteredTreeModel<T> _model = new();

    private Font? _boldFont;
    #endregion

    #region Properties
    /// <summary>
    /// Toggle the visibility of the search box.
    /// </summary>
    [DefaultValue(true), Description("Toggle the visibility of the search box."), Category("Appearance")]
    public bool ShowSearchBox { get => textSearch.Visible; set => textSearch.Visible = value; }

    /// <summary>
    /// The <see cref="INamed"/> (and optionally <see cref="IContextMenu"/>) objects to be listed in the tree.
    /// </summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SuppressMessage("Microsoft.Usage", "CA2227:CollectionPropertiesShouldBeReadOnly", Justification = "This control is supposed to represent a live and mutable collection")]
    public NamedCollection<T>? Nodes { get => _model.Entries; set => _model.Entries = value; }

    /// <summary>
    /// The <see cref="INamed"/> object currently selected in the <see cref="TreeView"/>; <c>null</c> for no selection.
    /// </summary>
    /// <remarks>Cleared when the object is removed from <see cref="Nodes"/>.</remarks>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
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

    /// <summary>
    /// Returns a list of all <see cref="INamed"/> objects currently marked with a check box.
    /// </summary>
    /// <remarks>
    /// Does NOT create a defensive copy. Take care to only add valid elements when modifying. Call <see cref="UpdateList"/> after changing.
    /// Objects removed from <see cref="Nodes"/> are also removed here. Do not hold on to this collection, since changing <see cref="Nodes"/> replaces it.
    /// </remarks>
    /// <see cref="CheckBoxes"/>
    public ICollection<T> CheckedEntries => _model.CheckedEntries;

    /// <summary>
    /// The character used to split <see cref="INamed.Name"/>s into tree levels.
    /// </summary>
    [DefaultValue(Named.TreeSeparator), Description("The character used to split names into tree levels.")]
    public char Separator { get => _model.Separator; set => _model.Separator = value; }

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
        _model.Changed += () => UpdateList();
        _model.SelectedEntryChanged += OnSelectedEntryChanged;
        _model.CheckedEntriesChanged += OnCheckedEntriesChanged;
    }
    #endregion

    //--------------------//

    #region Search control
    private void textSearch_TextChanged(object? sender, EventArgs e) => _model.Filter = textSearch.Text;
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
        if (node?.Tag is not FilteredTreeNode<T> {IsEntry: true} modelNode) return;
        if (!_contextMenuNodes.Add(node)) return;

        var entry = modelNode.Entry!;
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

        // Don't use the property, to prevent a loop
        _model.Select(treeView.SelectedNode?.Tag as FilteredTreeNode<T>);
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
            var expandedKeys = new List<string>();
            GetExpandedKeys(treeView.Nodes, expandedKeys);
            string? topKey = keepScrollPosition ? treeView.TopNode?.Name : null;

            DisposeContextMenus(deferred: true);
            treeView.Nodes.Clear();

            TreeNode? selectedNode = null;
            TreeNode CreateTreeNode(FilteredTreeNode<T> node)
            {
                var treeNode = BuildTreeNode(node, node.Children.Select(CreateTreeNode).ToArray());
                if (node == _model.SelectedNode) selectedNode = treeNode;
                return treeNode;
            }

            treeView.Nodes.AddRange(_model.Build(expandedKeys).Select(CreateTreeNode).ToArray());
            ExpandTreeNodes(treeView.Nodes);

            // Select only after expanding, since expanding nodes above the selection could push it out of view again
            if (selectedNode != null) treeView.SelectedNode = selectedNode;

            if (topKey != null)
            {
                var topNodes = treeView.Nodes.Find(topKey, searchAllChildren: true);
                if (topNodes.Length != 0) treeView.TopNode = topNodes[0];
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
    /// Creates a <see cref="TreeNode"/> representing a node from the <see cref="FilteredTreeModel{T}"/>.
    /// </summary>
    [SuppressMessage("ReSharper", "SuspiciousTypeConversion.Global")]
    private TreeNode BuildTreeNode(FilteredTreeNode<T> node, TreeNode[] children)
    {
        var treeNode = new TreeNode(node.Text, children) {Name = node.Key, Tag = node, Checked = node.Checked};

        // Apply the highlighting color if one is set
        var color = (node.Entry as IHighlightColor)?.HighlightColor ?? default;
        if (color != default)
        {
            treeNode.ForeColor = color;
            treeNode.NodeFont = _boldFont ??= new Font(treeView.Font, FontStyle.Bold);
        }

        return treeNode;
    }

    /// <summary>
    /// Expands all nodes marked with <see cref="FilteredTreeNode{T}.Expanded"/>.
    /// </summary>
    /// <param name="subTree">The current <see cref="TreeNodeCollection"/> used in recursion</param>
    private static void ExpandTreeNodes(TreeNodeCollection subTree)
    {
        foreach (var node in subTree.OfType<TreeNode>())
        {
            if (node.Tag is FilteredTreeNode<T> {Expanded: true}) node.Expand();
            ExpandTreeNodes(node.Nodes);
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
    #endregion

    #region Checkbox control
    private void treeView_AfterCheck(object? sender, TreeViewEventArgs e)
    {
        // Only handle check boxes toggled by the user, not ones synchronized programmatically
        if (e.Action == TreeViewAction.Unknown || e.Node?.Tag is not FilteredTreeNode<T> node) return;

        // Checking a parent will check all its children
        _model.SetChecked(node, e.Node.Checked);
        SyncChecked(e.Node.Nodes);

        OnCheckedEntriesChanged();
    }

    /// <summary>
    /// Updates check boxes to reflect <see cref="FilteredTreeNode{T}.Checked"/>.
    /// </summary>
    /// <param name="subTree">The current <see cref="TreeNodeCollection"/> used in recursion</param>
    private static void SyncChecked(TreeNodeCollection subTree)
    {
        foreach (var node in subTree.OfType<TreeNode>())
        {
            if (node.Tag is FilteredTreeNode<T> modelNode) node.Checked = modelNode.Checked;
            SyncChecked(node.Nodes);
        }
    }
    #endregion
}
