using System.IO.Compression;
using System.Net;
using Pockit.Core.Api;
using Pockit.Core.Images;
using Pockit.Core.Net;
using Pockit.Core.Platforms;

namespace Pockit.Core.Tests.Platforms;

public sealed class PlatformPackClientTests : IDisposable
{
    private const string Source = "https://packs.example.test/pocket";

    private const string PackList = """
        [{"owner":"pixelfolk","repository":"Platform-Images","variant":"Japan","image_platforms":["snes"],"data_platforms":["snes","gb"]},
         {"owner":"","repository":"Broken"},
         {"owner":"mono-art","repository":"Retro-Logos","image_platforms":["snes"],"data_platforms":[]}]
        """;

    private readonly TempDirectory _temp = new();
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly StubHttpHandler _handler;
    private readonly PlatformPackClient _client;

    public PlatformPackClientTests()
    {
        _handler = new StubHttpHandler(Respond);
        var http = _handler.CreateClient();
        _client = new PlatformPackClient(new CachedApiClient(http, new ApiCache(Path.Combine(_temp.Path, "api")), _time),
            new FileDownloader(http), _temp.Path, _time);
    }

    public bool Offline { get; set; }

    public void Dispose() => _temp.Dispose();

    private HttpResponseMessage Respond(HttpRequestMessage request)
    {
        if (Offline)
        {
            throw new HttpRequestException("offline");
        }

        return request.RequestUri!.AbsoluteUri switch
        {
            Source + "/image_packs.json" => StubHttpHandler.Json(PackList),
            Source + "/platforms.zip" => StubHttpHandler.Bytes(Zip()),
            _ => StubHttpHandler.Status(HttpStatusCode.NotFound),
        };
    }

    private static byte[] Zip()
    {
        var image = new PocketImage(PocketImage.PlatformWidth, PocketImage.PlatformHeight, new byte[PocketImage.PlatformWidth * PocketImage.PlatformHeight]);
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var entry = zip.CreateEntry("pixelfolk__Platform-Images__Japan/Platforms/snes.json").Open())
            {
                entry.Write("""{"platform":{"category":"Console","name":"Super Famicom","manufacturer":"Nintendo","year":1990}}"""u8);
            }

            using (var entry = zip.CreateEntry("pixelfolk__Platform-Images__Japan/Platforms/_images/snes.bin").Open())
            {
                entry.Write(image.Encode());
            }
        }

        return stream.ToArray();
    }

    [Fact]
    public async Task GetPacks_ReadsThePackListAndSkipsBrokenEntries()
    {
        var list = await _client.GetPacksAsync([Source + "/"]);

        Assert.Empty(list.FailedSources);
        Assert.Equal(["Platform-Images", "Retro-Logos"], list.Packs.Select(p => p.Repository));
        Assert.Equal("pixelfolk__Platform-Images__Japan", list.Packs[0].Folder);
        Assert.Equal("mono-art__Retro-Logos__default", list.Packs[1].Folder);
        Assert.True(list.Packs[0].HasData("GB"));
        Assert.False(list.Packs[1].HasData("snes"));
    }

    [Fact]
    public async Task GetPacks_ReportsSourcesThatCantBeReached()
    {
        var list = await _client.GetPacksAsync([Source, "https://missing.example.test"]);

        Assert.Equal(["https://missing.example.test"], list.FailedSources);
        Assert.Equal(2, list.Packs.Count);
    }

    [Fact]
    public async Task GetDataAndImage_ReadThePackZipOnce()
    {
        var pack = (await _client.GetPacksAsync([Source])).Packs[0];

        var data = await _client.GetDataAsync(pack, "snes");
        var image = await _client.GetImageAsync(pack, "snes");
        var missing = await _client.GetDataAsync(pack, "gb");

        Assert.Equal(new PlatformInfo("snes", "Super Famicom", "Console", "Nintendo", 1990), data);
        Assert.Equal(PocketImage.PlatformWidth, image!.Width);
        Assert.Null(missing);
        Assert.Equal(1, _handler.RequestsTo(Source + "/platforms.zip"));
    }

    [Fact]
    public async Task GetData_Offline_UsesTheDownloadedZip()
    {
        var pack = (await _client.GetPacksAsync([Source])).Packs[0];
        await _client.GetDataAsync(pack, "snes");
        Offline = true;
        _time.Advance(TimeSpan.FromDays(2));

        var client = new PlatformPackClient(new CachedApiClient(_handler.CreateClient(), new ApiCache(Path.Combine(_temp.Path, "api")), _time),
            new FileDownloader(_handler.CreateClient()), _temp.Path, _time);

        Assert.Equal("Super Famicom", (await client.GetDataAsync(pack, "snes"))?.Name);
    }

    [Fact]
    public async Task GetData_OfflineWithoutDownload_Throws()
    {
        Offline = true;
        var pack = new PlatformPack(Source, "pixelfolk", "Platform-Images", "Japan", [], ["snes"]);

        await Assert.ThrowsAsync<ApiException>(() => _client.GetDataAsync(pack, "snes"));
    }
}
