// Copyright Bastian Eicher
// Licensed under the MIT License

using NanoByte.Common.Controls;
using NanoByte.Common.Undo;
using TypeDescriptor = System.ComponentModel.TypeDescriptor;

namespace NanoByte.Common.EtoControls;

/// <summary>
/// Implements <see cref="PropertyEditor"/> using a Windows Forms <see cref="System.Windows.Forms.PropertyGrid"/>.
/// </summary>
internal sealed class PropertyEditorWinForms : IPropertyEditor
{
    private readonly ResettablePropertyGrid _propertyGrid = new() {ToolbarVisible = false};
    private readonly System.Windows.Forms.ContextMenuStrip? _resetMenu;

    public PropertyEditorWinForms()
    {
        _resetMenu = _propertyGrid.ContextMenuStrip;
        _propertyGrid.PropertyValueChanged += (_, e)
            => PropertyValueChanged?.Invoke(this, new(e.GetChangedProperty(), e.OldValue, e.ChangedItem!.Value));

        Control = _propertyGrid.ToEto();
        Control.Size = new(100, 100); // Small preferred size, otherwise the control may grow the containing window
    }

    /// <inheritdoc/>
    public Control Control { get; }

    /// <inheritdoc/>
    public event EventHandler<PropertyValueChangedEventArgs>? PropertyValueChanged;

    /// <inheritdoc/>
    public bool ReadOnly
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            _propertyGrid.ContextMenuStrip = value ? null : _resetMenu;
            UpdateSelectedObject();
        }
    }

    /// <inheritdoc/>
    public object? SelectedObject
    {
        get;
        set
        {
            field = value;
            UpdateSelectedObject();
        }
    }

    private void UpdateSelectedObject()
        => _propertyGrid.SelectedObject = ReadOnly && SelectedObject is {} target ? new ReadOnlyView(target) : SelectedObject;

    /// <inheritdoc/>
    public void RefreshValues() => _propertyGrid.Refresh();

    /// <inheritdoc/>
    public void CommitPendingChanges()
    {
        // The grid applies text input when its text box loses focus, so move the focus from there to the grid itself
        if (_propertyGrid.ContainsFocus) _propertyGrid.Focus();
    }

    /// <summary>
    /// Makes a <see cref="System.Windows.Forms.PropertyGrid"/> treat all properties of an object as read-only, without affecting how the object is displayed elsewhere.
    /// </summary>
    private sealed class ReadOnlyView(object target) : CustomTypeDescriptor(TypeDescriptor.GetProvider(target).GetTypeDescriptor(target))
    {
        public override AttributeCollection GetAttributes()
            => AttributeCollection.FromExisting(base.GetAttributes(), ReadOnlyAttribute.Yes);

        public override object GetPropertyOwner(PropertyDescriptor? pd) => target;
    }
}
