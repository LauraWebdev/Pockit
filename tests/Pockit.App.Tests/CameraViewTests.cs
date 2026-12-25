using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Pockit.App.ViewModels;
using Pockit.App.Views;
using Pockit.Core.Tests.Camera;
using static Pockit.App.Tests.Headless;

namespace Pockit.App.Tests;

public sealed class CameraViewTests : IDisposable
{
    private readonly CoresTestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    private async Task<ScreenshotsViewModel> LoadAsync()
    {
        var vm = _env.CreateScreenshots();
        await vm.LoadAsync();
        return vm;
    }

    [AvaloniaFact]
    public async Task Tab_ShowsThePhotosOfACameraSave()
    {
        _env.WriteBytes("Saves/gb/common/Game Boy Camera (USA, Europe).sav", CameraFiles.Save(album: [0, 1, 2]));
        var vm = await LoadAsync();
        var window = Show(new ScreenshotsView { DataContext = vm }, 1000, 800);
        await SettleAsync();

        Assert.True(window.GetVisualDescendants().OfType<TabStrip>().Single().IsEffectivelyVisible);
        Assert.DoesNotContain("Photo 3", VisibleTexts(window));

        vm.SelectedTab = 1;
        await SettleAsync();
        Screenshot(window, "camera-list");

        var texts = VisibleTexts(window);
        Assert.Contains("Game Boy Camera (USA, Europe)", texts);
        Assert.Contains("Photo 3", texts);
        Assert.Contains("Black & white", texts);

        vm.Camera.OpenCommand.Execute(vm.Camera.Shown[0]);
        await SettleAsync();
        Screenshot(window, "camera-viewer");

        Assert.Contains("Save file", VisibleTexts(window));
        Assert.DoesNotContain("Photo 3", VisibleTexts(window));
    }

    [AvaloniaFact]
    public async Task Tabs_AreHiddenWithoutACameraSave()
    {
        var window = Show(new ScreenshotsView { DataContext = await LoadAsync() }, 1000, 800);
        await SettleAsync();

        Assert.False(window.GetVisualDescendants().OfType<TabStrip>().Single().IsEffectivelyVisible);
    }
}
