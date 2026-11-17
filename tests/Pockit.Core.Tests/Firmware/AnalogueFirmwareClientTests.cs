using Pockit.Core.Api;
using Pockit.Core.Firmware;
using Pockit.Core.Storage;

namespace Pockit.Core.Tests.Firmware;

public sealed class AnalogueFirmwareClientTests : IDisposable
{
    private const string ListUrl = "https://www.analogue.co/support/pocket/firmware/list";

    private const string ListJson = """
        [
          {"version":"2.7","product":"pocket","publishedAt":"2026-09-04T09:17:08-07:00","url":"https://www.analogue.co/support/pocket/firmware/2.7"},
          {"version":"3.0","product":"pocket","publishedAt":"2026-12-07T07:57:33-08:00","url":"https://www.analogue.co/support/pocket/firmware/3.0"},
          {"version":"2.6.0","product":"pocket","publishedAt":"2026-06-17T08:00:01-07:00","url":"https://www.analogue.co/support/pocket/firmware/2.6.0"},
          {"version":"1.1-beta-7","product":"pocket","publishedAt":"2022-08-01T08:00:00-07:00","url":"https://www.analogue.co/support/pocket/firmware/1.1-beta-7"},
          {"version":"1.0B","product":"pocket","publishedAt":"2021-12-20T08:00:00-08:00","url":"http://example.test/insecure"},
          {"version":"","product":"pocket","publishedAt":"2021-12-01T08:00:00-08:00","url":"https://www.analogue.co/"},
          null
        ]
        """;

    private const string DetailsJson = """
        {"url":"https://www.analogue.co/support/pocket/firmware/3.0","product":"pocket","version":"3.0","published_at":"2026-12-07T07:57:33-08:00",
         "download_url":"https://assets.analogue.co/firmware/15ae71d9b08321c2ff2a0527c65b76d8/pocket_firmware_3_0.bin",
         "md5":"15AE71D9B08321C2FF2A0527C65B76D8","file_name":"pocket_firmware_3_0.bin","file_size":"54.5MB",
         "release_notes_html":"<h2>General</h2>","release_notes_markdown":"## General\n\n- New: Support for Analogue DAC\n"}
        """;

    private readonly TempDirectory _temp = new();
    private readonly StubHttpHandler _handler;
    private readonly AnalogueFirmwareClient _client;

    public AnalogueFirmwareClientTests()
    {
        _handler = new StubHttpHandler(request => request.RequestUri!.AbsolutePath.EndsWith("/list")
            ? StubHttpHandler.Json(ListJson)
            : StubHttpHandler.Json(DetailsJson));
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        _client = new AnalogueFirmwareClient(new CachedApiClient(_handler.CreateClient(), new ApiCache(_temp.Path), time));
    }

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task GetReleases_SortsNewestFirstAndSkipsBrokenEntries()
    {
        var releases = (await _client.GetReleasesAsync()).Value;

        Assert.Equal(["3.0", "2.7", "2.6.0", "1.1-beta-7", "1.0B"], releases.Select(r => r.Name));
    }

    [Fact]
    public async Task GetReleases_ParsesVersionsAndMarksBetas()
    {
        var releases = (await _client.GetReleasesAsync()).Value.ToDictionary(r => r.Name);

        Assert.Equal(new FirmwareVersion(2, 6), releases["2.6.0"].Version);
        Assert.Equal(new FirmwareVersion(1, 1, 7), releases["1.1-beta-7"].Version);
        Assert.True(releases["1.1-beta-7"].IsBeta);
        Assert.Null(releases["1.0B"].Version);
    }

    [Fact]
    public async Task GetReleases_ReplacesAPageUrlThatIsNotHttps()
    {
        var release = (await _client.GetReleasesAsync()).Value.Single(r => r.Name == "1.0B");

        Assert.Equal("https://www.analogue.co/support/pocket/firmware/1.0B", release.PageUrl.ToString());
    }

    [Fact]
    public async Task GetReleases_IsCachedFor24Hours()
    {
        await _client.GetReleasesAsync();
        var second = await _client.GetReleasesAsync();

        Assert.Equal(ApiSource.Cache, second.Source);
        Assert.Equal(1, _handler.RequestsTo(ListUrl));
        Assert.Equal(TimeSpan.FromHours(24), AnalogueFirmwareClient.ListMaxAge);
    }

    [Fact]
    public async Task GetDetails_ReadsTheDownload()
    {
        var details = (await _client.GetDetailsAsync("3.0")).Value;

        Assert.Equal("3.0", details.Name);
        Assert.Equal("pocket_firmware_3_0.bin", details.FileName);
        Assert.Equal("15ae71d9b08321c2ff2a0527c65b76d8", details.Md5);
        Assert.Equal("54.5MB", details.FileSize);
        Assert.Equal("## General\n\n- New: Support for Analogue DAC\n", details.ReleaseNotes);
        Assert.True(details.CanDownload);
        Assert.Equal(1, _handler.RequestsTo("https://www.analogue.co/support/pocket/firmware/3.0/details"));
    }

    [Theory]
    [InlineData(null, "15ae71d9b08321c2ff2a0527c65b76d8", "pocket_firmware_3_0.bin")]
    [InlineData("https://assets.analogue.co/f.bin", "not-a-hash", "pocket_firmware_3_0.bin")]
    [InlineData("https://assets.analogue.co/f.bin", "15ae71d9b08321c2ff2a0527c65b76d8", "../pocket_firmware_3_0.bin")]
    [InlineData("https://assets.analogue.co/f.bin", "15ae71d9b08321c2ff2a0527c65b76d8", "Cores/pocket_firmware_3_0.bin")]
    [InlineData("https://assets.analogue.co/f.bin", "15ae71d9b08321c2ff2a0527c65b76d8", "autorun.exe")]
    public void CanDownload_NeedsAnUrlAChecksumAndASafeFileName(string? url, string md5, string fileName)
    {
        var details = new FirmwareDetails("3.0", url is null ? null : new Uri(url), md5, fileName, null, string.Empty);

        Assert.False(details.CanDownload);
    }

    [Theory]
    [InlineData("2.5", 2, 5, null)]
    [InlineData("2.6.0", 2, 6, null)]
    [InlineData("1.1-beta-7", 1, 1, 7)]
    public void ParseName_ReadsVersions(string name, int major, int minor, int? beta)
    {
        Assert.Equal(new FirmwareVersion(major, minor, beta), AnalogueFirmwareClient.ParseName(name));
    }

    [Theory]
    [InlineData("1.0B")]
    [InlineData("2.6.1")]
    [InlineData("1.1-beta")]
    public void ParseName_GivesNullForNamesThatCantBeCompared(string name)
    {
        Assert.Null(AnalogueFirmwareClient.ParseName(name));
    }
}
