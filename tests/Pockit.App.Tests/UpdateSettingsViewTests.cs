using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using FluentAvalonia.UI.Controls;
using Pockit.App.ViewModels;
using Pockit.App.Views;
using Pockit.Core.Settings;
using Pockit.Core.Storage;
using Pockit.Core.Tests;

namespace Pockit.App.Tests;

public sealed class UpdateSettingsViewTests : IDisposable
{
    private readonly UpdateTestEnvironment _env = new();
    private readonly TempDirectory _temp = new();

    public void Dispose()
    {
        _env.Dispose();
        _temp.Dispose();
    }

    [AvaloniaFact]
    public async Task AvailableUpdate_IsShownAndMarkedInTheNavigation()
    {
        var settings = new SettingsViewModel(new AppSettingsStore(Path.Combine(_temp.Path, "settings.json")), new AppSettings(), _ => { },
            _temp.Path, _temp.Path, _ => Task.CompletedTask, _env.Updates);
        var main = new MainViewModel(new PocketFolderCheck(_temp.Path, PocketFolderProblem.None, new DeviceInfo(null, null, new FirmwareVersion(2, 5), null)),
            settings, new FirmwareViewModel(), new CoresViewModel(), new PlatformsViewModel(), new PalettesViewModel(), new ScreenshotsViewModel(), new CameraViewModel(), new SavesViewModel());
        var window = new MainWindow { DataContext = main };
        window.Show();
        main.Navigate("Settings");
        await Headless.SettleAsync();
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<FAInfoBadge>(), b => b.IsEffectivelyVisible);

        await _env.Updates.CheckInBackgroundAsync();
        await Headless.SettleAsync();
        Headless.Screenshot(window, "update-settings");

        Assert.Contains(window.GetVisualDescendants().OfType<FAInfoBadge>(), b => b.IsEffectivelyVisible);
        Assert.Contains("Pockit 1.1.0 is available", Headless.VisibleTexts(window));
    }
}
