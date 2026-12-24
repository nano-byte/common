// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.EtoControls;

/// <summary>
/// Creates <see cref="FilteredTreeViewWinForms{T}"/>s.
/// </summary>
internal sealed class FilteredTreeViewWinFormsFactory : IFilteredTreeViewFactory
{
    /// <inheritdoc/>
    public IFilteredTreeView<T> Create<T>() where T : INamed
        => new FilteredTreeViewWinForms<T>();
}
