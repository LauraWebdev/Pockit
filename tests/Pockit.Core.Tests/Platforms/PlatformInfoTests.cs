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
}
