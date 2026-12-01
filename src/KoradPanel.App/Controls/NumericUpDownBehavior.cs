using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace KoradPanel.App.Controls;

/// <summary>
/// App-wide NumericUpDown behaviour: an emptied field (Value = null) is allowed while typing, and
/// when the field loses focus still empty, the last valid value is restored.
/// </summary>
public static class NumericUpDownBehavior
{
    private static readonly AttachedProperty<decimal?> LastValueProperty =
        AvaloniaProperty.RegisterAttached<NumericUpDown, decimal?>("LastValue", typeof(NumericUpDownBehavior));

    private static bool _registered;

    public static void Register()
    {
        if (_registered) return;
        _registered = true;

        NumericUpDown.ValueProperty.Changed.AddClassHandler<NumericUpDown>((n, e) =>
        {
            if (e.NewValue is decimal d) n.SetValue(LastValueProperty, d);
        });

        // LostFocus bubbles up from the inner TextBox; check after the focus change has completed.
        InputElement.LostFocusEvent.AddClassHandler<NumericUpDown>((n, _) =>
            Dispatcher.UIThread.Post(() =>
            {
                if (n.Value is null && !n.IsKeyboardFocusWithin && n.GetValue(LastValueProperty) is { } last)
                    n.Value = last;
            }));
    }
}
