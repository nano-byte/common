// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.EtoControls;

/// <summary>
/// Creates platform-specific implementations of <see cref="FilteredTreeView{T}"/>.
/// </summary>
/// <remarks>Register an implementation with <see cref="Eto.Platform.Add{T}"/> to replace the cross-platform implementation.</remarks>
internal interface IFilteredTreeViewFactory
{
    /// <summary>
    /// Creates a new implementation of <see cref="FilteredTreeView{T}"/>.
    /// </summary>
    /// <typeparam name="T">The type of <see cref="INamed"/> object to list.</typeparam>
    IFilteredTreeView<T> Create<T>() where T : INamed;
}
