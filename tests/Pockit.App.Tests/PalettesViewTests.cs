using Avalonia.Automation;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Pockit.App.ViewModels;
using Pockit.App.Views;
using Pockit.Core.Palettes;

namespace Pockit.App.Tests;

public sealed class PalettesViewTests : IDisposable
{
    private readonly CoresTestEnvironment _env = new();

    public PalettesViewTests()
    {
        _env.WritePalette("Classic/DMG Classic.pal", GbPalette.Classic);
        _env.WritePalette("Classic/Grays.pal", GbPalette.Grays);
        _env.WritePalette("Campfire.pal", GbPalette.Classic with
        {
            Sprites1 = new PaletteShades(RgbColor.White, new(0xF4, 0xA2, 0x59), new(0xBC, 0x4B, 0x51), new(0x2D, 0x1E, 0x2F)),
            Window = GbPalette.Grays.Background,
        });
        _env.WriteBytes("Assets/gb/common/Palettes/Broken.pal", [1, 2, 3]);
    }

    public void Dispose() => _env.Dispose();

    private static Window Show(Control view, int width = 1000, int height = 1000)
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

    private static Point CenterOf(Visual target, Visual root) =>
        target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), root)!.Value;

    private async Task<PalettesViewModel> LoadAsync()
    {
        var vm = _env.CreatePalettes();
        await vm.LoadAsync();
        return vm;
    }

    [AvaloniaFact]
    public async Task List_ShowsFoldersCardsAndTheInfoBar()
    {
        var window = Show(new PalettesView { DataContext = await LoadAsync() });
        await SettleAsync();
        Screenshot(window, "palettes-list");

        var texts = VisibleTexts(window);
        Assert.Contains("Classic", texts);
        Assert.Contains("Not in a folder", texts);
        Assert.Contains("DMG Classic", texts);
        Assert.Contains("3 color sets", texts);
        Assert.Contains("1 color set", texts);
        Assert.Contains("Not a palette file", texts);
        Assert.Contains("Palettes recolor original Game Boy games.", texts);

        // Four cards in one row at this width, each with a picture
        var cards = window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("paletteCard")).ToList();
        Assert.Equal(4, cards.Count);
        Assert.Equal(3, window.GetVisualDescendants().OfType<Image>().Count(i => i.Source is not null));
    }

    [AvaloniaFact]
    public async Task List_MoreButtonOpensTheMenu()
    {
        var window = Show(new PalettesView { DataContext = await LoadAsync() });
        await SettleAsync();

        var more = window.GetVisualDescendants().OfType<Button>().First(b => AutomationProperties.GetName(b) == "More options for DMG Classic");
        var point = CenterOf(more, window);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        await SettleAsync();
        Screenshot(window, "palettes-menu");

        var menu = Assert.IsType<MenuFlyout>(more.Flyout);
        Assert.True(menu.IsOpen);
        Assert.Equal(["Rename or move", "Duplicate", "Copy share code", "Show in folder", "Delete"],
            menu.Items.OfType<MenuItem>().Select(i => i.Header));
    }

    [AvaloniaFact]
    public async Task List_EmptyCardShowsWhatToDo()
    {
        using var env = new CoresTestEnvironment();
        var vm = env.CreatePalettes();
        await vm.LoadAsync();

        var window = Show(new PalettesView { DataContext = vm });
        await SettleAsync();
        Screenshot(window, "palettes-empty");

        var texts = VisibleTexts(window);
        Assert.Contains("No palettes on this card yet", texts);
        Assert.DoesNotContain("Palettes recolor original Game Boy games.", texts);
        Assert.Single(window.GetVisualDescendants().OfType<Button>(), b => Equals(b.Content, "New palette") && b.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public async Task List_NarrowWindowsGetFewerColumns()
    {
        var vm = await LoadAsync();
        Show(new PalettesView { DataContext = vm }, width: 500);
        await SettleAsync();

        Assert.Equal(2, vm.Columns);
    }

    [AvaloniaTheory]
    [InlineData(PaletteFormKind.New)]
    [InlineData(PaletteFormKind.Import)]
    [InlineData(PaletteFormKind.Rename)]
    public async Task Form_ShowsTheFieldsOfEachKind(PaletteFormKind kind)
    {
        var vm = await LoadAsync();
        var form = kind switch
        {
            PaletteFormKind.New => new PaletteFormViewModel(kind, vm.Library, vm.Folders, [new PaletteStartOption("Game Boy greens", GbPalette.Classic)]),
            PaletteFormKind.Import => new PaletteFormViewModel(kind, vm.Library, vm.Folders) { Code = PaletteShareCode.Create(GbPalette.Grays, "Campfire.pal") },
            _ => new PaletteFormViewModel(kind, vm.Library, vm.Folders, current: vm.All.Single(i => i.Name == "Grays").File),
        };

        var window = Show(new PaletteFormView { DataContext = form }, 600, 420);
        await SettleAsync();
        Screenshot(window, "palette-form-" + kind.ToString().ToLowerInvariant());

        var texts = VisibleTexts(window);
        Assert.Contains("Name", texts);
        Assert.Contains("Folder", texts);
        Assert.Equal(kind == PaletteFormKind.Import, texts.Contains("Share code"));
        Assert.Equal(kind == PaletteFormKind.New, texts.Contains("Start with"));
        if (kind == PaletteFormKind.Import)
        {
            Assert.Contains("A palette with this name is already in that folder. Adding replaces it.", texts);
        }
    }

    [AvaloniaFact]
    public async Task MainWindow_ShowsThePaletteActions()
    {
        var vm = new MainViewModel(
            new Pockit.Core.Storage.PocketFolderCheck(_env.Paths.Root, Pockit.Core.Storage.PocketFolderProblem.None,
                new Pockit.Core.Storage.DeviceInfo(null, null, new Pockit.Core.Storage.FirmwareVersion(2, 5), null)),
            _env.Settings, new FirmwareViewModel(), _env.CreateCores(), _env.CreatePlatforms(), _env.CreatePalettes());
        var window = new MainWindow { DataContext = vm, Width = 1300, Height = 900 };
        window.Show();
        vm.Navigate("Palettes");
        await vm.Palettes.EnsureLoadedAsync();
        await SettleAsync();
        Screenshot(window, "palettes-window");

        var texts = VisibleTexts(window);
        Assert.Contains("Add from share code", texts);
        Assert.Contains("New palette", texts);
        Assert.Contains("Campfire", texts);
    }
}
