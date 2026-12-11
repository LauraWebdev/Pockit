using Pockit.Core.Images;

namespace Pockit.Core.Tests.Images;

public class PocketImageTests
{
    [Fact]
    public void Encode_IsTheReverseOfDecode()
    {
        var image = new PocketImage(3, 2, [0, 10, 20, 30, 40, 255]);

        var decoded = PocketImage.Decode(image.Encode(), 3, 2);

        Assert.Equal(image.Pixels, decoded.Pixels);
    }

    [Fact]
    public void Encode_StoresInvertedColumnsFromTheRight()
    {
        var image = new PocketImage(2, 1, [0, 255]);

        Assert.Equal([0, 0, 255, 0], image.Encode());
    }

    [Fact]
    public async Task SaveAsync_ReplacesTheFileAndLeavesNoTempFile()
    {
        using var dir = new TempDirectory();
        var path = Path.Combine(dir.Path, "_images", "gba.bin");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, new byte[100]);
        var image = new PocketImage(2, 1, [0, 255]);

        await image.SaveAsync(path);

        Assert.Equal(image.Encode(), await File.ReadAllBytesAsync(path));
        Assert.Equal([path], Directory.GetFiles(Path.GetDirectoryName(path)!));
    }

    [Fact]
    public void FromBgra32_UsesLuminosity()
    {
        byte[] bgra = [255, 255, 255, 255, 0, 0, 255, 255, 0, 255, 0, 255];

        var image = PocketImage.FromBgra32(bgra, 3, 1);

        Assert.Equal([255, 76, 150], image.Pixels);
    }

    [Fact]
    public void FromBgra32_TooShort_Throws()
    {
        Assert.Throws<ArgumentException>(() => PocketImage.FromBgra32(new byte[4], 2, 1));
    }
}
