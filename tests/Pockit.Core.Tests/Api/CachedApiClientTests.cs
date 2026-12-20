using System.Net;
using Pockit.Core.Api;

namespace Pockit.Core.Tests.Api;

public sealed class CachedApiClientTests : IDisposable
{
    private const string Url = "https://example.test/items";

    private readonly TempDirectory _temp = new();
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero));
    private Func<HttpRequestMessage, HttpResponseMessage> _respond = _ => StubHttpHandler.Json("""[1, 2, 3]""");

    public CachedApiClientTests()
    {
        Handler = new StubHttpHandler(request => _respond(request));
        Cache = new ApiCache(Path.Combine(_temp.Path, "cache"));
        Client = new CachedApiClient(Handler.CreateClient(), Cache, _time);
    }

    private StubHttpHandler Handler { get; }

    private ApiCache Cache { get; }

    private CachedApiClient Client { get; }

    public void Dispose() => _temp.Dispose();

    private Task<ApiResult<int[]>> GetAsync(bool refresh = false) =>
        Client.GetJsonAsync<int[]>(Url, TimeSpan.FromHours(24), refresh: refresh);

    [Fact]
    public async Task FirstCall_AsksTheServerAndCachesTheBody()
    {
        var result = await GetAsync();

        Assert.Equal([1, 2, 3], result.Value);
        Assert.Equal(ApiSource.Network, result.Source);
        Assert.Equal(_time.Now, result.FetchedAt);
        Assert.True(File.Exists(Cache.PathFor(Url)));
    }

    [Fact]
    public async Task WithinTheMaxAge_UsesTheCacheWithoutAsking()
    {
        await GetAsync();
        _time.Advance(TimeSpan.FromHours(23));

        var result = await GetAsync();

        Assert.Equal(ApiSource.Cache, result.Source);
        Assert.Equal(1, Handler.RequestsTo(Url));
    }

    [Fact]
    public async Task AfterTheMaxAge_AsksAgain()
    {
        await GetAsync();
        _time.Advance(TimeSpan.FromHours(24));
        _respond = _ => StubHttpHandler.Json("""[4]""");

        var result = await GetAsync();

        Assert.Equal([4], result.Value);
        Assert.Equal(ApiSource.Network, result.Source);
        Assert.Equal(2, Handler.RequestsTo(Url));
    }

    [Fact]
    public async Task Refresh_AsksEvenWhenTheCacheIsFresh()
    {
        await GetAsync();

        var result = await GetAsync(refresh: true);

        Assert.Equal(ApiSource.Network, result.Source);
        Assert.Equal(2, Handler.RequestsTo(Url));
    }

    [Fact]
    public async Task ACacheEntryFromTheFuture_CountsAsExpired()
    {
        await GetAsync();
        _time.Advance(TimeSpan.FromDays(-2));

        await GetAsync();

        Assert.Equal(2, Handler.RequestsTo(Url));
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task ServerError_UsesTheExpiredCacheAsStale(HttpStatusCode status)
    {
        await GetAsync();
        var fetchedAt = _time.Now;
        _time.Advance(TimeSpan.FromDays(3));
        _respond = _ => StubHttpHandler.Status(status);

        var result = await GetAsync();

        Assert.Equal([1, 2, 3], result.Value);
        Assert.Equal(ApiSource.StaleCache, result.Source);
        Assert.True(result.IsStale);
        Assert.Equal(fetchedAt, result.FetchedAt);
    }

    [Fact]
    public async Task UnreadableResponse_UsesTheExpiredCacheAsStale()
    {
        await GetAsync();
        _time.Advance(TimeSpan.FromDays(3));
        _respond = _ => StubHttpHandler.Json("<html>maintenance</html>");

        var result = await GetAsync();

        Assert.Equal(ApiSource.StaleCache, result.Source);
        Assert.Equal([1, 2, 3], result.Value);
    }

    [Fact]
    public async Task NoNetworkAndNoCache_Throws()
    {
        _respond = _ => throw new HttpRequestException("offline");

        var e = await Assert.ThrowsAsync<ApiException>(() => GetAsync());

        Assert.IsType<HttpRequestException>(e.InnerException);
    }

    [Fact]
    public async Task ATimeout_CountsAsAFailedRequest()
    {
        _respond = _ => throw new TaskCanceledException("timeout");

        await Assert.ThrowsAsync<ApiException>(() => GetAsync());
    }

    [Fact]
    public async Task CancellingTheCall_IsNotTurnedIntoAnApiError()
    {
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Client.GetJsonAsync<int[]>(Url, TimeSpan.FromHours(1), cancellationToken: cancel.Token));
    }

    [Theory]
    [InlineData("{ broken")]
    [InlineData("""{ "version": 99, "url": "https://example.test/items", "fetchedAt": "2026-12-11T12:00:00Z", "body": "[9]" }""")]
    [InlineData("""{ "version": 1, "url": "https://example.test/other", "fetchedAt": "2026-12-11T12:00:00Z", "body": "[9]" }""")]
    public async Task ADamagedOrForeignCacheFile_IsIgnored(string json)
    {
        Directory.CreateDirectory(Cache.FolderPath);
        await File.WriteAllTextAsync(Cache.PathFor(Url), json);

        var result = await GetAsync();

        Assert.Equal(ApiSource.Network, result.Source);
        Assert.Equal([1, 2, 3], result.Value);
    }

    [Fact]
    public async Task ACacheThatCantBeWritten_DoesNotFailTheRequest()
    {
        // A file where the cache folder should be
        var blocked = new ApiCache(Path.Combine(_temp.Path, "file"));
        await File.WriteAllTextAsync(blocked.FolderPath, "x");
        var client = new CachedApiClient(Handler.CreateClient(), blocked, _time);

        var result = await client.GetJsonAsync<int[]>(Url, TimeSpan.FromHours(1));

        Assert.Equal([1, 2, 3], result.Value);
    }

    [Fact]
    public async Task EachUrl_HasItsOwnCacheFile()
    {
        await GetAsync();
        var other = await Client.GetJsonAsync<int[]>("https://example.test/other", TimeSpan.FromHours(1));

        Assert.Equal(ApiSource.Network, other.Source);
        Assert.Equal(2, Directory.GetFiles(Cache.FolderPath, "*.json").Length);
        Assert.Equal(2, Directory.GetFiles(Cache.FolderPath).Length);
    }
}
