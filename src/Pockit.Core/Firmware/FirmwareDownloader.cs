using Pockit.Core.Net;

namespace Pockit.Core.Firmware;

/// <summary>Downloads a firmware file into a storage root and checks its MD5</summary>
public sealed class FirmwareDownloader(FileDownloader downloader)
{
    /// <returns>The full path to the firmware file</returns>
    /// <exception cref="ArgumentException">Analogue offers no file for this release or the file name isn't safe</exception>
    /// <exception cref="HttpRequestException">The download failed</exception>
    /// <exception cref="ChecksumMismatchException">The file doesn't match the checksum</exception>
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
        await downloader.DownloadAsync(details.DownloadUrl!, finalPath, details.Md5 is { } md5 ? new FileChecksum(ChecksumKind.Md5, md5) : null, progress, cancellationToken).ConfigureAwait(false);
        return finalPath;
    }
}
