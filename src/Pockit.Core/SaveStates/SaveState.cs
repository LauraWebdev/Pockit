using System.Buffers.Binary;
using System.Text.RegularExpressions;
using Pockit.Core.Text;

namespace Pockit.Core.SaveStates;

/// <summary>A save state / Memory in <c>Memories/Save States</c></summary>
/// <param name="SavedAt">Change date</param>
/// <param name="Game">The game name</param>
/// <param name="CoreId">The core that created it, <see langword="null"/> for cartridge</param>
/// <param name="Platform">The platform name</param>
/// <param name="AspectWidth">The thumbnail aspect ratio</param>
/// <param name="HasPicture">The file is a save state with a picture</param>
public sealed record SaveState(
    string Path,
    DateTimeOffset SavedAt,
    long Size,
    string Game,
    string? CoreId,
    string? CoreVersion,
    string Platform,
    int AspectWidth,
    int AspectHeight,
    bool HasPicture)
{
    public const int SlotLimit = 128;

    public const string Extension = ".sta";

    public string FileName => System.IO.Path.GetFileName(Path);

    public bool IsCartridge => CoreId is null;

    public string SavePath => System.IO.Path.ChangeExtension(Path, ".sav");
}

/// <param name="Game">The game's file name (for cores) or the title (for cartridge)</param>
public sealed record SaveStateHeader(bool IsCartridge, string Author, string Core, string Version, string Game, string PlatformId, string Platform)
{
    public const int Length = 512;

    // Magic to detect a save state / memory
    private static readonly byte[] Magic = [0x01, 0x53, 0x50, 0x41];

    public string? CoreId => Author.Length > 0 && Core.Length > 0 ? Author + "." + Core : null;

    public static SaveStateHeader? Read(ReadOnlySpan<byte> header, bool? isCartridge = null)
    {
        if (header.Length < Length || !header[..4].SequenceEqual(Magic))
        {
            return null;
        }

        // Cartridge flag: 0x0C
        if (isCartridge ?? BinaryPrimitives.ReadUInt32LittleEndian(header[0x0C..]) == 1)
        {
            // Cartridge name: 0x1C - 0x15C (320bytes)
            return new SaveStateHeader(true, string.Empty, string.Empty, string.Empty, PocketText.DecodeField(header[0x1C..0x15C]), string.Empty, string.Empty);
        }

        // Core metadata: 0x68
        // All fields have a fixed width of 32
        var text = header[68..];
        return new SaveStateHeader(
            false,
            PocketText.DecodeField(text[..32]),
            PocketText.DecodeField(text[32..64]),
            PocketText.DecodeField(text[64..96]),
            PocketText.DecodeField(text[96..352]),
            PocketText.DecodeField(text[352..368]),
            PocketText.DecodeField(text[368..400]));
    }
}

public sealed partial record SaveStateName(string SystemCode, string Title)
{
    /// <returns>The parts, or <see langword="null"/> when the filename is in a different format</returns>
    public static SaveStateName? Parse(string fileName)
    {
        var match = Pattern().Match(Path.GetFileNameWithoutExtension(fileName));
        return match.Success ? new SaveStateName(match.Groups[1].Value, match.Groups[2].Value) : null;
    }

    [GeneratedRegex(@"^\d{8}_\d{6}_([A-Za-z0-9]+)_[0-9A-Fa-f]{8}_(.+)$")]
    private static partial Regex Pattern();
}

/// <summary>The picture at the end of a save state</summary>
public static class SaveStatePicture
{
    public const int Width = 120;
    public const int Height = 145;
    private const int Columns = Width + 1;
    public const int Length = Columns * Height * 3 + Columns;

    /// <summary>Reads the picture</summary>
    /// <param name="data">The data for the picture</param>
    /// <returns><see cref="Width"/> x <see cref="Height"/> pixels in BGRA</returns>
    /// <exception cref="ArgumentException">There are too few bytes</exception>
    public static byte[] Decode(ReadOnlySpan<byte> data)
    {
        if (data.Length < Length)
        {
            throw new ArgumentException($"A save state picture has {Length} bytes.", nameof(data));
        }

        // Pixels are stored from right to left
        var pixels = new byte[Width * Height * 4];
        var position = 0;
        for (var column = 0; column < Columns; column++)
        {
            for (var y = 0; y < Height; y++)
            {
                // Every row is shifted by 0 to 3 bytes
                var source = Math.Min(position + y % 4, data.Length - 3);
                position += 3;
                if (column > 0)
                {
                    // Order: blue, green, red, alpha
                    var target = (y * Width + (Width - column)) * 4;
                    pixels[target] = data[source];
                    pixels[target + 1] = data[source + 1];
                    pixels[target + 2] = data[source + 2];
                    pixels[target + 3] = 0xFF;
                }
            }

            position++;
        }

        return pixels;
    }
}
