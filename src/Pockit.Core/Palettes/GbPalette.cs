using System.Globalization;

namespace Pockit.Core.Palettes;

public readonly record struct RgbColor(byte R, byte G, byte B)
{
    public static RgbColor Black { get; } = new(0, 0, 0);

    public static RgbColor White { get; } = new(0xFF, 0xFF, 0xFF);

    public string Hex => $"#{R:X2}{G:X2}{B:X2}";

    /// <summary>Reads <c>#RRGGBB</c>, <c>RRGGBB</c> or <c>#RGB</c></summary>
    public static bool TryParse(string? text, out RgbColor color)
    {
        color = default;
        var hex = text?.Trim().TrimStart('#') ?? string.Empty;
        if (hex.Length == 3)
        {
            hex = string.Concat(hex.Select(c => new string(c, 2)));
        }

        if (hex.Length != 6 || !uint.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value))
        {
            return false;
        }

        color = new RgbColor((byte)(value >> 16), (byte)(value >> 8), (byte)value);
        return true;
    }

    public override string ToString() => Hex;
}

/// <summary>The layers a Game Boy game uses</summary>
public enum PaletteLayer
{
    Background,
    /// <summary>OBJ0</summary>
    Sprites1,
    /// <summary>OBJ1</summary>
    Sprites2,
    Window,
}

public readonly record struct PaletteShades(RgbColor Lightest, RgbColor Light, RgbColor Dark, RgbColor Darkest)
{
    public const int Count = 4;

    public RgbColor this[int shade] => shade switch
    {
        0 => Lightest,
        1 => Light,
        2 => Dark,
        3 => Darkest,
        _ => throw new ArgumentOutOfRangeException(nameof(shade), shade, "A shade is 0 to 3."),
    };

    public PaletteShades With(int shade, RgbColor color) => shade switch
    {
        0 => this with { Lightest = color },
        1 => this with { Light = color },
        2 => this with { Dark = color },
        3 => this with { Darkest = color },
        _ => throw new ArgumentOutOfRangeException(nameof(shade), shade, "A shade is 0 to 3."),
    };

    public PaletteShades Reversed() => new(Darkest, Dark, Light, Lightest);

    public IEnumerable<RgbColor> All() => [Lightest, Light, Dark, Darkest];
}

/// <summary>
/// A custom Game Boy palette in the Analogue Pocket <c>.pal</c> format with support for the MiSTer <c>.gbp</c> format
/// </summary>
public sealed record GbPalette(PaletteShades Background, PaletteShades Sprites1, PaletteShades Sprites2, PaletteShades Window, RgbColor ScreenOff)
{
    public const int FileLength = 56;

    public const int GbpLength = 16;

    private static readonly byte[] Footer = [0x81, (byte)'A', (byte)'P', (byte)'G', (byte)'B'];

    public static IReadOnlyList<PaletteLayer> Layers { get; } = [PaletteLayer.Background, PaletteLayer.Sprites1, PaletteLayer.Sprites2, PaletteLayer.Window];

    /// <summary>The original palette</summary>
    public static GbPalette Classic { get; } = Same(new PaletteShades(new(0xE0, 0xF8, 0xD0), new(0x88, 0xC0, 0x70), new(0x34, 0x68, 0x56), new(0x08, 0x18, 0x20)), new(0xC8, 0xDC, 0xB4));

    public static GbPalette Grays { get; } = Same(new PaletteShades(RgbColor.White, new(0xAA, 0xAA, 0xAA), new(0x55, 0x55, 0x55), RgbColor.Black), RgbColor.White);

    public PaletteShades this[PaletteLayer layer] => layer switch
    {
        PaletteLayer.Background => Background,
        PaletteLayer.Sprites1 => Sprites1,
        PaletteLayer.Sprites2 => Sprites2,
        PaletteLayer.Window => Window,
        _ => throw new ArgumentOutOfRangeException(nameof(layer), layer, null),
    };
    
    public bool IsSingleSet => Sprites1 == Background && Sprites2 == Background && Window == Background;

    public int SetCount => Layers.Select(layer => this[layer]).Distinct().Count();

    public static GbPalette Same(PaletteShades shades, RgbColor screenOff) => new(shades, shades, shades, shades, screenOff);

    public GbPalette With(PaletteLayer layer, PaletteShades shades) => layer switch
    {
        PaletteLayer.Background => this with { Background = shades },
        PaletteLayer.Sprites1 => this with { Sprites1 = shades },
        PaletteLayer.Sprites2 => this with { Sprites2 = shades },
        PaletteLayer.Window => this with { Window = shades },
        _ => throw new ArgumentOutOfRangeException(nameof(layer), layer, null),
    };

    /// <exception cref="InvalidDataException">The data isn't a palette</exception>
    public static GbPalette Read(ReadOnlySpan<byte> data)
    {
        if (data.Length != FileLength || !data[51..].SequenceEqual(Footer))
        {
            throw new InvalidDataException($"A palette has {FileLength} bytes and ends with APGB.");
        }

        return new GbPalette(ReadShades(data[..12]), ReadShades(data[12..24]), ReadShades(data[24..36]), ReadShades(data[36..48]), ReadColor(data[48..51]));
    }

    public byte[] ToBytes()
    {
        var data = new byte[FileLength];
        var offset = 0;
        foreach (var layer in Layers)
        {
            // Darkest first
            foreach (var color in this[layer].All().Reverse())
            {
                WriteColor(data, offset, color);
                offset += 3;
            }
        }

        WriteColor(data, offset, ScreenOff);
        Footer.CopyTo(data, 51);
        return data;
    }

    public byte[] ToGbpBytes()
    {
        var data = new byte[GbpLength];
        var offset = 0;
        foreach (var color in Background.All())
        {
            WriteColor(data, offset, color);
            offset += 3;
        }

        return data;
    }

    private static PaletteShades ReadShades(ReadOnlySpan<byte> data) => new(ReadColor(data[9..12]), ReadColor(data[6..9]), ReadColor(data[3..6]), ReadColor(data[..3]));

    private static RgbColor ReadColor(ReadOnlySpan<byte> data) => new(data[0], data[1], data[2]);

    private static void WriteColor(byte[] data, int offset, RgbColor color)
    {
        data[offset] = color.R;
        data[offset + 1] = color.G;
        data[offset + 2] = color.B;
    }
}
