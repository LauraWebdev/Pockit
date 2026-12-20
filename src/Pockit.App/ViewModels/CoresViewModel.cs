using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pockit.App.Services;
using Pockit.Core.Api;
using Pockit.Core.Cores;
using Pockit.Core.GitHub;
using Pockit.Core.Net;
using Pockit.Core.Platforms;
using Pockit.Core.Storage;

namespace Pockit.App.ViewModels;

/// <summary>What the Cores pages need from the app</summary>
/// <param name="OpenUri">Opens a web page</param>
/// <param name="OpenFolder">Opens the file manager</param>
public sealed record CoreServices(CoreCatalogClient Catalog, AiCheckClient Ai, GitHubClient GitHub, CoreReleaseInstaller Releases, CoreImages Images, ICoreDialogs Dialogs,
    Func<Uri, Task> OpenUri, Func<string, Task> OpenFolder);

public sealed record SortOption(string Name, Func<IEnumerable<CoreRowViewModel>, IEnumerable<CoreRowViewModel>> Apply)
{
    public override string ToString() => Name;
}

public sealed partial class CoresViewModel : ViewModelBase
{
    public const string AllCategories = "All";

    private const string UpdatesTitle = "Updates available";

    private readonly SettingsViewModel _settings;
    private List<CoreRowViewModel> _installedRows = [];
    private List<CoreRowViewModel> _availableRows = [];
    private CancellationTokenSource? _filesCancel;
    private Task? _firstLoad;
    private readonly GroupOption<CoreRowViewModel> _byStatus = new("Status", r => r.HasUpdate ? UpdatesTitle : "Up to date", t => t == UpdatesTitle ? 0 : 1);
    private readonly IReadOnlyList<GroupOption<CoreRowViewModel>> _installedGroupOptions;
    private readonly IReadOnlyList<GroupOption<CoreRowViewModel>> _availableGroupOptions;
    private GroupOption<CoreRowViewModel> _installedGroup;
    private GroupOption<CoreRowViewModel> _availableGroup = GroupOption<CoreRowViewModel>.None;

