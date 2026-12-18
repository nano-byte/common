// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.Controls;

/// <summary>
/// An object that can provide its own context menu.
/// </summary>
/// <seealso cref="Controls.FilteredTreeView{T}"/>
public interface IContextMenu
{
    /// <summary>
    /// Returns the context menu for this object; can be <c>null</c>.
    /// </summary>
    /// <remarks>The caller takes ownership of the menu and disposes it when it is no longer needed, so return a new instance each time.</remarks>
    ContextMenuStrip? GetContextMenu();
}
