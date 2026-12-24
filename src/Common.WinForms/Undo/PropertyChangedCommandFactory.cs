// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.Undo;

/// <summary>
/// Provides methods for creating <see cref="PropertyChangedCommand"/>s.
/// </summary>
public static class PropertyChangedCommandFactory
{
    /// <summary>
    /// Initializes a <see cref="PropertyChangedCommand"/> after a property was first changed.
    /// </summary>
    /// <param name="e">The event data from the <see cref="PropertyGrid.PropertyValueChanged"/>.</param>
    /// <param name="target">The object the <see cref="PropertyGrid.SelectedObject"/> is target at.</param>
    public static PropertyChangedCommand ToPropertyChangedCommand(this PropertyValueChangedEventArgs e, object target)
        => new(target, e.GetChangedProperty(), e.OldValue, e.ChangedItem!.Value);

    /// <summary>
    /// Gets a descriptor for the property that was changed, relative to the object selected in the <see cref="PropertyGrid"/>.
    /// </summary>
    /// <param name="e">The event data from the <see cref="PropertyGrid.PropertyValueChanged"/>.</param>
    public static PropertyDescriptor GetChangedProperty(this PropertyValueChangedEventArgs e)
    {
        var item = e.ChangedItem!;
        var property = item.PropertyDescriptor!;
        if (item.GridItemType != GridItemType.Property) return property;

        var path = new List<PropertyDescriptor> {property};
        while (item.Parent is {GridItemType: GridItemType.Property, PropertyDescriptor: {} parentProperty} parent)
        {
            path.Insert(0, parentProperty);
            item = parent;
        }
        return path.Count == 1 ? property : new NestedPropertyDescriptor([..path]);
    }
}
