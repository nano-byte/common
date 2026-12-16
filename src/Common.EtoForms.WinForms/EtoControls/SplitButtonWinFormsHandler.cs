// Copyright Bastian Eicher
// Licensed under the MIT License

using Eto.WinForms.Forms.Controls;
using NanoByte.Common.Controls;

namespace NanoByte.Common.EtoControls;

/// <summary>
/// Shows <see cref="SplitButton"/>s as Windows Forms <see cref="DropDownButton"/>s.
/// </summary>
internal class SplitButtonWinFormsHandler : ButtonHandler<DropDownButton, SplitButton, Button.ICallback>, SplitButton.IHandler
{
    /// <inheritdoc/>
    protected override DropDownButton CreateControl()
        => new() {ShowSplit = true};

    /// <inheritdoc/>
    protected override Size GetDefaultMinimumSize() => ButtonHandler.DefaultMinimumSize;
}
