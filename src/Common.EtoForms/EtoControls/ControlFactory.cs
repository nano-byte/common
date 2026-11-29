// Copyright Bastian Eicher
// Licensed under the MIT License

using Binding = Eto.Forms.Binding;

namespace NanoByte.Common.EtoControls;

/// <summary>
/// Factory methods for common layout patterns and controls.
/// </summary>
public static class ControlFactory
{
    /// <summary>
    /// Creates a vertical stack whose items fill its full width.
    /// </summary>
    /// <param name="spacing">The space between items.</param>
    /// <param name="items">The items to place in the stack.</param>
    public static StackLayout VerticalStack(int spacing, params StackLayoutItem[] items)
        => new(items)
        {
            Orientation = Orientation.Vertical,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Spacing = spacing
        };

    /// <summary>
    /// Creates a horizontal stack whose items are centered vertically.
    /// </summary>
    /// <param name="spacing">The space between items.</param>
    /// <param name="items">The items to place in the stack. Use <see cref="Spacer"/> to push the following items to the right.</param>
    public static StackLayout HorizontalStack(int spacing, params StackLayoutItem[] items)
        => new(items)
        {
            Orientation = Orientation.Horizontal,
            VerticalContentAlignment = VerticalAlignment.Center,
            Spacing = spacing
        };

    /// <summary>
    /// Creates a row of buttons and similar controls.
    /// </summary>
    /// <param name="items">The items to place in the row. Use <see cref="Spacer"/> to push the following items to the right.</param>
    public static StackLayout ButtonBar(params StackLayoutItem[] items)
        => HorizontalStack(6, items);

    /// <summary>
    /// An empty item that takes up all remaining space in a <see cref="StackLayout"/>.
    /// </summary>
    public static StackLayoutItem Spacer
        => new(null, expand: true);

    /// <summary>
    /// Creates a captioned group box.
    /// </summary>
    /// <param name="text">The caption of the group box.</param>
    /// <param name="content">The content of the group box.</param>
    public static GroupBox Group([Localizable(true)] string text, Control content)
        => new() {Text = text, Padding = 6, Content = content};

    /// <summary>
    /// Creates a label for word-wrapped text that reflows when its width changes.
    /// </summary>
    /// <param name="text">The text to display.</param>
    public static Label WrappedLabel([Localizable(true)] string text)
        => new Label {Text = text, Wrap = WrapMode.Word}.ReflowOnResize();

    /// <summary>
    /// Creates a label for the input control next to it, centered vertically.
    /// </summary>
    /// <param name="text">The text to display.</param>
    public static Label FieldLabel([Localizable(true)] string text)
        => new() {Text = text, VerticalAlignment = VerticalAlignment.Center};

    /// <summary>
    /// Creates a text column for a <see cref="GridView"/>.
    /// </summary>
    /// <typeparam name="T">The type of the rows in the grid.</typeparam>
    /// <param name="headerText">The text to display in the column header.</param>
    /// <param name="getValue">Gets the text to display for a row.</param>
    /// <param name="setValue">Applies text edited by the user to a row; <c>null</c> for a read-only column.</param>
    /// <param name="expand"><c>true</c> to have the column fill the remaining width of the grid.</param>
    public static GridColumn TextColumn<T>([Localizable(true)] string headerText, Func<T, string?> getValue, Action<T, string?>? setValue = null, bool expand = false)
        => new()
        {
            HeaderText = headerText,
            Expand = expand,
            Editable = setValue != null,
            DataCell = new TextBoxCell {Binding = Binding.Delegate(getValue, setValue)}
        };
}
