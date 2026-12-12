using System.Text;

namespace Pockit.Core.Palettes;

/// <summary>A palette read from a share code</summary>
/// <param name="Name">The name it was shared with, or <see langword="null"/></param>
public sealed record SharedPalette(GbPalette Palette, string? Name);

/// <summary>Palette share codes as used in Pocket Sync</summary>
public static class PaletteShareCode
{
    private const int HexLength = GbPalette.FileLength * 2;

    private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, throwOnInvalidBytes: true);

    /// <param name="relativePath">The path below the palettes folder</param>
    public static string Create(GbPalette palette, string relativePath)
    {
        var path = "/" + relativePath.Replace('\\', '/').TrimStart('/');

        // Pocket Sync decodes with atob, which uses Latin-1
        var name = path.All(c => c <= 0xFF) ? Encoding.Latin1.GetBytes(path) : Encoding.UTF8.GetBytes(path);
        return Convert.ToHexStringLower(palette.ToBytes()) + Convert.ToBase64String(name);
    }

    /// <returns>The palette, or <see langword="null"/> when invalid</returns>
    public static SharedPalette? TryParse(string? text)
    {
        var code = string.Concat((text ?? string.Empty).Where(c => !char.IsWhiteSpace(c)));
        if (code.Length < HexLength)
        {
            return null;
        }

        GbPalette palette;
        try
        {
            palette = GbPalette.Read(Convert.FromHexString(code[..HexLength]));
        }
        catch (Exception e) when (e is FormatException or InvalidDataException)
        {
            return null;
        }

        return new SharedPalette(palette, ReadName(code[HexLength..]));
    }

    private static string? ReadName(string base64)
    {
        if (base64.Length == 0)
        {
            return null;
        }

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(base64);
        }
        catch (FormatException)
        {
            return null;
        }

        string path;
        try
        {
            path = StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            path = Encoding.Latin1.GetString(bytes);
        }

        var name = path.Replace('\\', '/').Split('/').LastOrDefault()?.Trim() ?? string.Empty;
        if (name.EndsWith(PaletteLibrary.Extension, StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^PaletteLibrary.Extension.Length];
        }

        return PaletteLibrary.IsValidName(name) ? name.Trim() : null;
    }
}
