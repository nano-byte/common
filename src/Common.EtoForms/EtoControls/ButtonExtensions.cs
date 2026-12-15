// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.EtoControls;

/// <summary>
/// Provides extension methods for <see cref="Button"/>s.
/// </summary>
public static class ButtonExtensions
{
    /// <summary>
    /// The <see cref="Eto.Widget.Style"/> that <see cref="AddElevationIcon"/> applies to buttons.
    /// </summary>
    public const string ElevationStyle = "elevation";

    extension(Button button)
    {
        /// <summary>
        /// Indicates whether the button is marked with <see cref="AddElevationIcon"/>.
        /// </summary>
        public bool HasElevationIcon
            => button.Style?.Split(' ').Contains(ElevationStyle) ?? false;

        /// <summary>
        /// Marks a button as triggering an action that requires elevation to administrator/root.
        /// </summary>
        public void AddElevationIcon()
        {
            #region Sanity checks
            if (button == null) throw new ArgumentNullException(nameof(button));
            #endregion

            if (button.HasElevationIcon) return;
            button.Style = string.IsNullOrEmpty(button.Style) ? ElevationStyle : $"{button.Style} {ElevationStyle}";
        }

        /// <summary>
        /// Removes the mark added by <see cref="AddElevationIcon"/>.
        /// </summary>
        /// <remarks>Also clears <see cref="Button.Image"/> on platforms that show the elevation icon as an image.</remarks>
        public void RemoveElevationIcon()
        {
            #region Sanity checks
            if (button == null) throw new ArgumentNullException(nameof(button));
            #endregion

            if (!button.HasElevationIcon) return;
            button.Style = string.Join(" ", button.Style!.Split(' ').Where(x => x != ElevationStyle));
        }
    }
}
