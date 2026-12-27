// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.Controls;

/// <summary>
/// Allows the input of a <see cref="TimeSpan"/> using <see cref="NumericUpDown"/> boxes.
/// </summary>
public partial class TimeSpanControl : UserControl
{
    /// <summary>The last value that was set.</summary>
    private TimeSpan _value;

    /// <summary>What the boxes show for <see cref="_value"/>.</summary>
    private TimeSpan _displayedValue;

    /// <summary>
    /// The time span currently represented by the control.
    /// </summary>
    /// <remarks>Fractions of seconds and negative values are not displayed but are preserved unless the user changes the value.</remarks>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public TimeSpan Value
    {
        get
        {
            var enteredValue = new TimeSpan((int)upDownDays.Value, (int)upDownHours.Value, (int)upDownMinutes.Value, (int)upDownSeconds.Value);
            return enteredValue == _displayedValue ? _value : enteredValue;
        }
        set
        {
            _value = value;
            _displayedValue = value < TimeSpan.Zero
                ? TimeSpan.Zero
                : new(Math.Min(value.Days, (int)upDownDays.Maximum), value.Hours, value.Minutes, value.Seconds);

            upDownDays.Value = _displayedValue.Days;
            upDownHours.Value = _displayedValue.Hours;
            upDownMinutes.Value = _displayedValue.Minutes;
            upDownSeconds.Value = _displayedValue.Seconds;
        }
    }

    public TimeSpanControl()
    {
        InitializeComponent();
        upDownDays.Maximum = TimeSpan.MaxValue.Days - 1; // Can be combined with any time of day
    }
}
