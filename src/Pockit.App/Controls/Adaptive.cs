using System;
using Avalonia;
using Avalonia.Controls;

namespace Pockit.App.Controls;

/// <summary>
/// Gives a control the <c>narrow</c> class when it's narrower than <see cref="NarrowBelowProperty"/>
/// </summary>
public static class Adaptive
{
    public static readonly AttachedProperty<double> NarrowBelowProperty =
        AvaloniaProperty.RegisterAttached<Control, Control, double>("NarrowBelow", double.NaN);

    public const string NarrowClass = "narrow";

    static Adaptive()
    {
        NarrowBelowProperty.Changed.AddClassHandler<Control>((control, _) => Update(control));
        Visual.BoundsProperty.Changed.AddClassHandler<Control>((control, _) =>
        {
            if (!double.IsNaN(GetNarrowBelow(control)))
            {
                Update(control);
            }
        });
    }

    public static double GetNarrowBelow(Control control) => control.GetValue(NarrowBelowProperty);

    public static void SetNarrowBelow(Control control, double value) => control.SetValue(NarrowBelowProperty, value);

    private static void Update(Control control)
    {
        var limit = GetNarrowBelow(control);

        // Wait for first update to apply
        var narrow = !double.IsNaN(limit) && control.Bounds.Width > 0 && control.Bounds.Width < limit;
        control.Classes.Set(NarrowClass, narrow);
    }
}
