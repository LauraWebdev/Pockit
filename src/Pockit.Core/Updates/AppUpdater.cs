using System.Diagnostics;
using System.IO.Compression;
using Pockit.Core.Net;

namespace Pockit.Core.Updates;

/// <param name="folder">Download location</param>
public sealed class AppUpdater(FileDownloader downloader, AppInstallation installation, string folder)
{
    private const string OldExtension = ".old";
    private const string NewExtension = ".new";

    /// <returns>The file</returns>
    /// <exception cref="ArgumentException">The update has no file</exception>
    /// <exception cref="HttpRequestException">The download failed</exception>
    /// <exception cref="ChecksumMismatchException">The file checksum is wrong</exception>
    /// <exception cref="IOException">The file can't be written</exception>
    /// <exception cref="UnauthorizedAccessException">The folder can't be written</exception>
    /// <exception cref="OperationCanceledException">Canceled or timed out</exception>
    public async Task<string> DownloadAsync(AppUpdate update, IProgress<DownloadProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var file = update.File ?? throw new ArgumentException($"Pockit {update.Version} has no file for this package.", nameof(update));
        var path = Path.Combine(folder, update.Version.ToString(), file.Name);
        if (File.Exists(path) && await MatchesAsync(path, file.Checksum, cancellationToken).ConfigureAwait(false))
        {
            return path;
        }

        await downloader.DownloadAsync(file.Url, path, file.Checksum, progress, cancellationToken).ConfigureAwait(false);
        return path;
    }

    /// <summary>Installs and restarts the application</summary>
    /// <exception cref="InvalidDataException">The download has no app in it</exception>
    /// <exception cref="IOException">Installation failed</exception>
    /// <exception cref="UnauthorizedAccessException">The folder can't be written</exception>
    public ProcessStartInfo Install(string downloadedFile)
    {
        switch (installation.Kind)
        {
            case PackageKind.WindowsInstaller:
                return new ProcessStartInfo(downloadedFile) { ArgumentList = { "/SILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/UPDATE=1" } };
            case PackageKind.WindowsPortable:
                ReplacePortable(downloadedFile);
                return new ProcessStartInfo(installation.FilePath);
            case PackageKind.AppImage:
                ReplaceAppImage(downloadedFile);
                var start = new ProcessStartInfo(installation.FilePath);
                foreach (var name in (string[])["APPIMAGE", "APPDIR", "ARGV0", "OWD"])
                {
                    start.Environment.Remove(name);
                }

                return start;
            default:
                throw new InvalidOperationException($"A {installation.Kind} package can't update itself.");
        }
    }

    public void CleanUp(AppVersion current)
    {
        if (installation.Kind == PackageKind.WindowsPortable)
        {
            TryDelete(() => File.Delete(installation.FilePath + OldExtension));
        }

        if (!Directory.Exists(folder))
        {
            return;
        }

        foreach (var path in Directory.GetDirectories(folder))
        {
            if (AppVersion.TryParse(Path.GetFileName(path), out var version) && version.CompareTo(current) <= 0)
            {
                TryDelete(() => Directory.Delete(path, recursive: true));
            }
        }
    }

    private void ReplacePortable(string zipPath)
    {
        var target = installation.FilePath;
        var next = target + NewExtension;
        try
        {
            using (var zip = ZipFile.OpenRead(zipPath))
            {
                var app = zip.Entries.SingleOrDefault(e => e.FullName == "Pockit.App.exe") ?? throw new InvalidDataException($"{zipPath} has no Pockit.App.exe.");
                app.ExtractToFile(next, overwrite: true);
            }

            File.Move(target, target + OldExtension, overwrite: true);
            try
            {
                File.Move(next, target);
            }
            catch
            {
                File.Move(target + OldExtension, target);
                throw;
            }
        }
        finally
        {
            TryDelete(() => File.Delete(next));
        }
    }

    private void ReplaceAppImage(string newFile)
    {
        var target = installation.FilePath;
        var next = target + NewExtension;
        try
        {
            File.Copy(newFile, next, overwrite: true);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(next, File.GetUnixFileMode(target) | UnixFileMode.UserExecute);
            }

            File.Move(next, target, overwrite: true);
        }
        finally
        {
            TryDelete(() => File.Delete(next));
        }
    }

    private static async Task<bool> MatchesAsync(string path, FileChecksum checksum, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        using var algorithm = checksum.CreateAlgorithm();
        var hash = await algorithm.ComputeHashAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexString(hash).Equals(checksum.Hex, StringComparison.OrdinalIgnoreCase);
    }

    private static void TryDelete(Action delete)
    {
        try
        {
            delete();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"Couldn't clean up an update: {e.Message}");
        }
    }
}
