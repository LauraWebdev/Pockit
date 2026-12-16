using System.Buffers.Binary;
using System.Text;
using Pockit.Core.Cores;
using Pockit.Core.Screenshots;
using Pockit.Core.Storage;

namespace Pockit.Core.Tests.Screenshots;

public sealed class ScreenshotLibraryTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly ScreenshotLibrary _library;

    public ScreenshotLibraryTests()
    {
        _library = new ScreenshotLibrary(new PocketPaths(_temp.Path));
    }

    public void Dispose() => _temp.Dispose();

    private string Folder => Path.Combine(_temp.Path, "Memories", "Screenshots");

    /// <summary>A PNG header with the Pocket's metadata after it</summary>
    public static byte[] Png(int width, int height, string author = "", string core = "", string game = "", string platform = "")
    {
        var data = new byte[33 + 64 + ScreenshotMetadata.Length];
        byte[] signature = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];
        signature.CopyTo(data, 0);
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(8), 13);
        "IHDR"u8.CopyTo(data.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(20), height);

        var block = data.AsSpan(data.Length - ScreenshotMetadata.Length);
        Encoding.UTF8.GetBytes(author).CopyTo(block);
        Encoding.UTF8.GetBytes(core).CopyTo(block[32..]);
        Encoding.UTF8.GetBytes(game).CopyTo(block[96..]);
        Encoding.UTF8.GetBytes(platform).CopyTo(block[^160..]);
        return data;
    }

    private void Write(string name, byte[] data)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllBytes(Path.Combine(Folder, name), data);
    }

    private void WriteVideo(string coreId, string json)
    {
        var folder = Path.Combine(_temp.Path, "Cores", coreId);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "video.json"), json);
    }

    [Fact]
    public async Task LoadAll_ReadsSizeAndMetadata()
    {
        Write("20261215_183200.png", Png(256, 224, "agg23", "SNES", "Super Metroid.sfc", "Super Nintendo"));
        Write("notes.txt", [1]);
        Write("._20261215_183200.png", [1]);
        Directory.CreateDirectory(Path.Combine(Folder, "Old"));

        var screenshot = Assert.Single(await _library.LoadAllAsync());

        Assert.Equal("20261215_183200.png", screenshot.FileName);
        Assert.Equal((256, 224), (screenshot.Width, screenshot.Height));
        Assert.Equal("agg23.SNES", screenshot.Metadata.CoreId);
        Assert.Equal("Super Metroid", screenshot.Metadata.GameName);
        Assert.Equal("Super Nintendo", screenshot.Metadata.Platform);
        Assert.Equal(new FileInfo(screenshot.Path).Length, screenshot.Size);
    }

    [Fact]
    public async Task LoadAll_IsEmptyWithoutAFolder()
    {
        Assert.Empty(await _library.LoadAllAsync());
    }

    [Fact]
    public async Task LoadAll_KeepsFilesThatArentPictures()
    {
        Write("broken.png", [1, 2, 3]);

        var screenshot = Assert.Single(await _library.LoadAllAsync());

        Assert.False(screenshot.IsPicture);
        Assert.Equal(ScreenshotMetadata.Empty, screenshot.Metadata);
    }

    [Fact]
    public async Task LoadAll_IgnoresPngsWithoutMetadata()
    {
        var png = Png(160, 144, game: "Tetris");
        new byte[] { 0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82 }.CopyTo(png, png.Length - 8);
        Write("copied.png", png);

        Assert.Equal(ScreenshotMetadata.Empty, Assert.Single(await _library.LoadAllAsync()).Metadata);
    }

    [Fact]
    public async Task LoadAll_UsesTheCoresScalerModeForTheDisplaySize()
    {
        WriteVideo("agg23.SNES", """
            {"video":{"magic":"APF_VER_1","scaler_modes":[
              {"width":256,"height":224,"aspect_w":8,"aspect_h":7,"rotation":0,"mirror":0},
              {"width":224,"height":256,"aspect_w":3,"aspect_h":4,"rotation":0,"mirror":0}]}}
            """);
        Write("a.png", Png(256, 224, "agg23", "SNES"));
        Write("b.png", Png(224, 256, "agg23", "SNES"));
        Write("c.png", Png(160, 144, "agg23", "SNES"));
        Write("d.png", Png(160, 144, "me", "Missing"));

        var sizes = (await _library.LoadAllAsync())
            .OrderBy(s => s.FileName, StringComparer.Ordinal)
            .Select(s => (s.DisplayWidth, s.DisplayHeight));

        Assert.Equal([(1600, 1400), (1080, 1440), (1600, 1440), (1600, 1440)], sizes);
    }

    [Fact]
    public void DisplaySize_ScalesByTenWithoutAMode()
    {
        Assert.Equal((2560, 2240), ScreenshotLibrary.DisplaySize(256, 224, [new ScalerMode(160, 144, 10, 9)]));
        Assert.Equal((1600, 1440), ScreenshotLibrary.DisplaySize(160, 144, [new ScalerMode(160, 144, 10, 9)]));
    }

    [Theory]
    [InlineData(ScreenshotExportSize.Original, 256, 224)]
    [InlineData(ScreenshotExportSize.PocketDisplay, 1600, 1400)]
    [InlineData(ScreenshotExportSize.Double, 512, 448)]
    [InlineData(ScreenshotExportSize.Triple, 768, 672)]
    [InlineData(ScreenshotExportSize.Quadruple, 1024, 896)]
    public void ExportSize_ScalesTheSavedPixels(ScreenshotExportSize size, int width, int height)
    {
        var screenshot = new Screenshot("shot.png", DateTimeOffset.Now, 1, 256, 224, 1600, 1400, ScreenshotMetadata.Empty);

        Assert.Equal((width, height), ScreenshotLibrary.ExportSize(screenshot, size));
    }

    [Fact]
    public async Task ScalerModes_SkipsBrokenEntries()
    {
        WriteVideo("me.Core", """
            {"video":{"scaler_modes":[{"width":"0x100","height":224,"aspect_w":4,"aspect_h":3},{"width":0,"height":1,"aspect_w":1,"aspect_h":1},"x"]}}
            """);

        var modes = await ScalerMode.LoadAsync(new PocketPaths(_temp.Path), "me.Core");

        Assert.Equal([new ScalerMode(256, 224, 4, 3)], modes);
    }

    [Theory]
    [InlineData("Super Metroid.sfc", "super_metroid_shot.png")]
    [InlineData("Dr. Mario", "dr._mario_shot.png")]
    [InlineData("What? Yes: No.gb", "what_yes_no_shot.png")]
    [InlineData("", "shot.png")]
    public void ExportFileName_UsesTheGame(string game, string expected)
    {
        var screenshot = new Screenshot("shot.png", DateTimeOffset.Now, 1, 1, 1, 1, 1, ScreenshotMetadata.Empty with { Game = game });

        Assert.Equal(expected, ScreenshotLibrary.ExportFileName(screenshot));
    }

    [Fact]
    public void ExportFileName_ShortensLongGames()
    {
        var screenshot = new Screenshot("shot.png", DateTimeOffset.Now, 1, 1, 1, 1, 1, ScreenshotMetadata.Empty with { Game = new string('a', 80) });

        Assert.Equal(new string('a', 60) + "_shot.png", ScreenshotLibrary.ExportFileName(screenshot));
    }

    [Fact]
    public async Task Delete_RemovesTheFile()
    {
        Write("a.png", Png(160, 144));
        var screenshot = Assert.Single(await _library.LoadAllAsync());

        _library.Delete(screenshot);

        Assert.Empty(await _library.LoadAllAsync());
    }

    [Fact]
    public void Delete_RefusesFilesOutsideTheFolder()
    {
        var outside = Path.Combine(_temp.Path, "a.png");
        File.WriteAllBytes(outside, [1]);

        Assert.Throws<ArgumentException>(() => _library.Delete(new Screenshot(outside, DateTimeOffset.Now, 1, 0, 0, 0, 0, ScreenshotMetadata.Empty)));
        Assert.True(File.Exists(outside));
    }
}
