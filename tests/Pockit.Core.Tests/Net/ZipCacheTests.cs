using Pockit.Core.Api;
using Pockit.Core.Net;

namespace Pockit.Core.Tests.Net;

public sealed class ZipCacheTests : IDisposable
{
    private static readonly Uri Url = new("https://zips.example.test/platforms.zip");
    private static readonly Uri OtherUrl = new("https://zips.example.test/older.zip");

    private readonly TempDirectory _temp = new();
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly StubHttpHandler _handler;
    private readonly ZipCache _cache;

    public ZipCacheTests()
    {
        _handler = new StubHttpHandler(_ => Offline ? throw new HttpRequestException("offline") : StubHttpHandler.Bytes([1, 2, 3]));
        _cache = new ZipCache(new FileDownloader(_handler.CreateClient()), _temp.Path, _time);
    }

    public bool Offline { get; set; }

    public void Dispose() => _temp.Dispose();

    private void Cache(Uri url, TimeSpan age)
    {
        File.WriteAllBytes(_cache.PathFor(url), [9]);
        File.SetLastWriteTimeUtc(_cache.PathFor(url), (_time.GetUtcNow() - age).UtcDateTime);
    }

    [Fact]
    public async Task Get_DownloadsOnceAndUsesTheFile()
    {
        var path = await _cache.GetAsync(Url);

        Assert.Equal(path, await _cache.GetAsync(Url));
        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(path));
        Assert.Equal(1, _handler.TotalRequests);
    }

    [Fact]
    public async Task Get_DownloadsAnOldFileAgain()
    {
        Cache(Url, TimeSpan.FromHours(25));

        var path = await _cache.GetAsync(Url, TimeSpan.FromDays(1));

        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(path));
        Assert.Equal(1, _handler.TotalRequests);
    }

    [Fact]
    public async Task Get_KeepsAFileWithoutMaxAge()
    {
        Cache(Url, TimeSpan.FromDays(365));

        var path = await _cache.GetAsync(Url);

        Assert.Equal([9], await File.ReadAllBytesAsync(path));
        Assert.Equal(0, _handler.TotalRequests);
    }

    [Fact]
    public async Task Get_UsesAnOldFileWhenOffline()
    {
        Cache(Url, TimeSpan.FromDays(2));
        Offline = true;

        var path = await _cache.GetAsync(Url, TimeSpan.FromDays(1));

        Assert.Equal([9], await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task Get_FailsOfflineWithoutAFile()
    {
        Offline = true;

        await Assert.ThrowsAsync<ApiException>(() => _cache.GetAsync(Url));
    }

    [Fact]
    public void DeleteAllBut_KeepsOnlyTheFileOfTheUrl()
    {
        Cache(Url, TimeSpan.Zero);
        Cache(OtherUrl, TimeSpan.Zero);
        File.WriteAllText(Path.Combine(_temp.Path, "notes.txt"), "mine");

        _cache.DeleteAllBut(Url);

        Assert.Equal([_cache.PathFor(Url), Path.Combine(_temp.Path, "notes.txt")], Directory.GetFiles(_temp.Path).Order(StringComparer.Ordinal));
    }
}
