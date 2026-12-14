using System.Text.Json.Nodes;
using Pockit.Core.Platforms;
using Pockit.Core.Storage;

namespace Pockit.Core.Tests.Platforms;

public sealed class PlatformInfoTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly PocketPaths _paths;

    public PlatformInfoTests()
    {
        _paths = new PocketPaths(_temp.Path);
        Write("Platforms/snes.json", """{"platform":{"category":"Console","name":"Super Nintendo","manufacturer":"Nintendo","year":1990,"extra":"kept"}}""");
        Write("Platforms/_archive/ws.json", """{"platform":{"category":"Handheld","name":"WonderSwan","manufacturer":"Bandai","year":1999}}""");
    }

    public void Dispose() => _temp.Dispose();

    private void Write(string path, string content)
    {
        var full = _paths.Resolve(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }

    [Fact]
    public async Task LoadAll_ReadsActiveAndArchivedPlatforms()
    {
        Write("Platforms/broken.json", "{ not json");
        Write("Platforms/._snes.json", "junk");

        var platforms = await PlatformInfo.LoadAllAsync(_paths);

        Assert.Equal(["broken", "snes", "ws"], platforms.Select(p => p.Id));
        Assert.Equal("broken", platforms[0].DisplayName);
        Assert.Equal(new PlatformInfo("snes", "Super Nintendo", "Console", "Nintendo", 1990), platforms[1]);
        Assert.True(platforms[2].IsArchived);
    }

    [Fact]
    public async Task LoadAll_WithoutPlatformsFolder_IsEmpty()
    {
        Directory.Delete(_paths.Platforms, recursive: true);

        Assert.Empty(await PlatformInfo.LoadAllAsync(_paths));
    }

    [Fact]
    public async Task Save_ChangesTheDetailsAndKeepsOtherValues()
    {
        var platform = (await PlatformInfo.LoadAsync(_paths, "snes"))!;

        await (platform with { Name = " Super Famicom ", Manufacturer = "", Year = null }).SaveAsync(_paths);

        var json = JsonNode.Parse(File.ReadAllText(_paths.Platform("snes")))!["platform"]!;
        Assert.Equal("Super Famicom", (string?)json["name"]);
        Assert.Equal("Console", (string?)json["category"]);
        Assert.Equal("kept", (string?)json["extra"]);
        Assert.Null(json["manufacturer"]);
        Assert.Null(json["year"]);
    }

    [Fact]
    public async Task Save_KeepsSpecialCharactersReadable()
    {
        var platform = (await PlatformInfo.LoadAsync(_paths, "snes"))!;

        await (platform with { Name = "Genesis & Mega Drive", Manufacturer = "Séga + Co's" }).SaveAsync(_paths);

        var text = File.ReadAllText(_paths.Platform("snes"));
        Assert.Contains("\"Genesis & Mega Drive\"", text);
        Assert.Contains("\"Séga + Co's\"", text);
        Assert.DoesNotContain("\\u", text);
    }

    [Fact]
    public async Task Save_WritesArchivedPlatformsIntoTheArchive()
    {
        var platform = (await PlatformInfo.LoadAsync(_paths, "ws"))!;

        await (platform with { Year = 2000 }).SaveAsync(_paths);

        Assert.Equal(2000, (await PlatformInfo.LoadAsync(_paths, "ws"))!.Year);
        Assert.False(File.Exists(_paths.Platform("ws")));
    }

    [Fact]
    public async Task MoveTo_ArchivesAndRestores()
    {
        var platform = (await PlatformInfo.LoadAsync(_paths, "snes"))!;

        var archived = platform.MoveTo(_paths, archived: true);

        Assert.True(archived.IsArchived);
        Assert.True(File.Exists(_paths.ArchivedPlatform("snes")));
        Assert.False(File.Exists(_paths.Platform("snes")));

        archived.MoveTo(_paths, archived: false);

        Assert.False((await PlatformInfo.LoadAsync(_paths, "snes"))!.IsArchived);
    }

    [Fact]
    public async Task Delete_RemovesTheJson()
    {
        var platform = (await PlatformInfo.LoadAsync(_paths, "ws"))!;

        platform.Delete(_paths);

        Assert.Null(await PlatformInfo.LoadAsync(_paths, "ws"));
    }
}
