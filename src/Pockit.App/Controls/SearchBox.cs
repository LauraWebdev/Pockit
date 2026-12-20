using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Pockit.App.Controls;

/// <summary>Escape in a search box with text clears it</summary>
public static class SearchBox
{
    public static readonly AttachedProperty<bool> ClearOnEscapeProperty =
        AvaloniaProperty.RegisterAttached<TextBox, TextBox, bool>("ClearOnEscape");

    static SearchBox()
    {
        ClearOnEscapeProperty.Changed.AddClassHandler<TextBox>((box, e) =>
        {
            if (e.NewValue is true)
            {
                box.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
            }
            else
            {
                box.RemoveHandler(InputElement.KeyDownEvent, OnKeyDown);
            }
        });
    }

    public static bool GetClearOnEscape(TextBox box) => box.GetValue(ClearOnEscapeProperty);

    public static void SetClearOnEscape(TextBox box, bool value) => box.SetValue(ClearOnEscapeProperty, value);

    private static void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && sender is TextBox { Text.Length: > 0 } box)
        {
            box.SetCurrentValue(TextBox.TextProperty, string.Empty);
            e.Handled = true;
        }
    }
}
