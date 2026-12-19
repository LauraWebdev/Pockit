using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Pockit.App.ViewModels;
using Pockit.App.Views;
using Pockit.Core.Tests.SaveStates;

namespace Pockit.App.Tests;

public sealed class SavesViewTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 18, 30, 0, TimeSpan.Zero);

    private readonly CoresTestEnvironment _env = new();

    public SavesViewTests()
    {
        _env.Write("Platforms/gba.json", """{"platform":{"category":"Handheld","name":"Game Boy Advance","manufacturer":"Nintendo","year":2001}}""");
        _env.WriteSave("gba/common/Metroid Fusion.sav", "sector 1", Now.AddHours(-2));
        _env.WriteSave("gba/common/Advance Wars.sav", "day 3", Now.AddDays(-1));
        _env.WriteSave("gbc/common/Tetris DX.sav", "lines", Now.AddDays(-40));

        _env.WriteSaveState("20261207_115242_GBC_E14E0520_Pokemon; Kristall-Edition.sta", SaveStateFiles.Cartridge("Pokemon: Kristall-Edition"), Now.AddDays(-8));
        _env.WriteSaveState("20261214_121846_GB_67AD6FEF_Wario Land II.sta", SaveStateFiles.Cartridge("Wario Land II"), Now.AddDays(-1));
        _env.WriteSaveState("BitBird.GBA/20261215_161550_USR_00000000_Donkey Kong Country (Europe) (En,Fr,De,.sta",
            SaveStateFiles.Core("BitBird", "GBA", "1.4.0", "Donkey Kong Country (Europe) (En,Fr,De,Es,It).gba", "gba", "Game Boy Advance"), Now.AddHours(-2));
    }

    public void Dispose() => _env.Dispose();

    private static Window Show(Control view, int width = 1100, int height = 800)
    {
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static async Task SettleAsync()
    {
        for (var i = 0; i < 20; i++)
        {
            await Task.Delay(10);
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    private static void Screenshot(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("POCKIT_SCREENSHOTS") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            window.CaptureRenderedFrame()?.Save(Path.Combine(folder, name + ".png"), new PngBitmapEncoderOptions());
        }
    }

    private static List<string?> VisibleTexts(Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();

    private static Button? VisibleButton(Visual root, string text) => root.GetVisualDescendants().OfType<Button>()
        .FirstOrDefault(b => b.IsEffectivelyVisible && (b.Content as string == text || b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text)));

    private static List<Button> Cards(Visual root) =>
        root.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Classes.Contains("memory")).ToList();

    private async Task<GameSavesViewModel> LoadSavesAsync()
    {
        var vm = new GameSavesViewModel(_env.Paths, _env.SaveServices, _env.Settings);
        await vm.LoadAsync();
        return vm;
    }

    private async Task<MemoriesViewModel> LoadMemoriesAsync()
    {
        var vm = new MemoriesViewModel(_env.Paths, _env.SaveServices);
        await vm.LoadAsync();
        foreach (var item in vm.All)
        {
            await item.LoadPictureAsync();
        }

        return vm;
    }

    private async Task<SavesViewModel> LoadPageAsync()
    {
        var vm = _env.CreateSaves();
        await vm.LoadAsync();
        return vm;
    }

    [AvaloniaFact]
    public async Task Saves_ShowTheBackupStateAndTheSaves()
    {
        var window = Show(new GameSavesView { DataContext = await LoadSavesAsync() });
        await SettleAsync();
        Screenshot(window, "saves-list");

        var texts = VisibleTexts(window);
        Assert.Contains("3 saves aren't backed up yet", texts);
        Assert.Contains("Game Boy Advance", texts);
        Assert.Contains("Metroid Fusion", texts);
        Assert.Contains("Not backed up", texts);
        Assert.Contains("No versions", texts);
        Assert.DoesNotContain("No saves on this card yet", texts);
        Assert.True(VisibleButton(window, "Back up now")!.IsEffectivelyEnabled);
    }

    [AvaloniaFact]
    public async Task Saves_BackUpNowClearsTheTags()
    {
        var vm = await LoadSavesAsync();
        var window = Show(new GameSavesView { DataContext = vm });
        await SettleAsync();

        await vm.BackUpNowCommand.ExecuteAsync(null);
        await SettleAsync();
        Screenshot(window, "saves-backed-up");

        var texts = VisibleTexts(window);
        Assert.Contains("All saves are backed up", texts);
        Assert.Contains("Backed up 3 saves", texts);
        Assert.DoesNotContain("Not backed up", texts);
        Assert.False(VisibleButton(window, "Back up now")!.IsEffectivelyEnabled);
    }

    [AvaloniaFact]
    public async Task Saves_ShowWhereSavesComeFromWithoutAny()
    {
        Directory.Delete(_env.Paths.Saves, recursive: true);
        var window = Show(new GameSavesView { DataContext = await LoadSavesAsync() });
        await SettleAsync();

        Assert.Contains("No saves on this card yet", VisibleTexts(window));
        Assert.Null(VisibleButton(window, "Back up now"));
    }

    [AvaloniaFact]
    public async Task SaveDetail_ShowsTheVersionsAndTheFile()
    {
        var vm = await LoadSavesAsync();
        await vm.BackUpNowCommand.ExecuteAsync(null);
        _env.WriteSave("gba/common/Metroid Fusion.sav", "sector 22", Now.AddMinutes(-10));
        await vm.LoadAsync();
        var detail = new SaveDetailViewModel(vm, vm.All.Single(r => r.Game == "Metroid Fusion"));

        var window = Show(new SaveDetailView { DataContext = detail });
        await SettleAsync();
        Screenshot(window, "saves-detail");

        var texts = VisibleTexts(window);
        Assert.Contains("Metroid Fusion", texts);
        Assert.Contains("Versions", texts);
        Assert.Contains("Not backed up", texts);
        Assert.Contains("Saves/gba/common", texts);
        Assert.Contains("Metroid Fusion.sav", texts);
        Assert.NotNull(VisibleButton(window, "Back up"));
        Assert.NotNull(VisibleButton(window, "Restore"));
        Assert.NotNull(VisibleButton(window, "Replace from file"));
        Assert.NotNull(VisibleButton(window, "Export"));
    }

    [AvaloniaFact]
    public async Task Memories_ShowTheGroupsWithTheirSlots()
    {
        var window = Show(new MemoriesView { DataContext = await LoadMemoriesAsync() });
        await SettleAsync();
        Screenshot(window, "saves-memories");

        var texts = VisibleTexts(window);
        Assert.Contains("Cartridge", texts);
        Assert.Contains(MemoriesViewModel.CartridgeSubtitle, texts);
        Assert.Contains("2 of 128 slots", texts);
        Assert.Contains("BitBird.GBA", texts);
        Assert.Contains("Wario Land II", texts);
        Assert.DoesNotContain("Details", texts);
        Assert.DoesNotContain("No memories on this card yet", texts);

        var cards = Cards(window);
        Assert.Equal(3, cards.Count);
        var shapes = cards.Select(c => c.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("screen")).Bounds)
            .Select(b => Math.Round(b.Width / b.Height, 2)).ToList();
        Assert.Equal([1.11, 1.11, 1.5], shapes);
    }

    [AvaloniaFact]
    public async Task Memories_ShowTheDetailsOfOne()
    {
        var vm = await LoadMemoriesAsync();
        var window = Show(new MemoriesView { DataContext = vm }, 1300);
        await SettleAsync();

        vm.OpenCommand.Execute(vm.All.Single(i => i.Core == "BitBird.GBA"));
        await SettleAsync();
        Screenshot(window, "saves-memory-details");

        var texts = VisibleTexts(window);
        Assert.Contains("Details", texts);
        Assert.Contains("BitBird.GBA 1.4.0", texts);
        Assert.Contains("20261215_161550_USR_00000000_Donkey Kong Country (Europe) (En,Fr,De,.sta", texts);
        var showInFolder = VisibleButton(window, "Show in folder")!;
        Assert.True(showInFolder.Bounds.Width > 250);

        Cards(window)[0].Focus();
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await SettleAsync();

        Assert.Null(vm.Details);
        Assert.DoesNotContain("Details", VisibleTexts(window));
    }

    [AvaloniaFact]
    public async Task Memories_SelectingShowsTheSelectionBar()
    {
        var vm = await LoadMemoriesAsync();
        var window = Show(new MemoriesView { DataContext = vm });
        await SettleAsync();

        vm.All[0].IsSelected = true;
        vm.All[1].IsSelected = true;
        await SettleAsync();
        Screenshot(window, "saves-memories-selecting");

        Assert.Contains("2 selected", VisibleTexts(window));
        Assert.NotNull(VisibleButton(window, "Select all"));
        Assert.NotNull(VisibleButton(window, "Delete"));
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBox>(), t => t.IsEffectivelyVisible);

        Cards(window)[0].Focus();
        window.KeyPress(Key.A, RawInputModifiers.Control, PhysicalKey.A, "a");
        Assert.Equal(3, vm.SelectedCount);
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Assert.False(vm.IsSelecting);
    }

    [AvaloniaFact]
    public async Task Memories_ShowWhereMemoriesComeFromWithoutAny()
    {
        Directory.Delete(_env.Paths.SaveStates, recursive: true);
        var window = Show(new MemoriesView { DataContext = await LoadMemoriesAsync() });
        await SettleAsync();

        Assert.Contains("No memories on this card yet", VisibleTexts(window));
    }

    [AvaloniaFact]
    public async Task Tabs_SwitchBetweenSavesAndMemories()
    {
        var vm = await LoadPageAsync();
        var window = Show(new SavesView { DataContext = vm });
        await SettleAsync();

        var texts = VisibleTexts(window);
        Assert.Contains("3 saves aren't backed up yet", texts);
        Assert.DoesNotContain("Cartridge", texts);

        vm.SelectedTab = 1;
        await SettleAsync();

        texts = VisibleTexts(window);
        Assert.Contains("Cartridge", texts);
        Assert.Contains("Wario Land II", texts);
        Assert.DoesNotContain("3 saves aren't backed up yet", texts);
    }

    [AvaloniaFact]
    public async Task MainWindow_ShowsTheCommandsOfTheTab()
    {
        var vm = new MainViewModel(
            new Pockit.Core.Storage.PocketFolderCheck(_env.Paths.Root, Pockit.Core.Storage.PocketFolderProblem.None,
                new Pockit.Core.Storage.DeviceInfo(null, null, new Pockit.Core.Storage.FirmwareVersion(2, 5), null)),
            _env.Settings, new FirmwareViewModel(), _env.CreateCores(), _env.CreatePlatforms(), _env.CreatePalettes(), _env.CreateScreenshots(), _env.CreateSaves());
        var window = new MainWindow { DataContext = vm, Width = 1300, Height = 900 };
        window.Show();
        vm.Navigate("Saves");
        await vm.Saves.EnsureLoadedAsync();
        await SettleAsync();
        Screenshot(window, "saves-main");

        Assert.Same(vm.Saves, vm.CurrentPage);
        Assert.Contains("Metroid Fusion", VisibleTexts(window));
        Assert.Null(VisibleButton(window, "Export all"));
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<FluentAvalonia.UI.Controls.FANavigationViewItem>(), i => i.Content as string == "Memories");

        vm.Saves.SelectedTab = 1;
        await SettleAsync();
        Screenshot(window, "saves-main-memories");

        Assert.True(VisibleButton(window, "Export all")!.IsEffectivelyEnabled);
        Assert.NotNull(VisibleButton(window, "Import"));

        vm.Saves.SelectedTab = 0;
        vm.Saves.GameSaves.OpenSaveCommand.Execute(vm.Saves.GameSaves.All[0]);
        await SettleAsync();
        Screenshot(window, "saves-main-detail");

        Assert.Equal(["Saves", vm.Saves.GameSaves.All[0].Game], vm.Breadcrumbs);
        Assert.Contains("Versions", VisibleTexts(window));
    }
}
