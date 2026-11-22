namespace Pockit.Core.Images;

/// <summary>
/// A greyscale image in the Pocket's <c>.bin</c> format
/// </summary>
/// <param name="Pixels">Brightness per pixel row by row from the top left, 0 is black</param>
public sealed record PocketImage(int Width, int Height, byte[] Pixels)
{
    private const int BytesPerPixel = 2;

    /// <summary>Size of the author icon of a core</summary>
    public const int IconSize = 36;

    /// <summary>Size of a platform banner in <c>Platforms/_images</c></summary>
    public const int PlatformWidth = 521;
    public const int PlatformHeight = 165;

    /// <summary>Decodes a <c>.bin</c> image</summary>
    /// <exception cref="InvalidDataException">The data is too short for the size</exception>
    public static PocketImage Decode(ReadOnlySpan<byte> data, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (data.Length < width * height * BytesPerPixel)
        {
            throw new InvalidDataException($"A {width}×{height} image needs {width * height * BytesPerPixel} bytes, got {data.Length}.");
        }

        var pixels = new byte[width * height];
        var index = 0;
        for (var x = width - 1; x >= 0; x--)
        {
            for (var y = 0; y < height; y++)
            {
                pixels[y * width + x] = (byte)(255 - data[index]);
                index += BytesPerPixel;
            }
        }

        return new PocketImage(width, height, pixels);
    }

    public byte[] ToBgra32()
    {
        var bgra = new byte[Pixels.Length * 4];
        for (var i = 0; i < Pixels.Length; i++)
        {
            var value = Pixels[i];
            bgra[i * 4] = value;
            bgra[i * 4 + 1] = value;
            bgra[i * 4 + 2] = value;
            bgra[i * 4 + 3] = 255;
        }

        return bgra;
    }
}
