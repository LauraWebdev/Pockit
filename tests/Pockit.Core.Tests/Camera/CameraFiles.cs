using Pockit.Core.Camera;

namespace Pockit.Core.Tests.Camera;

/// <summary>Game Boy Camera test files</summary>
public static class CameraFiles
{
    /// <param name="album">The place of each slot</param>
    /// <param name="shift">Bytes the save is offset</param>
    public static byte[] Save(byte[]? album = null, int shift = 0)
    {
        var data = new byte[CameraSave.Length];
        if (album is not null)
        {
            data.AsSpan(0x11B2 + shift, CameraSave.Slots).Fill(0xFF);
            album.CopyTo(data, 0x11B2 + shift);
            "Magic"u8.CopyTo(data.AsSpan(0x11D0 + shift));
        }

        "Magic"u8.CopyTo(data.AsSpan(0x2FCA + shift));
        return data;
    }

    /// <summary>Fills the a photo so its first pixel has <paramref name="shade"/></summary>
    public static void Mark(byte[] save, int slot, int shade, int shift = 0)
    {
        var photo = 0x2000 + shift + slot * 0x1000;
        save[photo] = (byte)((shade & 1) << 7);
        save[photo + 1] = (byte)((shade >> 1) << 7);
    }
}
