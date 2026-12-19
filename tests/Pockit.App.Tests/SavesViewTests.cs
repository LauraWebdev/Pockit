using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Pockit.App.ViewModels;
using Pockit.App.Views;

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

    private async Task<GameSavesViewModel> LoadSavesAsync()
    {
        var vm = new GameSavesViewModel(_env.Paths, _env.SaveServices, _env.Settings);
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
}
