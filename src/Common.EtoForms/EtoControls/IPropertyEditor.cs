// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.EtoControls;

/// <summary>
/// An implementation of <see cref="PropertyEditor"/>, either cross-platform or native to a specific platform.
/// </summary>
/// <remarks>Register an implementation with <see cref="Eto.Platform.Add{T}"/> to replace the cross-platform implementation.</remarks>
internal interface IPropertyEditor
{
    /// <summary>
    /// The control to display.
    /// </summary>
    Control Control { get; }

    /// <summary>
    /// Only display the property values, do not allow editing them.
    /// </summary>
    bool ReadOnly { get; set; }

    /// <summary>
    /// Occurs when the user changed a property value.
    /// </summary>
    event EventHandler<PropertyValueChangedEventArgs>? PropertyValueChanged;

    /// <summary>
    /// The object whose properties are displayed; can be <c>null</c>.
    /// </summary>
    object? SelectedObject { get; set; }

    /// <summary>
    /// Updates the displayed values after the <see cref="SelectedObject"/> was modified externally.
    /// </summary>
    void RefreshValues();

    /// <summary>
    /// Applies any text input that has not been committed yet (e.g., because the control still has focus).
    /// </summary>
    void CommitPendingChanges();
}
