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

public enum ChecksumKind
{
    Md5,
    Sha256,
}

/// <param name="Hex">The checksum</param>
public sealed record FileChecksum(ChecksumKind Kind, string Hex)
{
    internal HashAlgorithm CreateAlgorithm() => Kind == ChecksumKind.Md5 ? MD5.Create() : SHA256.Create();
}

/// <summary>Downloads a file</summary>
public sealed class FileDownloader(HttpClient http)
{
    /// <param name="url">The file to download</param>
    /// <param name="targetPath">Target location. An existing file is replaced</param>
    /// <param name="checksum">The correct checksum or <see langword="null"/> to skip the check</param>
    /// <exception cref="HttpRequestException">The download failed</exception>
    /// <exception cref="ChecksumMismatchException">The file doesn't match <paramref name="checksum"/></exception>
    /// <exception cref="IOException">The file can't be written</exception>
    /// <exception cref="UnauthorizedAccessException">The folder can't be written</exception>
    /// <exception cref="OperationCanceledException">Canceled or timed out</exception>
    public async Task DownloadAsync(Uri url, string targetPath, FileChecksum? checksum = null, IProgress<DownloadProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        // Download as temp first
        await SafeFile.WriteThroughTempAsync(targetPath, async tempPath =>
        {
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength;

            using var algorithm = (checksum ?? new FileChecksum(ChecksumKind.Sha256, string.Empty)).CreateAlgorithm();
            await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var hashed = new CryptoStream(source, algorithm, CryptoStreamMode.Read))
            {
                var writer = new CardWriter();
                progress?.Report(new DownloadProgress(0, total));
                await writer.WriteAsync(hashed, tempPath,
                    progress is null ? null : () => progress.Report(new DownloadProgress(writer.BytesWritten, total, writer.Speed.BytesPerSecond)),
                    cancellationToken).ConfigureAwait(false);
            }

            var hash = Convert.ToHexStringLower(algorithm.Hash!);
            if (checksum is not null && !string.Equals(hash, checksum.Hex, StringComparison.OrdinalIgnoreCase))
            {
                throw new ChecksumMismatchException($"{Path.GetFileName(targetPath)} has the {checksum.Kind} {hash}, expected {checksum.Hex}.");
            }
        }).ConfigureAwait(false);
    }
}