    public CoresViewModel() : this(new PocketPaths(@"E:\"), new DeviceInfo("Analogue Pocket", "2.5", new FirmwareVersion(2, 5), null),
        DesignServices(), new SettingsViewModel())
    {
        _firstLoad = Task.CompletedTask;
        _installedRows =
        [
            new CoreRowViewModel("agg23.SNES", true, "Super Nintendo", "agg23", new PlatformInfo("snes", "Super Nintendo", "Console", "Nintendo", 1990), "1.3.2", null,
                [new CoreTagViewModel("Update 1.4.0", TagKind.Caution)], null),
            new CoreRowViewModel("jotego.jtcps1", true, "CP System I", "jotego", new PlatformInfo("jtcps1", "CP System I", "Arcade", "Capcom", 1988), "1.5.3", "10/12 files",
                [new CoreTagViewModel("2 files missing", TagKind.Critical)], null),
            new CoreRowViewModel("Spiritualized.GBA", true, "Game Boy Advance", "Spiritualized", new PlatformInfo("gba", "Game Boy Advance", "Handheld", "Nintendo", 2001), "1.1.0", "1/1 files",
                [], null),
        ];
        InstalledCount = _installedRows.Count;
        AvailableCount = 412;
        UpdateCount = 1;
        Categories.Add("Arcade");
        Categories.Add("Console");
        Categories.Add("Handheld");
        ApplyFilter();
    }

    /// <param name="paths">The card</param>
    /// <param name="device">The device file of the card</param>
    /// <param name="services">Clients and dialogs</param>
    /// <param name="settings">Holds hidden cores</param>
    public CoresViewModel(PocketPaths paths, DeviceInfo device, CoreServices services, SettingsViewModel settings)
    {
        Paths = paths;
        Device = device;
        Services = services;
        Notice = new NoticeViewModel(services.OpenFolder);
        _settings = settings;
        _settings.HiddenCoresChanged += (_, _) => Rebuild();

        GroupOption<CoreRowViewModel> byCategory = new("Category", r => string.IsNullOrWhiteSpace(r.Category) ? PlatformsViewModel.Uncategorised : r.Category,
            GroupOption<CoreRowViewModel>.Last(PlatformsViewModel.Uncategorised));
        GroupOption<CoreRowViewModel> byAuthor = new("Author", r => r.Author);
        _installedGroupOptions = [_byStatus, byCategory, byAuthor, GroupOption<CoreRowViewModel>.None];
        _availableGroupOptions = [byCategory, byAuthor, GroupOption<CoreRowViewModel>.None];
        _installedGroup = _byStatus;

        SortOptions =
        [
            new SortOption("Name", rows => rows.OrderBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase)),
            new SortOption("Author", rows => rows.OrderBy(r => r.Author, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase)),
            new SortOption("Newest release", rows => rows.OrderByDescending(r => r.ReleaseDate).ThenBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase)),
        ];
        SelectedSort = SortOptions[0];
    }

    public PocketPaths Paths { get; }

    public DeviceInfo Device { get; }

    public CoreServices Services { get; }

    public IPageHost? Host { get; set; }

    public IReadOnlyList<InstalledCore> Installed { get; private set; } = [];

    public event EventHandler? InstalledChanged;

    public IReadOnlyList<CatalogCore> Catalog { get; private set; } = [];

    public IReadOnlyDictionary<string, PlatformInfo> Platforms { get; private set; } = new Dictionary<string, PlatformInfo>();

    public IReadOnlyList<InstalledCoreStatus> InstalledStatus { get; private set; } = [];

    public IReadOnlyDictionary<string, CoreAiReport> AiReports { get; private set; } = new Dictionary<string, CoreAiReport>();

    public CoreOperationViewModel Operation { get; } = new();

    [ObservableProperty]
    public partial IReadOnlyList<object> Items { get; private set; } = [];

    public ObservableCollection<string> Categories { get; } = [AllCategories];

    public IReadOnlyList<SortOption> SortOptions { get; }

    public IReadOnlyList<GroupOption<CoreRowViewModel>> GroupOptions => IsInstalledTab ? _installedGroupOptions : _availableGroupOptions;

    public GroupOption<CoreRowViewModel> SelectedGroup
    {
        get => IsInstalledTab ? _installedGroup : _availableGroup;
        set
        {
            if (value is null || value == SelectedGroup)
            {
                return;
            }

            if (IsInstalledTab)
            {
                _installedGroup = value;
            }
            else
            {
                _availableGroup = value;
            }

            OnPropertyChanged();
            OnPropertyChanged(nameof(GroupingTooltip));
            ApplyFilter();
        }
    }

    public string GroupingTooltip => "Group by: " + SelectedGroup.Name;

    public string SortTooltip => "Sort by: " + SelectedSort.Name;

    public IReadOnlyList<AiFilterOption> AiFilterOptions => AiFilterOption.All;

    [ObservableProperty]
    public partial AiFilterOption SelectedAiFilter { get; set; } = AiFilterOption.All[0];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsInstalledTab), nameof(IsAvailableTab), nameof(GroupOptions), nameof(SelectedGroup), nameof(GroupingTooltip))]
    public partial int SelectedTab { get; set; }

    public bool IsInstalledTab => SelectedTab == 0;

    public bool IsAvailableTab => SelectedTab == 1;

    [ObservableProperty]
    public partial string? SearchText { get; set; }

    [ObservableProperty]
    public partial string SelectedCategory { get; set; } = AllCategories;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SortTooltip))]
    public partial SortOption SelectedSort { get; set; }

    [ObservableProperty]
    public partial int InstalledCount { get; private set; }

    [ObservableProperty]
    public partial int AvailableCount { get; private set; }

    public string InstalledTabText => $"Installed ({InstalledCount})";

    public string AvailableTabText => $"Available ({AvailableCount})";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UpdateTitle), nameof(IsUpdateBarVisible))]
    [NotifyCanExecuteChangedFor(nameof(UpdateAllCommand))]
    public partial int UpdateCount { get; private set; }

    public string UpdateTitle => UpdateCount == 1 ? "1 update available" : $"{UpdateCount} updates available";

    public bool IsUpdateBarVisible => UpdateCount > 0 && IsInstalledTab;

    [ObservableProperty]
    public partial bool IsUpdateBarOpen { get; set; } = true;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckAgainCommand))]
    public partial bool IsLoading { get; private set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    [ObservableProperty]
    public partial string? EmptyText { get; private set; }

    [ObservableProperty]
    public partial bool IsSearchEmpty { get; private set; }

    // Message bars

    [ObservableProperty]
    public partial bool IsErrorOpen { get; set; }

    [ObservableProperty]
    public partial string? ErrorTitle { get; private set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; private set; }

    [ObservableProperty]
    public partial bool IsInfoOpen { get; set; }

    [ObservableProperty]
    public partial string? InfoTitle { get; private set; }

    [ObservableProperty]
    public partial string? InfoMessage { get; private set; }

    public NoticeViewModel Notice { get; }

    public bool IsBusy => Operation.IsActive;

    public Task EnsureLoadedAsync() => _firstLoad ??= LoadAsync(refresh: false);

    /// <summary>Reads the card and the core library</summary>
    /// <param name="refresh">Force refresh without cache</param>
    public async Task LoadAsync(bool refresh)
    {
        if (IsLoading)
        {
            return;
        }

        IsLoading = true;
        try
        {
            await ReadCardAsync();

            try
            {
                var cores = await Task.Run(() => Services.Catalog.GetCoresAsync(refresh));
                Catalog = cores.Value;
                if (cores.IsStale)
                {
                    ShowInfo("Showing an older core list", $"Pockit couldn't reach the openFPGA core library, so this list is from {cores.FetchedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)}.");
                }

                Platforms = MergePlatforms((await Task.Run(() => Services.Catalog.GetPlatformsAsync(refresh))).Value);
                IsErrorOpen = false;
            }
            catch (ApiException)
            {
                ShowError("Can't reach the core library", "Pockit couldn't load the openFPGA core library, so updates and available cores aren't shown. Check your internet connection and choose \"Check again\".");
            }

            try
            {
                AiReports = (await Task.Run(() => Services.Ai.GetReportsAsync())).Value;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                AiReports = new Dictionary<string, CoreAiReport>();
            }

            Rebuild();
        }
        finally
        {
            IsLoading = false;
        }
    }

    public async Task ReloadCardAsync()
    {
        await ReadCardAsync();
        Rebuild();
        InstalledChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Downloads and installs a release</summary>
    /// <param name="showError">Shows an error on the page</param>
    /// <returns><see langword="true"/> when the core was installed</returns>
    public async Task<bool> InstallReleaseAsync(CatalogCore core, CoreRelease release, Action<string, string>? showError = null)
    {
        showError ??= ShowError;
        if (IsBusy)
        {
            return false;
        }

        var installed = Installed.FirstOrDefault(c => c.Id.Equals(core.Id, StringComparison.OrdinalIgnoreCase));
        var verb = installed is null ? "Installing" : "Updating";
        var version = $"v{release.Version.TrimStart('v')}";
        StartOperation($"{verb} {core.Id} {version}", "Downloading");
        try
        {
            var download = new Progress<DownloadProgress>(p => Operation.Report(new ReleaseInstallProgress(p, null)));
            using var package = await Services.Releases.DownloadAsync(Paths, release, download);
            if (package.Files.Count == 0)
            {
                showError($"Can't install {core.Id}", "The release has no files for the Pocket. Try another version, or report it to the core's author.");
                return false;
            }

            Operation.Wait("Choose the files to install");
            var dialog = new InstallPackageViewModel($"Install {core.Id} {version}", package.Files);
            if (!await Services.Dialogs.ConfirmPackageAsync(dialog))
            {
                return false;
            }

            var progress = new Progress<InstallProgress>(p => Operation.Report(new ReleaseInstallProgress(null, p)));
            var result = await CoreInstaller.InstallAsync(Paths, package, dialog.SelectedPaths, new InstallOptions(dialog.RemoveMovedFiles), progress);
            Services.Images.Forget(Paths, core.Id);
            await OfferReplacementsAsync(result.Replacements, showError);
            Notice.Show(installed is null ? $"Installed {core.Id} {version}" : $"Updated {core.Id} to {version}", "Your games, saves and settings stay as they are.");
            return true;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            showError($"Can't download {core.Id}", "Pockit couldn't download the release. Check your internet connection and try again.");
        }
        catch (InvalidDataException)
        {
            showError($"Can't install {core.Id}", "The downloaded file isn't a valid ZIP. Try again later, or report it to the core's author.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            showError(CardErrorTitle, CardErrorMessage);
        }
        finally
        {
            FinishOperation();
            await ReloadCardAsync();
        }

        return false;
    }

    /// <param name="showError">Shows an error on the page</param>
    public async Task<bool> UninstallAsync(string coreId, Action<string, string>? showError = null)
    {
        showError ??= ShowError;
        if (IsBusy)
        {
            return false;
        }

        StartOperation($"Uninstalling {coreId}", "Removing files from the card");
        try
        {
            await CoreUninstaller.UninstallAsync(Paths, coreId);
            Services.Images.Forget(Paths, coreId);
            Notice.Show($"Uninstalled {coreId}", "Its games, saves and BIOS files stay on the card.");
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            showError(CardErrorTitle, CardErrorMessage);
            return false;
        }
        finally
        {
            FinishOperation();
            await ReloadCardAsync();
        }
    }

    public void Hide(string coreId) => _settings.HideCore(coreId);

    [RelayCommand]
    private void OpenCore(CoreRowViewModel? row)
    {
        if (row is null || Host is null)
        {
            return;
        }

        var detail = new CoreDetailViewModel(this, row.Id);
        Host.OpenSubPage(row.Title, detail);
        _ = detail.LoadAsync();
    }

    [RelayCommand(CanExecute = nameof(CanCheckAgain))]
    private Task CheckAgainAsync() => LoadAsync(refresh: true);

    private bool CanCheckAgain() => !IsLoading;

    [RelayCommand]
    private void ClearSearch()
    {
        SearchText = null;
        SelectedCategory = AllCategories;
        SelectedAiFilter = AiFilterOptions[0];
    }

    public void ResetView()
    {
        ClearSearch();
        _installedGroup = _byStatus;
        _availableGroup = GroupOption<CoreRowViewModel>.None;
        OnPropertyChanged(nameof(SelectedGroup));
        OnPropertyChanged(nameof(GroupingTooltip));
        ApplyFilter();
    }

    [RelayCommand(CanExecute = nameof(CanUpdateAll))]
    private async Task UpdateAllAsync()
    {
        var updates = InstalledStatus.Where(s => s.Hints.HasFlag(CoreHints.UpdateAvailable) && s.Catalog is not null).ToArray();
        if (updates.Length == 0 || IsBusy)
        {
            return;
        }

        var names = string.Join(", ", updates.Select(u => u.Core.Id));
        if (!await Services.Dialogs.ConfirmAsync(updates.Length == 1 ? "Update 1 core?" : $"Update {updates.Length} cores?", $"Pockit downloads and installs the latest release of {names}.", "Update all"))
        {
            return;
        }

        var failed = new List<string>();
        var updated = new List<string>();
        for (var i = 0; i < updates.Length; i++)
        {
            var update = updates[i];
            StartOperation($"Updating {i + 1} of {updates.Length}: {update.Core.Id}", "Downloading");
            try
            {
                var result = await Services.Releases.InstallAsync(Paths, update.Catalog!.Latest, new Progress<ReleaseInstallProgress>(Operation.Report));
                Services.Images.Forget(Paths, update.Core.Id);
                await OfferReplacementsAsync(result.Replacements);
                updated.Add(update.Core.Id);
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or InvalidDataException)
            {
                failed.Add(update.Core.Id);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                ShowCardError();
                break;
            }
            finally
            {
                FinishOperation();
            }
        }

        if (updated.Count > 0)
        {
            Notice.Show(updated.Count == 1 ? "Updated 1 core" : $"Updated {updated.Count} cores", $"{string.Join(", ", updated)} {(updated.Count == 1 ? "has" : "have")} the latest release. Your games, saves and settings stay as they are.");
        }

        if (failed.Count > 0)
        {
            ShowError("Some cores weren't updated", $"Pockit couldn't download {string.Join(", ", failed)}. Check your internet connection and try again.");
        }

        await ReloadCardAsync();
    }

    private bool CanUpdateAll() => UpdateCount > 0;

    [RelayCommand]
    private async Task InstallFromZipAsync()
    {
        if (IsBusy || await Services.Dialogs.PickZipAsync() is not { } zip)
        {
            return;
        }

        CorePackage package;
        try
        {
            package = CorePackage.Open(zip, Paths);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            ShowError("Can't open the file", $"{Path.GetFileName(zip)} isn't a ZIP file Pockit can read. Choose another file.");
            return;
        }

        using (package)
        {
            if (package.Files.Count == 0)
            {
                ShowError("The ZIP file is empty", $"{Path.GetFileName(zip)} has no files for the Pocket. Choose another file.");
                return;
            }

            var dialog = new InstallPackageViewModel($"Install {Path.GetFileName(zip)}", package.Files);
            if (!await Services.Dialogs.ConfirmPackageAsync(dialog))
            {
                return;
            }

            StartOperation($"Installing {Path.GetFileName(zip)}", "Copying files to the card");
            try
            {
                var progress = new Progress<InstallProgress>(p => Operation.Report(new ReleaseInstallProgress(null, p)));
                var result = await CoreInstaller.InstallAsync(Paths, package, dialog.SelectedPaths, new InstallOptions(dialog.RemoveMovedFiles), progress);
                foreach (var id in result.InstalledCores)
                {
                    Services.Images.Forget(Paths, id);
                }

                await OfferReplacementsAsync(result.Replacements);
                Notice.Show("Installed", result.InstalledCores.Count switch
                {
                    0 => "The files are on the card.",
                    1 => $"{result.InstalledCores[0]} is on the card.",
                    _ => $"{string.Join(", ", result.InstalledCores)} are on the card.",
                });
            }
            catch (InvalidDataException)
            {
                ShowError("The ZIP file is damaged", "Some files couldn't be read. Download the file again and retry.");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                ShowCardError();
            }
            finally
            {
                FinishOperation();
            }
        }

        await ReloadCardAsync();
    }

    partial void OnSelectedTabChanged(int value)
    {
        OnPropertyChanged(nameof(IsUpdateBarVisible));
        ApplyFilter();
    }

    partial void OnSearchTextChanged(string? value) => ApplyFilter();

    partial void OnSelectedCategoryChanged(string value) => ApplyFilter();

    partial void OnSelectedSortChanged(SortOption value) => ApplyFilter();

    partial void OnSelectedAiFilterChanged(AiFilterOption value) => ApplyFilter();

    partial void OnInstalledCountChanged(int value) => OnPropertyChanged(nameof(InstalledTabText));

    partial void OnAvailableCountChanged(int value) => OnPropertyChanged(nameof(AvailableTabText));

    partial void OnIsLoadingChanged(bool value) => IsEmpty = (IsInstalledTab ? _installedRows : _availableRows).Count == 0 && !value;

    private async Task OfferReplacementsAsync(IReadOnlyList<CoreReplacement> replacements, Action<string, string>? showError = null)
    {
        showError ??= ShowError;
        foreach (var replacement in replacements)
        {
            if (!await Services.Dialogs.ConfirmAsync($"Replace {replacement.OldId}?", $"{replacement.NewId} replaces {replacement.OldId}. Pockit moves its games, saves and settings to {replacement.NewId} and removes the old core.", "Replace"))
            {
                continue;
            }

            try
            {
                await ReplacedCores.MigrateAsync(Paths, replacement);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                showError(CardErrorTitle, CardErrorMessage);
                return;
            }
        }
    }

    private async Task ReadCardAsync()
    {
        try
        {
            Installed = await InstalledCore.LoadAllAsync(Paths);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Installed = [];
            ShowError("Can't read the card", $"Pockit couldn't read {Paths.Cores}. Check that the card is inserted and choose \"Check again\".");
        }

        // Prefer Platforms on the card over the library
        var platforms = new Dictionary<string, PlatformInfo>(Platforms, StringComparer.OrdinalIgnoreCase);
        foreach (var id in Installed.Select(c => c.Metadata.MainPlatformId).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (await PlatformInfo.LoadAsync(Paths, id) is { } platform)
            {
                platforms[id] = platform;
            }
        }

        Platforms = platforms;
    }

    private IReadOnlyDictionary<string, PlatformInfo> MergePlatforms(IReadOnlyDictionary<string, PlatformInfo> library)
    {
        var merged = new Dictionary<string, PlatformInfo>(library, StringComparer.OrdinalIgnoreCase);
        foreach (var (id, platform) in Platforms)
        {
            if (!platform.Equals(library.GetValueOrDefault(id)))
            {
                merged[id] = platform;
            }
        }

        return merged;
    }

    private void Rebuild()
    {
        var device = Device.FirmwareVersion;
        InstalledStatus = CoreStatus.ForInstalled(Installed, Catalog, device);
        var available = CoreStatus.ForAvailable(Installed, Catalog, _settings.HiddenCores, device);

        _installedRows = InstalledStatus.Select(s =>
        {
            var platform = PlatformOf(s.Core.Metadata.MainPlatformId);
            var tags = CoreTagViewModel.From(s.Hints, s.Catalog?.Latest.Version, new FirmwareText(s.Core.Framework.VersionRequired));
            return new CoreRowViewModel(s.Core.Id, true, platform?.DisplayName ?? s.Core.Name, s.Core.Author, platform, s.Core.Metadata.Version, null, tags, s.Core.Metadata.ReleaseDate) { LoadImage = LoadImageOf(s.Core.Id, true), Ai = AiOf(s.Core.Id, s.Catalog, s.Core.Updaters) };
        }).ToList();

        _availableRows = available.Select(a =>
        {
            var platform = PlatformOf(a.Core.Latest.Metadata.MainPlatformId);
            var tags = CoreTagViewModel.From(a.Hints, null, new FirmwareText(a.Core.Latest.Framework.VersionRequired));
            var date = a.Core.Latest.Metadata.ReleaseDate;
            return new CoreRowViewModel(a.Core.Id, false, platform?.DisplayName ?? a.Core.Name, a.Core.Author, platform, a.Core.Latest.Version, date?.ToString("d", CultureInfo.CurrentCulture), tags, date) { LoadImage = LoadImageOf(a.Core.Id, false), Ai = AiOf(a.Core.Id, a.Core, null) };
        }).ToList();

        InstalledCount = _installedRows.Count;
        AvailableCount = _availableRows.Count;
        UpdateCount = InstalledStatus.Count(s => s.Hints.HasFlag(CoreHints.UpdateAvailable));

        var selected = SelectedCategory;
        Categories.Clear();
        Categories.Add(AllCategories);
        foreach (var category in _installedRows.Concat(_availableRows).Select(r => r.Category).OfType<string>().Distinct(StringComparer.CurrentCultureIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase))
        {
            Categories.Add(category);
        }

        SelectedCategory = Categories.Contains(selected) ? selected : AllCategories;
        ApplyFilter();
        _ = LoadRowDetailsAsync();
    }

    /// <summary>The AI score of a core</summary>
    /// <param name="installed">The updaters of the installed core</param>
    /// <param name="coreId">The core Id</param>
    public CoreAiViewModel AiOf(string coreId, CatalogCore? catalog, CoreUpdaters? installed)
    {
        var declared = catalog?.DeclaredAi ?? installed?.DeclareAi?.Where(t => !string.IsNullOrWhiteSpace(t)).ToArray() ?? [];
        return new CoreAiViewModel(AiReports.GetValueOrDefault(coreId), declared);
    }

    private Func<Task<Bitmap?>> LoadImageOf(string coreId, bool installed) => () => Services.Images.GetAsync(Paths, coreId, installed);

    private PlatformInfo? PlatformOf(string? id) => id is not null && Platforms.TryGetValue(id, out var platform) ? platform : null;

    private void ApplyFilter()
    {
        var rows = IsInstalledTab ? _installedRows : _availableRows;
        var search = SearchText?.Trim();
        var shown = rows.Where(r => (string.IsNullOrEmpty(search) || r.Matches(search)) && (SelectedCategory == AllCategories || string.Equals(r.Category, SelectedCategory, StringComparison.CurrentCultureIgnoreCase)) && SelectedAiFilter.Matches(r.Ai.Use));
        var sorted = (SelectedSort?.Apply(shown) ?? shown).ToList();

        var groups = SelectedGroup.Apply(sorted).ToList();
        var hasUpdates = groups.Any(g => g.Title == UpdatesTitle);
        var items = new List<object>(sorted.Count + groups.Count);
        foreach (var (title, groupRows) in groups)
        {
            var heading = SelectedGroup.IsNone ? (IsInstalledTab ? "Installed" : "From the openFPGA core library")
                : SelectedGroup == _byStatus && !hasUpdates ? "Installed"
                : title;
            AddGroup(items, heading, groupRows);
        }

        Items = items;

        IsSearchEmpty = sorted.Count == 0 && rows.Count > 0;
        IsEmpty = rows.Count == 0 && !IsLoading;
        EmptyText = IsInstalledTab ? "No cores on the card yet. Install one from Available." : "No cores to show. Check your internet connection and choose \"Check again\".";
    }

    private static void AddGroup(List<object> items, string title, IReadOnlyList<CoreRowViewModel> rows)
    {
        if (rows.Count > 0)
        {
            items.Add(new CoreGroupViewModel(title, rows.Count));
            items.AddRange(rows);
        }
    }

    /// <summary>Additional async data loaded</summary>
    private async Task LoadRowDetailsAsync()
    {
        _filesCancel?.Cancel();
        using var cancel = new CancellationTokenSource();
        _filesCancel = cancel;

        foreach (var row in _installedRows.ToArray())
        {
            if (cancel.IsCancellationRequested)
            {
                return;
            }

            try
            {
                var files = await Task.Run(() => RequiredFiles.FindAsync(Paths, row.Id, cancel.Token), cancel.Token);
                if (files.Count > 0)
                {
                    var ready = files.Count(f => f.IsPresent);
                    row.RightText = $"{ready}/{files.Count} files";
                    var missing = files.Count(f => !f.IsPresent && f.Required);
                    if (missing > 0)
                    {
                        row.Tags.Add(new CoreTagViewModel(missing == 1 ? "1 file missing" : $"{missing} files missing", TagKind.Critical));
                    }
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
            {
            }
        }

        if (_filesCancel == cancel)
        {
            _filesCancel = null;
        }
    }

    private void StartOperation(string title, string status)
    {
        Operation.Start(title, status);
        OnPropertyChanged(nameof(IsBusy));
    }

    private void FinishOperation()
    {
        Operation.Finish();
        OnPropertyChanged(nameof(IsBusy));
    }

    internal void ShowError(string title, string message)
    {
        ErrorTitle = title;
        ErrorMessage = message;
        IsErrorOpen = true;
    }

    private const string CardErrorTitle = "Can't write to the card";

    private string CardErrorMessage => $"Pockit couldn't change files on {Paths.Root}. Check that the card is inserted, isn't write-protected and has enough free space.";

    internal void ShowCardError() => ShowError(CardErrorTitle, CardErrorMessage);

    private void ShowInfo(string title, string message)
    {
        InfoTitle = title;
        InfoMessage = message;
        IsInfoOpen = true;
    }

    private static CoreServices DesignServices()
    {
        var http = new HttpClient();
        var api = new CachedApiClient(http, new ApiCache(Path.GetTempPath()), TimeProvider.System);
        var catalog = new CoreCatalogClient(api);
        return new CoreServices(catalog, new AiCheckClient(api), new GitHubClient(api, () => null), new CoreReleaseInstaller(new FileDownloader(http), Path.GetTempPath()), new CoreImages(null), new NoDialogs(), _ => Task.CompletedTask, _ => Task.CompletedTask);
    }

    private sealed class NoDialogs : ICoreDialogs
    {
        public Task<string?> PickZipAsync() => Task.FromResult<string?>(null);

        public Task<bool> ConfirmPackageAsync(InstallPackageViewModel package) => Task.FromResult(false);

        public Task<bool> ConfirmAsync(string title, string message, string action) => Task.FromResult(false);
    }
}

/// <summary>Shows sub pages</summary>
public interface IPageHost
{
    void OpenSubPage(string title, ViewModelBase page);

    void CloseSubPage(ViewModelBase page);

    void RenameSubPage(ViewModelBase page, string title);
}
