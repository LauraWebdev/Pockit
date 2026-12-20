using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pockit.Core.Api;
using Pockit.Core.Firmware;
using Pockit.Core.Net;
using Pockit.Core.Text;
using Pockit.Core.Storage;

namespace Pockit.App.ViewModels;

/// <summary>The firmware page</summary>
public sealed partial class FirmwareViewModel : ViewModelBase
{
    private readonly AnalogueFirmwareClient _client;
    private readonly FirmwareDownloader _downloader;
    private readonly Func<Uri, Task> _openUri;
    private readonly Func<string, string, string, Task<bool>> _confirm;
    private readonly Dictionary<string, FirmwareDetails> _details = new(StringComparer.Ordinal);
    private CancellationTokenSource? _downloadCancel;
    private string? _downloadingName;
    private bool _isWritingSlowly;
    private Func<Task>? _retry;
    private bool _readyDismissed;
    private Task? _firstLoad;

    public FirmwareViewModel() : this(@"E:\", new DeviceInfo("Analogue Pocket", "2.5", new FirmwareVersion(2, 5), new DateOnly(2025, 3, 18)),
        new AnalogueFirmwareClient(new CachedApiClient(new HttpClient(), new ApiCache(Path.GetTempPath()), TimeProvider.System)),
        new FirmwareDownloader(new FileDownloader(new HttpClient())), _ => Task.CompletedTask, (_, _, _) => Task.FromResult(false))
    {
        _firstLoad = Task.CompletedTask;

        var now = DateTimeOffset.Now;
        ShowReleases([
            new FirmwareRelease("3.0", new FirmwareVersion(3, 0), now.AddDays(-4), AnalogueFirmwareClient.FirmwarePage),
            new FirmwareRelease("2.7", new FirmwareVersion(2, 7), now.AddDays(-98), AnalogueFirmwareClient.FirmwarePage),
            new FirmwareRelease("2.5", new FirmwareVersion(2, 5), now.AddDays(-268), AnalogueFirmwareClient.FirmwarePage),
        ]);
        ShowLatestNotes(new FirmwareDetails("3.0", null, null, null, "54.5MB", "## General\n\n- New: Sample release note\n- Fix: Another sample note"));
    }

    /// <param name="rootPath">The storage root</param>
    /// <param name="device">The device file of the root</param>
    /// <param name="client">Reads Analogue's releases</param>
    /// <param name="downloader">Downloads and checks a firmware file</param>
    /// <param name="openUri">Opens a web page in the browser</param>
    /// <param name="confirm">Asks with a title, a message and the action, <see langword="true"/> when the user agrees</param>
    public FirmwareViewModel(string rootPath, DeviceInfo device, AnalogueFirmwareClient client, FirmwareDownloader downloader, Func<Uri, Task> openUri,
        Func<string, string, string, Task<bool>> confirm)
    {
        _client = client;
        _downloader = downloader;
        _openUri = openUri;
        _confirm = confirm;
        RootPath = rootPath;
        Installed = device.FirmwareVersion;

        var built = device.FirmwareBuildDate is { } date ? $" built {date.ToString("d", CultureInfo.CurrentCulture)}" : string.Empty;
        InstalledText = $"Installed: {Installed}{built}";
        RefreshFiles();
    }

    public string RootPath { get; }

    public FirmwareVersion Installed { get; }

    public string InstalledText { get; }

    public ObservableCollection<FirmwareReleaseViewModel> Releases { get; } = [];

    public ObservableCollection<FirmwareFileViewModel> Files { get; } = [];

