// Copyright Bastian Eicher
// Licensed under the MIT License

using Eto;

namespace NanoByte.Common.EtoControls;

/// <summary>
/// A <see cref="CheckBoxCell"/> that also shows a text next to the check box.
/// Unlike separate check box and text columns, both are indented together in the first column of a <see cref="TreeGridView"/>.
/// </summary>
/// <remarks>Not supported on all platforms. Check <see cref="IsSupported"/> and fall back to separate columns otherwise.</remarks>
[Handler(typeof(IHandler))]
public class CheckBoxTextCell : CheckBoxCell
{
    /// <summary>
    /// Indicates whether the current platform supports <see cref="CheckBoxTextCell"/>.
    /// </summary>
    public static bool IsSupported => Platform.Instance.Supports<IHandler>();

    /// <summary>
    /// Gets the text to show next to the check box for an item.
    /// </summary>
    public IIndirectBinding<string>? TextBinding { get; set; }

    /// <summary>
    /// Handler interface for <see cref="CheckBoxTextCell"/>.
    /// </summary>
    /// <remarks>Has no members of its own, but lets platforms register a handler specifically for check boxes with text.</remarks>
    public new interface IHandler : CheckBoxCell.IHandler;
}
