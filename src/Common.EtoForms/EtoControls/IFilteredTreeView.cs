// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.EtoControls;

/// <summary>
/// An implementation of <see cref="FilteredTreeView{T}"/>, either cross-platform or native to a specific platform.
/// </summary>
/// <typeparam name="T">The type of <see cref="INamed"/> object to list.</typeparam>
/// <seealso cref="IFilteredTreeViewFactory"/>
/// <remarks>Disposing it releases resources other than <see cref="Control"/>, which belongs to the <see cref="FilteredTreeView{T}"/> showing it.</remarks>
internal interface IFilteredTreeView<T> : IDisposable where T : INamed
{
    /// <summary>
    /// The control to display.
    /// </summary>
    Control Control { get; }

    /// <summary>
    /// Occurs whenever <see cref="SelectedEntry"/> has been changed.
    /// </summary>
    event EventHandler? SelectedEntryChanged;

    /// <summary>
    /// Occurs when the user has confirmed the <see cref="SelectedEntry"/> via double-clicking or pressing Enter.
    /// </summary>
    event EventHandler? SelectionConfirmed;

    /// <summary>
    /// Occurs whenever the content of <see cref="CheckedEntries"/> has changed.
    /// </summary>
    event EventHandler? CheckedEntriesChanged;

    /// <summary>
    /// Toggle the visibility of the search box.
    /// </summary>
    bool ShowSearchBox { get; set; }

    /// <summary>
    /// The <see cref="INamed"/> objects to be listed in the tree.
    /// </summary>
    NamedCollection<T>? Nodes { get; set; }

    /// <summary>
    /// The <see cref="INamed"/> object currently selected; <c>null</c> for no selection.
    /// </summary>
    T? SelectedEntry { get; set; }

    /// <summary>
    /// Returns a list of all <see cref="INamed"/> objects currently marked with a check box.
    /// </summary>
    ICollection<T> CheckedEntries { get; }

    /// <summary>
    /// The character used to split <see cref="INamed.Name"/>s into tree levels.
    /// </summary>
    char Separator { get; set; }

    /// <summary>
    /// Controls whether check boxes are displayed for every entry.
    /// </summary>
    bool CheckBoxes { get; set; }

    /// <summary>
    /// Updates the filtered tree representation of <see cref="Nodes"/>.
    /// </summary>
    void UpdateList();
}
