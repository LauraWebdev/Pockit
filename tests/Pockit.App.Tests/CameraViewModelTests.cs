using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Pockit.App.ViewModels;
using Pockit.Core.Palettes;
using Pockit.Core.Screenshots;
using Pockit.Core.Tests;
using Pockit.Core.Tests.Camera;

namespace Pockit.App.Tests;

public sealed class CameraViewModelTests : IDisposable
{

    private readonly CoresTestEnvironment _env = new();
    private readonly TempDirectory _export = new();

    public CameraViewModelTests()
    {
        var save = CameraFiles.Save(album: [0, 1]);
        CameraFiles.Mark(save, slot: 1, shade: 3);
        _env.WriteBytes("Saves/gb/common/Game Boy Camera (USA, Europe).sav", save);
        var japan = CameraFiles.Save(album: [0]);
        CameraFiles.Mark(japan, slot: 0, shade: 2);
        _env.WriteBytes("Saves/gb/common/Pocket Camera (Japan).sav", japan);
        _env.WriteBytes("Saves/gb/common/Tetris.sav", [1, 2, 3]);
    }

    public void Dispose()
    {
        _env.Dispose();
        _export.Dispose();
    }

    private async Task<CameraViewModel> LoadAsync()
    {
        var camera = _env.CreateCamera();
        await camera.LoadAsync();
        return camera;
    }

    private static RgbColor FirstPixel(Bitmap picture)
    {
        var pixel = new byte[4];
        var handle = System.Runtime.InteropServices.GCHandle.Alloc(pixel, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            picture.CopyPixels(new Avalonia.PixelRect(0, 0, 1, 1), handle.AddrOfPinnedObject(), pixel.Length, pixel.Length);
        }
        finally
        {
            handle.Free();
        }

        return new RgbColor(pixel[2], pixel[1], pixel[0]);
    }

    [AvaloniaFact]
    public async Task Load_GroupsThePhotosByGame()
    {
        _env.WritePalette("Pastel/Mint.pal", GbPalette.Classic);

        var camera = await LoadAsync();

        Assert.Equal(["Game Boy Camera (USA, Europe)", "Pocket Camera (Japan)"], camera.Groups.Select(g => g.Title));
        Assert.Equal(["Photo 1", "Photo 2", "Photo 1"], camera.Shown.Select(i => i.Title));
        Assert.Equal(3, camera.Count);
        Assert.Equal("Mint", Assert.Single(camera.Palettes, p => p.Kind == CameraPaletteKind.Card).Name);
        Assert.False(camera.IsEmpty);
    }

    [AvaloniaFact]
    public async Task Load_AddsThePhotosOfACartridgeMemory()
    {
        var save = CameraFiles.Save(album: [0, 0xFF]);
        CameraFiles.Mark(save, slot: 1, shade: 1);
        _env.WriteSaveState("20261228_011137_GB_C54AC95A_Game Boy Camera.sav", save, DateTimeOffset.UnixEpoch);

        var camera = await LoadAsync();

        // Its other photo is already in a save
        var photo = Assert.Single(camera.Groups.Single(g => g.Title == "Game Boy Camera · Deleted").Items);
        Assert.Equal("Game Boy", photo.Platform);
        Assert.Equal(4, camera.Count);
    }

    [AvaloniaFact]
    public async Task Export_UsesThePalette()
    {
        var camera = await LoadAsync();
        _env.Dialogs.ExportFolder = _export.Path;
        camera.SelectedPalette = camera.Palettes.Single(p => p.Name == "Game Boy");
        camera.Shown[1].IsSelected = true;

        await camera.ExportSelection.ExportCommand.ExecuteAsync(ScreenshotExportSize.Double);

        var path = Assert.Single(Directory.GetFiles(_export.Path));
        Assert.Equal("game_boy_camera_(usa,_europe)_02.png", Path.GetFileName(path));
        using var picture = new Bitmap(path);
        Assert.Equal(new Avalonia.PixelSize(256, 224), picture.PixelSize);
        Assert.Equal(new RgbColor(15, 56, 15), FirstPixel(picture));
        Assert.Equal("Exported 1 photo", camera.Notice.Title);
    }

    [AvaloniaFact]
    public async Task Copy_PutsSeveralPhotosOnTheClipboardAsFiles()
    {
        var camera = await LoadAsync();
        camera.SelectAllCommand.Execute(null);

        await camera.CopySelectedCommand.ExecuteAsync(null);

        Assert.Equal(3, _env.CopiedFiles!.Count);
        Assert.All(_env.CopiedFiles, path => Assert.True(File.Exists(path)));
    }

    [AvaloniaFact]
    public async Task CustomColors_RepaintThePhotos()
    {
        var camera = await LoadAsync();
        var photo = camera.Shown[1];
        Assert.Equal(RgbColor.Black, FirstPixel(photo.Picture));
        _env.Dialogs.OnColors = colors =>
        {
            colors.Darkest = Colors.Red;
            return true;
        };

        await camera.CustomColorsCommand.ExecuteAsync(null);

        Assert.Equal(CameraPaletteKind.Custom, camera.SelectedPalette.Kind);
        Assert.Equal(new RgbColor(255, 0, 0), FirstPixel(photo.Picture));
    }

    [AvaloniaFact]
    public async Task Viewer_StepsThroughThePhotosOfEverySave()
    {
        var camera = await LoadAsync();

        camera.OpenCommand.Execute(camera.Shown[1]);

        var viewer = camera.Viewer!;
        Assert.Equal("Game Boy Camera (USA, Europe) · 2 of 2", viewer.Subtitle);
        Assert.Equal("Saves/gb/common", viewer.Current.Photo.File.Folder);
        viewer.NextCommand.Execute(null);
        Assert.Equal("Pocket Camera (Japan)", viewer.Current.Game);

        Assert.True(camera.StepBack());
        Assert.Null(camera.Viewer);
    }
}
