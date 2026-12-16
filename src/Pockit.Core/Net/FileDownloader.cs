using System.Security.Cryptography;
using Pockit.Core.Storage;

namespace Pockit.Core.Net;

/// <summary>Progress of a download</summary>
/// <param name="BytesReceived">Bytes that are written</param>
/// <param name="TotalBytes">The file size, or <see langword="null"/> when unknown</param>
/// <param name="WriteBytesPerSecond">The write speed or <see langword="null"/> while unknown</param>
public readonly record struct DownloadProgress(long BytesReceived, long? TotalBytes, double? WriteBytesPerSecond = null)
{
    public bool IsWritingSlowly => WriteBytesPerSecond < WriteSpeed.SlowBytesPerSecond;
}

public sealed class ChecksumMismatchException(string message) : Exception(message);

/// <summary>Downloads a file</summary>
public sealed class FileDownloader(HttpClient http)
{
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
            
            using var md5 = MD5.Create();
            await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var hashed = new CryptoStream(source, md5, CryptoStreamMode.Read))
            {

                var writer = new CardWriter();
                progress?.Report(new DownloadProgress(0, total));
                await writer.WriteAsync(hashed, tempPath,
                    progress is null ? null : () => progress.Report(new DownloadProgress(writer.BytesWritten, total, writer.Speed.BytesPerSecond)),
                    cancellationToken).ConfigureAwait(false);
            }

            // Check MD5
            var hash = Convert.ToHexStringLower(md5.Hash!);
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
