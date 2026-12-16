using System.Collections;
using System.Collections.Specialized;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;

namespace Pockit.App.Controls;

public static class ChoiceMenu
{
    public static readonly AttachedProperty<IEnumerable?> ChoicesProperty =
        AvaloniaProperty.RegisterAttached<Button, Button, IEnumerable?>("Choices");

    public static readonly AttachedProperty<object?> SelectedProperty =
        AvaloniaProperty.RegisterAttached<Button, Button, object?>("Selected", defaultBindingMode: BindingMode.TwoWay);

    private static readonly AttachedProperty<NotifyCollectionChangedEventHandler?> WatcherProperty =
        AvaloniaProperty.RegisterAttached<Button, Button, NotifyCollectionChangedEventHandler?>("Watcher");

    static ChoiceMenu()
    {
        ChoicesProperty.Changed.AddClassHandler<Button>((button, e) =>
        {
            if (e.OldValue is INotifyCollectionChanged old && button.GetValue(WatcherProperty) is { } watcher)
            {
                old.CollectionChanged -= watcher;
            }

            if (e.NewValue is INotifyCollectionChanged changing)
            {
                NotifyCollectionChangedEventHandler handler = (_, _) => Fill(button);
                changing.CollectionChanged += handler;
                button.SetValue(WatcherProperty, handler);
            }

            Fill(button);
        });
        SelectedProperty.Changed.AddClassHandler<Button>((button, _) => Check(button));
    }

    public static IEnumerable? GetChoices(Button button) => button.GetValue(ChoicesProperty);

    public static void SetChoices(Button button, IEnumerable? value) => button.SetValue(ChoicesProperty, value);

    public static object? GetSelected(Button button) => button.GetValue(SelectedProperty);

    public static void SetSelected(Button button, object? value) => button.SetValue(SelectedProperty, value);

    private static ItemCollection ItemsOf(Button button)
    {
        if (button.Flyout is not MenuFlyout flyout)
        {
            flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
            button.Flyout = flyout;
        }

        return flyout.Items;
    }

    private static void Fill(Button button)
    {
        var items = ItemsOf(button);
        items.Clear();
        var group = "choice" + button.GetHashCode();
        foreach (var choice in GetChoices(button)?.Cast<object?>() ?? [])
        {
            var item = new MenuItem
            {
                Header = choice?.ToString(),
                Tag = choice,
                ToggleType = MenuItemToggleType.Radio,
                GroupName = group,
                IsChecked = Equals(choice, GetSelected(button)),
            };
            item.Click += (_, _) => button.SetCurrentValue(SelectedProperty, choice);
            items.Add(item);
        }
    }

    private static void Check(Button button)
    {
        foreach (var item in ItemsOf(button).OfType<MenuItem>())
        {
            item.IsChecked = Equals(item.Tag, GetSelected(button));
        }
    }
}
