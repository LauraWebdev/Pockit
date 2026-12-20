using Pockit.Core.Palettes;
using Pockit.Core.Storage;

namespace Pockit.Core.Tests.Palettes;

public sealed class PaletteLibraryTests : IDisposable
{
    private readonly TempCard _card = new();
    private readonly PaletteLibrary _library;

    public PaletteLibraryTests()
    {
        _library = new PaletteLibrary(_card.Paths);
    }

    public void Dispose() => _card.Dispose();

    private string Folder => Path.Combine(_card.Path, "Assets", "gb", "common", "Palettes");

    private void Write(string relativePath, byte[] data) => _card.Write("Assets/gb/common/Palettes/" + relativePath, data);

    [Fact]
    public async Task LoadAll_ReadsSubfoldersAndMarksBrokenFiles()
    {
        Write("Grays.pal", GbPalette.Grays.ToBytes());
        Write("Classic/DMG.pal", GbPalette.Classic.ToBytes());
        Write("Classic/More/Deep.PAL", GbPalette.Classic.ToBytes());
        Write("Broken.pal", [1, 2, 3]);
        Write("._Grays.pal", GbPalette.Grays.ToBytes());
        Write("Grays.gbp", GbPalette.Grays.ToGbpBytes());
        Write("notes.txt", [1]);

        var files = (await _library.LoadAllAsync()).OrderBy(f => f.RelativePath, StringComparer.Ordinal).ToList();

        Assert.Equal(["Broken.pal", "Classic/DMG.pal", "Classic/More/Deep.PAL", "Grays.pal"], files.Select(f => f.RelativePath));
        Assert.Null(files[0].Palette);
        Assert.Equal(GbPalette.Classic, files[1].Palette);
        Assert.Equal("Classic", files[1].Folder);
        Assert.Equal("DMG", files[1].Name);
        Assert.Equal("Classic/More", files[2].Folder);
        Assert.Equal(string.Empty, files[3].Folder);
    }

    [Fact]
    public async Task LoadAll_IsEmptyWithoutAFolder()
    {
        Assert.Empty(await _library.LoadAllAsync());
        Assert.Empty(_library.LoadFolders());
    }

    [Fact]
    public void FolderPath_KeepsTheSpellingOnTheCard()
    {
        var lower = Path.Combine(_card.Path, "Assets", "gb", "common", "palettes");
        Directory.CreateDirectory(lower);

        Assert.Equal("palettes", Path.GetFileName(_library.FolderPath));
        Assert.Equal("Assets/gb/common/palettes", _library.RelativeFolderPath);
    }

    [Fact]
    public void FolderPath_DefaultsToPalettes()
    {
        Assert.Equal(Folder, _library.FolderPath);
    }

    [Fact]
    public async Task Save_WritesThePaletteAndOptionallyTheGbp()
    {
        await _library.SaveAsync("New/Mine.pal", GbPalette.Classic, writeGbp: false);
        var file = await _library.SaveAsync("Other.pal", GbPalette.Grays, writeGbp: true);

        Assert.Equal(GbPalette.Classic.ToBytes(), await File.ReadAllBytesAsync(Path.Combine(Folder, "New", "Mine.pal")));
        Assert.False(File.Exists(Path.Combine(Folder, "New", "Mine.gbp")));
        Assert.Equal(GbPalette.Grays.ToGbpBytes(), await File.ReadAllBytesAsync(Path.Combine(Folder, "Other.gbp")));
        Assert.Equal(GbPalette.Grays, file.Palette);
    }

    [Fact]
    public async Task Save_KeepsTheOldPaletteWhenTheWriteFails()
    {
        await _library.SaveAsync("Mine.pal", GbPalette.Classic, writeGbp: false);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _library.SaveAsync("Mine.pal", GbPalette.Grays, writeGbp: false, new CancellationToken(true)));

