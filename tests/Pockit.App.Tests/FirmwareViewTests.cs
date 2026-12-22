using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAvalonia.UI.Controls;
using Pockit.App.Controls;
using Pockit.App.ViewModels;
using Pockit.App.Views;

namespace Pockit.App.Tests;

public class FirmwareViewTests
{
    private static Window Show(FirmwareViewModel vm) => Headless.Show(new FirmwareView { DataContext = vm }, height: 900);

    private static void ExpandHistory(Window window)
    {
        window.GetVisualDescendants().OfType<FASettingsExpander>().Single(e => e.Header as string == "Release history").IsExpanded = true;
        Dispatcher.UIThread.RunJobs();
    }

    private static Color PresenterColor(Button button) =>
        ((ISolidColorBrush)button.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().First().Background!).Color;

    private static Button ButtonWith(Window window, string text) =>
        window.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == text && b.IsEffectivelyVisible);

    [AvaloniaFact]
    public void ShowsTheStatusAndTheReleases()
    {
        var window = Show(new FirmwareViewModel());

        var texts = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        Assert.Contains("Firmware 3.0 is available", texts);
        Assert.Contains("New: Sample release note", texts);
        Assert.Contains("What's new in 3.0", texts);
    }

    [AvaloniaFact]
    public void InfoBars_PutTheTitleAboveTheMessage()
    {
        var vm = new FirmwareViewModel();
        var window = Show(vm);
        vm.Notice.Show("Deleted the file", "It's no longer on the card.");
        Dispatcher.UIThread.RunJobs();

        Assert.All(window.GetVisualDescendants().OfType<FAInfoBar>(), b => Assert.IsType<StackedInfoBar>(b));
        var bar = window.GetVisualDescendants().OfType<StackedInfoBar>().Single(b => b.IsOpen);
        var title = bar.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "Deleted the file");
        var message = bar.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "It's no longer on the card.");
        Assert.True(message.TranslatePoint(default, window)!.Value.Y >= title.TranslatePoint(default, window)!.Value.Y + title.Bounds.Height);
        Headless.Screenshot(window, "firmware-notice");
    }

    [AvaloniaFact]
    public void DownloadToCard_IsTheOnlyAccentButton()
    {
        var window = Show(new FirmwareViewModel());
        ExpandHistory(window);

        var download = ButtonWith(window, "Download to card");
        var plain = window.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "Download" && b.IsEffectivelyVisible);

        Assert.NotEqual(PresenterColor(plain), PresenterColor(download));
        Assert.Single(window.GetLogicalDescendants().OfType<Button>(), b => b.Classes.Contains("accent"));
    }

    [AvaloniaFact]
    public void HistoryButtons_HaveNamesThatSayWhichRelease()
    {
        var window = Show(new FirmwareViewModel());
        ExpandHistory(window);

        var names = window.GetVisualDescendants().OfType<Button>()
            .Select(b => Avalonia.Automation.AutomationProperties.GetName(b))
            .Where(n => !string.IsNullOrEmpty(n))
            .ToList();

        Assert.Contains("Download Firmware 2.7 to card", names);
        Assert.Contains("Release notes of Firmware 2.7", names);
    }
}
