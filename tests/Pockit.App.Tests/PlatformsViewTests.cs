using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Pockit.App.ViewModels;
using Pockit.App.Views;
using Pockit.Core.Platforms;

namespace Pockit.App.Tests;

public sealed class PlatformsViewTests : IDisposable
{
    private readonly CoresTestEnvironment _env = new();

    public PlatformsViewTests()
    {
        _env.Write("Cores/agg23.SNES/data.json", """
            {"data":{"data_slots":[{"name":"Cartridge","id":0,"required":true,"parameters":0,"extensions":["sfc","smc"]}]}}
            """);
        _env.WriteBytes("Platforms/_images/snes.bin", CoresTestEnvironment.PlatformBanner());
        _env.Write("Platforms/ws.json", """{"platform":{"category":"Handheld","name":"WonderSwan","manufacturer":"Bandai","year":1999}}""");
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

    private static List<string?> VisibleTexts(Window window) =>
        window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();

    [AvaloniaFact]
    public async Task List_ShowsGroupsRowsAndTheCorelessBar()
    {
        var vm = _env.CreatePlatforms();
        await vm.LoadAsync();

        var window = Show(new PlatformsView { DataContext = vm });
        await SettleAsync();
        Screenshot(window, "platforms-list");

        var texts = VisibleTexts(window);
        Assert.Contains("Console", texts);
        Assert.Contains("Super Nintendo", texts);
        Assert.Contains("Nintendo · 1990 · 2 cores", texts);
        Assert.Contains(".sfc .smc", texts);
        Assert.Contains("1 game", texts);
        Assert.Contains("1 platform has no installed core.", texts);
        Assert.Contains("No core", texts);
    }

    [AvaloniaFact]
    public async Task Detail_ShowsGamesMenuImageDetailsAndCores()
    {
        var list = _env.CreatePlatforms();
        await list.LoadAsync();
        var vm = new PlatformDetailViewModel(list, list.Platforms.Single(p => p.Id == "snes"));
        await vm.LoadAsync();

        var window = Show(new PlatformDetailView { DataContext = vm }, height: 1800);
        await SettleAsync();
        Screenshot(window, "platforms-detail");

        var texts = VisibleTexts(window);
        Assert.Contains("Open games folder", texts);
        Assert.Contains("Accepted file types", texts);
        Assert.Contains("Assets/snes/common", texts);
        Assert.Contains("Show in the Pocket menu", texts);
        Assert.Contains("From Image Pack", texts);
        Assert.Contains("From Data Pack", texts);
        Assert.Contains("Cores using this platform", texts);
        Assert.DoesNotContain("Hidden from the Pocket menu.", texts);
    }

    [AvaloniaFact]
    public async Task Detail_Typing_EnablesSaveRightAway()
    {
        var list = _env.CreatePlatforms();
        await list.LoadAsync();
        var vm = new PlatformDetailViewModel(list, list.Platforms.Single(p => p.Id == "snes"));
        await vm.LoadAsync();
        var window = Show(new PlatformDetailView { DataContext = vm }, height: 1800);
        var save = window.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Save");
        Assert.False(save.IsEffectivelyEnabled);

        var name = window.GetVisualDescendants().OfType<TextBox>().Single(t => Avalonia.Automation.AutomationProperties.GetName(t) == "Name");
        name.Focus();
        window.KeyTextInput("!");
        Dispatcher.UIThread.RunJobs();

        Assert.True(name.IsFocused);
        Assert.True(save.IsEffectivelyEnabled);
    }

    [AvaloniaFact]
    public async Task Detail_Archived_ShowsTheInfoBar()
    {
        var list = _env.CreatePlatforms();
        await list.LoadAsync();
        var vm = new PlatformDetailViewModel(list, list.Platforms.Single(p => p.Id == "snes"));
        await vm.LoadAsync();
        vm.IsShownOnPocket = false;

        var window = Show(new PlatformDetailView { DataContext = vm });
        await SettleAsync();

        Assert.Contains("Hidden from the Pocket menu.", VisibleTexts(window));
    }

    [AvaloniaFact]
    public async Task ImagePicker_ShowsThePacksAndTheCurrentImage()
    {
        var list = _env.CreatePlatforms();
        await list.LoadAsync();
        var picker = new PackImagePickerViewModel("Super Nintendo", null);
        await picker.LoadAsync(_env.PlatformServices.Packs, list.GetPacksAsync(), "snes");
        picker.Selected = picker.Options[1];

        var window = Show(new PackImagePickerView { DataContext = picker }, 600, 700);
        await SettleAsync();
        Screenshot(window, "platforms-image-pack");

        var texts = VisibleTexts(window);
        Assert.Contains("In use", texts);
        Assert.Contains("Platform Images", texts);
        Assert.Contains("pixelfolk · Japan", texts);
        Assert.True(picker.CanApply);
    }

    [AvaloniaFact]
    public async Task DataPicker_ShowsWhatChanges()
    {
        var list = _env.CreatePlatforms();
        await list.LoadAsync();
        var picker = new PackDataPickerViewModel(list.Platforms.Single(p => p.Id == "snes"));
        await picker.LoadAsync(_env.PlatformServices.Packs, list.GetPacksAsync());

        var window = Show(new PackDataPickerView { DataContext = picker }, 600, 700);
        await SettleAsync();
        Screenshot(window, "platforms-data-pack");

        var texts = VisibleTexts(window);
        Assert.Contains("1 change", texts);
        Assert.Contains("Same as yours", texts);
        Assert.Contains("Super Famicom", texts);
        Assert.Contains("Changed", texts);
        var disabled = window.GetVisualDescendants().OfType<ListBoxItem>().Where(i => !i.IsEnabled).ToList();
        Assert.Single(disabled);
    }

    [AvaloniaFact]
    public void Crop_ShowsTheFrameAndZoom()
    {
        var source = new Avalonia.Media.Imaging.WriteableBitmap(new Avalonia.PixelSize(800, 400), new Avalonia.Vector(96, 96));
        var crop = new ImageCropViewModel("Super Nintendo", source);

        var window = Show(new ImageCropView { DataContext = crop }, 600, 400);
        Screenshot(window, "platforms-crop");

        Assert.Contains("100%", VisibleTexts(window));
        Assert.Contains(window.GetVisualDescendants().OfType<Slider>(), s => s.Value == 1);
    }

    [AvaloniaFact]
    public void Settings_ListsThePackSources()
    {
        var window = Show(new SettingsView { DataContext = _env.Settings }, height: 1400);
        var expander = window.GetVisualDescendants().OfType<FluentAvalonia.UI.Controls.FASettingsExpander>().Single(e => e.Name == "PackSources");
        expander.IsExpanded = true;
        Dispatcher.UIThread.RunJobs();
        Screenshot(window, "platforms-settings");

        var texts = VisibleTexts(window);
        Assert.Contains("Image and data pack sources", texts);
        Assert.Contains("pocket-sync community packs", texts);
        Assert.Contains("Add source", window.GetVisualDescendants().OfType<Button>().Select(b => b.Content as string));
    }
}
