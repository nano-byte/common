// Copyright Bastian Eicher
// Licensed under the MIT License

using System.ComponentModel.DataAnnotations;

namespace NanoByte.Common.EtoControls;

/// <summary>
/// Displays the public properties of an object and optionally allows editing them. A simplified alternative to the Windows Forms PropertyGrid.
/// </summary>
/// <remarks>
/// Respects <see cref="BrowsableAttribute"/>, <see cref="CategoryAttribute"/>, <see cref="DisplayNameAttribute"/>, <see cref="DescriptionAttribute"/>, <see cref="DefaultValueAttribute"/>, <see cref="PasswordPropertyTextAttribute"/> and <see cref="RangeAttribute"/>.
/// </remarks>
public sealed class PropertyEditor : Panel
{
    private readonly IPropertyEditor _implementation;

    /// <summary>
    /// Only display the property values, do not allow editing them.
    /// </summary>
    [DefaultValue(false), Description("Only display the property values, do not allow editing them.")]
    public bool ReadOnly { get => _implementation.ReadOnly; set => _implementation.ReadOnly = value; }

    /// <summary>
    /// Occurs when the user changed a property value.
    /// </summary>
    public event EventHandler<PropertyValueChangedEventArgs>? PropertyValueChanged;

    /// <summary>
    /// Creates a new property editor.
    /// </summary>
    public PropertyEditor()
    {
        var platform = Eto.Platform.Instance;
        _implementation = platform.Supports<IPropertyEditor>()
            ? platform.Create<IPropertyEditor>()
            : new ScrollablePropertyEditor();

        _implementation.PropertyValueChanged += (_, e) => PropertyValueChanged?.Invoke(this, e);

        Content = _implementation.Control;
    }

    /// <summary>
    /// The object whose properties are displayed; can be <c>null</c>.
    /// </summary>
    public object? SelectedObject { get => _implementation.SelectedObject; set => _implementation.SelectedObject = value; }

    /// <summary>
    /// Updates the displayed values after the <see cref="SelectedObject"/> was modified externally.
    /// </summary>
    public void RefreshValues() => _implementation.RefreshValues();

    /// <summary>
    /// Applies any text input that has not been committed yet (e.g., because the control still has focus).
    /// </summary>
    /// <remarks>Call this before reading the <see cref="SelectedObject"/>, e.g., when the user clicks an OK button.</remarks>
    public void CommitPendingChanges() => _implementation.CommitPendingChanges();
}
