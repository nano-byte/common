// Copyright Bastian Eicher
// Licensed under the MIT License

using Eto.WinForms.Forms;
using Eto.WinForms.Forms.Controls;
using NanoByte.Common.EtoControls;
using NanoByte.Common.Native;

namespace NanoByte.Common;

/// <summary>
/// Extension methods for setting up the Eto.Forms WinForms platform for NanoByte.Common.EtoForms.
/// </summary>
public static class EtoWinFormsPlatformExtensions
{
    private static readonly object _lock = new();
    private static bool _stylesAdded;

    extension(Eto.WinForms.Platform platform)
    {
        /// <summary>
        /// Registers native handlers for NanoByte.Common.EtoForms controls and adds <see cref="Eto.Style"/>s that make Eto.Forms controls behave more like native controls.
        /// </summary>
        /// <returns>The platform, to pass to the <see cref="Eto.Forms.Application"/>.</returns>
        /// <remarks>Call this before creating any controls. <see cref="Eto.Style"/>s are global, so they are only added once, even if this is called for multiple platforms.</remarks>
        public Eto.WinForms.Platform ApplyNanoByte()
        {
            #region Sanity checks
            if (platform == null) throw new ArgumentNullException(nameof(platform));
            #endregion

            platform.Add<SplitButton.IHandler>(() => new SplitButtonWinFormsHandler());
            platform.Add<IFilteredTreeViewFactory>(() => new FilteredTreeViewWinFormsFactory());
            platform.Add<IPropertyEditor>(() => new PropertyEditorWinForms());
            AddStyles();
            return platform;
        }
    }

    private static void AddStyles()
    {
        lock (_lock)
        {
            if (_stylesAdded) return;

#if NETFRAMEWORK
            Style.Add<FormHandler>(null, handler => handler.Control.Font = Drawing.DefaultFonts.Modern);
            Style.Add<DialogHandler>(null, handler => handler.Control.Font = Drawing.DefaultFonts.Modern);
#endif

            ButtonHandler.DefaultMinimumSize = new(85, 23);
            Style.Add<ButtonHandler>(null, handler => handler.Control.UseVisualStyleBackColor = true);
            Style.Add<SplitButtonWinFormsHandler>(null, handler => handler.Control.UseVisualStyleBackColor = true);

            Style.Add<ButtonHandler>(ButtonExtensions.ElevationStyle, handler =>
            {
                AddShieldIcon(handler);
                WatchForElevationRemoval(handler.Widget);
            });
            Style.Add<SplitButtonWinFormsHandler>(ButtonExtensions.ElevationStyle, handler =>
            {
                // The native shield needs FlatStyle.System, which would prevent DropDownButton from drawing its arrow
                if (!WindowsUtils.IsWindowsVista) return;
                using var icon = new System.Drawing.Icon(System.Drawing.SystemIcons.Shield, System.Windows.Forms.SystemInformation.SmallIconSize);
                handler.Control.Image = icon.ToBitmap();
                handler.Control.TextImageRelation = System.Windows.Forms.TextImageRelation.ImageBeforeText;
                WatchForElevationRemoval(handler.Widget);
            });

            Style.Add<NotificationHandler>(nameof(LogSeverity.Info), handler => handler.NotificationIcon = NotificationIcon.Info);
            Style.Add<NotificationHandler>(nameof(LogSeverity.Warn), handler => handler.NotificationIcon = NotificationIcon.Warning);
            Style.Add<NotificationHandler>(nameof(LogSeverity.Error), handler => handler.NotificationIcon = NotificationIcon.Error);

            _stylesAdded = true;
        }
    }

    /// <summary>
    /// Adds a native UAC shield to the button, right away if it is already loaded or otherwise once it loads.
    /// </summary>
    private static void AddShieldIcon(ButtonHandler handler)
    {
        if (handler.Widget.Loaded)
        {
            handler.Control.AddShieldIcon();
            return;
        }

        void OnLoad(object? sender, EventArgs e)
        {
            handler.Widget.Load -= OnLoad;
            if (handler.Widget.HasElevationIcon) handler.Control.AddShieldIcon();
        }
        handler.Widget.Load += OnLoad;
    }

    /// <summary>
    /// Removes the elevation icon again once <see cref="ButtonExtensions.RemoveElevationIcon"/> is called.
    /// </summary>
    private static void WatchForElevationRemoval(Button button)
    {
        button.StyleChanged -= OnStyleChanged; // Avoid duplicate subscriptions when styles are re-applied
        button.StyleChanged += OnStyleChanged;
    }

    private static void OnStyleChanged(object? sender, EventArgs e)
    {
        if (sender is not Button button || button.HasElevationIcon) return;
        button.StyleChanged -= OnStyleChanged;

        switch (button.Handler)
        {
            case ButtonHandler handler:
                handler.Control.RemoveShieldIcon();
                break;
            case SplitButtonWinFormsHandler handler:
                handler.Control.Image = null;
                break;
        }
    }
}
