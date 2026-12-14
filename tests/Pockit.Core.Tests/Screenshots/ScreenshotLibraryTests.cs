using System.Buffers.Binary;
using System.Text;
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
}