    public ObservableCollection<ReleaseNoteViewModel> LatestNotes { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLatest), nameof(LatestTitle))]
    public partial FirmwareReleaseViewModel? Latest { get; private set; }

    public bool HasLatest => Latest is not null;

    public string LatestTitle => Latest is null ? "What's new" : $"What's new in {Latest.Name}";

    [ObservableProperty]
    public partial string? LatestDescription { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLatestNotesStatus))]
    public partial string? LatestNotesStatus { get; private set; }

    public bool HasLatestNotesStatus => LatestNotesStatus is not null;

    public string HistoryDescription => Releases.Count == 1 ? "1 release" : $"{Releases.Count} releases · Download an older one to go back";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckAgainCommand))]
    public partial bool IsLoading { get; private set; }

    // Download
    
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DownloadCommand), nameof(DownloadLatestCommand), nameof(CheckAgainCommand), nameof(DeleteFileCommand))]
    public partial bool IsDownloading { get; private set; }

    [ObservableProperty]
    public partial string? DownloadTitle { get; private set; }

    [ObservableProperty]
    public partial string? DownloadStatus { get; private set; }

    [ObservableProperty]
    public partial string? DownloadSizeText { get; private set; }

    [ObservableProperty]
    public partial double DownloadProgress { get; private set; }

    [ObservableProperty]
    public partial bool IsProgressIndeterminate { get; private set; }

    // Message bars

    [ObservableProperty]
    public partial bool IsErrorOpen { get; set; }

    [ObservableProperty]
    public partial string? ErrorTitle { get; private set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRetry))]
    public partial string? RetryText { get; private set; }

    public bool CanRetry => RetryText is not null;

    public NoticeViewModel Notice { get; } = new();

    [ObservableProperty]
    public partial bool IsReadyOpen { get; set; }

    [ObservableProperty]
    public partial string? ReadyMessage { get; private set; }

    [ObservableProperty]
    public partial bool IsStaleOpen { get; set; }

    [ObservableProperty]
    public partial string? StaleMessage { get; private set; }

    // Status
    
    public FirmwareFileViewModel? ReadyFile => Files.FirstOrDefault(f => f.File.IsNewerThan(Installed) == true);

    public bool IsUpdateAvailable => Latest?.Release.Version is { } latest && latest.CompareTo(Installed) > 0;

    public string Headline
    {
        get
        {
            if (IsDownloading)
            {
                return $"Getting firmware {_downloadingName} ready";
            }

            if (ReadyFile?.File.Version is { } ready)
            {
                return $"Firmware {ready} is ready to install";
            }

            if (Latest is null)
            {
                return IsLoading ? "Checking for updates" : "Couldn't check for updates";
            }

            return IsUpdateAvailable ? $"Firmware {Latest.Name} is available" : "Your Pocket is up to date";
        }
    }

    public bool IsCheckIcon => !IsDownloading && (ReadyFile is not null || (Latest is not null && !IsUpdateAvailable));

    public bool IsUpdateIcon => !IsCheckIcon;

    public bool ShowDownloadLatest => !IsDownloading && ReadyFile is null && IsUpdateAvailable;

    public bool ShowCheckAgain => !IsDownloading && !IsLoading && !ShowDownloadLatest;

    public bool HasFiles => Files.Count > 0;

    public Task EnsureLoadedAsync() => _firstLoad ??= LoadAsync(refresh: false);

    /// <summary>Reads the files on the card and Analogue's releases</summary>
    /// <param name="refresh">Fetch even with a fresh cache</param>
    public async Task LoadAsync(bool refresh)
    {
        if (IsLoading)
        {
            return;
        }

        IsLoading = true;
        RefreshFiles();
        UpdateStatus();
        try
        {
            var result = await _client.GetReleasesAsync(refresh);
            ShowReleases(result.Value);

            IsStaleOpen = result.IsStale;
            StaleMessage = result.IsStale ? $"Pockit couldn't reach Analogue, so this list is from {result.FetchedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)}." : null;
            if (_retry == RetryLoad)
            {
                CloseError();
            }
        }
        catch (ApiException)
        {
            ShowError("Can't reach Analogue", "Pockit couldn't load the firmware releases. Check your internet connection and try again.", "Try again", RetryLoad);
        }
        finally
        {
            IsLoading = false;
            UpdateStatus();
        }

        await LoadLatestNotesAsync();
    }

    partial void OnIsReadyOpenChanged(bool value)
    {
        // Closed by the user
        if (!value && ReadyFile is not null)
        {
            _readyDismissed = true;
        }
    }

    partial void OnIsErrorOpenChanged(bool value)
    {
        if (!value)
        {
            _retry = null;
        }
    }

    [RelayCommand(CanExecute = nameof(CanCheckAgain))]
    private Task CheckAgainAsync() => LoadAsync(refresh: true);

    private bool CanCheckAgain() => !IsLoading && !IsDownloading;

    [RelayCommand(CanExecute = nameof(CanDownload))]
    private Task DownloadLatestAsync() => Latest is null ? Task.CompletedTask : DownloadAsync(Latest);

    [RelayCommand(CanExecute = nameof(CanDownload))]
    private async Task DownloadAsync(FirmwareReleaseViewModel? release)
    {
        if (release is null || IsDownloading)
        {
            return;
        }

        CloseError();
        _downloadingName = release.Name;
        DownloadTitle = $"Firmware {release.Name}";
        DownloadStatus = $"Downloading to {RootPath}";
        _isWritingSlowly = false;
        DownloadSizeText = null;
        DownloadProgress = 0;
        IsProgressIndeterminate = false;
        IsDownloading = true;
        UpdateStatus();

        using var cancel = new CancellationTokenSource();
        _downloadCancel = cancel;
        try
        {
            var details = await GetDetailsAsync(release.Name, cancel.Token);
            if (!details.CanDownload)
            {
                ShowError($"Firmware {release.Name} can't be downloaded", "Analogue doesn't offer a file for this release. Choose another release, or open Analogue's firmware page.");
                return;
            }

            // Progress arrives on this thread; ignore reports that come in after the download ended
            var progress = new Progress<DownloadProgress>(p =>
            {
                if (_downloadCancel == cancel)
                {
                    ShowProgress(p);
                }
            });

            await _downloader.DownloadAsync(details, RootPath, progress, cancel.Token);
            _readyDismissed = false;
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            // Cancelled by the user; the downloader left nothing on the card
        }
        catch (ChecksumMismatchException)
        {
            ShowError("The file is damaged", "Its checksum doesn't match Analogue's.", "Download again", () => DownloadAsync(release));
        }
        catch (Exception e) when (e is ApiException or HttpRequestException or OperationCanceledException)
        {
            ShowError($"Can't download firmware {release.Name}", "Pockit couldn't reach Analogue. Check your internet connection and try again.", "Try again", () => DownloadAsync(release));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowError("Can't save to the card", $"Pockit couldn't write to {RootPath}. Check that the card is inserted, isn't write-protected and has enough free space.", "Try again", () => DownloadAsync(release));
        }
        finally
        {
            _downloadCancel = null;
            IsDownloading = false;
            RefreshFiles();
            UpdateStatus();
        }
    }

    private bool CanDownload() => !IsDownloading;

    [RelayCommand]
    private void CancelDownload() => _downloadCancel?.Cancel();

    [RelayCommand]
    private Task RetryAsync() => _retry?.Invoke() ?? Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanDeleteFile))]
    private async Task DeleteFileAsync(FirmwareFileViewModel? file)
    {
        if (file is null || !await _confirm($"Delete {file.FileName}?", $"Pockit deletes {file.FileName} from the card. You can download it again later.", "Delete"))
        {
            return;
        }

        try
        {
            File.Delete(file.File.FilePath);
            Notice.Show($"Deleted {file.FileName}", "It's no longer on the card.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowError("Can't delete the file", $"Pockit couldn't delete {file.FileName}. Check that the card is inserted and isn't write-protected, then try again.");
        }

        RefreshFiles();
        UpdateStatus();
    }

    private bool CanDeleteFile() => !IsDownloading;

    [RelayCommand]
    private Task OpenAnaloguePageAsync() => _openUri(AnalogueFirmwareClient.FirmwarePage);

    private Task RetryLoad() => LoadAsync(refresh: true);

    private void ShowReleases(IReadOnlyList<FirmwareRelease> releases)
    {
        Releases.Clear();
        foreach (var release in releases.Where(r => !r.IsBeta))
        {
            Releases.Add(new FirmwareReleaseViewModel(release, release.Version == Installed, DownloadCommand, LoadNotesAsync));
        }

        if (Latest?.Name != Releases.FirstOrDefault()?.Name)
        {
            LatestNotes.Clear();
            LatestDescription = null;
        }

        Latest = Releases.FirstOrDefault();
        LatestDescription ??= Latest is null ? null : $"Released {Latest.DateText}";
        OnPropertyChanged(nameof(HistoryDescription));
    }

    private async Task LoadLatestNotesAsync()
    {
        if (Latest is not { } latest || LatestNotes.Count > 0)
        {
            return;
        }

        LatestNotesStatus = "Loading release notes";
        try
        {
            var details = await GetDetailsAsync(latest.Name, CancellationToken.None);
            if (Latest == latest)
            {
                ShowLatestNotes(details);
            }
        }
        catch (ApiException)
        {
            LatestNotesStatus = "Couldn't load the release notes. Check your internet connection and choose \"Check again\".";
        }
    }

    private void ShowLatestNotes(FirmwareDetails details)
    {
        LatestNotes.Clear();
        foreach (var block in MarkdownBlocks.Parse(details.ReleaseNotes))
        {
            LatestNotes.Add(new ReleaseNoteViewModel(block));
        }

        var size = string.IsNullOrWhiteSpace(details.FileSize) ? string.Empty : $" · {details.FileSize}";
        LatestDescription = Latest is null ? null : $"Released {Latest.DateText}{size}";
        LatestNotesStatus = LatestNotes.Count == 0 ? "Analogue published no notes for this release." : null;
    }

    private async Task LoadNotesAsync(FirmwareReleaseViewModel release)
    {
        release.NotesStatus = "Loading release notes";
        try
        {
            var details = await GetDetailsAsync(release.Name, CancellationToken.None);
            release.Notes.Clear();
            foreach (var block in MarkdownBlocks.Parse(details.ReleaseNotes))
            {
                release.Notes.Add(new ReleaseNoteViewModel(block));
            }

            release.NotesStatus = release.Notes.Count == 0 ? "Analogue published no notes for this release." : null;
        }
        catch (ApiException)
        {
            release.NotesStatus = "Couldn't load the release notes. Check your internet connection and try again.";
        }
    }

    private async Task<FirmwareDetails> GetDetailsAsync(string name, CancellationToken cancellationToken)
    {
        if (_details.TryGetValue(name, out var details))
        {
            return details;
        }

        details = (await _client.GetDetailsAsync(name, cancellationToken)).Value;
        _details[name] = details;
        return details;
    }

    private void ShowProgress(DownloadProgress progress)
    {
        if (progress.IsWritingSlowly && !_isWritingSlowly)
        {
            _isWritingSlowly = true;
            DownloadStatus = $"{RootPath} has a slow write speed. A common reason is a bad USB cable, try another cable or USB port.";
        }

        if (progress.TotalBytes is > 0 and var total)
        {
            IsProgressIndeterminate = false;
            DownloadProgress = 100.0 * progress.BytesReceived / total;
            DownloadSizeText = $"{MainViewModel.FormatBytes(progress.BytesReceived)} of {MainViewModel.FormatBytes(total)}";
        }
        else
        {
            IsProgressIndeterminate = true;
            DownloadSizeText = MainViewModel.FormatBytes(progress.BytesReceived);
        }
    }

    private void RefreshFiles()
    {
        IReadOnlyList<FirmwareUpdate> found;
        try
        {
            found = FirmwareUpdate.Discover(RootPath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            found = []; // card removed or unreadable
        }

        Files.Clear();
        foreach (var file in found.OrderByDescending(f => f.Version ?? default))
        {
            Files.Add(new FirmwareFileViewModel(file, DeleteFileCommand));
        }

        var ready = ReadyFile?.File.Version;
        ReadyMessage = ready is null ? null : $"Eject the card, put it in your Pocket and turn it on. The Pocket installs firmware {ready} when it starts.";
        IsReadyOpen = ready is not null && !_readyDismissed;
    }

    private void ShowError(string title, string message, string? retryText = null, Func<Task>? retry = null)
    {
        ErrorTitle = title;
        ErrorMessage = message;
        RetryText = retry is null ? null : retryText;
        IsErrorOpen = true;
        _retry = retry;
    }

    private void CloseError()
    {
        IsErrorOpen = false;
        _retry = null;
    }

    private void UpdateStatus()
    {
        OnPropertyChanged(nameof(Headline));
        OnPropertyChanged(nameof(IsCheckIcon));
        OnPropertyChanged(nameof(IsUpdateIcon));
        OnPropertyChanged(nameof(ShowDownloadLatest));
        OnPropertyChanged(nameof(ShowCheckAgain));
        OnPropertyChanged(nameof(HasFiles));
    }
}
