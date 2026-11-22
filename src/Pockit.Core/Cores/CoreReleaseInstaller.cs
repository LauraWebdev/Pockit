using Pockit.Core.Net;
using Pockit.Core.Storage;

namespace Pockit.Core.Cores;

/// <summary>Progress of installing a release</summary>
/// <param name="Download">The ZIP download, or <see langword="null"/> when done</param>
/// <param name="Install">Copying files, or <see langword="null"/> while downloading</param>
public readonly record struct ReleaseInstallProgress(DownloadProgress? Download, InstallProgress? Install);

/// <summary>Downloads a release and installs it</summary>
/// <param name="tempFolder">Temp folder while installing</param>
public sealed class CoreReleaseInstaller(FileDownloader downloader, string tempFolder)
{
    /// <summary>Downloads and opens a release</summary>
    /// <exception cref="HttpRequestException">The download failed</exception>
    /// <exception cref="InvalidDataException">The download isn't a ZIP</exception>
    /// <exception cref="OperationCanceledException">Cancelled or timed out</exception>
    public async Task<CorePackage> DownloadAsync(PocketPaths paths, CoreRelease release, IProgress<DownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var zip = Path.Combine(tempFolder, $"{Guid.NewGuid():N}.zip");
        await downloader.DownloadAsync(release.DownloadUrl, zip, progress: progress, cancellationToken: cancellationToken).ConfigureAwait(false);
        try
        {
            var stream = new FileStream(zip, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 4096, FileOptions.DeleteOnClose);
            return CorePackage.Open(stream, paths);
        }
        catch
        {
            File.Delete(zip);
            throw;
        }
    }

    /// <summary>Downloads a release and installs the files</summary>
    /// <exception cref="HttpRequestException">The download failed</exception>
    /// <exception cref="InvalidDataException">The download isn't a ZIP</exception>
    /// <exception cref="IOException">The card can't be written</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be written</exception>
    /// <exception cref="OperationCanceledException">Canceled or timed out</exception>
    public async Task<InstallResult> InstallAsync(PocketPaths paths, CoreRelease release, IProgress<ReleaseInstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var download = progress is null ? null : new InlineProgress<DownloadProgress>(p => progress.Report(new ReleaseInstallProgress(p, null)));
        using var package = await DownloadAsync(paths, release, download, cancellationToken).ConfigureAwait(false);

        var selected = package.Files.Where(f => f.SelectedByDefault).Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var install = progress is null ? null : new InlineProgress<InstallProgress>(p => progress.Report(new ReleaseInstallProgress(null, p)));
        return await CoreInstaller.InstallAsync(paths, package, selected, new InstallOptions(), install, cancellationToken).ConfigureAwait(false);
    }

    private sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}
