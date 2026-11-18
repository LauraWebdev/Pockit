using System.Security.Cryptography;

namespace Pockit.Core.Net;

/// <summary>Progress of a download</summary>
/// <param name="TotalBytes">The file size, or <see langword="null"/> when unknown</param>
public readonly record struct DownloadProgress(long BytesReceived, long? TotalBytes);

public sealed class ChecksumMismatchException(string message) : Exception(message);

/// <summary>Downloads a file</summary>
public sealed class FileDownloader(HttpClient http)
{
    private const int BufferSize = 81920;

    /// <param name="url">The file to download</param>
    /// <param name="targetPath">Target location. An existing file is replaced</param>
    /// <param name="expectedMd5">The MD5 as hex, or <see langword="null"/> to skip the check</param>
    /// <exception cref="HttpRequestException">The download failed</exception>
    /// <exception cref="ChecksumMismatchException">The file doesn't match <paramref name="expectedMd5"/></exception>
    /// <exception cref="IOException">The file can't be written</exception>
    /// <exception cref="UnauthorizedAccessException">The folder can't be written</exception>
    /// <exception cref="OperationCanceledException">Canceled or timed out</exception>
    public async Task DownloadAsync(Uri url, string targetPath, string? expectedMd5 = null, IProgress<DownloadProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var folder = Path.GetDirectoryName(targetPath)!;
        Directory.CreateDirectory(folder);

        // Download as temp first
        var tempPath = Path.Combine(folder, $".{Path.GetFileName(targetPath)}.download");
        try
        {
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength;
            
            using var md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
            await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var target = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, useAsync: true))
            {
                var buffer = new byte[BufferSize];
                long received = 0;
                progress?.Report(new DownloadProgress(0, total));

                int read;
                while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    md5.AppendData(buffer, 0, read);
                    received += read;
                    progress?.Report(new DownloadProgress(received, total));
                }
            }

            // Check MD5
            var hash = Convert.ToHexStringLower(md5.GetHashAndReset());
            if (expectedMd5 is not null && !string.Equals(hash, expectedMd5, StringComparison.OrdinalIgnoreCase))
            {
                throw new ChecksumMismatchException($"{Path.GetFileName(targetPath)} has the MD5 {hash}, expected {expectedMd5}.");
            }

            File.Move(tempPath, targetPath, overwrite: true);
        }
        finally
        {
            TryDelete(tempPath);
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
