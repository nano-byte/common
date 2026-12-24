// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.EtoControls;

/// <summary>
/// Implements <see cref="FilteredTreeView{T}"/> using a Windows Forms <see cref="Controls.FilteredTreeView{T}"/>.
/// </summary>
/// <typeparam name="T">The type of <see cref="INamed"/> object to list.</typeparam>
internal sealed class FilteredTreeViewWinForms<T> : IFilteredTreeView<T> where T : INamed
{
    private readonly Controls.FilteredTreeView<T> _control = new()
    {
        // Use the native menu strips behind Eto context menus
        ContextMenuProvider = entry => (entry as IContextMenu)?.GetContextMenu()?.ControlObject as System.Windows.Forms.ContextMenuStrip
    };

    public FilteredTreeViewWinForms() => Control = _control.ToEto();

    /// <inheritdoc/>
    public Control Control { get; }

    /// <inheritdoc/>
    public event EventHandler? SelectedEntryChanged { add => _control.SelectedEntryChanged += value; remove => _control.SelectedEntryChanged -= value; }

    /// <inheritdoc/>
    public event EventHandler? SelectionConfirmed { add => _control.SelectionConfirmed += value; remove => _control.SelectionConfirmed -= value; }

    /// <inheritdoc/>
    public event EventHandler? CheckedEntriesChanged { add => _control.CheckedEntriesChanged += value; remove => _control.CheckedEntriesChanged -= value; }

    /// <inheritdoc/>
    public bool ShowSearchBox { get => _control.ShowSearchBox; set => _control.ShowSearchBox = value; }

    /// <inheritdoc/>
    public NamedCollection<T>? Nodes { get => _control.Nodes; set => _control.Nodes = value; }

    /// <inheritdoc/>
    public T? SelectedEntry { get => _control.SelectedEntry; set => _control.SelectedEntry = value; }

    /// <inheritdoc/>
    public ICollection<T> CheckedEntries => _control.CheckedEntries;

    /// <inheritdoc/>
    public char Separator { get => _control.Separator; set => _control.Separator = value; }

    /// <inheritdoc/>
    public bool CheckBoxes { get => _control.CheckBoxes; set => _control.CheckBoxes = value; }

    /// <inheritdoc/>
    public void UpdateList() => _control.UpdateList();

    /// <inheritdoc/>
    public void Dispose() {} // Only holds Control
}
