using Pockit.Core.SaveStates;
using Pockit.Core.Storage;

namespace Pockit.Core.Tests.SaveStates;

public sealed class SaveStateLibraryTests : IDisposable
{
    private const string CartridgeName = "20261207_115242_GBC_E14E0520_Pokemon; Kristall-Edition";
    private const string CoreName = "20261215_161550_USR_00000000_Donkey Kong Country (Europe) (En,Fr,De,";

    private readonly TempCard _card = new("card");
    private readonly SaveStateLibrary _library;

    public SaveStateLibraryTests()
    {
        _library = new SaveStateLibrary(_card.Paths);
    }

    public void Dispose() => _card.Dispose();

    private string Folder => _library.FolderPath;

    private string Write(string path, byte[] data) => _card.WriteInTemp(path, data);

    private string WriteState(string name, byte[] data) => Write("card/Memories/Save States/" + name, data);

    private static byte[] Gba() =>
        SaveStateFiles.Core("BitBird", "GBA", "1.4.0", "Donkey Kong Country (Europe) (En,Fr,De,Es,It).gba", "gba", "Game Boy Advance");

    [Fact]
    public async Task LoadAll_ReadsTheStatesOfCores()
    {
        var saved = new DateTime(2026, 12, 15, 16, 15, 50, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(WriteState($"BitBird.GBA/{CoreName}.sta", Gba()), saved);
        WriteState("BitBird.GBA/._hidden.sta", Gba());
        WriteState("BitBird.GBA/notes.txt", [1]);
        Write("card/Cores/BitBird.GBA/video.json", """
            {"video":{"magic":"APF_VER_1","scaler_modes":[{"width":240,"height":160,"aspect_w":3,"aspect_h":2,"rotation":0,"mirror":0},
            {"width":240,"height":160,"aspect_w":16,"aspect_h":9,"rotation":0,"mirror":0}]}}
            """u8.ToArray());

        var state = Assert.Single(await _library.LoadAllAsync());

        Assert.Equal("Donkey Kong Country (Europe) (En,Fr,De,Es,It)", state.Game);
        Assert.Equal("BitBird.GBA", state.CoreId);
        Assert.Equal("1.4.0", state.CoreVersion);
        Assert.Equal("Game Boy Advance", state.Platform);
        Assert.Equal((3, 2), (state.AspectWidth, state.AspectHeight));
        Assert.Equal(saved, state.SavedAt.UtcDateTime);
        Assert.False(state.IsCartridge);
        Assert.True(state.HasPicture);
    }

    [Fact]
    public async Task LoadAll_ReadsTheStatesOfCartridges()
    {
        WriteState(CartridgeName + ".sta", SaveStateFiles.Cartridge("Pokemon: Kristall-Edition"));
        WriteState(CartridgeName + ".sav", [1, 2, 3]);
        WriteState("20261207_121548_GBA_BE6D75EF_Metroid Fusion.sta", SaveStateFiles.Cartridge("Metroid Fusion"));

        var states = (await _library.LoadAllAsync()).OrderBy(s => s.Game, StringComparer.Ordinal).ToList();

        Assert.Equal(["Metroid Fusion", "Pokemon: Kristall-Edition"], states.Select(s => s.Game));
        Assert.All(states, s => Assert.True(s.IsCartridge));
        Assert.Equal(("Game Boy Advance", 3, 2), (states[0].Platform, states[0].AspectWidth, states[0].AspectHeight));
        Assert.Equal(("Game Boy Color", 10, 9), (states[1].Platform, states[1].AspectWidth, states[1].AspectHeight));
        Assert.Equal([states[1].Path, states[1].SavePath], SaveStateLibrary.FilesOf(states[1]));
        Assert.Equal([states[0].Path], SaveStateLibrary.FilesOf(states[0]));
    }

    [Fact]
    public async Task LoadAll_ShowsFilesThatAreNotSaveStatesByName()
    {
        WriteState(CartridgeName + ".sta", [1, 2, 3]);
        WriteState("agg23.SNES/broken.sta", new byte[600]);

        var states = (await _library.LoadAllAsync()).OrderBy(s => s.Game, StringComparer.Ordinal).ToList();

        Assert.Equal(["Pokemon; Kristall-Edition", "broken"], states.Select(s => s.Game));
        Assert.All(states, s => Assert.False(s.HasPicture));
        Assert.Equal("agg23.SNES", states[1].CoreId);
        Assert.Equal(string.Empty, states[1].Platform);
    }

    [Fact]
    public async Task LoadAll_UsesThePlatformsShapeWithoutTheCore()
    {
        WriteState($"BitBird.GBA/{CoreName}.sta", Gba());
        WriteState("budude2.GBC/20261214_114152_USR_00000000_polishedcrystal-3.2.3.sta",
            SaveStateFiles.Core("budude2", "GBC", "1.4.0", "polishedcrystal-3.2.3.gbc", "gbc", "Game Boy Color"));
        WriteState("agg23.SNES/20261214_114152_USR_00000000_Super Metroid.sta",
            SaveStateFiles.Core("agg23", "SNES", "0.5.0", "Super Metroid.sfc", "snes", string.Empty));

        var states = (await _library.LoadAllAsync()).ToDictionary(s => s.CoreId!, s => (s.AspectWidth, s.AspectHeight, s.Platform, s.Game));

        Assert.Equal((3, 2, "Game Boy Advance", "Donkey Kong Country (Europe) (En,Fr,De,Es,It)"), states["BitBird.GBA"]);
        Assert.Equal((10, 9, "Game Boy Color", "polishedcrystal-3.2.3"), states["budude2.GBC"]);
        Assert.Equal((4, 3, "snes", "Super Metroid"), states["agg23.SNES"]);
    }

    [Fact]
    public async Task LoadAll_IsEmptyWithoutTheFolder()
    {
        Assert.Empty(await _library.LoadAllAsync());
    }

    [Fact]
    public async Task ReadPicture_ReadsTheColumnsFromRightToLeft()
    {
        WriteState($"BitBird.GBA/{CoreName}.sta", Gba());
        WriteState("BitBird.GBA/short.sta", [1, 2, 3]);
        var states = (await _library.LoadAllAsync()).OrderByDescending(s => s.Size).ToList();

        var pixels = await SaveStateLibrary.ReadPictureAsync(states[0]);

        // The first stored column isn't shown, the second is the right edge
        Assert.Equal(SaveStatePicture.Width * SaveStatePicture.Height * 4, pixels!.Length);
        Assert.Equal([1, 1, 1, 0xFF], pixels[((SaveStatePicture.Width - 1) * 4)..(SaveStatePicture.Width * 4)]);
        Assert.Equal([120, 120, 120, 0xFF], pixels[..4]);
        var lastRow = (SaveStatePicture.Height - 1) * SaveStatePicture.Width * 4;
        Assert.Equal([120, 120, 120, 0xFF], pixels[lastRow..(lastRow + 4)]);
        Assert.Null(await SaveStateLibrary.ReadPictureAsync(states[1]));
    }

    [Fact]
    public async Task Delete_RemovesTheCartridgesSaveToo()
    {
        var state = WriteState(CartridgeName + ".sta", SaveStateFiles.Cartridge("Pokemon: Kristall-Edition"));
        var save = WriteState(CartridgeName + ".sav", [1, 2, 3]);
        var core = WriteState($"BitBird.GBA/{CoreName}.sta", Gba());

        foreach (var loaded in await _library.LoadAllAsync())
        {
            _library.Delete(loaded);
        }

        Assert.False(File.Exists(state));
        Assert.False(File.Exists(save));
        Assert.False(File.Exists(core));
    }

    [Fact]
    public void Delete_RefusesFilesInOtherFolders()
    {
        var path = Write("card/Saves/gb/common/Tetris.sta", Gba());
        var state = new SaveState(path, DateTimeOffset.UtcNow, 1, "Tetris", null, null, string.Empty, 10, 9, true);

        Assert.Throws<ArgumentException>(() => _library.Delete(state));
        Assert.Throws<ArgumentException>(() => _library.Delete(state with { CoreId = "agg23.SNES" }));
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task Export_CopiesTheStateAndTheCartridgesSave()
    {
        WriteState(CartridgeName + ".sta", SaveStateFiles.Cartridge("Pokemon: Kristall-Edition"));
        WriteState(CartridgeName + ".sav", [1, 2, 3]);
        var folder = Directory.CreateDirectory(Path.Combine(_card.Path, "export")).FullName;

        SaveStateLibrary.Export(Assert.Single(await _library.LoadAllAsync()), folder);

        Assert.Equal([CartridgeName + ".sav", CartridgeName + ".sta"], Directory.GetFiles(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Import_PutsTheStateOfACoreInTheCoresFolder()
    {
        var saved = new DateTime(2026, 12, 15, 16, 15, 50, DateTimeKind.Utc);
        var source = Write($"pc/{CoreName}.sta", Gba());
        File.SetLastWriteTimeUtc(source, saved);

        Assert.Equal(SaveStateImport.Imported, await _library.ImportAsync(source));

        var state = Assert.Single(await _library.LoadAllAsync());
        Assert.Equal(Path.Combine(Folder, "BitBird.GBA", CoreName + ".sta"), state.Path);
        Assert.Equal(saved, state.SavedAt.UtcDateTime);
        Assert.Equal(SaveStateImport.AlreadyOnCard, await _library.ImportAsync(source));
    }

    [Fact]
    public async Task Import_PutsTheStateOfACartridgeNextToItsSave()
    {
        var source = Write($"pc/{CartridgeName}.sta", SaveStateFiles.Cartridge("Pokemon: Kristall-Edition"));
        Write($"pc/{CartridgeName}.sav", [1, 2, 3]);

        Assert.Equal(SaveStateImport.Imported, await _library.ImportAsync(source));

        Assert.Equal([CartridgeName + ".sav", CartridgeName + ".sta"], Directory.GetFiles(Folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Import_KeepsTheSaveOnTheCardWhenTheCopyFails()
    {
        WriteState(CartridgeName + ".sav", [9, 9]);
        var source = Write($"pc/{CartridgeName}.sta", SaveStateFiles.Cartridge("Pokemon: Kristall-Edition"));
        var save = Write($"pc/{CartridgeName}.sav", [1, 2, 3]);

        await using (new FileStream(save, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            await Assert.ThrowsAsync<IOException>(() => _library.ImportAsync(source));
        }

        Assert.Equal([CartridgeName + ".sav"], Directory.GetFiles(Folder).Select(Path.GetFileName));
        Assert.Equal([9, 9], await File.ReadAllBytesAsync(Path.Combine(Folder, CartridgeName + ".sav")));
    }

    [Fact]
    public async Task Import_RefusesOtherFilesAndFullFolders()
    {
        Assert.Equal(SaveStateImport.NotASaveState, await _library.ImportAsync(Write("pc/picture.sta", new byte[600])));
        Assert.Equal(SaveStateImport.NotASaveState, await _library.ImportAsync(Write("pc/state.bin", Gba())));
        Assert.Equal(SaveStateImport.NotASaveState, await _library.ImportAsync(
            Write("pc/nocore.sta", SaveStateFiles.Core(string.Empty, string.Empty, "1.0", "Game.gba", "gba", "Game Boy Advance"))));

        for (var i = 0; i < SaveState.SlotLimit; i++)
        {
            WriteState($"BitBird.GBA/{i}.sta", [1]);
        }

        Assert.Equal(SaveStateImport.NoSlotLeft, await _library.ImportAsync(Write($"pc/{CoreName}.sta", Gba())));
        Assert.Equal(SaveState.SlotLimit, Directory.GetFiles(Path.Combine(Folder, "BitBird.GBA")).Length);
    }
}
