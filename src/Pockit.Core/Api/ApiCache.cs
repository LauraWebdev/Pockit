using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pockit.Core.Api;

/// <summary>A cached response body</summary>
/// <param name="Url">The URL the body came from</param>
/// <param name="FetchedAt">When the server sent it</param>
/// <param name="Body">The response text</param>
public sealed record ApiCacheEntry(string Url, DateTimeOffset FetchedAt, string Body);

/// <summary>
/// Caches response bodies by saving it as a JSON file per URL. The file name is a hash of the URL
/// </summary>
public sealed class ApiCache(string folderPath)
{
    private const int FileVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public string FolderPath { get; } = folderPath;

    /// <returns>The entry, or <see langword="null"/> when nothing readable is cached for <paramref name="url"/></returns>
    public async Task<ApiCacheEntry?> ReadAsync(string url, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var stream = File.OpenRead(PathFor(url));
            var file = await JsonSerializer.DeserializeAsync<CacheFile>(stream, JsonOptions, cancellationToken).ConfigureAwait(false);

            // Ignore other versions
            if (file is null || file.Version != FileVersion || file.Url != url || file.Body is null)
            {
                return null;
            }

            return new ApiCacheEntry(file.Url, file.FetchedAt, file.Body);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException or JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <exception cref="IOException">The file can't be written</exception>
    /// <exception cref="UnauthorizedAccessException">The folder can't be written</exception>
    public async Task WriteAsync(ApiCacheEntry entry, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(FolderPath);

        // Write into a temp file first so a failed write keeps the old entry
        var path = PathFor(entry.Url);
        var tempPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = File.Create(tempPath))
            {
                var file = new CacheFile(FileVersion, entry.Url, entry.FetchedAt, entry.Body);
                await JsonSerializer.SerializeAsync(stream, file, JsonOptions, cancellationToken).ConfigureAwait(false);
            }

            File.Move(tempPath, path, overwrite: true);
        }
        finally
        {
            File.Delete(tempPath);
        }
    }

    /// <summary>The cache file path for <paramref name="url"/></summary>
    public string PathFor(string url)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(url));
        return Path.Combine(FolderPath, Convert.ToHexStringLower(hash) + ".json");
    }

    private sealed record CacheFile(
        [property: JsonPropertyName("version")] int Version,
        [property: JsonPropertyName("url")] string? Url,
        [property: JsonPropertyName("fetchedAt")] DateTimeOffset FetchedAt,
        [property: JsonPropertyName("body")] string? Body);
}
