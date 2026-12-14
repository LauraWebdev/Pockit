using System.Buffers.Binary;
using System.Text.RegularExpressions;
using Pockit.Core.Text;

namespace Pockit.Core.Screenshots;

/// <summary>Metadata appended to a screenshot</summary>
/// <param name="Game">The game file name</param>
public sealed partial record ScreenshotMetadata(string Author, string Core, string Game, string Platform)
{
    /// <summary>The bytes after the PNG data</summary>
    public const int Length = 528;

    public static ScreenshotMetadata Empty { get; } = new(string.Empty, string.Empty, string.Empty, string.Empty);

    public string? CoreId => Author.Length > 0 && Core.Length > 0 ? Author + "." + Core : null;

    public string GameName => FileExtension().Replace(Game, string.Empty);

    public static ScreenshotMetadata Read(ReadOnlySpan<byte> block)
    {
        if (block.Length != Length)
        {
            return Empty;
        }

        // 32 byte text fields, the platform is in the last 160 bytes
        return new ScreenshotMetadata(
            PocketText.DecodeField(block[..32]),
            PocketText.DecodeField(block[32..64]),
            PocketText.DecodeField(block[96..320]),
            PocketText.DecodeField(block[^160..]));
    }

    [GeneratedRegex(@"\.[A-Za-z0-9]{1,4}$")]
    private static partial Regex FileExtension();
}

/// <summary>A screenshot in <c>Memories/Screenshots</c></summary>
/// <param name="TakenAt">When the file was last written</param>
/// <param name="Width">The pixels saved, 0 when the file isn't a PNG</param>
/// <param name="DisplayWidth">The size on the screen, see <see cref="ScreenshotLibrary.DisplaySize"/></param>
public sealed record Screenshot(
    string Path,
    DateTimeOffset TakenAt,
    long Size,
    int Width,
    int Height,
    int DisplayWidth,
    int DisplayHeight,
    ScreenshotMetadata Metadata)
{
    private static readonly byte[] PngSignature = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    public string FileName => System.IO.Path.GetFileName(Path);

    public bool IsPicture => Width > 0 && Height > 0;

    /// <summary>Reads the size from the PNG header</summary>
    public static (int Width, int Height) ReadSize(ReadOnlySpan<byte> header)
    {
        if (header.Length < 24 || !header[..8].SequenceEqual(PngSignature) || !header[12..16].SequenceEqual("IHDR"u8))
        {
            return (0, 0);
        }

        var width = BinaryPrimitives.ReadInt32BigEndian(header[16..20]);
        var height = BinaryPrimitives.ReadInt32BigEndian(header[20..24]);
        return width > 0 && height > 0 ? (width, height) : (0, 0);
    }
}
