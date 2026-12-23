using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pockit.Core.Api;
using Pockit.Core.GitHub;
using Pockit.Core.Net;
using Pockit.Core.Updates;

namespace Pockit.App.ViewModels;

public enum UpdateState
{
    Unknown,
    Checking,
    UpToDate,
    Available,
    Downloading,
    Ready,
    Installing,
}

/// <param name="OpenUri">Opens a web page in the browser</param>
/// <param name="Restart">Starts the new version or the installer</param>
public sealed record UpdateServices(AppUpdateClient Client, AppUpdater Updater, AppInstallation Installation, AppVersion Current, TimeProvider Time,
    Func<Uri, Task> OpenUri, Action<ProcessStartInfo> Restart);

public sealed partial class UpdateViewModel : PageViewModel
{
    private readonly UpdateServices _services;
    private readonly HashSet<object> _writers = [];
    private Func<Task>? _retry;
    private DateTimeOffset _checkedAt;

    public UpdateViewModel() : this(DesignServices())
    {
    }

    public UpdateViewModel(UpdateServices services) : base(Path.GetDirectoryName(services.Installation.FilePath) ?? string.Empty, new NoticeViewModel())
    {
        _services = services;
        Download.PropertyChanged += (_, _) => OnPropertyChanged(nameof(Description));
    }

    public DownloadViewModel Download { get; } = new();

    public ObservableCollection<ReleaseNoteViewModel> Notes { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title), nameof(Description), nameof(CanInstall), nameof(HasUpdate), nameof(HasNotes), nameof(ShowUpdate), nameof(ShowDownloadPage))]
    public partial AppUpdate? Update { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title), nameof(Description), nameof(IsDownloading), nameof(ShowCheck), nameof(ShowUpdate), nameof(ShowDownloadPage), nameof(ShowRestart), nameof(ShowStartUpdate))]
    [NotifyCanExecuteChangedFor(nameof(CheckCommand))]
    public partial UpdateState State { get; private set; }

    public bool IsCardBusy => _writers.Count > 0;

    public bool HasUpdate => Update is not null;

    public bool HasNotes => Notes.Count > 0;

    public bool CanInstall => Update?.File is not null && _services.Installation.CanUpdateItself;

    public bool IsDownloading => State == UpdateState.Downloading;

    public bool ShowCheck => State is UpdateState.Unknown or UpdateState.UpToDate;

    public bool ShowUpdate => State == UpdateState.Available && CanInstall;

    public bool ShowDownloadPage => State == UpdateState.Available && !CanInstall;

    public bool ShowRestart => State == UpdateState.Ready;

    public bool ShowStartUpdate => State is UpdateState.Available or UpdateState.Ready;

    public string Title => State switch
    {
        UpdateState.Checking => "Checking for updates",
        UpdateState.UpToDate => $"Pockit {_services.Current} is up to date",
        UpdateState.Available => $"Pockit {Update?.Version} is available",
        UpdateState.Downloading => $"Downloading Pockit {Update?.Version}",
        UpdateState.Ready => $"Pockit {Update?.Version} is ready to install",
        UpdateState.Installing => $"Installing Pockit {Update?.Version}",
        _ => $"Pockit {_services.Current}",
    };

    public string? Description => State switch
    {
        UpdateState.Unknown => "Not checked yet",
        UpdateState.UpToDate => $"Checked {RelativeDate.Long(_checkedAt.ToLocalTime(), _services.Time.GetLocalNow().Date)}",
        UpdateState.Available when CanInstall => MainViewModel.FormatBytes(Update!.File!.Size),
        UpdateState.Available => ManualText,
        UpdateState.Downloading => Download.SizeText,
        UpdateState.Ready when IsCardBusy => "You can restart when Pockit is done writing to the card",
        UpdateState.Ready or UpdateState.Installing => "Pockit closes, updates itself and opens again",
        _ => null,
    };

    private string ManualText => _services.Installation.Kind == PackageKind.Flatpak
        ? "Download the new .flatpak file and install it manually"
        : "Download the new version and install it manually";

    public void ShowUpdated() => Notice.Show($"Updated to Pockit {_services.Current}", "You can read what changed in the release notes.");

    public Task CheckInBackgroundAsync() => CheckAsync(refresh: false);

    [RelayCommand(CanExecute = nameof(ShowCheck))]
    private Task CheckAsync() => CheckAsync(refresh: true);

    private async Task CheckAsync(bool refresh)
    {
        if (!ShowCheck)
        {
            return;
        }

        var before = State;
        IsErrorOpen = false;
        State = UpdateState.Checking;
        try
        {
            var result = await _services.Client.CheckAsync(refresh);
            _checkedAt = result.CheckedAt;
            ReleaseNoteViewModel.Show(Notes, result.Update?.Notes);
            Update = result.Update;
            State = Update is null ? UpdateState.UpToDate : UpdateState.Available;
            if (refresh && result.IsStale)
            {
                ShowCheckError();
            }
        }
        catch (ApiException e)
        {
            Trace.TraceWarning(e.Message);
            State = before;
            if (refresh)
            {
                ShowCheckError();
            }
        }
    }

    private void ShowCheckError() => ShowError("Can't check for updates", "Check your internet connection and try again.", () => CheckAsync(refresh: true));

    [RelayCommand]
    private Task RetryAsync() => _retry?.Invoke() ?? Task.CompletedTask;

    [RelayCommand]
    private Task OpenDownloadPageAsync() => _services.OpenUri(Update?.PageUrl ?? AppUpdateClient.LatestReleasePage);

    [RelayCommand]
    private Task OpenCurrentNotesAsync() => _services.OpenUri(AppUpdateClient.ReleasePage(_services.Current));

    private void ShowError(string title, string message, Func<Task> retry)
    {
        _retry = retry;
        base.ShowError(title, message);
    }

    private static UpdateServices DesignServices()
    {
        var http = new HttpClient();
        var installation = new AppInstallation(PackageKind.Unknown, "Pockit.App.exe");
        var current = new AppVersion(1, 0, 0);
        var api = new CachedApiClient(http, new ApiCache(Path.GetTempPath()), TimeProvider.System);
        return new UpdateServices(new AppUpdateClient(new GitHubClient(api, () => null), installation, current),
            new AppUpdater(new FileDownloader(http), installation, Path.GetTempPath()), installation, current, TimeProvider.System, _ => Task.CompletedTask, _ => { });
    }
}
