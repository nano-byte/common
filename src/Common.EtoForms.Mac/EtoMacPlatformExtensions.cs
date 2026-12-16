// Copyright Bastian Eicher
// Licensed under the MIT License

using Eto.Mac.Drawing;
using Eto.Mac.Forms.Controls;
using MonoMac.AppKit;
using NanoByte.Common.EtoControls;

namespace NanoByte.Common;

/// <summary>
/// Extension methods for setting up the Eto.Forms Mac platform for NanoByte.Common.EtoForms.
/// </summary>
public static class EtoMacPlatformExtensions
{
    private static readonly Lock _lock = new();
    private static bool _stylesAdded;

    extension(Eto.Mac.Platform platform)
    {
        /// <summary>
        /// Registers native handlers for NanoByte.Common.EtoForms controls and adds <see cref="Eto.Style"/>s that make Eto.Forms controls behave more like native controls.
        /// </summary>
        /// <returns>The platform, to pass to the <see cref="Eto.Forms.Application"/>.</returns>
        /// <remarks>Call this before creating any controls. <see cref="Eto.Style"/>s are global, so they are only added once, even if this is called for multiple platforms.</remarks>
        public Eto.Mac.Platform ApplyNanoByte()
        {
            #region Sanity checks
            if (platform == null) throw new ArgumentNullException(nameof(platform));
            #endregion

            platform.Add<SplitButton.IHandler>(() => new SplitButtonMacHandler());
            platform.Add<CheckBoxTextCell.IHandler>(() => new CheckBoxTextCellMacHandler());
            AddStyles();
            return platform;
        }
    }

    private static void AddStyles()
    {
        lock (_lock)
        {
            if (_stylesAdded) return;

            Style.Add<ButtonHandler>(ButtonExtensions.ElevationStyle, handler => AddLockImage(handler.Widget));
            Style.Add<SplitButtonMacHandler>(ButtonExtensions.ElevationStyle, handler => AddLockImage(handler.Widget));

            _stylesAdded = true;
        }
    }

    private static void AddLockImage(Button button)
    {
        if (GetLockImage() is not {} image) return;
        button.Image = image;
        button.StyleChanged -= OnStyleChanged; // Avoid duplicate subscriptions when styles are re-applied
        button.StyleChanged += OnStyleChanged;
    }

    /// <summary>
    /// Removes the elevation icon again once <see cref="ButtonExtensions.RemoveElevationIcon"/> is called.
    /// </summary>
    private static void OnStyleChanged(object? sender, EventArgs e)
    {
        if (sender is not Button button || button.HasElevationIcon) return;
        button.StyleChanged -= OnStyleChanged;
        button.Image = null;
    }

    private static Bitmap? GetLockImage()
        => NSImage.ImageNamed("NSLockLockedTemplate") is {} image
            ? new Bitmap(new BitmapHandler(image))
            : null;
}
