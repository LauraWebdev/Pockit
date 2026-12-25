using Pockit.Core.Camera;
using Pockit.Core.Saves;

namespace Pockit.Core.Tests.Camera;

public sealed class CameraSaveTests
{
    [Fact]
    public void Read_DecodesTheTiles()
    {
        var save = CameraFiles.Save(album: [0]);
        save[0x2000] = 0b1111_0000;
        save[0x2001] = 0b1100_1100;
        save[0x2000 + 17 * 16 + 4] = 0b0000_0001;

        var photo = Assert.Single(CameraSave.Read(save));

        Assert.Equal(CameraPhoto.Width * CameraPhoto.Height, photo.Shades.Length);
        Assert.Equal([3, 3, 1, 1, 2, 2, 0, 0], photo.Shades[..8]);
        Assert.Equal(1, photo.Shades[10 * CameraPhoto.Width + 15]);
    }

    [Fact]
    public void Read_FollowsTheAlbum()
    {
        var save = CameraFiles.Save(album: [1, 0xFF, 0]);
        CameraFiles.Mark(save, slot: 0, shade: 1);
        CameraFiles.Mark(save, slot: 1, shade: 2);
        CameraFiles.Mark(save, slot: 2, shade: 3);

        var photos = CameraSave.Read(save);

        Assert.Equal([1, 2], photos.Select(p => p.Number));
        Assert.Equal([3, 1], photos.Select(p => (int)p.Shades[0]));
    }

    [Fact]
    public void Read_ShowsEverySlotWithoutAnAlbum()
    {
        var save = CameraFiles.Save();
        CameraFiles.Mark(save, slot: 29, shade: 2);

        var photos = CameraSave.Read(save);

        Assert.Equal(CameraSave.Slots, photos.Count);
        Assert.Equal(2, photos[29].Shades[0]);
    }

    [Fact]
    public void Read_FindsPhotosThatAreOneByteOff()
    {
        var save = CameraFiles.Save(album: [0], shift: 1);
        CameraFiles.Mark(save, slot: 0, shade: 3, shift: 1);

        Assert.Equal(3, Assert.Single(CameraSave.Read(save)).Shades[0]);
    }

    [Theory]
    [InlineData("Game Boy Camera (USA, Europe).sav", CameraSave.Length, true)]
    [InlineData("Pocket Camera (Japan) (Rev 1).sav", CameraSave.Length, true)]
    [InlineData("Game Boy Camera Gold.sav", 32768, false)]
    [InlineData("Tetris.sav", CameraSave.Length, false)]
    public void IsCamera_GoesByNameAndSize(string name, int size, bool expected)
    {
        var save = new SaveFile(@"E:\Saves\gb\common\" + name, "gb/common/" + name, DateTimeOffset.UnixEpoch, size);

        Assert.Equal(expected, CameraSave.IsCamera(save));
    }

    [Fact]
    public async Task LoadAll_ReadsOnlyCameraSaves()
    {
        using var card = new TempCard();
        card.Write("Saves/gb/common/Game Boy Camera (USA, Europe).sav", CameraFiles.Save(album: [0, 1]));
        card.Write("Saves/gb/common/Tetris.sav", new byte[CameraSave.Length]);

        var roll = Assert.Single(await new CameraLibrary(card.Paths).LoadAllAsync());

        Assert.Equal("Game Boy Camera (USA, Europe)", roll.Save.Game);
        Assert.Equal(2, roll.Photos.Count);
        Assert.Equal("game_boy_camera_(usa,_europe)_02.png", CameraLibrary.ExportFileName(roll.Save, roll.Photos[1]));
    }
}
