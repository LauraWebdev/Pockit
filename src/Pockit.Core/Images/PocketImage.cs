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

    /// <summary>Turns colored pixels into greyscale</summary>
    /// <exception cref="ArgumentException">The data is too short for the size</exception>
    public static PocketImage FromBgra32(ReadOnlySpan<byte> bgra, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (bgra.Length < width * height * 4)
        {
            throw new ArgumentException($"A {width}×{height} image needs {width * height * 4} bytes, got {bgra.Length}.", nameof(bgra));
        }

        var pixels = new byte[width * height];
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = (byte)Math.Round(0.114 * bgra[i * 4] + 0.587 * bgra[i * 4 + 1] + 0.299 * bgra[i * 4 + 2]);
        }

        return new PocketImage(width, height, pixels);
    }

    /// <summary>Encodes the image in the <c>.bin</c> format</summary>
    public byte[] Encode()
    {
        var data = new byte[Width * Height * BytesPerPixel];
        var index = 0;
        for (var x = Width - 1; x >= 0; x--)
        {
            for (var y = 0; y < Height; y++)
            {
                data[index] = (byte)(255 - Pixels[y * Width + x]);
                index += BytesPerPixel;
            }
        }

        return data;
    }

    /// <summary>Writes the image in the <c>.bin</c> format</summary>
    /// <exception cref="IOException">The file can't be written</exception>
    /// <exception cref="UnauthorizedAccessException">The folder can't be written</exception>
    public async Task SaveAsync(string path, CancellationToken cancellationToken = default)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // Write to temp file to prevent breaking files
        var tempPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true))
            {
                await stream.WriteAsync(Encode(), cancellationToken).ConfigureAwait(false);

                // Force the device to write the file NOW
                stream.Flush(flushToDisk: true);
            }

            File.Move(tempPath, path, overwrite: true);
        }
        finally
        {
            File.Delete(tempPath);
        }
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
