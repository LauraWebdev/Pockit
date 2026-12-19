using System.Text;
using Pockit.Core.SaveStates;

namespace Pockit.Core.Tests.SaveStates;

public static class SaveStateFiles
{
    /// <summary>A save state of a core</summary>
    /// <param name="game">The game's file name</param>
    public static byte[] Core(string author, string core, string version, string game, string platformId, string platform)
    {
        // Format explained in SaveState.cs:61
        var data = Empty();
        data[0x10] = 0x0A;  // Mark as non-cartridge save
        Encoding.UTF8.GetBytes(author).CopyTo(data, 0x44);
        Encoding.UTF8.GetBytes(core).CopyTo(data, 0x44 + 32);
        Encoding.UTF8.GetBytes(version).CopyTo(data, 0x44 + 64);
        Encoding.UTF8.GetBytes(game).CopyTo(data, 0x44 + 96);
        Encoding.UTF8.GetBytes(platformId).CopyTo(data, 0x44 + 352);
        Encoding.UTF8.GetBytes(platform).CopyTo(data, 0x44 + 368);
        return data;
    }

    /// <summary>A save state of a game played from a cartridge</summary>
    public static byte[] Cartridge(string title)
    {
        var data = Empty();
        data[0x0C] = 1;     // Mark as cartridge save
        data[0x10] = 3;     // Mark header version to 3
        Encoding.UTF8.GetBytes(title).CopyTo(data, 0x1C);
        return data;
    }

    /// <summary>An empty save state</summary>
    private static byte[] Empty()
    {
        var data = new byte[SaveStateHeader.Length + 64 + SaveStatePicture.Length];
        byte[] magic = [0x01, 0x53, 0x50, 0x41];
        magic.CopyTo(data, 0);

        var picture = data.AsSpan(data.Length - SaveStatePicture.Length);
        var column = SaveStatePicture.Height * 3 + 1;
        for (var i = 0; i <= SaveStatePicture.Width; i++)
        {
            picture.Slice(i * column, column).Fill((byte)i);
        }

        return data;
    }
}
