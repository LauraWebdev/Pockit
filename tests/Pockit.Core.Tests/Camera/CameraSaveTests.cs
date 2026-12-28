using Pockit.Core.Camera;

namespace Pockit.Core.Tests.Camera;

public sealed class CameraSaveTests
{
    private const string Memories = "Memories/Save States/";

    [Fact]
    public void Read_DecodesTheTiles()
    {
        var save = CameraFiles.Save(album: [0]);
        save[0x2000] = 0b1111_0000;
        save[0x2001] = 0b1100_1100;
        save[0x2000 + 17 * 16 + 4] = 0b0000_0001;

        var photo = Assert.Single(CameraSave.Read(save)).Shades;

        Assert.Equal(CameraPhoto.Width * CameraPhoto.Height, photo.Length);
        Assert.Equal([3, 3, 1, 1, 2, 2, 0, 0], photo[..8]);
        Assert.Equal(1, photo[10 * CameraPhoto.Width + 15]);
    }

    [Fact]
    public void Read_FollowsTheAlbum()
    {
        var save = CameraFiles.Save(album: [1, 0xFF, 0]);
        CameraFiles.Mark(save, slot: 0, shade: 1);
        CameraFiles.Mark(save, slot: 2, shade: 3);

        Assert.Equal([3, 1], CameraSave.Read(save).Select(p => (int)p.Shades[0]));
    }

    [Fact]
    public void Read_AddsTheDeletedPhotosAndTheGameFace()
    {
        var save = CameraFiles.Save(album: [0xFF, 0]);
        CameraFiles.Mark(save, slot: 0, shade: 1);
        CameraFiles.Mark(save, slot: 1, shade: 2);
        save[0x11FC] = 0x80;

        Assert.Equal([(2, CameraPhotoKind.Album), (1, CameraPhotoKind.Deleted), (1, CameraPhotoKind.GameFace)],
            CameraSave.Read(save).Select(p => ((int)p.Shades[0], p.Kind)));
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

    [Fact]
    public async Task LoadAll_FindsCameraSavesByNameOrAlbum()
    {
        using var card = new TempCard();
        card.Write("Saves/gb/common/Game Boy Camera Gold (USA).sav", Photos(1));
        card.Write("Saves/gb/common/Pocket Camera (Japan) (Rev 1).sav", Photos(2));
        card.Write("Saves/gb/common/My photos.sav", Photos(3));
        card.Write("Saves/gb/common/Tetris.sav", new byte[CameraSave.Length]);
        card.Write("Saves/gb/common/Game Boy Camera (small).sav", new byte[32768]);

        var rolls = await new CameraLibrary(card.Paths).LoadAllAsync();

        Assert.Equal(["Game Boy Camera Gold (USA)", "My photos", "Pocket Camera (Japan) (Rev 1)"], rolls.Select(r => r.Game));
        var photo = rolls[0].Photos[0];
        Assert.Equal("Saves/gb/common", photo.File.Folder);
        Assert.Equal("gb", photo.File.PlatformId);
        Assert.Equal("game_boy_camera_gold_(usa)_01.png", CameraLibrary.ExportFileName(rolls[0], photo));
    }

    [Fact]
    public async Task LoadAll_ShowsAPhotoOfSeveralMemoriesOnce()
    {
        using var card = new TempCard();
        var older = card.Write(Memories + "20261220_090000_GB_C54AC95A_Game Boy Camera.sav", Photos(1, 2));
        var withDeleted = Photos(2, 3);
        withDeleted[0x2000 + 5 * 0x1000 + 2] = 0xFF;
        var newer = card.Write(Memories + "20261228_011137_GB_C54AC95A_Game Boy Camera.sav", withDeleted);
        File.SetLastWriteTimeUtc(older, new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(newer, new DateTime(2026, 12, 28, 1, 11, 37, DateTimeKind.Utc));
        card.Write(Memories + "groucho.GB/20261224_184248_USR_00000000_Camera.sav", Photos(1));

        var roll = Assert.Single(await new CameraLibrary(card.Paths).LoadAllAsync());

        Assert.Equal("Game Boy Camera", roll.Game);
        Assert.Equal([2, 3, 1, 0], roll.Photos.Select(p => (int)p.Shades[0]));
        Assert.Equal([1, 2, 3, 4], roll.Photos.Select(p => p.Number));
        Assert.Equal([newer, newer, older, newer], roll.Photos.Select(p => p.File.Path));
        Assert.Equal(CameraPhotoKind.Deleted, roll.Photos[3].Kind);
        Assert.Equal("Game Boy", roll.Photos[0].File.Cartridge);
        Assert.Equal("Memories/Save States", roll.Photos[0].File.Folder);
    }

    /// <summary>A save with a photo per shade</summary>
    private static byte[] Photos(params int[] shades)
    {
        var save = CameraFiles.Save(album: Enumerable.Range(0, shades.Length).Select(i => (byte)i).ToArray());
        for (var slot = 0; slot < shades.Length; slot++)
        {
            CameraFiles.Mark(save, slot, shades[slot]);
        }

        return save;
    }
}
