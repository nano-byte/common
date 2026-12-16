// Copyright Bastian Eicher
// Licensed under the MIT License

using Eto.GtkSharp.Forms.Controls;

namespace NanoByte.Common.EtoControls;

/// <summary>
/// Shows <see cref="SplitButton"/>s as a GTK button linked to a second button with an arrow that opens the menu.
/// </summary>
internal class SplitButtonGtkHandler : ButtonHandler, SplitButton.IHandler
{
    private Gtk.Box? _box;

    /// <inheritdoc/>
    public override global::Gtk.Widget ContainerControl => _box ??= CreateBox();

    private Gtk.Box CreateBox()
    {
        var arrow = new global::Gtk.Button
        {
            Image = Gtk.Image.NewFromIconName("pan-down-symbolic", Gtk.IconSize.Button),
            Sensitive = Control.Sensitive
        };
        arrow.Clicked += delegate { Widget.ContextMenu?.Show(Widget, new PointF(0, Widget.Height)); };
        Control.StateFlagsChanged += delegate { arrow.Sensitive = Control.Sensitive; };

        var box = new Gtk.Box(Gtk.Orientation.Horizontal, 0);
        box.StyleContext.AddClass("linked");
        box.PackStart(Control, expand: true, fill: true, padding: 0);
        box.PackStart(arrow, expand: false, fill: false, padding: 0);
        Control.Show();
        arrow.Show();
        return box;
    }
}
