using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Pockit.App.ViewModels;
using Pockit.Core.Screenshots;
using Pockit.Core.Tests;
using Pockit.Core.Tests.Camera;

namespace Pockit.App.Tests;

public sealed class ScreenshotsViewModelTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 18, 30, 0, TimeSpan.Zero);

    private readonly CoresTestEnvironment _env = new();
    private readonly TempDirectory _export = new();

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

    public void Dispose()
    {
        _env.Dispose();
        _export.Dispose();
    }

    private async Task<ScreenshotsViewModel> LoadAsync()
    {
        var vm = _env.CreateScreenshots();
        await vm.LoadAsync();
        return vm;
    }

    private static List<string> Groups(ScreenshotsViewModel vm) => vm.Items.OfType<ScreenshotGroupViewModel>().Select(g => g.Title).ToList();

    private static List<string> Games(ScreenshotsViewModel vm) => vm.Shown.Select(i => i.Game).ToList();

    private static ScreenshotItemViewModel Shot(ScreenshotsViewModel vm, string game) => vm.All.Single(i => i.Game == game);

    private static void GroupBy(ScreenshotsViewModel vm, ScreenshotGrouping grouping) => vm.SelectedGroup = vm.GroupOptions.Single(o => o.Value == grouping);

    private static void SortBy(ScreenshotsViewModel vm, ScreenshotSort sort) => vm.SelectedSort = vm.SortOptions.Single(o => o.Value == sort);

    [AvaloniaFact]
    public async Task Load_GroupsByDateNewestFirst()
    {
        var vm = await LoadAsync();

        Assert.Equal(["Today", "Yesterday", "November 2026", "November 2025"], Groups(vm));
        Assert.Equal(["Pokémon Gold", "Super Metroid", "Tetris", ScreenshotItemViewModel.UnknownGame], Games(vm));
        Assert.Equal("Game Boy · " + new DateTime(2026, 12, 15, 17, 45, 0).ToString("t"), Shot(vm, "Pokémon Gold").Caption);
        Assert.Equal("Game Boy · " + new DateTime(2026, 11, 3).ToString("d"), Shot(vm, "Tetris").Caption);
        Assert.Single(vm.Items.OfType<ScreenshotGroupViewModel>().First().Items);
        Assert.True(Shot(vm, ScreenshotItemViewModel.UnknownGame).IsBroken);
        Assert.Equal([ScreenshotsViewModel.AllPlatforms, "Game Boy", "Super Nintendo", PlatformLabel.Unknown], vm.PlatformFilters);
        Assert.False(vm.IsEmpty);
    }

    [AvaloniaFact]
    public async Task Load_IsEmptyWithoutScreenshots()
    {
        Directory.Delete(_env.Paths.Screenshots, recursive: true);

        var vm = await LoadAsync();

        Assert.True(vm.IsEmpty);
        Assert.False(vm.ShowsFilters);
        Assert.Empty(vm.Items);
    }

    [AvaloniaFact]
    public async Task CameraTab_ShowsOnlyWithACameraSave()
    {
        var save = _env.Paths.Resolve("Saves/gb/common/Game Boy Camera (USA, Europe).sav");
        _env.WriteBytes("Saves/gb/common/Game Boy Camera (USA, Europe).sav", CameraFiles.Save(album: [0]));
        var vm = await LoadAsync();
        vm.SelectedTab = 1;
        vm.Camera.OpenCommand.Execute(vm.Camera.Shown[0]);

        Assert.Equal(ScreenshotsViewModel.CameraTitle, vm.Title);
        Assert.True(vm.IsCameraTab);
        Assert.Same(vm.Camera.Viewer, vm.OpenViewer);
        Assert.True(vm.StepBack());
        Assert.Null(vm.OpenViewer);

        File.Delete(save);
        await vm.LoadAsync();

        Assert.Equal("Screenshots", vm.Title);
        Assert.True(vm.IsScreenshotsTab);
    }

    [AvaloniaFact]
    public async Task SearchAndPlatform_Filter()
    {
        var vm = await LoadAsync();

        vm.SearchText = "metroid";
        Assert.Equal(["Super Metroid"], Games(vm));

        vm.SearchText = "game boy";
        Assert.Equal(["Pokémon Gold", "Tetris"], Games(vm));

        vm.SearchText = "agg23";
        Assert.Equal(["Super Metroid"], Games(vm));

        vm.SearchText = "unknown platform";
        Assert.Equal([ScreenshotItemViewModel.UnknownGame], Games(vm));

        vm.SearchText = null;
        vm.SelectedPlatform = "Super Nintendo";
        Assert.Equal(["Super Metroid"], Games(vm));

        vm.SelectedPlatform = PlatformLabel.Unknown;
        Assert.Equal([ScreenshotItemViewModel.UnknownGame], Games(vm));

        vm.SearchText = "nothing";
        Assert.True(vm.IsSearchEmpty);
        vm.ClearSearchCommand.Execute(null);
        Assert.Equal(4, vm.Shown.Count);
        Assert.Equal(ScreenshotsViewModel.AllPlatforms, vm.SelectedPlatform);
    }

    [AvaloniaFact]
    public async Task GroupAndSort_ChangeTheList()
    {
        var vm = await LoadAsync();

        GroupBy(vm, ScreenshotGrouping.Platform);
        Assert.Equal(["Game Boy", "Super Nintendo", "Unknown platform"], Groups(vm));
        Assert.Equal("Group by: Platform", vm.GroupingTooltip);
        Assert.Equal(ScreenshotGrouping.Platform, vm.Grouping);

        GroupBy(vm, ScreenshotGrouping.None);
        Assert.Empty(Groups(vm));

        SortBy(vm, ScreenshotSort.Game);
        Assert.Equal(["Pokémon Gold", "Super Metroid", "Tetris", ScreenshotItemViewModel.UnknownGame], Games(vm));
        Assert.Equal("Sort by: Game name", vm.SortTooltip);

        GroupBy(vm, ScreenshotGrouping.Date);
        SortBy(vm, ScreenshotSort.Oldest);
        Assert.Equal(["November 2025", "November 2026", "Yesterday", "Today"], Groups(vm));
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
    public async Task Selection_ReplacesOpeningWhileSelecting()
    {
        var vm = await LoadAsync();
        var gold = Shot(vm, "Pokémon Gold");
        var tetris = Shot(vm, "Tetris");

        gold.IsSelected = true;
        Assert.True(vm.IsSelecting);
        Assert.False(vm.ShowsFilters);
        Assert.Equal("1 selected", vm.SelectionText);
        Assert.Equal("Export 1 screenshot at", vm.ExportSelection.Heading);

        vm.OpenCommand.Execute(tetris);
        Assert.True(tetris.IsSelected);
        Assert.Null(vm.Viewer);
        Assert.Equal(2, vm.SelectedCount);

        vm.SelectAllCommand.Execute(null);
        Assert.Equal(4, vm.SelectedCount);
        Assert.Equal("Export 3 screenshots at", vm.ExportSelection.Heading);

        vm.ClearSelectionCommand.Execute(null);
        Assert.False(vm.IsSelecting);
        Assert.True(vm.ShowsFilters);
    }

    [AvaloniaFact]
    public async Task Selection_GroupCheckboxSelectsTheGroup()
    {
        var vm = await LoadAsync();
        GroupBy(vm, ScreenshotGrouping.Platform);
        var gameBoy = vm.Items.OfType<ScreenshotGroupViewModel>().First();

        Shot(vm, "Tetris").IsSelected = true;
        Assert.Null(gameBoy.IsChecked);

        gameBoy.IsChecked = false;
        Assert.True(gameBoy.IsChecked);
        Assert.Equal(2, vm.SelectedCount);

        gameBoy.IsChecked = false;
        Assert.False(gameBoy.IsChecked);
        Assert.False(vm.IsSelecting);
    }

    [AvaloniaFact]
    public async Task Selection_DropsHiddenScreenshots()
    {
        var vm = await LoadAsync();
        vm.SelectAllCommand.Execute(null);

        vm.SearchText = "tetris";

        Assert.Equal(1, vm.SelectedCount);
    }

    [AvaloniaFact]
    public async Task Viewer_StepsAndWrapsAround()
    {
        var vm = await LoadAsync();

        vm.OpenCommand.Execute(Shot(vm, "Pokémon Gold"));
        var viewer = Assert.IsType<ScreenshotViewerViewModel>(vm.Viewer);
        Assert.True(vm.IsViewing);
        Assert.Equal("Game Boy · " + new DateTime(2026, 12, 15, 17, 45, 0).ToString("f"), viewer.Subtitle);
        Assert.Equal("spiritualized.GB", viewer.Core);
        Assert.Equal("160x144 px", viewer.PixelSize);
        Assert.Equal("Export this screenshot at", viewer.Export.Heading);
        Assert.Equal("1600x1440 px", viewer.Export.Pixels(ScreenshotExportSize.PocketDisplay));

        viewer.PreviousCommand.Execute(null);
        Assert.Equal(ScreenshotItemViewModel.UnknownGame, viewer.Current.Game);
        viewer.NextCommand.Execute(null);
        viewer.NextCommand.Execute(null);
        Assert.Equal("Super Metroid", viewer.Current.Game);

        viewer.Selected = null;
        Assert.Equal("Super Metroid", viewer.Current.Game);

        viewer.CloseCommand.Execute(null);
        Assert.Null(vm.Viewer);
    }

    [AvaloniaFact]
    public async Task Viewer_ZoomsTheSavedPixels()
    {
        var vm = await LoadAsync();
        vm.OpenCommand.Execute(Shot(vm, "Super Metroid"));
        var viewer = vm.Viewer!;

        Assert.True(viewer.IsFit);
        Assert.False(viewer.ZoomOutCommand.CanExecute(null));

        viewer.ZoomInCommand.Execute(null);
        viewer.ZoomInCommand.Execute(null);

        Assert.Equal("200%", viewer.Zoom.Name);
        Assert.Equal(448, viewer.ImageHeight);
        Assert.Equal(512, viewer.ImageWidth);
        Assert.True(viewer.IsZoomed);
    }

    [AvaloniaFact]
    public async Task Export_WritesSharpScaledCopies()
    {
        var vm = await LoadAsync();
        _env.Dialogs.ExportFolder = _export.Path;

        await vm.ExportAll.ExportCommand.ExecuteAsync(ScreenshotExportSize.PocketDisplay);

        Assert.Equal(["pokémon_gold_20261215_174500.png", "super_metroid_20261214_201000.png", "tetris_20261103_120000.png"],
            Directory.GetFiles(_export.Path).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        using (var gold = new Bitmap(Path.Combine(_export.Path, "pokémon_gold_20261215_174500.png")))
        {
            Assert.Equal(new Avalonia.PixelSize(1600, 1440), gold.PixelSize);
        }

        using (var metroid = new Bitmap(Path.Combine(_export.Path, "super_metroid_20261214_201000.png")))
        {
            Assert.Equal(new Avalonia.PixelSize(2560, 2240), metroid.PixelSize);
        }

        Assert.True(vm.Notice.IsOpen);
        Assert.Equal("Exported 3 screenshots", vm.Notice.Title);
        await vm.Notice.OpenFolderCommand.ExecuteAsync(null);
        Assert.Equal([_export.Path], _env.OpenedFolders);
    }

    [AvaloniaFact]
    public async Task Export_KeepsPixelsSharp()
    {
        var vm = await LoadAsync();
        _env.Dialogs.ExportFolder = _export.Path;

        await vm.ExportAsync([Shot(vm, "Tetris").Screenshot], ScreenshotExportSize.Triple);

        using var picture = new Bitmap(Path.Combine(_export.Path, "tetris_20261103_120000.png"));
        var pixels = new byte[picture.PixelSize.Width * 4];
        var handle = System.Runtime.InteropServices.GCHandle.Alloc(pixels, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            picture.CopyPixels(new Avalonia.PixelRect(0, 0, picture.PixelSize.Width, 1), handle.AddrOfPinnedObject(), pixels.Length, pixels.Length);
        }
        finally
        {
            handle.Free();
        }

        // Each source column becomes 3 equal columns
        Assert.Equal(480, picture.PixelSize.Width);
        Assert.Equal([0x20, 0x20, 0x20, 0xD0, 0xD0, 0xD0], Enumerable.Range(0, 6).Select(x => pixels[x * 4]));
    }

    [AvaloniaFact]
    public async Task Export_DoesNothingWhenCancelled()
    {
        var vm = await LoadAsync();

        await vm.ExportAll.ExportCommand.ExecuteAsync(ScreenshotExportSize.Original);

        Assert.Empty(Directory.GetFiles(_export.Path));
        Assert.False(vm.Notice.IsOpen);
    }

    [AvaloniaFact]
    public async Task ExportChoices_ShowThePixels()
    {
        var vm = await LoadAsync();

        Assert.Equal("Export all 3 screenshots at", vm.ExportAll.Heading);
        Assert.Equal(ScreenshotExportChoices.Varies, vm.ExportAll.Pixels(ScreenshotExportSize.Original));

        Shot(vm, "Pokémon Gold").IsSelected = true;

        Assert.Equal("160x144 px", vm.ExportSelection.Pixels(ScreenshotExportSize.Original));
        Assert.Equal("1600x1440 px", vm.ExportSelection.Pixels(ScreenshotExportSize.PocketDisplay));
        Assert.Equal("640x576 px", vm.ExportSelection.Pixels(ScreenshotExportSize.Quadruple));
    }

    [AvaloniaFact]
    public async Task ExportAll_IgnoresTheSearchAndFilter()
    {
        var vm = await LoadAsync();

        vm.SearchText = "game boy";

        Assert.Equal("Export all 3 screenshots at", vm.ExportAll.Heading);
    }

    [AvaloniaFact]
    public async Task Copy_PutsOnePictureOrSeveralFilesOnTheClipboard()
    {
        var vm = await LoadAsync();

        Shot(vm, "Super Metroid").IsSelected = true;
        await vm.CopySelectedCommand.ExecuteAsync(null);
        Assert.Equal(new Avalonia.PixelSize(2560, 2240), _env.CopiedPicture!.PixelSize);
        Assert.Equal("Copied", vm.Notice.Title);

        Shot(vm, "Tetris").IsSelected = true;
        await vm.CopySelectedCommand.ExecuteAsync(null);
        Assert.Equal(["20261214_201000.png", "20261103_120000.png"], _env.CopiedFiles!.Select(Path.GetFileName));
        Assert.Equal("Copied 2 screenshots", vm.Notice.Title);
    }

    [AvaloniaFact]
    public async Task Delete_AsksAndRemovesTheSelection()
    {
        var vm = await LoadAsync();
        Shot(vm, "Tetris").IsSelected = true;
        Shot(vm, "Super Metroid").IsSelected = true;

        _env.Dialogs.Answer = false;
        await vm.DeleteSelectedCommand.ExecuteAsync(null);
        Assert.Equal(4, vm.All.Count);

        _env.Dialogs.Answer = true;
        await vm.DeleteSelectedCommand.ExecuteAsync(null);

        Assert.Equal(["Delete 2 screenshots?", "Delete 2 screenshots?"], _env.Dialogs.Asked);
        Assert.Equal(["Pokémon Gold", ScreenshotItemViewModel.UnknownGame], Games(vm));
        Assert.False(File.Exists(_env.Paths.Resolve("Memories/Screenshots/20261103_120000.png")));
        Assert.False(vm.IsSelecting);
        Assert.Equal("Deleted 2 screenshots", vm.Notice.Title);
    }

    [AvaloniaFact]
    public async Task Delete_InTheViewerShowsTheNextOne()
    {
        var vm = await LoadAsync();
        vm.OpenCommand.Execute(Shot(vm, "Super Metroid"));

        await vm.Viewer!.DeleteCommand.ExecuteAsync(null);

        Assert.Equal(["Delete this screenshot?"], _env.Dialogs.Asked);
        Assert.Equal("Tetris", vm.Viewer!.Current.Game);
        Assert.Equal(3, vm.Viewer.Items.Count);
    }

    [AvaloniaFact]
    public async Task Picture_LoadsAndMarksBrokenFiles()
    {
        var vm = await LoadAsync();

        Assert.NotNull(await Shot(vm, "Tetris").LoadPictureAsync());
        Assert.Null(await Shot(vm, ScreenshotItemViewModel.UnknownGame).LoadPictureAsync());
    }
}
