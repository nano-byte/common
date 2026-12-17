// Copyright Bastian Eicher
// Licensed under the MIT License

using NanoByte.Common.Native;

namespace NanoByte.Common.Controls;

/// <summary>
/// Shared helpers for simple modal boxes like <see cref="ErrorBox"/> and <see cref="OutputBox"/>.
/// </summary>
internal static class BoxExtensions
{
    extension(Form form)
    {
        /// <summary>
        /// Shows a form as a modal dialog, centered on the screen and visible in the taskbar if there is no <paramref name="owner"/>.
        /// </summary>
        /// <param name="owner">The parent window the dialog is modal to; can be <c>null</c>.</param>
        public DialogResult ShowBox(IWin32Window? owner)
        {
            if (owner == null)
            {
                form.StartPosition = FormStartPosition.CenterScreen;
                form.ShowInTaskbar = true;
                form.PreventPinning();
            }
            else form.ShowInTaskbar = false;

            return form.ShowDialog(owner);
        }
    }
}
