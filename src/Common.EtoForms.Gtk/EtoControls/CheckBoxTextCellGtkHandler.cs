// Copyright Bastian Eicher
// Licensed under the MIT License

using Eto.GtkSharp.Forms.Cells;

namespace NanoByte.Common.EtoControls;

/// <summary>
/// Shows <see cref="CheckBoxTextCell"/>s as a GTK toggle renderer followed by a text renderer in the same tree view column.
/// </summary>
internal class CheckBoxTextCellGtkHandler : CheckBoxCellHandler, CheckBoxTextCell.IHandler
{
    private readonly TextRenderer _textRenderer;
    private int _textDataIndex = -1;

    public CheckBoxTextCellGtkHandler()
    {
        _textRenderer = new() {Handler = this};
    }

    /// <inheritdoc/>
    public override void AddCells(Gtk.TreeViewColumn column)
    {
        column.PackStart(Control, expand: false);
        column.PackStart(_textRenderer, expand: true);
    }

    /// <inheritdoc/>
    protected override void BindCell(ref int dataIndex)
    {
        base.BindCell(ref dataIndex);

        Column.Control.ClearAttributes(_textRenderer);
        _textDataIndex = SetColumnMap(dataIndex, GLib.GType.String);
        Column.Control.AddAttribute(_textRenderer, "text", dataIndex++);
        Column.Control.AddAttribute(_textRenderer, "row", Source.RowDataColumn);
        Column.Control.AddAttribute(_textRenderer, "item", Source.ItemDataColumn);
    }

    /// <inheritdoc/>
    protected override GLib.Value GetValueInternal(object dataItem, int dataColumn, int row)
        => dataColumn == _textDataIndex
            ? new(((CheckBoxTextCell)Widget).TextBinding?.GetValue(dataItem) ?? "")
            : base.GetValueInternal(dataItem, dataColumn, row);

    /// <summary>
    /// Renders the text and applies <see cref="Grid.CellFormatting"/> to it, like Eto's own text cells.
    /// </summary>
    private sealed class TextRenderer : Gtk.CellRendererText
    {
        private WeakReference<CheckBoxTextCellGtkHandler>? _handler;

        public CheckBoxTextCellGtkHandler? Handler
        {
            get => _handler != null && _handler.TryGetTarget(out var handler) ? handler : null;
            set => _handler = value == null ? null : new(value);
        }

        [GLib.Property("row")]
        public int Row { get; set; }

        private object? _item;

        [GLib.Property("item")]
        public object? Item
        {
            get => _item;
            set
            {
                _item = value;
                Handler?.Format(this, value!, Row);
            }
        }

        protected override void OnGetPreferredHeight(Gtk.Widget widget, out int minimum_size, out int natural_size)
        {
            base.OnGetPreferredHeight(widget, out minimum_size, out natural_size);
            if (Handler?.Source is {} source) natural_size = source.RowHeight;
        }
    }
}
