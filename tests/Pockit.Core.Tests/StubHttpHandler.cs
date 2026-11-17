using System.Net;
using System.Text;

namespace Pockit.Core.Tests;

/// <summary>Fakes HTTP requests from a function instead of the network</summary>
public sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    private readonly Dictionary<string, int> _counts = [];

    public int RequestsTo(string url) => _counts.GetValueOrDefault(url);

    public int TotalRequests => _counts.Values.Sum();

    public HttpClient CreateClient() => new(this, disposeHandler: false);

    public static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json"),
    };

    public static HttpResponseMessage Bytes(byte[] bytes) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };

    public static HttpResponseMessage Status(HttpStatusCode status) => new(status) { Content = new StringContent(string.Empty) };

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var url = request.RequestUri!.ToString();
        _counts[url] = RequestsTo(url) + 1;
        return Task.FromResult(respond(request));
    }
}

/// <summary>A clock that only moves when told to</summary>
public sealed class ManualTimeProvider(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;

    public void Advance(TimeSpan by) => Now += by;
}
