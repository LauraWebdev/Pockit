using System.Security.Cryptography;

namespace Pockit.Core.Firmware;

/// <summary>Progress of <see cref="FirmwareDownloader.DownloadAsync"/></summary>
/// <param name="TotalBytes">The file size, or <see langword="null"/> when the server doesn't say</param>
public readonly record struct DownloadProgress(long BytesReceived, long? TotalBytes);

/// <summary>The downloaded file doesn't match Analogue's checksum</summary>
public sealed class FirmwareChecksumException(string message) : Exception(message);

/// <summary>Downloads a firmware file into a storage root and checks its MD5</summary>
public sealed class FirmwareDownloader(HttpClient http)
{
    private const int BufferSize = 81920;

    /// <returns>The full path to the firmware file</returns>
    /// <exception cref="ArgumentException">Analogue offers no file for this release or the file name isn't safe</exception>
    /// <exception cref="HttpRequestException">The download failed</exception>
    /// <exception cref="FirmwareChecksumException">The file doesn't match the checksum</exception>
    /// <exception cref="IOException">The file can't be written</exception>
    /// <exception cref="UnauthorizedAccessException">The root can't be written</exception>
    /// <exception cref="OperationCanceledException">Cancelled or timed out</exception>
    public async Task<string> DownloadAsync(FirmwareDetails details, string rootPath, IProgress<DownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!details.CanDownload)
        {
            throw new ArgumentException($"Firmware {details.Name} has no file that can be downloaded.", nameof(details));
        }

        var finalPath = Path.Combine(rootPath, details.FileName!);

        // The dot keeps the temp file from matching pocket_firmware_*.bin
        var tempPath = Path.Combine(rootPath, $".{details.FileName}.download");
        try
        {
            using var response = await http.GetAsync(details.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength;

            // Download firmware to a temp file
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

            // Check hashes
            var hash = Convert.ToHexStringLower(md5.GetHashAndReset());
            if (!string.Equals(hash, details.Md5, StringComparison.OrdinalIgnoreCase))
            {
                throw new FirmwareChecksumException($"{details.FileName} has the MD5 {hash}, expected {details.Md5}.");
            }

            // Okay, safe to move to final location
            File.Move(tempPath, finalPath, overwrite: true);
            return finalPath;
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
