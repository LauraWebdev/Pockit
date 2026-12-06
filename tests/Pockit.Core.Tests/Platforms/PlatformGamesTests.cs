using Pockit.Core.Cores;
using Pockit.Core.Platforms;
using Pockit.Core.Storage;

namespace Pockit.Core.Tests.Platforms;

public sealed class PlatformGamesTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly PocketPaths _paths;

    public PlatformGamesTests()
    {
        _paths = new PocketPaths(_temp.Path);

        // agg23.SNES reads common, other.SNES has its own folder and reads .bs too
        WriteCore("agg23.SNES", "snes", """
            [{"name":"BIOS","id":1,"required":true,"parameters":0,"filename":"bios.sfc"},
             {"name":"Slot 1","id":2,"required":false,"parameters":0,"extensions":["sfc","SMC"]}]
            """);
        WriteCore("other.SNES", "snes", """[{"name":"Game","id":1,"required":true,"parameters":2,"extensions":[".sfc",".bs"]}]""");
        WriteCore("other.SGB", "sgb\",\"snes", """[{"name":"Game","id":1,"required":true,"parameters":0,"extensions":["gb"]}]""");

        Write("Assets/snes/common/a.sfc", "12345");
        Write("Assets/snes/common/sub/b.SMC", "123");
        Write("Assets/snes/common/bios.sfc", "1");
        Write("Assets/snes/common/._a.sfc", "1");
        Write("Assets/snes/common/readme.txt", "12");
        Write("Assets/snes/other.SNES/c.bs", "1234");
    }

    public void Dispose() => _temp.Dispose();

    private void Write(string path, string content)
    {
        var full = _paths.Resolve(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }

    private void WriteCore(string id, string platforms, string slots)
    {
        Write($"Cores/{id}/core.json", "{\"core\":{\"metadata\":{\"platform_ids\":[\"" + platforms + "\"],\"shortname\":\"" + id + "\"}}}");
        Write($"Cores/{id}/data.json", "{\"data\":{\"data_slots\":" + slots + "}}");
    }

    [Fact]
    public async Task Scan_CombinesFileTypesAndCountsGamesWithoutBios()
    {
        var cores = await InstalledCore.LoadAllAsync(_paths);

        var games = await PlatformGames.ScanAsync(_paths, "snes", cores);

        Assert.Equal(["bs", "sfc", "smc"], games.Extensions);
        Assert.Equal(3, games.GameCount);
        Assert.Equal(16, games.Bytes);
        Assert.Equal(["agg23.SNES", "other.SGB", "other.SNES"], games.Cores.Select(c => c.Core.Id));
        Assert.Empty(games.Cores[1].Extensions);
        Assert.True(games.Cores[2].HasOwnFolder);
    }

    [Fact]
    public async Task Scan_ListsTheSharedAndTheCoreFolders()
    {
        var cores = await InstalledCore.LoadAllAsync(_paths);

        var games = await PlatformGames.ScanAsync(_paths, "snes", cores);

        Assert.Equal(
        [
            new GameFolder("Assets/snes/common", null, 2, 12),
            new GameFolder("Assets/snes/other.SNES", "other.SNES", 1, 4),
        ], games.Folders);
    }

    [Fact]
    public async Task Scan_PlatformWithoutCores_HasNoGames()
    {
        Write("Assets/lynx/common/game.lnx", "1");

        var games = await PlatformGames.ScanAsync(_paths, "lynx", await InstalledCore.LoadAllAsync(_paths));

        Assert.False(games.HasCores);
        Assert.Empty(games.Extensions);
        Assert.Equal(0, games.GameCount);
        Assert.Equal(1, games.Bytes);
        Assert.Empty(games.Folders);
    }
}
