using System.IO.Compression;
using System.Net;
using Pockit.Core.Api;
using Pockit.Core.GitHub;
using Pockit.Core.Net;
using Pockit.Core.Palettes;

namespace Pockit.Core.Tests.Palettes;

public sealed class PaletteCatalogClientTests : IDisposable
{
    private const string LatestUrl = "https://api.github.com/repos/davewongillies/openfpga-palettes/releases/latest";
    private const string ZipUrl = "https://github.com/davewongillies/openfpga-palettes/releases/download/2026-03-13/openfpga-palettes-2026-03-13.zip";

    private readonly TempDirectory _temp = new();
    private readonly StubHttpHandler _handler;
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly PaletteCatalogClient _client;

    public PaletteCatalogClientTests()
    {
        _handler = new StubHttpHandler(Respond);
        var http = _handler.CreateClient();
        var api = new CachedApiClient(http, new ApiCache(Path.Combine(_temp.Path, "api")), _time);
        _client = new PaletteCatalogClient(new GitHubClient(api, () => null), new FileDownloader(http), _temp.Path);
    }

    public bool Offline { get; set; }

    public string Release { get; set; } = $$"""
        {"name":"2026-03-13","tag_name":"2026-03-13","published_at":"2026-03-13T10:00:00Z","html_url":"https://github.com/davewongillies/openfpga-palettes/releases/tag/2026-03-13",
         "assets":[{"name":"openfpga-palettes-2026-03-13.zip","browser_download_url":"{{ZipUrl}}","download_count":5}]}
        """;

    public void Dispose() => _temp.Dispose();

    public static byte[] Zip(params (string Path, byte[] Data)[] files)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, data) in files)
            {
                using var entry = zip.CreateEntry(path).Open();
                entry.Write(data);
            }
        }

        return stream.ToArray();
    }

    private HttpResponseMessage Respond(HttpRequestMessage request)
    {
        if (Offline)
        {
            throw new HttpRequestException("offline");
        }

        return request.RequestUri!.AbsoluteUri switch
        {
            LatestUrl => StubHttpHandler.Json(Release),
            ZipUrl => StubHttpHandler.Bytes(Zip(
                ("Assets/gb/common/Palettes/Analogue Palettes/Analogue Blue.pal", GbPaletteTests.AnalogueBlue),
                ("Assets/gb/common/Palettes/Analogue Palettes/Analogue Blue.gbp", GbPalette.Grays.ToGbpBytes()),
                ("Assets/gb/common/Palettes/TheWolfBunny64/Pastels/Mint.pal", GbPalette.Classic.ToBytes()),
                ("Assets/gb/common/Palettes/Loose.pal", GbPalette.Grays.ToBytes()),
                ("Assets/gb/common/Palettes/TheWolfBunny64/Legacy Palette Pack/DMG Ver..pal", GbPalette.Classic.ToBytes()),
                ("Assets/gb/common/Palettes/Broken.pal", new byte[56]),
                ("Assets/gb/common/Palettes/.hidden.pal", GbPalette.Grays.ToBytes()),
                ("Assets/gb/common/Borders/Frame.bin", [1, 2, 3]))),
            _ => StubHttpHandler.Status(HttpStatusCode.NotFound),
        };
    }

    [Fact]
    public async Task Get_ReadsThePalettesOfTheNewestRelease()
    {
        var catalog = await _client.GetAsync();

        Assert.Equal("2026-03-13", catalog.Release.TagName);
        Assert.False(catalog.IsStale);
        Assert.Equal(
            ["Analogue Palettes/Analogue Blue.pal", "Loose.pal", "TheWolfBunny64/Legacy Palette Pack/DMG Ver..pal", "TheWolfBunny64/Pastels/Mint.pal"],
            catalog.Palettes.Select(p => p.RelativePath).Order(StringComparer.Ordinal)
        );
        var mint = catalog.Palettes.Single(p => p.Name == "Mint");
        Assert.Equal("TheWolfBunny64/Pastels", mint.Folder);
        Assert.Equal(GbPalette.Classic, mint.Palette);
    }

    [Fact]
    public async Task Get_DownloadsTheZipOnce()
    {
        await _client.GetAsync();
        await _client.GetAsync();

        Assert.Equal(1, _handler.RequestsTo(ZipUrl));
    }

    [Fact]
    public async Task Get_UsesTheCacheWhenOffline()
    {
        await _client.GetAsync();
        _time.Advance(TimeSpan.FromDays(2));
        Offline = true;

        var catalog = await _client.GetAsync();

        Assert.True(catalog.IsStale);
        Assert.Equal(4, catalog.Palettes.Count);
    }

    [Fact]
    public async Task Get_FailsOfflineWithoutACache()
    {
        Offline = true;

        await Assert.ThrowsAsync<ApiException>(() => _client.GetAsync());
    }

    [Fact]
    public async Task Get_FailsWhenTheReleaseHasNoZip()
    {
        Release = """{"tag_name":"empty","assets":[]}""";

        await Assert.ThrowsAsync<ApiException>(() => _client.GetAsync());
    }

    [Fact]
    public async Task ReadZip_RejectsADamagedFile()
    {
        var path = Path.Combine(_temp.Path, "broken.zip");
        await File.WriteAllBytesAsync(path, [1, 2, 3, 4]);

        Assert.Throws<ApiException>(() => PaletteCatalogClient.ReadZip(path));
        Assert.False(File.Exists(path));
    }
}
