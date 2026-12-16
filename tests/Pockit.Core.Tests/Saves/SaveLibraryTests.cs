using Pockit.Core.Saves;
using Pockit.Core.Storage;

namespace Pockit.Core.Tests.Saves;

public sealed class SaveLibraryTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly SaveLibrary _library;

    public SaveLibraryTests()
    {
        _library = new SaveLibrary(new PocketPaths(Path.Combine(_temp.Path, "card")));
    }

    public void Dispose() => _temp.Dispose();

    private string Write(string relativePath, string content = "save")
    {
        var path = Path.Combine(_temp.Path, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public void LoadAll_FindsSavesInEveryFolder()
    {
        var changed = new DateTime(2026, 12, 15, 16, 9, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(Write("card/Saves/gba/common/Metroid Fusion.sav", "12345"), changed);
        Write("card/Saves/gba/common/Metroid Fusion.gbkstat");
        Write("card/Saves/gbc/common/Hacks/Pokemon - PureRed.sav");
        Write("card/Saves/gbc/common/Settings/budude2.GBC/Input/_core/input_persist.json");
        Write("card/Saves/gbc/common/._Pokemon - PureRed.sav");
        Write("card/Saves/gbc/common/Tetris.sav2");

        var saves = _library.LoadAll().OrderBy(s => s.RelativePath, StringComparer.Ordinal).ToList();

        Assert.Equal(["gba/common/Metroid Fusion.sav", "gbc/common/Hacks/Pokemon - PureRed.sav"], saves.Select(s => s.RelativePath));
        Assert.Equal("Metroid Fusion", saves[0].Game);
        Assert.Equal("gba", saves[0].PlatformId);
        Assert.Equal(5, saves[0].Size);
        Assert.Equal(changed, saves[0].ChangedAt.UtcDateTime);
        Assert.Equal("gbc", saves[1].PlatformId);
    }

    [Fact]
    public void LoadAll_IsEmptyWithoutTheFolder()
    {
        Assert.Empty(_library.LoadAll());
    }

    [Fact]
    public void Delete_RemovesTheSave()
    {
        var path = Write("card/Saves/gb/common/Tetris.sav");

        _library.Delete(Assert.Single(_library.LoadAll()));

        Assert.False(File.Exists(path));
    }

    [Fact]
    public void Delete_RefusesFilesOutsideOfSaves()
    {
        var path = Write("card/Assets/gb/common/Tetris.sav");
        var save = new SaveFile(path, "../Assets/gb/common/Tetris.sav", DateTimeOffset.UtcNow, 4);

        Assert.Throws<ArgumentException>(() => _library.Delete(save));
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void Export_CopiesTheSave()
    {
        Write("card/Saves/gb/common/Tetris.sav", "lines");
        var folder = Directory.CreateDirectory(Path.Combine(_temp.Path, "export")).FullName;

        var exported = _library.Export(Assert.Single(_library.LoadAll()), folder);

        Assert.Equal(Path.Combine(folder, "Tetris.sav"), exported);
        Assert.Equal("lines", File.ReadAllText(exported));
    }

    [Fact]
    public async Task Replace_PutsTheFileOnTheCard()
    {
        var path = Write("card/Saves/gb/common/Tetris.sav", "old");
        var source = Write("pc/Tetris (from a friend).sav", "new save");

        var replaced = await _library.ReplaceAsync(Assert.Single(_library.LoadAll()), source);

        Assert.Equal("new save", File.ReadAllText(path));
        Assert.Equal(8, replaced.Size);
        Assert.Equal("gb/common/Tetris.sav", replaced.RelativePath);
        Assert.Equal(["Tetris.sav"], Directory.GetFiles(Path.GetDirectoryName(path)!).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Replace_KeepsTheSaveWhenTheFileIsGone()
    {
        var path = Write("card/Saves/gb/common/Tetris.sav", "old");
        var save = Assert.Single(_library.LoadAll());

        await Assert.ThrowsAsync<FileNotFoundException>(() => _library.ReplaceAsync(save, Path.Combine(_temp.Path, "missing.sav")));

        Assert.Equal("old", File.ReadAllText(path));
    }

    [Fact]
    public void Find_ReadsTheSaveAgain()
    {
        var path = Write("card/Saves/gb/common/Tetris.sav", "old");
        var save = Assert.Single(_library.LoadAll());

        File.WriteAllText(path, "longer");
        Assert.Equal(6, _library.Find(save)!.Size);

        File.Delete(path);
        Assert.Null(_library.Find(save));
    }
}
