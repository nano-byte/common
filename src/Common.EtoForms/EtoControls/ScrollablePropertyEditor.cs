// Copyright Bastian Eicher
// Licensed under the MIT License

using System.ComponentModel.DataAnnotations;
using System.Reflection;
using NanoByte.Common.Net;

namespace NanoByte.Common.EtoControls;

/// <summary>
/// Implements <see cref="PropertyEditor"/> using cross-platform Eto.Forms controls.
/// </summary>
/// <remarks>
/// Uses check boxes for <see cref="bool"/>s, drop-downs for enums, numeric steppers for <see cref="int"/>s and text boxes with <see cref="TypeConverter"/>s for everything else.
/// </remarks>
internal sealed class ScrollablePropertyEditor : IPropertyEditor
{
    private readonly Scrollable _scrollable = new()
    {
        Border = BorderType.None,
        ExpandContentWidth = true,
        ExpandContentHeight = false,
        Size = new(100, 100) // Small preferred size, otherwise expanding the content width may grow the containing window
    };

    /// <inheritdoc/>
    public Control Control => _scrollable;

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
            Build();
        }
    }

    private object? _selectedObject;

    /// <inheritdoc/>
    public object? SelectedObject
    {
        get => _selectedObject;
        set
        {
            _selectedObject = value;
            Build();
        }
    }

    /// <summary>Callbacks that transfer the current property values to the editor controls.</summary>
    private readonly List<Action> _refreshActions = [];

    /// <summary>Callbacks that transfer pending text input to the properties.</summary>
    private readonly List<Action> _commitActions = [];

    /// <summary>Suppresses change events while editor controls are updated programmatically.</summary>
    private bool _refreshing;

    /// <summary>Incremented whenever the editor controls are replaced, to detect callbacks from controls that are no longer in use.</summary>
    private int _generation;

    private void Build()
    {
        _generation++;
        _refreshActions.Clear();
        _commitActions.Clear();

        if (_selectedObject == null)
        {
            _scrollable.Content = null;
            return;
        }

        var table = new TableLayout {Spacing = new(8, 4), Padding = 4};
        string? currentCategory = null;
        foreach (var property in TypeDescriptor.GetProperties(_selectedObject).Cast<PropertyDescriptor>()
                                               .Where(x => x.IsBrowsable)
                                               .OrderBy(x => x.Category)
                                               .ThenBy(x => x.DisplayName))
        {
            if (property.Category != currentCategory && property.Category != CategoryAttribute.Default.Category)
                table.Rows.Add(new TableRow(new Label {Text = property.Category, Font = SystemFonts.Bold()}));
            currentCategory = property.Category;

            var label = new Label {Text = property.DisplayName, VerticalAlignment = VerticalAlignment.Center, ToolTip = property.Description};
            if (!ReadOnly && !property.IsReadOnly && property.Attributes[typeof(DefaultValueAttribute)] != null)
                label.ContextMenu = BuildResetMenu(property);

            var editor = BuildEditor(property);
            editor.ToolTip = property.Description;

            table.Rows.Add(new TableRow(label, new TableCell(editor, scaleWidth: true)));
        }
        table.Rows.Add(new TableRow {ScaleHeight = true});

        _scrollable.Content = table;
        RefreshValues();
    }

    private ContextMenu BuildResetMenu(PropertyDescriptor property)
    {
        var resetItem = new ButtonMenuItem {Text = Resources.ResetValue};
        resetItem.Click += delegate
        {
            object? oldValue = property.GetValue(_selectedObject!);
            property.ResetValue(_selectedObject!);
            RefreshValues();
            PropertyValueChanged?.Invoke(this, new(property, oldValue, property.GetValue(_selectedObject!)));
        };
        return new ContextMenu(resetItem);
    }

    private Control BuildEditor(PropertyDescriptor property)
    {
        var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        if (ReadOnly || property.IsReadOnly)
        {
            var textBox = new TextBox {ReadOnly = true};
            _refreshActions.Add(() => textBox.Text = FormatValue(property));
            return textBox;
        }

        if (type == typeof(bool))
        {
            var checkBox = new CheckBox();
            _refreshActions.Add(() => checkBox.Checked = property.GetValue(_selectedObject!) is true);
            checkBox.CheckedChanged += delegate { SetValue(property, checkBox.Checked == true); };
            return checkBox;
        }

        if (type.IsEnum)
        {
            var dropDown = new DropDown {DataStore = Enum.GetValues(type).Cast<object>().ToList()};
            _refreshActions.Add(() => dropDown.SelectedValue = property.GetValue(_selectedObject!));
            dropDown.SelectedValueChanged += delegate
            {
                if (dropDown.SelectedValue != null) SetValue(property, dropDown.SelectedValue);
            };
            return dropDown;
        }

        if (type == typeof(int))
        {
            var range = property.Attributes[typeof(RangeAttribute)] as RangeAttribute;
            var stepper = new NumericStepper
            {
                DecimalPlaces = 0,
                MinValue = range?.Minimum is int min ? min : int.MinValue,
                MaxValue = range?.Maximum is int max ? max : int.MaxValue
            };
            _refreshActions.Add(() => stepper.Value = property.GetValue(_selectedObject!) as int? ?? 0);
            int generation = _generation;
            stepper.ValueChanged += delegate
            {
                // Pending input is committed on losing focus, which may be caused by the control being replaced
                if (generation == _generation) SetValue(property, (int)stepper.Value);
            };
            return stepper;
        }

        if (property.Attributes[typeof(PasswordPropertyTextAttribute)] is PasswordPropertyTextAttribute {Password: true})
        {
            var passwordBox = new PasswordBox();
            _refreshActions.Add(() => passwordBox.Text = FormatValue(property));
            HookTextCommit(passwordBox, property, () => passwordBox.Text);
            return passwordBox;
        }
        else
        {
            var textBox = new TextBox();
            _refreshActions.Add(() => textBox.Text = FormatValue(property));
            HookTextCommit(textBox, property, () => textBox.Text);
            return textBox;
        }
    }

    /// <summary>
    /// Applies text input when the control loses focus or the user presses Enter.
    /// </summary>
    private void HookTextCommit(Control control, PropertyDescriptor property, Func<string> getText)
    {
        int generation = _generation;

        void Commit()
        {
            if (generation != _generation) return;

            string text = getText();
            if (text == FormatValue(property)) return;

            if (TryParse(property, text, out object? value)) SetValue(property, value);
            else RefreshValues();
        }

        _commitActions.Add(Commit);
        control.LostFocus += delegate { Commit(); };
        control.KeyDown += (_, e) =>
        {
            if (e.Key == Keys.Enter) Commit();
        };
    }

    private string FormatValue(PropertyDescriptor property)
        => property.GetValue(_selectedObject!) switch
        {
            null => "",
            Uri uri => uri.ToStringRfc(),
            var value => property.Converter.ConvertToInvariantString(value) ?? ""
        };

    private bool TryParse(PropertyDescriptor property, string text, out object? value)
    {
        var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        try
        {
            if (string.IsNullOrEmpty(text) && (!type.IsValueType || type != property.PropertyType)) value = null;
            else if (type != typeof(string) && type.GetConstructor([typeof(string)]) != null) value = Activator.CreateInstance(type, text);
            else value = property.Converter.ConvertFromInvariantString(text);
            return true;
        }
        #region Error handling
        catch (Exception ex) when (ex is FormatException or ArgumentException or NotSupportedException or TargetInvocationException)
        {
            Msg.Inform(_scrollable, (ex.InnerException ?? ex).Message, MsgSeverity.Warn);
            value = null;
            return false;
        }
        #endregion
    }

    private void SetValue(PropertyDescriptor property, object? value)
    {
        if (_refreshing) return;

        object? oldValue = property.GetValue(_selectedObject!);
        try
        {
            property.SetValue(_selectedObject!, value);
        }
        #region Error handling
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or UnauthorizedAccessException or TargetInvocationException)
        {
            Msg.Inform(_scrollable, (ex.InnerException ?? ex).Message, MsgSeverity.Warn);
            RefreshValues();
            return;
        }
        #endregion

        PropertyValueChanged?.Invoke(this, new(property, oldValue, value));
    }

    /// <inheritdoc/>
    public void RefreshValues()
    {
        _refreshing = true;
        try
        {
            foreach (var action in _refreshActions) action();
        }
        finally
        {
            _refreshing = false;
        }
    }

    /// <inheritdoc/>
    public void CommitPendingChanges()
    {
        // Event handlers may cause the editor controls to be replaced
        foreach (var action in _commitActions.ToList()) action();
    }
}
