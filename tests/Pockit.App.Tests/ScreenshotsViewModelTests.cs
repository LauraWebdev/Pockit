using Avalonia.Headless.XUnit;
using Pockit.App.ViewModels;
using Pockit.Core.Screenshots;

namespace Pockit.App.Tests;

public sealed class ScreenshotsViewModelTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 18, 30, 0, TimeSpan.Zero);

    private readonly CoresTestEnvironment _env = new();

    public ScreenshotsViewModelTests()
    {
        _env.Write("Cores/spiritualized.GB/video.json", """
            {"video":{"magic":"APF_VER_1","scaler_modes":[{"width":160,"height":144,"aspect_w":10,"aspect_h":9,"rotation":0,"mirror":0}]}}
            """);
        _env.WriteScreenshot("20261215_174500.png", 160, 144, Now.AddMinutes(-45), "Pokémon Gold.gbc", "Game Boy", "spiritualized.GB");
        _env.WriteScreenshot("20261214_201000.png", 256, 224, Now.AddDays(-1), "Super Metroid.sfc", "Super Nintendo", "agg23.SNES");
        _env.WriteScreenshot("20261103_120000.png", 160, 144, Now.AddDays(-42), "Tetris.gb", "Game Boy", "spiritualized.GB");
        _env.WriteBytes("Memories/Screenshots/broken.png", [1, 2, 3]);
        File.SetLastWriteTimeUtc(_env.Paths.Resolve("Memories/Screenshots/broken.png"), Now.AddDays(-400).UtcDateTime);
    }

    public void Dispose() => _env.Dispose();

    private async Task<ScreenshotsViewModel> LoadAsync()
    {
        var vm = _env.CreateScreenshots();
        await vm.LoadAsync();
        return vm;
    }

    private static List<string> Groups(ScreenshotsViewModel vm) => vm.Items.OfType<ScreenshotGroupViewModel>().Select(g => g.Title).ToList();

    private static List<string> Games(ScreenshotsViewModel vm) => vm.Shown.Select(i => i.Game).ToList();

    private static ScreenshotItemViewModel Shot(ScreenshotsViewModel vm, string game) => vm.All.Single(i => i.Game == game);

    [AvaloniaFact]
    public async Task Load_GroupsByDateNewestFirst()
    {
        var vm = await LoadAsync();

        Assert.Equal(["Today", "Yesterday", "November 2026", "November 2025"], Groups(vm));
        Assert.Equal(["Pokémon Gold", "Super Metroid", "Tetris", ScreenshotItemViewModel.UnknownGame], Games(vm));
        Assert.Equal("Game Boy · " + new DateTime(2026, 12, 15, 17, 45, 0).ToString("t"), Shot(vm, "Pokémon Gold").Caption);
        Assert.Equal("Game Boy · " + new DateTime(2026, 11, 3).ToString("d"), Shot(vm, "Tetris").Caption);
        Assert.Equal("1 screenshot", vm.Items.OfType<ScreenshotGroupViewModel>().First().CountText);
        Assert.True(Shot(vm, ScreenshotItemViewModel.UnknownGame).IsBroken);
        Assert.False(vm.IsEmpty);
    }

    [AvaloniaFact]
    public async Task Load_IsEmptyWithoutScreenshots()
    {
        Directory.Delete(_env.Paths.Screenshots, recursive: true);

        var vm = await LoadAsync();

        Assert.True(vm.IsEmpty);
        Assert.Empty(vm.Items);
    }

    [AvaloniaFact]
    public async Task Load_KeepsTheShapeOnThePocket()
    {
        var vm = await LoadAsync();

        Assert.Equal(10.0 / 9, Shot(vm, "Pokémon Gold").Aspect, 3);
        Assert.Equal(256.0 / 224, Shot(vm, "Super Metroid").Aspect, 3);
    }

    [AvaloniaFact]
    public void Rows_FillTheWidth()
    {
        var items = Enumerable.Range(0, 5)
            .Select(i => new ScreenshotItemViewModel(new Screenshot($"{i}.png", Now, 1, 160, 144, 1600, 1440, ScreenshotMetadata.Empty)))
            .ToList();

        var rows = ScreenshotRows.Build(items, 500);

        Assert.Equal([3, 2], rows.Select(r => r.Tiles.Count));
        Assert.InRange(rows[0].Tiles.Sum(t => t.Width) + ScreenshotRows.Spacing * 2, 498, 500);
        Assert.Equal(ScreenshotRows.RowHeight, rows[1].Tiles[0].Height);
    }

    [AvaloniaFact]
    public async Task Picture_LoadsAndMarksBrokenFiles()
    {
        var vm = await LoadAsync();

        Assert.NotNull(await Shot(vm, "Tetris").LoadPictureAsync());
        Assert.Null(await Shot(vm, ScreenshotItemViewModel.UnknownGame).LoadPictureAsync());
    }
}
