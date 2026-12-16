// Copyright Bastian Eicher
// Licensed under the MIT License

using Eto.GtkSharp.Drawing;
using Eto.GtkSharp.Forms.Controls;
using Gtk;
using NanoByte.Common.EtoControls;
using Style = Eto.Style;

namespace NanoByte.Common;

/// <summary>
/// Extension methods for setting up the Eto.Forms GTK platform for NanoByte.Common.EtoForms.
/// </summary>
public static class EtoGtkPlatformExtensions
{
    private static readonly Lock _lock = new();
    private static bool _stylesAdded;

    extension(Eto.GtkSharp.Platform platform)
    {
        /// <summary>
        /// Registers native handlers for NanoByte.Common.EtoForms controls and adds <see cref="Eto.Style"/>s that make Eto.Forms controls behave more like native controls.
        /// </summary>
        /// <returns>The platform, to pass to the <see cref="Eto.Forms.Application"/>.</returns>
        /// <remarks>Call this before creating any controls. <see cref="Eto.Style"/>s are global, so they are only added once, even if this is called for multiple platforms.</remarks>
        public Eto.GtkSharp.Platform ApplyNanoByte()
        {
            #region Sanity checks
            if (platform == null) throw new ArgumentNullException(nameof(platform));
            #endregion

            platform.Add<SplitButton.IHandler>(() => new SplitButtonGtkHandler());
            platform.Add<CheckBoxTextCell.IHandler>(() => new CheckBoxTextCellGtkHandler());
            AddStyles();
            return platform;
        }
    }

    private static void AddStyles()
    {
        lock (_lock)
        {
            if (_stylesAdded) return;

            Style.Add<TabControlHandler>(null, handler => handler.Control.Scrollable = true);

            Style.Add<ButtonHandler>(ButtonExtensions.ElevationStyle, handler =>
            {
                if (GetLockIcon(handler.Control) is {} icon)
                {
                    handler.Widget.Image = icon;
                    handler.Control.AlwaysShowImage = true;
                    handler.Widget.StyleChanged -= OnStyleChanged; // Avoid duplicate subscriptions when styles are re-applied
                    handler.Widget.StyleChanged += OnStyleChanged;
                }
            });

            _stylesAdded = true;
        }
    }

    /// <summary>
    /// Removes the elevation icon again once <see cref="ButtonExtensions.RemoveElevationIcon"/> is called.
    /// </summary>
    private static void OnStyleChanged(object? sender, EventArgs e)
    {
        if (sender is not Eto.Forms.Button button || button.HasElevationIcon) return;
        button.StyleChanged -= OnStyleChanged;

        button.Image = null;
        if (button.Handler is ButtonHandler handler) handler.Control.AlwaysShowImage = false;
    }

    /// <summary>
    /// Loads a padlock icon from the current icon theme, colored to match <paramref name="widget"/>.
    /// </summary>
    private static Bitmap? GetLockIcon(Gtk.Widget widget)
    {
        foreach (string name in new[] {"changes-prevent-symbolic", "object-locked"})
        {
            if (IconTheme.Default.LookupIcon(name, 16, 0) is not {} info) continue;
            try
            {
                return new Bitmap(new BitmapHandler(info.LoadSymbolicForContext(widget.StyleContext, out _)));
            }
            catch (GLib.GException ex)
            {
                Log.Debug($"Unable to load icon {name}", ex);
            }
        }
        return null;
    }
}
