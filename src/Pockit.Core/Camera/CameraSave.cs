using Pockit.Core.Saves;

namespace Pockit.Core.Camera;

/// <param name="Number">The album position, from 1</param>
/// <param name="Shades">A shade per pixel</param>
public sealed record CameraPhoto(int Number, byte[] Shades)
{
    public const int Width = 128;
    public const int Height = 112;
}

/// <summary>Reads the photos from a Game Boy Camera</summary>
public static class CameraSave
{
    public const int Slots = 30;

    public const int Length = 0x20000;

    private const int FirstPhoto = 0x2000;
    private const int SlotLength = 0x1000;
    private const int TileSize = 8;

    private const int Album = 0x11B2;
    private const byte FreeSlot = 0xFF;

    private static readonly string[] Games = ["Game Boy Camera", "Gameboy Camera", "Pocket Camera"];

    public static bool IsCamera(SaveFile save) =>
        save.Size >= Length && Games.Any(game => save.Game.Contains(game, StringComparison.OrdinalIgnoreCase));

    /// <summary>Reads the photos in the album</summary>
    /// <exception cref="InvalidDataException">The data is too short</exception>
    public static IReadOnlyList<CameraPhoto> Read(ReadOnlySpan<byte> data)
    {
        if (data.Length < Length)
        {
            throw new InvalidDataException($"A camera save has {Length} bytes, got {data.Length}.");
        }

        // Some saves are one byte off but the marker of the first photo tells
        var shift = data.Slice(FirstPhoto + 0xFCB, 5).SequenceEqual("Magic"u8) ? 1 : 0;
        var album = data.Slice(Album + shift, Slots);
        var photos = new List<(int Place, int Slot)>();
        for (var slot = 0; slot < Slots; slot++)
        {
            if (album[slot] != FreeSlot)
            {
                photos.Add((album[slot], slot));
            }
        }

        if (!data.Slice(Album + shift + Slots, 5).SequenceEqual("Magic"u8) || photos.Any(p => p.Place >= Slots) || photos.DistinctBy(p => p.Place).Count() != photos.Count)
        {
            photos = Enumerable.Range(0, Slots).Select(slot => (slot, slot)).ToList();
        }

        var result = new List<CameraPhoto>(photos.Count);
        foreach (var (_, slot) in photos.OrderBy(p => p.Place))
        {
            result.Add(new CameraPhoto(result.Count + 1, ReadShades(data.Slice(FirstPhoto + shift + slot * SlotLength, CameraPhoto.Width * CameraPhoto.Height / 4))));
        }

        return result;
    }

    private static byte[] ReadShades(ReadOnlySpan<byte> tiles)
    {
        var shades = new byte[CameraPhoto.Width * CameraPhoto.Height];
        var tilesPerRow = CameraPhoto.Width / TileSize;
        for (var tile = 0; tile < tiles.Length / (TileSize * 2); tile++)
        {
            var left = tile % tilesPerRow * TileSize;
            var top = tile / tilesPerRow * TileSize;
            for (var row = 0; row < TileSize; row++)
            {
                var low = tiles[tile * TileSize * 2 + row * 2];
                var high = tiles[tile * TileSize * 2 + row * 2 + 1];
                for (var x = 0; x < TileSize; x++)
                {
                    var bit = 7 - x;
                    shades[(top + row) * CameraPhoto.Width + left + x] = (byte)(((low >> bit) & 1) | (((high >> bit) & 1) << 1));
                }
            }
        }

        return shades;
    }
}
