using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pockit.Core.Api;
using Pockit.Core.Cores;
using Pockit.Core.GitHub;
using Pockit.Core.Platforms;
using Pockit.Core.Text;

namespace Pockit.App.ViewModels;

/// <summary>The detail page of a core</summary>
public sealed partial class CoreDetailViewModel : ViewModelBase
{
    private const int CollapsedFileCount = 6;
    private const string DefaultErrorTitle = "Something went wrong";

    private readonly CoresViewModel _owner;
    private IReadOnlyList<RequiredFileViewModel> _allFiles = [];

    public CoreDetailViewModel() : this(new CoresViewModel(), "jotego.jtcps1")
    {
    }

    public CoreDetailViewModel(CoresViewModel owner, string coreId)
    {
        _owner = owner;
        CoreId = coreId;
        Title = coreId;
    }

    public string CoreId { get; }

    public CoreOperationViewModel Operation => _owner.Operation;

    public InstalledCoreStatus? Status { get; private set; }

    public CatalogCore? Catalog { get; private set; }

    public bool IsInstalled => Status is not null;

    public bool IsRemote => !IsInstalled;

    [ObservableProperty]
    public partial string Title { get; private set; }

    [ObservableProperty]
    public partial string? Headline { get; private set; }

    [ObservableProperty]
    public partial string? Subtitle { get; private set; }

    [ObservableProperty]
    public partial Bitmap? Image { get; private set; }

    public string Initials => new(Title.Where(char.IsLetterOrDigit).Take(3).ToArray());

