// Copyright Bastian Eicher
// Licensed under the MIT License

using Eto.Mac;
using Eto.Mac.Forms.Cells;
using Eto.Mac.Forms.Controls;
using MonoMac.AppKit;
using MonoMac.Foundation;

namespace NanoByte.Common.EtoControls;

/// <summary>
/// Shows <see cref="CheckBoxTextCell"/>s as native check boxes (<c>NSButton</c>) that use the text as their title.
/// </summary>
internal class CheckBoxTextCellMacHandler : CheckBoxCellHandler, CheckBoxTextCell.IHandler
{
    private static readonly NSString _enabledBinding = new("enabled");

    /// <inheritdoc/>
    public override NSView GetViewForItem(NSTableView tableView, NSTableColumn tableColumn, int row, NSObject obj, Func<NSObject, int, object> getItem)
    {
        if (tableView.MakeView(tableColumn.Identifier, tableView) is not CellView view)
        {
            view = new() {Identifier = tableColumn.Identifier, Handler = this};
            view.SetButtonType(NSButtonType.Switch);
            view.Bind(_enabledBinding, tableColumn, "editable", null);

            int column = Array.IndexOf(tableView.TableColumns(), tableColumn);
            view.Activated += (sender, _) =>
            {
                var control = (CellView)sender!;
                if (control.Handler is not {ColumnHandler: {} columnHandler} handler) return;
                int r = (int)control.Tag;
                object item = getItem(control.Item!, r);
                var args = MacConversions.CreateCellEventArgs(columnHandler.Widget, null, r, column, item);
                columnHandler.DataViewHandler?.OnCellEditing(args);
                handler.SetObjectValue(item, control.ObjectValue);
                control.ObjectValue = handler.GetObjectValue(item);
                columnHandler.DataViewHandler?.OnCellEdited(args);
            };
        }

        object dataItem = getItem(obj, row);
        view.Tag = row;
        view.Item = obj;
        view.ResetFormatting(((CheckBoxTextCell)Widget).TextBinding?.GetValue(dataItem) ?? "");
        ColumnHandler.DataViewHandler.OnCellFormatting(new MacGridCellFormatEventArgs(ColumnHandler.Widget, dataItem, row, view));
        return view;
    }

    /// <inheritdoc/>
    public override Font GetFont(NSView view) => ((CellView)view).Font.ToEto();

    /// <inheritdoc/>
    public override void SetFont(NSView view, Font font) => ((CellView)view).SetFont(font.ToNS());

    /// <inheritdoc/>
    public override Color GetForegroundColor(NSView view) => (((CellView)view).TextColor ?? NSColor.ControlText).ToEto();

    /// <inheritdoc/>
    public override void SetForegroundColor(NSView view, Color color) => ((CellView)view).TextColor = color.ToNSUI();

    /// <inheritdoc/>
    public override Color GetBackgroundColor(NSView view) => ((CellView)view).Cell.BackgroundColor.ToEto();

    /// <inheritdoc/>
    public override void SetBackgroundColor(NSView view, Color color) => ((CellView)view).Cell.BackgroundColor = color.ToNSUI();

    /// <summary>
    /// A check box that shows the cell's text as its title and applies <see cref="Grid.CellFormatting"/> to it, like Eto's own text cells.
    /// </summary>
    private sealed class CellView : NSButton
    {
        private static readonly NSFont _defaultFont = NSFont.SystemFontOfSize(NSFont.SystemFontSize);
        private static readonly NSColor? _defaultBackgroundColor = new NSButtonCell().BackgroundColor;

        [Export("item")]
        public NSObject? Item { get; set; }

        private WeakReference<CheckBoxTextCellMacHandler>? _handler;

        public CheckBoxTextCellMacHandler? Handler
        {
            get => _handler != null && _handler.TryGetTarget(out var handler) ? handler : null;
            set => _handler = value == null ? null : new(value);
        }

        public CellView() {}

        public CellView(IntPtr handle) : base(handle) {}

        private string _text = "";

        /// <summary>
        /// Sets the text and undoes formatting left over from the row this view was previously used for.
        /// </summary>
        public void ResetFormatting(string text)
        {
            _text = text;
            Font = _defaultFont;
            _textColor = null;
            Cell.BackgroundColor = _defaultBackgroundColor!;
            UpdateTitle();
        }

        public void SetFont(NSFont font)
        {
            Font = font;
            UpdateTitle();
        }

        private NSColor? _textColor;

        public NSColor? TextColor
        {
            get => _textColor;
            set
            {
                _textColor = value;
                UpdateTitle();
            }
        }

        private void UpdateTitle()
        {
            if (_textColor == null) Title = _text;
            else
            {
                using var attributes = NSDictionary.FromObjectsAndKeys(
                    [_textColor, Font],
                    [NSStringAttributeKey.ForegroundColor, NSStringAttributeKey.Font]);
                AttributedTitle = new(_text, attributes);
            }
        }
    }
}
