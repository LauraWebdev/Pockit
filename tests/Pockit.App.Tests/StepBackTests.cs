using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Pockit.App.ViewModels;
using Pockit.App.Views;
using Pockit.Core.Storage;

namespace Pockit.App.Tests;

public sealed class StepBackTests : IDisposable
{
    private readonly CoresTestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    private async Task<(MainWindow Window, MainViewModel Main, PlatformDetailViewModel Detail)> ShowPlatformAsync()
    {
        var main = new MainViewModel(
            new PocketFolderCheck(_env.Paths.Root, PocketFolderProblem.None, new DeviceInfo(null, null, new FirmwareVersion(2, 5), null)),
            _env.Settings, new FirmwareViewModel(), _env.CreateCores(), _env.CreatePlatforms(), _env.CreatePalettes(), _env.CreateScreenshots(), _env.CreateCamera(), _env.CreateSaves());
        await main.Platforms.EnsureLoadedAsync();
        var detail = new PlatformDetailViewModel(main.Platforms, main.Platforms.Platforms.Single(p => p.Id == "snes"));
        await detail.LoadAsync();
        main.OpenSubPage("Super Nintendo", detail);

        var window = new MainWindow { DataContext = main, Width = 1300, Height = 900 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, main, detail);
    }

    [AvaloniaFact]
    public async Task Escape_GoesBackOnePage()
    {
        var (window, main, _) = await ShowPlatformAsync();

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(main.Platforms, main.CurrentPage);

        // Nothing before the section
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(main.Platforms, main.CurrentPage);
    }

    [AvaloniaFact]
    public async Task AltLeft_GoesBackOnePage()
    {
        var (window, main, _) = await ShowPlatformAsync();

        window.KeyPress(Key.Left, RawInputModifiers.Alt, PhysicalKey.ArrowLeft, null);
        Dispatcher.UIThread.RunJobs();

        Assert.Same(main.Platforms, main.CurrentPage);
    }

    [AvaloniaFact]
    public async Task MouseBackButton_GoesBackOnePage()
    {
        var (window, main, _) = await ShowPlatformAsync();

        window.MouseDown(new Point(650, 450), MouseButton.XButton1);
        window.MouseUp(new Point(650, 450), MouseButton.XButton1);
        Dispatcher.UIThread.RunJobs();

        Assert.Same(main.Platforms, main.CurrentPage);
    }

    [AvaloniaFact]
    public async Task Escape_AsksAboutUnsavedChanges()
    {
        var (window, main, detail) = await ShowPlatformAsync();
        var asked = 0;
        main.AskToLeave = _ =>
        {
            asked++;
            return Task.FromResult(LeaveChoice.Cancel);
        };
        detail.Name = "Super Famicom";

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(1, asked);
        Assert.Same(detail, main.CurrentPage);
    }

    [AvaloniaFact]
    public async Task StepBack_ClosesTheViewerThenClearsTheSelection()
    {
        _env.WriteScreenshot("20261215_174500.png", 160, 144, DateTimeOffset.Now, "Tetris.gb", "Game Boy", "spiritualized.GB");
        _env.WriteScreenshot("20261214_201000.png", 160, 144, DateTimeOffset.Now, "Pokémon Gold.gbc", "Game Boy", "spiritualized.GB");
        var main = new MainViewModel(
            new PocketFolderCheck(_env.Paths.Root, PocketFolderProblem.None, new DeviceInfo(null, null, new FirmwareVersion(2, 5), null)),
            _env.Settings, new FirmwareViewModel(), _env.CreateCores(), _env.CreatePlatforms(), _env.CreatePalettes(), _env.CreateScreenshots(), _env.CreateCamera(), _env.CreateSaves());
        main.Navigate("Screenshots");
        var screenshots = main.Screenshots;
        await screenshots.EnsureLoadedAsync();
        screenshots.OpenCommand.Execute(screenshots.Shown[0]);
        screenshots.Shown[1].IsSelected = true;

        await main.StepBackCommand.ExecuteAsync(null);
        Assert.False(screenshots.IsViewing);
        Assert.True(screenshots.IsSelecting);

        await main.StepBackCommand.ExecuteAsync(null);
        Assert.False(screenshots.IsSelecting);

        await main.StepBackCommand.ExecuteAsync(null);
        Assert.Same(screenshots, main.CurrentPage);
    }
}