    public ObservableCollection<CoreTagViewModel> Tags { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPrimaryAction))]
    public partial string? PrimaryActionText { get; private set; }

    public bool HasPrimaryAction => PrimaryActionText is not null;

    public bool CanHide => IsRemote && Catalog is not null;

    public bool HasReleases => Releases.Count > 0;

    [ObservableProperty]
    public partial bool IsReleasesExpanded { get; set; }

    // Message bars

    [ObservableProperty]
    public partial bool IsMissingFilesOpen { get; set; }

    [ObservableProperty]
    public partial string? MissingFilesTitle { get; private set; }

    [ObservableProperty]
    public partial string? MissingFilesMessage { get; private set; }

    [ObservableProperty]
    public partial bool IsWarningOpen { get; set; }

    [ObservableProperty]
    public partial string? WarningTitle { get; private set; }

    [ObservableProperty]
    public partial string? WarningMessage { get; private set; }

    [ObservableProperty]
    public partial bool IsLicenseOpen { get; set; }

    [ObservableProperty]
    public partial string? LicenseMessage { get; private set; }

    [ObservableProperty]
    public partial bool IsErrorOpen { get; set; }

    [ObservableProperty]
    public partial string ErrorTitle { get; private set; } = DefaultErrorTitle;

    [ObservableProperty]
    public partial string? ErrorMessage { get; private set; }

    // About

    [ObservableProperty]
    public partial string? Description { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBanner))]
    public partial Bitmap? Banner { get; private set; }

    public bool HasBanner => Banner is not null;

    // AI check

    [ObservableProperty]
    public partial CoreAiViewModel Ai { get; private set; } = CoreAiViewModel.Unknown;

    public ObservableCollection<CoreFactViewModel> Facts { get; } = [];

    public ObservableCollection<CoreFeatureViewModel> Features { get; } = [];

    // Required files

    public ObservableCollection<RequiredFileViewModel> Files { get; } = [];

    [ObservableProperty]
    public partial string? FilesSummary { get; private set; }

    [ObservableProperty]
    public partial bool HasFiles { get; private set; }

    [ObservableProperty]
    public partial bool CanShowAllFiles { get; private set; }

    public string ShowAllFilesText => $"Show all {_allFiles.Count} files";

    // On the Pocket

    [ObservableProperty]
    public partial CoreSettingsSectionViewModel? CoreSettings { get; private set; }

    [ObservableProperty]
    public partial CoreInputsSectionViewModel? Inputs { get; private set; }

    [ObservableProperty]
    public partial DisplayModesSectionViewModel? DisplayModes { get; private set; }

    // README

    public ObservableCollection<ReleaseNoteViewModel> Readme { get; } = [];

    [ObservableProperty]
    public partial string? ReadmeStatus { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ReadmeButtonText))]
    public partial bool IsReadmeExpanded { get; set; }

    public string ReadmeButtonText => IsReadmeExpanded ? "Show less" : "Show full README";

    [ObservableProperty]
    public partial string? ReadmeSource { get; private set; }

    [ObservableProperty]
    public partial Uri? ReadmeUrl { get; private set; }

    public bool HasReadme => Readme.Count > 0;

    public bool IsReadmeVisible => Catalog?.Repository is { IsGitHub: true };

    // Releases

    public ObservableCollection<CoreReleaseViewModel> Releases { get; } = [];

    [ObservableProperty]
    public partial string? ReleasesDescription { get; private set; }

    // Related

    public ObservableCollection<CoreLinkViewModel> Links { get; } = [];

    public bool HasLinks => Links.Count > 0;

    public string UninstallMessage => $"{Title} and its presets and settings will be uninstalled.";

    public async Task LoadAsync()
    {
        Status = _owner.InstalledStatus.FirstOrDefault(s => s.Core.Id.Equals(CoreId, StringComparison.OrdinalIgnoreCase));
        Catalog = Status?.Catalog ?? _owner.Catalog.FirstOrDefault(c => c.Id.Equals(CoreId, StringComparison.OrdinalIgnoreCase));
        OnPropertyChanged(nameof(IsInstalled));
        OnPropertyChanged(nameof(IsRemote));
        OnPropertyChanged(nameof(CanHide));
        OnPropertyChanged(nameof(IsReadmeVisible));
        HideCommand.NotifyCanExecuteChanged();
        UninstallCommand.NotifyCanExecuteChanged();
        OpenFolderCommand.NotifyCanExecuteChanged();

        Ai = _owner.AiOf(CoreId, Catalog, Status?.Core.Updaters);
        ShowHeader();
        ShowAbout();
        ShowLinks();
        ShowReleases(null);
        Image = await _owner.Services.Images.GetAsync(_owner.Paths, CoreId, IsInstalled);
        Banner = PlatformId is { } platformId ? await _owner.Services.Images.GetPlatformAsync(_owner.Paths, platformId) : null;

        if (IsInstalled)
        {
            await LoadRequiredFilesAsync();
            await LoadOnThePocketAsync();
        }

        await LoadGitHubAsync();
    }

    [RelayCommand]
    private async Task PrimaryActionAsync()
    {
        if (Catalog is not null)
        {
            await InstallAsync(Catalog.Latest);
        }
    }

    [RelayCommand]
    private async Task InstallReleaseAsync(CoreReleaseViewModel? release)
    {
        if (release is not null)
        {
            await InstallAsync(release.Release);
        }
    }

    [RelayCommand]
    private void ShowOlderVersions() => IsReleasesExpanded = true;

    [RelayCommand(CanExecute = nameof(IsInstalled))]
    private Task OpenFolderAsync() => _owner.Services.OpenFolder(_owner.Paths.Core(CoreId));

    [RelayCommand(CanExecute = nameof(IsInstalled))]
    private async Task UninstallAsync()
    {
        IsErrorOpen = false;
        if (await _owner.UninstallAsync(CoreId, ShowError))
        {
            await LoadAsync();

            if (Catalog is null)
            {
                _owner.Host?.CloseSubPage(this);
            }
        }
    }

    [RelayCommand(CanExecute = nameof(IsInstalled))]
    private async Task ConfirmUninstallAsync()
    {
        if (await _owner.Services.Dialogs.ConfirmAsync($"Uninstall {Title}?", $"{UninstallMessage} Your games, saves and BIOS files stay on the card.", "Uninstall"))
        {
            await UninstallAsync();
        }
    }

    [RelayCommand(CanExecute = nameof(CanHide))]
    private void Hide()
    {
        _owner.Hide(CoreId);
        _owner.Host?.CloseSubPage(this);
    }

    [RelayCommand]
    private Task OpenAiCheckAsync() => _owner.Services.OpenUri(AiCheckClient.AboutUrl);

    [RelayCommand]
    private Task OpenLinkAsync(Uri? url) => url is null ? Task.CompletedTask : _owner.Services.OpenUri(url);

    [RelayCommand]
    private Task CheckFilesAgainAsync() => LoadRequiredFilesAsync();

    [RelayCommand]
    private Task OpenAssetsFolderAsync()
    {
        var missing = _allFiles.FirstOrDefault(f => f.IsMissing) ?? _allFiles.FirstOrDefault();
        if (missing is null)
        {
            return Task.CompletedTask;
        }

        var folder = _owner.Paths.Resolve(missing.File.Folder);
        Directory.CreateDirectory(folder);
        return _owner.Services.OpenFolder(folder);
    }

    [RelayCommand]
    private void ShowAllFiles()
    {
        Files.Clear();
        foreach (var file in _allFiles)
        {
            Files.Add(file);
        }

        CanShowAllFiles = false;
    }

    [RelayCommand]
    private void ToggleReadme() => IsReadmeExpanded = !IsReadmeExpanded;

    private async Task InstallAsync(CoreRelease release)
    {
        if (Catalog is null)
        {
            return;
        }

        IsErrorOpen = false;
        await _owner.InstallReleaseAsync(Catalog, release, ShowError);
        await LoadAsync();
    }

    private string? PlatformId => Status?.Core.Metadata.MainPlatformId ?? Catalog?.Latest.Metadata.MainPlatformId;

    private void ShowHeader()
    {
        var core = Status?.Core;
        var platformId = PlatformId;
        var platform = platformId is not null && _owner.Platforms.TryGetValue(platformId, out var p) ? p : null;
        Title = platform?.DisplayName ?? core?.Name ?? Catalog?.Name ?? CoreId;
        OnPropertyChanged(nameof(Initials));
        OnPropertyChanged(nameof(UninstallMessage));

        var author = core?.Author ?? Catalog?.Author;
        Subtitle = core is not null
            ? $"{CoreId} · v{core.Metadata.Version?.TrimStart('v')} installed · by {author}"
            : Catalog is not null ? $"{CoreId} · v{Catalog.Latest.Version.TrimStart('v')} · by {author}" : CoreId;

        Tags.Clear();
        var hints = Status?.Hints ?? (Catalog is null ? CoreHints.None : CoreStatus.Hints(Catalog.Latest, Catalog, _owner.Device.FirmwareVersion));
        foreach (var tag in CoreTagViewModel.From(hints, Catalog?.Latest.Version,
                     new FirmwareText((core?.Framework ?? Catalog?.Latest.Framework)?.VersionRequired)))
        {
            Tags.Add(tag);
        }

        Headline = !IsInstalled ? "Not installed"
            : hints.HasFlag(CoreHints.UpdateAvailable) && Catalog is not null ? $"Update to v{Catalog.Latest.Version.TrimStart('v')} available"
            : Catalog is null ? "Installed"
            : "Up to date";

        if (Ai.Tag is { } ai)
        {
            Tags.Add(ai);
        }

        if (platform?.Category is { } category)
        {
            Tags.Add(new CoreTagViewModel(category, TagKind.Neutral));
        }

        PrimaryActionText = Catalog is null ? null
            : !IsInstalled ? $"Install v{Catalog.Latest.Version.TrimStart('v')}"
            : hints.HasFlag(CoreHints.UpdateAvailable) ? $"Update to v{Catalog.Latest.Version.TrimStart('v')}"
            : null;

        // Message bars, most important first
        if (core?.IsBroken == true)
        {
            ShowWarning("This core can't be read", $"core.json is damaged: {core.Problem} Install the core again to repair it.");
        }
        else if (Status?.ReplacedBy is { } replacement)
        {
            ShowWarning("A newer core replaces this one", $"{replacement} replaces {CoreId}. Install it from Available.");
        }
        else if (hints.HasFlag(CoreHints.NeedsNewerFirmware))
        {
            var required = (core?.Framework ?? Catalog?.Latest.Framework)?.VersionRequired;
            ShowWarning($"Needs firmware {required} or newer", $"Your Pocket has firmware {_owner.Device.FirmwareVersion}. Update it first.");
        }
        else
        {
            IsWarningOpen = false;
        }

        var license = (Catalog?.Latest.Updaters ?? core?.Updaters)?.License?.Filename;
        IsLicenseOpen = hints.HasFlag(CoreHints.RequiresLicense);
        LicenseMessage = license is null
            ? "This core runs only with a license file at the root of the card."
            : $"This core runs only with {license} at the root of the card.";
    }

    private void ShowAbout()
    {
        var core = Status?.Core;
        var latest = Catalog?.Latest;
        var platformId = core?.Metadata.MainPlatformId ?? latest?.Metadata.MainPlatformId;
        var platform = platformId is not null && _owner.Platforms.TryGetValue(platformId, out var p) ? p : null;

        Description = core?.Metadata.Description;
        Facts.Clear();
        if (core is not null)
        {
            Facts.Add(new CoreFactViewModel("Installed", $"v{core.Metadata.Version?.TrimStart('v')}"));
        }

        if (latest is not null)
        {
            var date = latest.Metadata.ReleaseDate?.ToString("d", CultureInfo.CurrentCulture);
            Facts.Add(new CoreFactViewModel(IsInstalled ? "Latest" : "Latest release", date is null ? $"v{latest.Version.TrimStart('v')}" : $"v{latest.Version.TrimStart('v')} · {date}"));
        }

        if (platform is not null)
        {
            var parts = new[] { platform.Manufacturer, platform.Year?.ToString(CultureInfo.CurrentCulture), platform.Category }.Where(s => !string.IsNullOrWhiteSpace(s));
            Facts.Add(new CoreFactViewModel("Platform", string.Join(" · ", parts)));
        }

        if (!IsInstalled && Catalog is not null)
        {
            Facts.Add(new CoreFactViewModel("Author", Catalog.Author));
        }

        if ((core?.Framework ?? latest?.Framework)?.VersionRequired is { } firmware)
        {
            Facts.Add(new CoreFactViewModel("Needs firmware", $"{firmware} or newer"));
        }

        Features.Clear();
        if (IsInstalled && core is { IsBroken: false })
        {
            var features = core.Features;
            Features.Add(new CoreFeatureViewModel("Sleep & save states", features.SleepAndSaveStates));
            Features.Add(new CoreFeatureViewModel("Dock", features.Dock));
            Features.Add(new CoreFeatureViewModel("Analog dock output", features.AnalogDockOutput));
            Features.Add(new CoreFeatureViewModel("Cartridge adapter", features.CartridgeAdapter));
        }
    }

    private void ShowLinks()
    {
        Links.Clear();
        if (Catalog?.Repository.Url is { } repository)
        {
            Links.Add(new CoreLinkViewModel("Source on GitHub", repository, OpenLinkCommand));
        }
        else if (Uri.TryCreate(Status?.Core.Metadata.Url, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps)
        {
            Links.Add(new CoreLinkViewModel("Core website", url, OpenLinkCommand));
        }

        var author = Status?.Core.Author ?? Catalog?.Author;
        foreach (var sponsor in Catalog?.Repository.SponsorLinks ?? [])
        {
            Links.Add(new CoreLinkViewModel($"Sponsor {author} on {SponsorSite(sponsor)}", sponsor, OpenLinkCommand));
        }

        OnPropertyChanged(nameof(HasLinks));
    }

    private void ShowReleases(IReadOnlyList<GitHubRelease>? github)
    {
        Releases.Clear();
        if (Catalog is null)
        {
            ReleasesDescription = null;
            OnPropertyChanged(nameof(HasReleases));
            return;
        }

        var installedVersion = Status?.Core.Metadata.Version;
        foreach (var release in Catalog.Releases)
        {
            var notes = github is null ? null : FindGitHubRelease(github, release)?.Body;
            var isInstalled = installedVersion is not null && !CoreStatus.IsUpdate(installedVersion, release.Version);
            Releases.Add(new CoreReleaseViewModel(release, release == Catalog.Latest, isInstalled, IsInstalled, notes, InstallReleaseCommand));
        }

        var count = Releases.Count == 1 ? "1 release" : $"{Releases.Count} releases";
        var downloads = github?.Sum(r => r.DownloadCount) ?? 0;
        ReleasesDescription = downloads > 0 ? $"{count} · {downloads.ToString("N0", CultureInfo.CurrentCulture)} downloads" : count;
        OnPropertyChanged(nameof(HasReleases));

        if (!IsInstalled && downloads > 0 && Facts.All(f => f.Label != "Downloads"))
        {
            Facts.Add(new CoreFactViewModel("Downloads", downloads.ToString("N0", CultureInfo.CurrentCulture)));
        }
    }

    private static GitHubRelease? FindGitHubRelease(IReadOnlyList<GitHubRelease> github, CoreRelease release)
    {
        return github.FirstOrDefault(r => r.Assets.Any(a => a.DownloadUrl == release.DownloadUrl))
               ?? github.FirstOrDefault(r => r.TagName is { } tag && tag.TrimStart('v', 'V').Equals(release.Version.TrimStart('v', 'V'), StringComparison.OrdinalIgnoreCase));
    }

    private async Task LoadRequiredFilesAsync()
    {
        try
        {
            var files = await Task.Run(() => RequiredFiles.FindAsync(_owner.Paths, CoreId));
            _allFiles = files.OrderBy(f => f.IsPresent).Select(f => new RequiredFileViewModel(f)).ToArray();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _allFiles = [];
        }

        Files.Clear();
        foreach (var file in _allFiles.Take(CollapsedFileCount))
        {
            Files.Add(file);
        }

        HasFiles = _allFiles.Count > 0;
        CanShowAllFiles = _allFiles.Count > CollapsedFileCount;
        OnPropertyChanged(nameof(ShowAllFilesText));
        FilesSummary = $"{_allFiles.Count(f => f.IsPresent)} of {_allFiles.Count} ready";

        var missing = _allFiles.Where(f => f.IsMissing && f.File.Required).ToArray();
        IsMissingFilesOpen = missing.Length > 0;
        MissingFilesTitle = missing.Length == 1 ? "1 required file is missing" : $"{missing.Length} required files are missing";
        var names = missing.Length <= 3 ? string.Join(" and ", missing.Select(f => f.FileName)) : $"{missing.Length} files";
        MissingFilesMessage = $"Some games won't start without them. Copy {names} into the core's folder on the card, then check again.";
    }

    private async Task LoadOnThePocketAsync()
    {
        CoreSettings = new CoreSettingsSectionViewModel(_owner.Paths, CoreId, ShowError);
        Inputs = new CoreInputsSectionViewModel(_owner.Paths, CoreId);
        DisplayModes = new DisplayModesSectionViewModel(_owner.Paths, CoreId, _owner.Services.Dialogs.ConfirmAsync, ShowError);
        await CoreSettings.LoadAsync();
        await Inputs.LoadAsync();
        await DisplayModes.LoadAsync();
    }

    private async Task LoadGitHubAsync()
    {
        if (Catalog?.Repository is not { IsGitHub: true } repository)
        {
            return;
        }

        ReadmeStatus = "Loading the README";
        try
        {
            var readme = (await _owner.Services.GitHub.GetReadmeAsync(repository.Owner!, repository.Name!)).Value;
            Readme.Clear();
            foreach (var block in MarkdownBlocks.Parse(readme.Markdown))
            {
                Readme.Add(new ReleaseNoteViewModel(block));
            }

            ReadmeUrl = readme.PageUrl ?? repository.Url;
            ReadmeSource = $"From github.com/{repository.Owner}/{repository.Name}";
            ReadmeStatus = Readme.Count == 0 ? "The README is empty." : null;
        }
        catch (ApiException e)
        {
            ReadmeStatus = e.StatusCode == System.Net.HttpStatusCode.NotFound
                ? "This repository has no README."
                : "Couldn't load the README from GitHub. Try again later, or add a GitHub token in Settings.";
        }

        OnPropertyChanged(nameof(HasReadme));

        try
        {
            ShowReleases((await _owner.Services.GitHub.GetReleasesAsync(repository.Owner!, repository.Name!)).Value);
        }
        catch (ApiException)
        {
        }
    }

    private void ShowWarning(string title, string message)
    {
        WarningTitle = title;
        WarningMessage = message;
        IsWarningOpen = true;
    }

    private void ShowError(string message) => ShowError(DefaultErrorTitle, message);

    private void ShowError(string title, string message)
    {
        ErrorTitle = title;
        ErrorMessage = message;
        IsErrorOpen = true;
    }

    private static string SponsorSite(Uri url) => url.Host.ToLowerInvariant() switch
    {
        "github.com" => "GitHub",
        "www.patreon.com" or "patreon.com" => "Patreon",
        "ko-fi.com" => "Ko-fi",
        "www.buymeacoffee.com" or "buymeacoffee.com" => "Buy Me a Coffee",
        "www.paypal.me" or "paypal.me" or "www.paypal.com" => "PayPal",
        var host => host,
    };
}
