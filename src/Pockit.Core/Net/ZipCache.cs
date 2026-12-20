using System.Security.Cryptography;
using System.Text;
using Pockit.Core.Api;

namespace Pockit.Core.Net;

/// <summary>Downloaded ZIP files in a folder</summary>
public sealed class ZipCache(FileDownloader downloader, string folderPath, TimeProvider? time = null)
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public string FolderPath { get; } = folderPath;

    public string PathFor(Uri url) =>
        Path.Combine(FolderPath, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(url.AbsoluteUri)))[..16] + ".zip");

    /// <summary>Downloads <paramref name="url"/> unless it is cached</summary>
    /// <param name="maxAge">How long a cached file is used before it is downloaded again</param>
    /// <returns>The path of the ZIP</returns>
    /// <exception cref="ApiException">The file can't be downloaded and nothing is cached</exception>
    /// <exception cref="OperationCanceledException">Cancelled</exception>
    public async Task<string> GetAsync(Uri url, TimeSpan? maxAge = null, CancellationToken cancellationToken = default)
    {
        var path = PathFor(url);
        var file = new FileInfo(path);
        if (file.Exists && (maxAge is null || _time.GetUtcNow() - file.LastWriteTimeUtc < maxAge))
        {
            return path;
        }

        try
        {
            await downloader.DownloadAsync(url, path, cancellationToken: cancellationToken).ConfigureAwait(false);
            return path;
        }
        catch (Exception e) when (e is HttpRequestException or IOException or UnauthorizedAccessException || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            if (file.Exists)
            {
                System.Diagnostics.Trace.TraceWarning($"Using the cached {url}: {e.Message}");
                return path;
            }

            throw new ApiException($"Couldn't get {url}: {e.Message}", e);
        }
    }

    /// <summary>Deletes the files of every other URL</summary>
    public void DeleteAllBut(Uri url)
    {
        var keep = Path.GetFileName(PathFor(url));
        try
        {
            foreach (var old in Directory.EnumerateFiles(FolderPath, "*.zip").Where(f => !Path.GetFileName(f).Equals(keep, StringComparison.OrdinalIgnoreCase)))
            {
                TryDelete(old);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning($"Couldn't clean up {FolderPath}: {e.Message}");
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning($"Couldn't delete {path}: {e.Message}");
        }
    }
}
