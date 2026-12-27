// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.EtoControls;

/// <summary>
/// Displays a list of <see cref="INamed"/>s objects in a tree with incremental search.
/// An automatic hierarchy is generated based on a <see cref="Separator"/> character.
/// </summary>
/// <typeparam name="T">The type of <see cref="INamed"/> object to list.
/// Special support for types implementing <see cref="IHighlightColor"/> and/or <see cref="IContextMenu"/>.</typeparam>
public sealed class FilteredTreeView<T> : Panel where T : INamed
{
    #region Events
    /// <summary>
    /// Occurs whenever <see cref="SelectedEntry"/> has been changed.
    /// </summary>
    public event EventHandler? SelectedEntryChanged;

    /// <summary>
    /// Occurs when the user has confirmed the <see cref="SelectedEntry"/> via double-clicking or pressing Enter.
    /// </summary>
    public event EventHandler? SelectionConfirmed;

    /// <summary>
    /// Occurs whenever the content of <see cref="CheckedEntries"/> has changed.
    /// </summary>
    public event EventHandler? CheckedEntriesChanged;
    #endregion

    private readonly IFilteredTreeView<T> _implementation;

    #region Properties
    /// <summary>
    /// Toggle the visibility of the search box.
    /// </summary>
    public bool ShowSearchBox { get => _implementation.ShowSearchBox; set => _implementation.ShowSearchBox = value; }

    /// <summary>
    /// The <see cref="INamed"/> (and optionally <see cref="IContextMenu"/>) objects to be listed in the tree.
    /// </summary>
    [SuppressMessage("Microsoft.Usage", "CA2227:CollectionPropertiesShouldBeReadOnly", Justification = "This control is supposed to represent a live and mutable collection")]
    public NamedCollection<T>? Nodes { get => _implementation.Nodes; set => _implementation.Nodes = value; }

    /// <summary>
    /// The <see cref="INamed"/> object currently selected in the tree; <c>null</c> for no selection.
    /// </summary>
    /// <remarks>Cleared when the object is removed from <see cref="Nodes"/>.</remarks>
    public T? SelectedEntry { get => _implementation.SelectedEntry; set => _implementation.SelectedEntry = value; }

    /// <summary>
    /// Returns a list of all <see cref="INamed"/> objects currently marked with a check box.
    /// </summary>
    /// <remarks>
    /// Does NOT create a defensive copy. Take care to only add valid elements when modifying. Call <see cref="UpdateList"/> after changing.
    /// Objects removed from <see cref="Nodes"/> are also removed here. Do not hold on to this collection, since changing <see cref="Nodes"/> replaces it.
    /// </remarks>
    /// <see cref="CheckBoxes"/>
    public ICollection<T> CheckedEntries => _implementation.CheckedEntries;

    /// <summary>
    /// The character used to split <see cref="INamed.Name"/>s into tree levels.
    /// </summary>
    public char Separator { get => _implementation.Separator; set => _implementation.Separator = value; }

    /// <summary>
    /// Controls whether check boxes are displayed for every entry.
    /// </summary>
    /// <see cref="CheckedEntries"/>
    public bool CheckBoxes { get => _implementation.CheckBoxes; set => _implementation.CheckBoxes = value; }
    #endregion

    #region Constructor
    public FilteredTreeView()
    {
        var platform = Eto.Platform.Instance;
        _implementation = platform.Supports<IFilteredTreeViewFactory>()
            ? platform.Create<IFilteredTreeViewFactory>().Create<T>()
            : new TreeGridFilteredTreeView<T>();

        _implementation.SelectedEntryChanged += (_, e) => SelectedEntryChanged?.Invoke(this, e);
        _implementation.SelectionConfirmed += (_, e) => SelectionConfirmed?.Invoke(this, e);
        _implementation.CheckedEntriesChanged += (_, e) => CheckedEntriesChanged?.Invoke(this, e);

        Content = _implementation.Control;
    }
    #endregion

    /// <summary>
    /// Updates the filtered tree representation of <see cref="Nodes"/>.
    /// </summary>
    /// <remarks>Called automatically internally.</remarks>
    public void UpdateList() => _implementation.UpdateList();

    protected override void Dispose(bool disposing)
    {
        if (disposing) _implementation.Dispose();
        base.Dispose(disposing);
    }
}