        Assert.Equal(GbPalette.Classic.ToBytes(), await File.ReadAllBytesAsync(Path.Combine(Folder, "Mine.pal")));
        Assert.Equal(["Mine.pal"], Directory.GetFiles(Folder).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Move_TakesTheGbpAlongAndRemovesTheEmptyFolder()
    {
        await _library.SaveAsync("Old/Mine.pal", GbPalette.Classic, writeGbp: true);
        var file = (await _library.LoadAllAsync()).Single();

        var moved = _library.Move(file, "New/Renamed.pal");

        Assert.Equal("New/Renamed.pal", moved.RelativePath);
        Assert.True(File.Exists(Path.Combine(Folder, "New", "Renamed.pal")));
        Assert.True(File.Exists(Path.Combine(Folder, "New", "Renamed.gbp")));
        Assert.False(Directory.Exists(Path.Combine(Folder, "Old")));
        Assert.True(Directory.Exists(Folder));
    }

    [Fact]
    public async Task Move_DoesNotReplaceAnotherPalette()
    {
        await _library.SaveAsync("A.pal", GbPalette.Classic, false);
        await _library.SaveAsync("B.pal", GbPalette.Grays, false);
        var a = (await _library.LoadAllAsync()).Single(f => f.Name == "A");

        Assert.ThrowsAny<IOException>(() => _library.Move(a, "B.pal"));
        Assert.Equal(GbPalette.Grays.ToBytes(), await File.ReadAllBytesAsync(Path.Combine(Folder, "B.pal")));
    }

    [Fact]
    public async Task Delete_RemovesTheGbpToo()
    {
        await _library.SaveAsync("Classic/Mine.pal", GbPalette.Classic, writeGbp: true);
        await _library.SaveAsync("Keep.pal", GbPalette.Classic, writeGbp: false);

        _library.Delete("Classic/Mine.pal");

        Assert.False(Directory.Exists(Path.Combine(Folder, "Classic")));
        Assert.True(File.Exists(Path.Combine(Folder, "Keep.pal")));
    }

    [Fact]
    public async Task FreeName_CountsUp()
    {
        await _library.SaveAsync("Mine copy.pal", GbPalette.Classic, false);
        await _library.SaveAsync("Mine copy 2.pal", GbPalette.Classic, false);

        Assert.Equal("Mine copy 3", _library.FreeName(null, "Mine copy"));
        Assert.Equal("Other", _library.FreeName(null, "Other"));
    }

    [Fact]
    public void LoadFolders_ListsEmptyFoldersToo()
    {
        Directory.CreateDirectory(Path.Combine(Folder, "Empty"));
        Directory.CreateDirectory(Path.Combine(Folder, "A", "B"));

        Assert.Equal(["A", "A/B", "Empty"], _library.LoadFolders().Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("Mine", true)]
    [InlineData(" Spaces are fine ", true)]
    [InlineData("Café 緑", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("..", false)]
    [InlineData("DMG Ver.", true)]
    [InlineData("a/b", false)]
    [InlineData("a\\b", false)]
    [InlineData("a:b", false)]
    [InlineData("what?", false)]
    [InlineData("a|b", false)]
    public void IsValidName(string name, bool valid)
    {
        Assert.Equal(valid, PaletteLibrary.IsValidName(name));
    }

    [Theory]
    [InlineData(null, "Mine", "Mine.pal")]
    [InlineData("", " Mine ", "Mine.pal")]
    [InlineData("Classic", "Mine", "Classic/Mine.pal")]
    [InlineData("/A / B/", "Mine", "A/B/Mine.pal")]
    public void PathOf_JoinsFolderAndName(string? folder, string name, string expected)
    {
        Assert.Equal(expected, PaletteLibrary.PathOf(folder, name));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("Misc. Palette Pack", true)]
    [InlineData("A/B", true)]
    [InlineData("Ends with a dot.", false)]
    [InlineData("A/../B", false)]
    [InlineData("A:B", false)]
    public void IsValidFolder(string? folder, bool valid)
    {
        Assert.Equal(valid, PaletteLibrary.IsValidFolder(folder));
    }

    [Fact]
    public async Task NamesEndingWithADot_AreSavedAndRead()
    {
        await _library.SaveAsync(PaletteLibrary.PathOf("Legacy", "DMG Ver."), GbPalette.Classic, false);

        Assert.Equal("DMG Ver.", (await _library.LoadAllAsync()).Single().Name);
    }

    [Fact]
    public void PathOf_RejectsInvalidParts()
    {
        Assert.Throws<ArgumentException>(() => PaletteLibrary.PathOf("..", "Mine"));
        Assert.Throws<ArgumentException>(() => PaletteLibrary.PathOf(null, "a/b"));
    }

    [Fact]
    public void FullPath_StaysInTheFolder()
    {
        Assert.Throws<ArgumentException>(() => _library.FullPath("../Escape.pal"));
        Assert.Equal(Path.Combine(Folder, "A", "B.pal"), _library.FullPath("A/B.pal"));
    }
}
