using System.Diagnostics;
using System.Text.Json;

namespace Pockit.Core.Api;

/// <summary>Where an <see cref="ApiResult{T}"/> came from</summary>
public enum ApiSource
{
    Network,
    Cache,
    StaleCache,
}

/// <summary>A value from <see cref="CachedApiClient"/></summary>
/// <param name="Value">The parsed response</param>
/// <param name="FetchedAt">When the server sent the response</param>
/// <param name="Source">Where the response came from</param>
public sealed record ApiResult<T>(T Value, DateTimeOffset FetchedAt, ApiSource Source)
{
    public bool IsStale => Source == ApiSource.StaleCache;

    /// <summary>Converts the value and keeps the time and source</summary>
    public ApiResult<TResult> Map<TResult>(Func<T, TResult> convert) => new(convert(Value), FetchedAt, Source);
}

/// <summary>The server couldn't be reached or sent something unreadable and nothing is cached</summary>
public sealed class ApiException(string message, Exception? innerException = null) : Exception(message, innerException)
{
    public System.Net.HttpStatusCode? StatusCode => (InnerException as HttpRequestException)?.StatusCode;
}

/// <summary>
/// Gets JSON from web APIs and keeps every response in an <see cref="ApiCache"/>.
/// A cached response younger than the maximum age is used without another API call.
/// An older one is used when the server can't be reached
/// </summary>
public sealed class CachedApiClient(HttpClient http, ApiCache cache, TimeProvider time)
{
    public ApiCache Cache { get; } = cache;

    /// <summary>Gets <paramref name="url"/> and parses it as <typeparamref name="T"/></summary>
    /// <param name="url">An absolute URL</param>
    /// <param name="maxAge">How long a cached response is used without asking the server</param>
    /// <param name="options">JSON options, default <see cref="JsonSerializerOptions.Web"/></param>
    /// <param name="refresh">Ask the server even when the cached response is fresh</param>
    /// <param name="prepare">Changes the request before sending</param>
    /// <exception cref="ApiException">The request failed and nothing is cached</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled</exception>
    public Task<ApiResult<T>> GetJsonAsync<T>(string url, TimeSpan maxAge, JsonSerializerOptions? options = null, bool refresh = false,
        Action<HttpRequestMessage>? prepare = null, CancellationToken cancellationToken = default)
    {
        options ??= JsonSerializerOptions.Web;
        return GetAsync(url, maxAge, refresh, prepare, async content => await content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false), body => Parse<T>(body, options), cancellationToken);
    }

    /// <summary>Gets <paramref name="url"/> as bytes</summary>
    /// <exception cref="ApiException">The request failed and nothing is cached</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled</exception>
    public Task<ApiResult<byte[]>> GetBytesAsync(string url, TimeSpan maxAge, bool refresh = false, Action<HttpRequestMessage>? prepare = null,
        CancellationToken cancellationToken = default)
    {
        return GetAsync(url, maxAge, refresh, prepare, async content => Convert.ToBase64String(await content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false)), Convert.FromBase64String, cancellationToken);
    }

    /// <param name="read">Turns the response into the text that is cached</param>
    /// <param name="parse">Turns the cached text into the value, throws <see cref="JsonException"/> or <see cref="FormatException"/> when it can't</param>
    private async Task<ApiResult<T>> GetAsync<T>(string url, TimeSpan maxAge, bool refresh, Action<HttpRequestMessage>? prepare,
        Func<HttpContent, Task<string>> read, Func<string, T> parse, CancellationToken cancellationToken)
    {
        var cached = await Cache.ReadAsync(url, cancellationToken).ConfigureAwait(false);
        var now = time.GetUtcNow();

        // An entry from the future counts as expired
        if (!refresh && cached is not null && cached.FetchedAt <= now && now - cached.FetchedAt < maxAge && TryParse(cached.Body, parse, out var fresh))
        {
            return new ApiResult<T>(fresh, cached.FetchedAt, ApiSource.Cache);
        }

        string body;
        T value;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            prepare?.Invoke(request);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            body = await read(response.Content).ConfigureAwait(false);
            value = parse(body);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or FormatException || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested)) // timeout
        {
            if (cached is not null && TryParse(cached.Body, parse, out var stale))
            {
                Trace.TraceWarning($"Using the cached response for {url}: {e.Message}");
                return new ApiResult<T>(stale, cached.FetchedAt, ApiSource.StaleCache);
            }

            throw new ApiException($"Couldn't get {url}: {e.Message}", e);
        }

        var fetchedAt = time.GetUtcNow();
        try
        {
            await Cache.WriteAsync(new ApiCacheEntry(url, fetchedAt, body), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"Couldn't cache {url} in {Cache.FolderPath}: {e.Message}");
        }

        return new ApiResult<T>(value, fetchedAt, ApiSource.Network);
    }

    private static T Parse<T>(string body, JsonSerializerOptions options)
    {
        return JsonSerializer.Deserialize<T>(body, options) ?? throw new JsonException("The response is empty.");
    }

    private static bool TryParse<T>(string body, Func<string, T> parse, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out T? value)
    {
        try
        {
            value = parse(body)!;
            return true;
        }
        catch (Exception e) when (e is JsonException or FormatException)
        {
            value = default;
            return false;
        }
    }
}
