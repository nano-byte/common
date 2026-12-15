// Copyright Bastian Eicher
// Licensed under the MIT License

using Eto;

namespace NanoByte.Common.EtoControls;

/// <summary>
/// A <see cref="Button"/> split into a main part that raises <see cref="Button.Click"/> and an arrow that opens the <see cref="Control.ContextMenu"/>.
/// </summary>
[Handler(typeof(IHandler))]
public class SplitButton : Button
{
    private SplitButton() {}

    /// <summary>
    /// Creates a <see cref="SplitButton"/> if the current platform has a handler for it, otherwise a plain <see cref="Button"/>.
    /// </summary>
    public static Button Create()
        => Platform.Instance.Supports<IHandler>() ? new SplitButton() : new Button();

    /// <summary>
    /// Handler interface for <see cref="SplitButton"/>.
    /// </summary>
    /// <remarks>Has no members of its own, but lets platforms register a handler specifically for split buttons.</remarks>
    public new interface IHandler : Button.IHandler;
}
