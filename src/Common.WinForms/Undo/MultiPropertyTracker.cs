// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.Undo;

/// <summary>
/// Tracks values in <see cref="PropertyGrid"/>s in order to be able to generate <see cref="MultiPropertyChangedCommand"/>s after a property was changed.
/// </summary>
/// <remarks>Call <see cref="Control.Refresh"/> on the <see cref="PropertyGrid"/> after modifying the selected objects by other means.</remarks>
public sealed class MultiPropertyTracker
{
    /// <summary>The property grid being tracked.</summary>
    private readonly PropertyGrid _propertyGrid;

    /// <summary>Contains backups of the values of a property for each target.</summary>
    private (string Property, object[] Targets, object?[] Values)? _backup;

    /// <summary>The backup of the same property that was replaced by <see cref="_backup"/> while handling the current window message.</summary>
    private object?[]? _replacedValues;

    /// <summary>
    /// Creates a new multi-property tracker.
    /// </summary>
    /// <param name="propertyGrid">The property grid being tracked.</param>
    public MultiPropertyTracker(PropertyGrid propertyGrid)
    {
        _propertyGrid = propertyGrid ?? throw new ArgumentNullException(nameof(propertyGrid));
        propertyGrid.SelectedGridItemChanged += SelectionChanged;
    }

    /// <summary>
    /// Reacts to any focus change in the <see cref="PropertyGrid"/> and creates backups of the current values before the user can change them.
    /// </summary>
    private void SelectionChanged(object? sender, SelectedGridItemChangedEventArgs e)
    {
        _replacedValues = null;

        // Only handle property selections
        if (e.NewSelection is not { GridItemType: GridItemType.Property })
        {
            _backup = null;
            return;
        }

        var previous = _backup;
        var current = CreateBackup(e.NewSelection);
        _backup = current;

        // Some properties (e.g., nested in value types) cause a re-selection before the change is reported, so keep the previous backup until the current window message was handled
        if (previous is var (property, targets, values) && property == current.Property && targets.SequenceEqual(current.Targets) && _propertyGrid.IsHandleCreated)
        {
            _replacedValues = values;
            _propertyGrid.BeginInvoke(new Action(() =>
            {
                if (_replacedValues == values) _replacedValues = null;
            }));
        }
    }

    private (string Property, object[] Targets, object?[] Values) CreateBackup(GridItem item)
    {
        string property = MoveOutOfNested(item).PropertyDescriptor!.Name;
        object[] targets = _propertyGrid.SelectedObjects;
        return (property, targets, [..targets.Select(x => x.GetType().GetProperty(property)!.GetValue(x, null))]);
    }

    /// <summary>
    /// Creates an undo command representing a property change the <see cref="PropertyGrid"/> has just performed.
    /// </summary>
    /// <param name="changedItem">The property grid item that was changed.</param>
    /// <exception cref="InvalidOperationException">No change was recorded yet.</exception>
    public IUndoCommand GetCommand(GridItem changedItem)
    {
        var current = CreateBackup(changedItem);
        if (_backup is not var (property, _, oldValues) || property != current.Property) throw new InvalidOperationException("No change was recorded yet.");
        if (_replacedValues != null && oldValues.SequenceEqual(current.Values)) oldValues = _replacedValues;

        // The current values are the old values for the next change
        _backup = current;
        _replacedValues = null;

        return new MultiPropertyChangedCommand(current.Targets, MoveOutOfNested(changedItem).PropertyDescriptor!, oldValues, current.Values.FirstOrDefault());
    }

    /// <summary>
    /// Moves up a hierarchy of nested properties to the top element that is still a property.
    /// </summary>
    private static GridItem MoveOutOfNested(GridItem item)
    {
        while (item.Parent is {GridItemType: GridItemType.Property})
            item = item.Parent;
        return item;
    }
}
