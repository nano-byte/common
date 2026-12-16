// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.EtoControls;

/// <summary>
/// Implements <see cref="FilteredTreeView{T}"/>s using Windows Forms <see cref="Controls.FilteredTreeView{T}"/>s.
/// </summary>
internal class FilteredTreeViewWinFormsFactory : IFilteredTreeViewFactory
{
    /// <inheritdoc/>
    public IFilteredTreeView<T> Create<T>() where T : INamed
        => new Implementation<T>();

    private sealed class Implementation<T> : IFilteredTreeView<T> where T : INamed
    {
        private readonly Controls.FilteredTreeView<T> _control = new()
        {
            // Use the native menu strips behind Eto context menus
            ContextMenuProvider = entry => (entry as IContextMenu)?.GetContextMenu()?.ControlObject as System.Windows.Forms.ContextMenuStrip
        };

        public Implementation() => Control = _control.ToEto();

        public Control Control { get; }

        public event EventHandler? SelectedEntryChanged { add => _control.SelectedEntryChanged += value; remove => _control.SelectedEntryChanged -= value; }
        public event EventHandler? SelectionConfirmed { add => _control.SelectionConfirmed += value; remove => _control.SelectionConfirmed -= value; }
        public event EventHandler? CheckedEntriesChanged { add => _control.CheckedEntriesChanged += value; remove => _control.CheckedEntriesChanged -= value; }

        public bool ShowSearchBox { get => _control.ShowSearchBox; set => _control.ShowSearchBox = value; }
        public NamedCollection<T>? Nodes { get => _control.Nodes; set => _control.Nodes = value; }
        public T? SelectedEntry { get => _control.SelectedEntry; set => _control.SelectedEntry = value; }
        public ICollection<T> CheckedEntries => _control.CheckedEntries;
        public char Separator { get => _control.Separator; set => _control.Separator = value; }
        public bool CheckBoxes { get => _control.CheckBoxes; set => _control.CheckBoxes = value; }
        public void UpdateList() => _control.UpdateList();

        public void Dispose() {} // Only holds Control
    }
}
