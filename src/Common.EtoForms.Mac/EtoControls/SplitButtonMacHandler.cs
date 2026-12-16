// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Text;
using Eto.Mac;
using Eto.Mac.Forms.Controls;
using MonoMac.AppKit;
using MonoMac.Foundation;
using MonoMac.ObjCRuntime;
using Messaging = MonoMac.ObjCRuntime.Messaging;

namespace NanoByte.Common.EtoControls;

/// <summary>
/// Shows <see cref="SplitButton"/>s as a native <c>NSComboButton</c>.
/// </summary>
internal class SplitButtonMacHandler : MacControl<NSControl, SplitButton, Button.ICallback>, SplitButton.IHandler
{
    /// <inheritdoc/>
    protected override NSControl CreateControl()
    {
        // NSComboButton is not bound by MonoMac, so it is created via the Objective-C runtime.
        // Uses the default NSComboButtonStyleSplit, where clicking the arrow opens the menu.
        using var title = new NSString("");
        return Runtime.GetNSObject<NSControl>(Messaging.IntPtr_objc_msgSend_IntPtr_IntPtr_IntPtr_IntPtr(
            Class.GetHandle("NSComboButton"), Selector.GetHandle("comboButtonWithTitle:menu:target:action:"),
            title.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero));
    }

    /// <inheritdoc/>
    protected override void Initialize()
    {
        base.Initialize();
        Control.Activated += delegate { Callback.OnClick(Widget, EventArgs.Empty); };
    }

    /// <inheritdoc/>
    public override ContextMenu ContextMenu
    {
        get => base.ContextMenu;
        set
        {
            base.ContextMenu = value;
            Control.Menu = (value?.Handler as Eto.Mac.Forms.Menu.ContextMenuHandler)?.Control; // NSComboButton.menu overrides NSResponder.menu
        }
    }

    private string? _text;

    /// <inheritdoc/>
    public string? Text
    {
        get => _text;
        set
        {
            _text = value;
            UpdateTitle();
        }
    }

    private void UpdateTitle()
    {
        string text = _text ?? "";
        using var title = new NSString(UseMnemonic ? StripMnemonic(text) : text);
        Messaging.void_objc_msgSend_IntPtr(Control.Handle, Selector.GetHandle("setTitle:"), title.Handle);
        InvalidateMeasure();
    }

    /// <summary>
    /// Removes Windows-style mnemonic markers (<c>&amp;</c>), which macOS does not use.
    /// </summary>
    private static string StripMnemonic(string text)
    {
        var builder = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '&' && i + 1 < text.Length) i++; // "&&" becomes "&", "&x" becomes "x"
            builder.Append(text[i]);
        }
        return builder.ToString();
    }

    /// <inheritdoc/>
    public bool UseMnemonic
    {
        get;
        set
        {
            field = value;
            UpdateTitle();
        }
    } = true;

    /// <inheritdoc/>
    /// <remarks>Has no effect, since macOS does not display mnemonics.</remarks>
    public bool AlwaysShowMnemonic { get; set; }

    /// <inheritdoc/>
    /// <remarks>Not supported on macOS: <c>NSComboButton</c> always uses the system text color.</remarks>
    public Color TextColor { get; set; }

    private Image? _image;

    /// <inheritdoc/>
    public Image? Image
    {
        get => _image;
        set
        {
            _image = value;
            Messaging.void_objc_msgSend_IntPtr(Control.Handle, Selector.GetHandle("setImage:"), value?.ToNS()?.Handle ?? IntPtr.Zero);
            InvalidateMeasure();
        }
    }

    /// <inheritdoc/>
    /// <remarks>Not supported on macOS: <c>NSComboButton</c> always places the image before the text.</remarks>
    public ButtonImagePosition ImagePosition { get; set; }

    /// <inheritdoc/>
    /// <remarks>Not supported on macOS: <c>NSComboButton</c> always places the image next to the text.</remarks>
    public bool ImageNextToText { get; set; }
}
