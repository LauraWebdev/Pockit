using Avalonia;
using Avalonia.Controls;
using Pockit.App.ViewModels;
using Pockit.Core.Screenshots;

namespace Pockit.App.Controls;

public sealed class ExportMenu : MenuFlyout
{
    public static readonly StyledProperty<ScreenshotExportChoices?> ChoicesProperty =
        AvaloniaProperty.Register<ExportMenu, ScreenshotExportChoices?>(nameof(Choices));

    public ScreenshotExportChoices? Choices
    {
        get => GetValue(ChoicesProperty);
        set => SetValue(ChoicesProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ChoicesProperty)
        {
            Fill(change.GetNewValue<ScreenshotExportChoices?>());
        }
    }

    private void Fill(ScreenshotExportChoices? choices)
    {
        Items.Clear();
        if (choices is null)
        {
            return;
        }

        Items.Add(new MenuItem { Header = choices.Heading, IsEnabled = false });
        Items.Add(new Separator());
        Add("Original size", ScreenshotExportSize.Original);
        Add("Analogue Pocket display", ScreenshotExportSize.PocketDisplay);
        Add("2x", ScreenshotExportSize.Double);
        Add("3x", ScreenshotExportSize.Triple);
        Add("4x", ScreenshotExportSize.Quadruple);

        void Add(string name, ScreenshotExportSize size)
        {
            var pixels = new TextBlock { Text = choices.Pixels(size), Margin = new Thickness(24, 0, 0, 0) };
            pixels.Classes.Add("secondary");
            DockPanel.SetDock(pixels, Dock.Right);

            Items.Add(new MenuItem
            {
                Header = new DockPanel { MinWidth = 260, Children = { pixels, new TextBlock { Text = name } } },
                Command = choices.ExportCommand,
                CommandParameter = size,
            });
        }
    }
}
