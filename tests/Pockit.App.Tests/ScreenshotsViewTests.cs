using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Pockit.App.Controls;
using Pockit.App.ViewModels;
using Pockit.App.Views;
using static Pockit.App.Tests.Headless;

namespace Pockit.App.Tests;

public sealed class ScreenshotsViewTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 18, 30, 0, TimeSpan.Zero);

    private readonly CoresTestEnvironment _env = new();

    public ScreenshotsViewTests()
    {
        _env.Write("Cores/spiritualized.GB/video.json", """
            {"video":{"magic":"APF_VER_1","scaler_modes":[{"width":160,"height":144,"aspect_w":10,"aspect_h":9,"rotation":0,"mirror":0}]}}
            """);
        _env.WriteScreenshot("20261215_174500.png", 160, 144, Now.AddMinutes(-45), "Pokémon Gold.gbc", "Game Boy", "spiritualized.GB");
        _env.WriteScreenshot("20261215_120000.png", 160, 144, Now.AddHours(-6), "Link's Awakening.gb", "Game Boy", "spiritualized.GB");
        _env.WriteScreenshot("20261214_201000.png", 256, 224, Now.AddDays(-1), "Super Metroid.sfc", "Super Nintendo", "agg23.SNES");
        _env.WriteScreenshot("20261103_120000.png", 160, 144, Now.AddDays(-42), "Tetris.gb", "Game Boy", "spiritualized.GB");
    }

    public void Dispose() => _env.Dispose();

    private static Window Show(Control view, int width = 1000, int height = 800) => Headless.Show(view, width, height);

    private static Button? VisibleButton(Visual root, string text) => root.GetVisualDescendants().OfType<Button>()
        .FirstOrDefault(b => b.IsEffectivelyVisible && b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text));

    private async Task<ScreenshotsViewModel> LoadAsync()
    {
        var vm = _env.CreateScreenshots();
        await vm.LoadAsync();
        foreach (var item in vm.All)
        {
            await item.LoadPictureAsync();
        }

        return vm;
    }

    [AvaloniaFact]
    public async Task List_ShowsGroupsAndScreenshots()
    {
        var window = Show(new ScreenshotsView { DataContext = await LoadAsync() });
        await SettleAsync();
        Screenshot(window, "screenshots-list");

        var texts = VisibleTexts(window);
        Assert.Contains("Today", texts);
        Assert.Contains("2", texts);
        Assert.DoesNotContain("2 screenshots", texts);
        Assert.Contains("Yesterday", texts);
        Assert.Contains("November 2026", texts);
        Assert.Contains("Pokémon Gold", texts);
        Assert.Contains("Platform", texts);
        Assert.DoesNotContain("No screenshots on this card yet", texts);
    }

    [AvaloniaFact]
    public async Task ExportMenu_ListsTheSizesOfTheSelection()
    {
        var vm = await LoadAsync();
        var window = Show(new ScreenshotsView { DataContext = vm });
        await SettleAsync();
        vm.SelectAllCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        var export = window.GetVisualDescendants().OfType<Button>().Single(b => b.Flyout is ExportMenu);
        export.Flyout!.ShowAt(export);
        Dispatcher.UIThread.RunJobs();
        Screenshot(window, "screenshots-export-menu");

        var items = ((ExportMenu)export.Flyout).Items.OfType<MenuItem>().ToList();
        Assert.Equal(vm.ExportSelection.Heading, items[0].Header);
        Assert.False(items[0].IsEffectivelyEnabled);
        Assert.Equal(["Original size", "Analogue Pocket display", "2x", "3x", "4x", "10x"],
            items.Skip(1).Select(i => ((DockPanel)i.Header!).Children.OfType<TextBlock>().Last().Text));
        Assert.All(items.Skip(1), i => Assert.True(i.IsEffectivelyEnabled));
    }

    [AvaloniaFact]
    public async Task Rows_FillTheWidthAndKeepTheShape()
    {
        var window = Show(new ScreenshotsView { DataContext = await LoadAsync() }, 1200);
        await SettleAsync();

        var tiles = window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("shot")).ToList();
        Assert.Equal(4, tiles.Count);
        var image = tiles[0].GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("screen"));
        Assert.Equal(10.0 / 9, image.Bounds.Width / image.Bounds.Height, 1);
    }

    [AvaloniaFact]
    public async Task Selecting_ShowsTheSelectionBar()
    {
        var vm = await LoadAsync();
        var window = Show(new ScreenshotsView { DataContext = vm });
        await SettleAsync();

        vm.All[0].IsSelected = true;
        vm.All[1].IsSelected = true;
        await SettleAsync();
        Screenshot(window, "screenshots-selecting");

        var texts = VisibleTexts(window);
        Assert.Contains("2 selected", texts);
        Assert.NotNull(VisibleButton(window, "Select all"));
        Assert.NotNull(VisibleButton(window, "Delete"));
        Assert.False(window.GetVisualDescendants().OfType<TextBox>().First().IsEffectivelyVisible);

        Assert.True(vm.StepBack());
        Assert.False(vm.IsSelecting);
    }

    [AvaloniaFact]
    public async Task Viewer_ShowsTheScreenshotAndDetails()
    {
        var vm = await LoadAsync();
        var window = Show(new ScreenshotsView { DataContext = vm }, 1200, 800);
        await SettleAsync();

        vm.OpenCommand.Execute(vm.Shown[0]);
        await SettleAsync();
        Screenshot(window, "screenshots-viewer");

        var texts = VisibleTexts(window);
        Assert.Contains("Pokémon Gold", texts);
        Assert.Contains("spiritualized.GB", texts);
        Assert.Contains("160x144 px", texts);
        Assert.Contains("20261215_174500.png", texts);
        Assert.DoesNotContain("Today", texts);

        window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
        Assert.Equal("Link's Awakening", vm.Viewer!.Current.Game);
        Assert.True(vm.StepBack());
        Assert.Null(vm.Viewer);
    }

    [AvaloniaFact]
    public async Task Empty_ShowsWhereScreenshotsComeFrom()
    {
        Directory.Delete(_env.Paths.Screenshots, recursive: true);
        var window = Show(new ScreenshotsView { DataContext = await LoadAsync() });
        await SettleAsync();

        Assert.Contains("No screenshots on this card yet", VisibleTexts(window));
    }

    [AvaloniaFact]
    public async Task MainWindow_ShowsTheExportButton()
    {
        var vm = new MainViewModel(
            new Pockit.Core.Storage.PocketFolderCheck(_env.Paths.Root, Pockit.Core.Storage.PocketFolderProblem.None,
                new Pockit.Core.Storage.DeviceInfo(null, null, new Pockit.Core.Storage.FirmwareVersion(2, 5), null)),
            _env.Settings, new FirmwareViewModel(), _env.CreateCores(), _env.CreatePlatforms(), _env.CreatePalettes(), _env.CreateScreenshots(), _env.CreateCamera(), _env.CreateSaves());
        var window = new MainWindow { DataContext = vm, Width = 1300, Height = 900 };
        window.Show();
        vm.Navigate("Screenshots");
        await vm.Screenshots.EnsureLoadedAsync();
        await SettleAsync();
        Screenshot(window, "screenshots-main");

        Assert.Same(vm.Screenshots, vm.CurrentPage);
        var export = VisibleButton(window, "Export all");
        Assert.NotNull(export);
        Assert.True(export.IsEffectivelyEnabled);

        vm.Screenshots.OpenCommand.Execute(vm.Screenshots.Shown[0]);
        await SettleAsync();
        Screenshot(window, "screenshots-main-viewer");

        Assert.False(vm.IsHeaderVisible);
        Assert.False(window.GetVisualDescendants().OfType<FluentAvalonia.UI.Controls.FABreadcrumbBar>().Single().IsEffectivelyVisible);

        vm.Screenshots.CloseViewer();
        await SettleAsync();

        Assert.True(vm.IsHeaderVisible);
        Assert.NotNull(VisibleButton(window, "Export all"));
    }

    [AvaloniaFact]
    public async Task Shortcuts_LeaveTheSearchBoxAlone()
    {
        var vm = await LoadAsync();
        var window = Show(new ScreenshotsView { DataContext = vm });
        await SettleAsync();

        window.GetVisualDescendants().OfType<TextBox>().First().Focus();
        window.KeyPress(Key.A, RawInputModifiers.Control, PhysicalKey.A, "a");
        Assert.False(vm.IsSelecting);

        window.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("shot")).Focus();
        window.KeyPress(Key.A, RawInputModifiers.Control, PhysicalKey.A, "a");
        Assert.Equal(vm.Shown.Count, vm.SelectedCount);
    }

    [AvaloniaFact]
    public async Task Viewer_ClosesTheDetailsPane()
    {
        var vm = await LoadAsync();
        var window = Show(new ScreenshotsView { DataContext = vm }, 1200, 800);
        await SettleAsync();
        vm.OpenCommand.Execute(vm.Shown[0]);
        await SettleAsync();

        window.KeyPress(Key.Enter, RawInputModifiers.Alt, PhysicalKey.Enter, null);
        await SettleAsync();

        Assert.False(vm.Viewer!.IsDetailsOpen);
        Assert.DoesNotContain("spiritualized.GB", VisibleTexts(window));
    }
}
