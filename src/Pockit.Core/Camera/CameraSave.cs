namespace Pockit.Core.Camera;

public enum CameraPhotoKind
{
    Album,
    Deleted,
    GameFace,
}

/// <param name="Number">The place in the roll</param>
/// <param name="Shades">A shade per pixel</param>
/// <param name="File">The save it was read from</param>
public sealed record CameraPhoto(int Number, byte[] Shades, CameraFile File, CameraPhotoKind Kind = CameraPhotoKind.Album)
{
    public const int Width = 128;
    public const int Height = 112;
}

/// <summary>Reads the photos from a Game Boy Camera</summary>
public static class CameraSave
{
    public const int Slots = 30;

    public const int Length = 0x20000;

    public const int AlbumEnd = Album + Slots;

    public const int AlbumEndLength = 6;

    private const int FirstPhoto = 0x2000;
    private const int SlotLength = 0x1000;
    private const int PhotoLength = CameraPhoto.Width * CameraPhoto.Height / 4;
    private const int GameFace = 0x11FC;
    private const int TileSize = 8;

    private const int Album = 0x11B2;
    private const byte FreeSlot = 0xFF;

    // Game Boy Camera, Game Boy Camera Gold, Pocket Camera and Hello Kitty Pocket Camera
    private static readonly string[] Games = ["Game Boy Camera", "Gameboy Camera", "Pocket Camera"];

    public static bool IsNamed(string game) => Games.Any(name => game.Contains(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The album end is defined by some magic bytes</summary>
    /// <param name="bytes">The bytes from <see cref="AlbumEnd"/></param>
    public static bool IsAlbumEnd(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= AlbumEndLength && (bytes[..5].SequenceEqual("Magic"u8) || bytes.Slice(1, 5).SequenceEqual("Magic"u8));

    /// <summary>Reads the phots in the album</summary>
    /// <returns>A shade per pixel for each photo</returns>
    /// <exception cref="InvalidDataException">The data is too short</exception>
    public static IReadOnlyList<(byte[] Shades, CameraPhotoKind Kind)> Read(ReadOnlySpan<byte> data)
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

        if (!data.Slice(AlbumEnd + shift, 5).SequenceEqual("Magic"u8) || photos.Any(p => p.Place >= Slots) || photos.DistinctBy(p => p.Place).Count() != photos.Count)
        {
            photos = Enumerable.Range(0, Slots).Select(slot => (slot, slot)).ToList();
        }

        var result = new List<(byte[] Shades, CameraPhotoKind Kind)>(photos.Count);
        foreach (var (_, slot) in photos.OrderBy(p => p.Place))
        {
            result.Add((ReadShades(data.Slice(FirstPhoto + shift + slot * SlotLength, PhotoLength)), CameraPhotoKind.Album));
        }

        // Deleted photos are still in the save but with a "Deletion Bit" set
        // We can still show them like normal
        foreach (var slot in Enumerable.Range(0, Slots).Except(photos.Select(p => p.Slot)))
        {
            AddUsed(result, data.Slice(FirstPhoto + shift + slot * SlotLength, PhotoLength), CameraPhotoKind.Deleted);
        }

        AddUsed(result, data.Slice(GameFace + shift, PhotoLength), CameraPhotoKind.GameFace);
        return result;
    }

    private static void AddUsed(List<(byte[] Shades, CameraPhotoKind Kind)> photos, ReadOnlySpan<byte> tiles, CameraPhotoKind kind)
    {
        if (tiles.IndexOfAnyExcept(tiles[0]) >= 0)
        {
            photos.Add((ReadShades(tiles), kind));
        }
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
