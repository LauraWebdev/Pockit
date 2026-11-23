using System.Net;
using System.Text;
using Pockit.Core.Api;
using Pockit.Core.GitHub;

namespace Pockit.Core.Tests.GitHub;

public sealed class GitHubClientTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly List<string?> _authorizations = [];

    public void Dispose() => _temp.Dispose();

    private GitHubClient Client(string? token, Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var handler = new StubHttpHandler(request =>
        {
            _authorizations.Add(request.Headers.Authorization?.ToString());
            return respond(request);
        });
        return new GitHubClient(new CachedApiClient(handler.CreateClient(), new ApiCache(_temp.Path), new ManualTimeProvider(DateTimeOffset.UtcNow)), () => token);
    }

    private static HttpResponseMessage Readme(string markdown)
    {
        // GitHub wraps the Base64 text
        var base64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(markdown)).Insert(4, "\n");
        return StubHttpHandler.Json($$"""{"content":"{{base64.Replace("\n", "\\n")}}","encoding":"base64","html_url":"https://github.com/agg23/openfpga-snes#readme"}""");
    }

    [Fact]
    public async Task Readme_IsDecodedWithoutAToken()
    {
        var readme = (await Client(null, _ => Readme("# SNES ✓")).GetReadmeAsync("agg23", "openfpga-snes")).Value;

        Assert.Equal("# SNES ✓", readme.Markdown);
        Assert.Equal(new Uri("https://github.com/agg23/openfpga-snes#readme"), readme.PageUrl);
        Assert.Equal([null], _authorizations);
    }

    [Fact]
    public async Task Token_IsSentWhenSet()
    {
        await Client(" ghp_secret ", _ => Readme("x")).GetReadmeAsync("agg23", "openfpga-snes");

        Assert.Equal(["Bearer ghp_secret"], _authorizations);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task RefusedToken_IsRetriedWithoutIt(HttpStatusCode status)
    {
        var client = Client("expired", request => request.Headers.Authorization is null ? Readme("x") : StubHttpHandler.Status(status));

        var readme = await client.GetReadmeAsync("agg23", "openfpga-snes");

        Assert.Equal("x", readme.Value.Markdown);
        Assert.Equal(["Bearer expired", null], _authorizations);
    }

    [Fact]
    public async Task NotFound_IsNotRetried()
    {
        var client = Client("token", _ => StubHttpHandler.Status(HttpStatusCode.NotFound));

        var error = await Assert.ThrowsAsync<ApiException>(() => client.GetReadmeAsync("agg23", "openfpga-snes"));

        Assert.Equal(HttpStatusCode.NotFound, error.StatusCode);
        Assert.Single(_authorizations);
    }

    [Fact]
    public async Task Releases_AreSortedAndCountDownloads()
    {
        const string json = """
            [{"name":"0.4.3","tag_name":"0.4.3","published_at":"2024-01-01T00:00:00Z","body":"old","html_url":"https://github.com/a/b/releases/0.4.3",
              "assets":[{"name":"a.zip","browser_download_url":"https://github.com/a/b/a.zip","download_count":10}]},
             {"name":"0.4.4","tag_name":"0.4.4","published_at":"2024-09-16T00:00:00Z","body":"new","html_url":"https://github.com/a/b/releases/0.4.4",
              "assets":[{"name":"a.zip","browser_download_url":"https://github.com/a/b/a.zip","download_count":5},{"name":"b.zip","download_count":2}]},
             null]
            """;

        var releases = (await Client(null, _ => StubHttpHandler.Json(json)).GetReleasesAsync("a", "b")).Value;

        Assert.Equal(["0.4.4", "0.4.3"], releases.Select(r => r.TagName));
        Assert.Equal(7, releases[0].DownloadCount);
    }
}
