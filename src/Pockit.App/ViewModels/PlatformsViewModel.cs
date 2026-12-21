using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pockit.App.Services;
using Pockit.Core.Api;
using Pockit.Core.Cores;
using Pockit.Core.Net;
using Pockit.Core.Platforms;
using Pockit.Core.Storage;

namespace Pockit.App.ViewModels;

/// <summary>What the Platforms pages need from the app</summary>
/// <param name="OpenFolder">Opens the file manager</param>
public sealed record PlatformServices(PlatformPackClient Packs, CoreImages Images, IPlatformDialogs Dialogs, Func<string, Task> OpenFolder);

public sealed record PlatformShowOption(string Name, Func<PlatformRowViewModel, bool> Matches);

public sealed record PlatformSortOption(string Name, Func<IEnumerable<PlatformRowViewModel>, IEnumerable<PlatformRowViewModel>> Apply)
{
    public override string ToString() => Name;
}

/// <summary>The platforms in <c>Platforms</c> and <c>Platforms/_archive</c></summary>
public sealed partial class PlatformsViewModel : ViewModelBase
{
    public const string AllCategories = "All";
    public const string Uncategorised = "Uncategorised";
    public const string UnknownManufacturer = "Unknown manufacturer";

    private readonly SettingsViewModel _settings;
    private readonly CoresViewModel _cores;
    private readonly Dictionary<string, Task<PlatformGames>> _games = new(StringComparer.OrdinalIgnoreCase);
    private List<PlatformRowViewModel> _rows = [];
    private Task<PlatformPackList>? _packs;
    private CancellationTokenSource? _detailsCancel;
    private Task? _firstLoad;
    private bool _reloadPending;
    private bool _readFailed;

    public PlatformsViewModel() : this(new PocketPaths(@"E:\"), DesignServices(), new SettingsViewModel(), new CoresViewModel())
    {
        _firstLoad = Task.CompletedTask;
        _rows =
        [
            new PlatformRowViewModel(new PlatformInfo("snes", "Super Nintendo", "Console", "Nintendo", 1990), 2)
                { ExtensionsText = ".bs .sfc .smc", GamesText = "214 games", SizeText = "412 MB" },
            new PlatformRowViewModel(new PlatformInfo("gb", "Game Boy", "Handheld", "Nintendo", 1989), 1)
                { ExtensionsText = ".gb", GamesText = "58 games", SizeText = "21 MB" },
            new PlatformRowViewModel(new PlatformInfo("ws", "WonderSwan", "Handheld", "Bandai", 1999, true), 0) { SizeText = "Empty" },
        ];
        Categories.Add("Console");
        Categories.Add("Handheld");
        CorelessCount = 1;
        ApplyFilter();
    }

    /// <param name="paths">The card</param>
    /// <param name="services">Clients and dialogs</param>
    /// <param name="settings">Holds the pack sources</param>
    /// <param name="cores">Opens core pages</param>
    public PlatformsViewModel(PocketPaths paths, PlatformServices services, SettingsViewModel settings, CoresViewModel cores)
    {
        Paths = paths;
        Services = services;
        Notice = new NoticeViewModel(services.OpenFolder);
        _settings = settings;
        _cores = cores;
        _settings.PackSourcesChanged += (_, _) => _packs = null;
        _cores.InstalledChanged += (_, _) => OnInstalledChanged();

        ShowOptions =
        [
            new PlatformShowOption("All platforms", _ => true),
            new PlatformShowOption("With cores", r => r.HasCores),
            new PlatformShowOption("Without cores", r => !r.HasCores),
            new PlatformShowOption("Archived", r => r.IsArchived),
        ];
        SortOptions =
        [
            new PlatformSortOption("Name", rows => rows.OrderBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase)),
            new PlatformSortOption("Manufacturer", rows => rows.OrderBy(r => r.Platform.Manufacturer ?? "\uffff", StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase)),
            new PlatformSortOption("Year", rows => rows.OrderBy(r => r.Platform.Year ?? int.MaxValue).ThenBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase)),
        ];
        SelectedShow = ShowOptions[0];
        SelectedSort = SortOptions[0];
        GroupOptions =
        [
            new GroupOption<PlatformRowViewModel>("Category", CategoryOf, GroupOption<PlatformRowViewModel>.Last(Uncategorised)),
            new GroupOption<PlatformRowViewModel>("Manufacturer", r => r.Platform.Manufacturer ?? UnknownManufacturer, GroupOption<PlatformRowViewModel>.Last(UnknownManufacturer)),
            GroupOption<PlatformRowViewModel>.None,
        ];
        SelectedGroup = GroupOptions[0];
    }

    public PocketPaths Paths { get; }

    public PlatformServices Services { get; }

    public IPageHost? Host { get; set; }

    public IReadOnlyList<PlatformInfo> Platforms { get; private set; } = [];

    public IReadOnlyList<InstalledCore> Installed { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<object> Items { get; private set; } = [];

    public ObservableCollection<string> Categories { get; } = [AllCategories];

    public IReadOnlyList<PlatformShowOption> ShowOptions { get; }

    public IReadOnlyList<PlatformSortOption> SortOptions { get; }

    public IReadOnlyList<GroupOption<PlatformRowViewModel>> GroupOptions { get; }

    public string GroupingTooltip => "Group by: " + SelectedGroup.Name;

    public string SortTooltip => "Sort by: " + SelectedSort.Name;

    [ObservableProperty]
    public partial string? SearchText { get; set; }

    [ObservableProperty]
    public partial string SelectedCategory { get; set; } = AllCategories;

    [ObservableProperty]
    public partial PlatformShowOption SelectedShow { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SortTooltip))]
    public partial PlatformSortOption SelectedSort { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GroupingTooltip))]
    public partial GroupOption<PlatformRowViewModel> SelectedGroup { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    [ObservableProperty]
    public partial bool IsSearchEmpty { get; private set; }

    // Message bars

    [ObservableProperty]
    public partial bool IsErrorOpen { get; set; }

    [ObservableProperty]
    public partial string? ErrorTitle { get; private set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; private set; }

    public NoticeViewModel Notice { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CorelessTitle))]
    [NotifyCanExecuteChangedFor(nameof(RemoveCorelessCommand))]
    public partial int CorelessCount { get; private set; }

    [ObservableProperty]
    public partial bool IsCorelessOpen { get; set; } = true;

    public string CorelessTitle => CorelessCount == 1 ? "1 platform has no installed core." : $"{CorelessCount} platforms have no installed core.";

    public bool IsCorelessVisible => CorelessCount > 0;

    public IReadOnlyList<string> KnownCategories => Platforms.Select(p => p.Category).OfType<string>().Where(c => !string.IsNullOrWhiteSpace(c)).Distinct(StringComparer.CurrentCultureIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase).ToArray();

    public Task EnsureLoadedAsync() => _firstLoad ??= LoadAsync();

    private void OnInstalledChanged()
    {
        if (_firstLoad is not null)
        {
            _firstLoad = LoadAsync();
        }
    }

    /// <summary>Reads the platforms and cores from the card</summary>
    [RelayCommand]
    public async Task LoadAsync()
    {
        if (IsLoading)
        {
            _reloadPending = true;
            return;
        }

        IsLoading = true;
        try
        {
            try
            {
                Installed = await Task.Run(() => InstalledCore.LoadAllAsync(Paths));
                Platforms = await Task.Run(() => PlatformInfo.LoadAllAsync(Paths));

                if (_readFailed)
                {
                    IsErrorOpen = false;
                    _readFailed = false;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Platforms = [];
                ShowError("Can't read the card", $"Pockit couldn't read {Paths.Platforms}. Check that the card is inserted.");
                _readFailed = true;
            }

            _games.Clear();
            Rebuild();
        }
        finally
        {
            IsLoading = false;
        }

        if (_reloadPending)
        {
            _reloadPending = false;
            await LoadAsync();
        }
    }

    /// <summary>The cores and games of a platform</summary>
    /// <exception cref="IOException">The card can't be read</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be read</exception>
    public Task<PlatformGames> GamesOf(string platformId)
    {
        if (!_games.TryGetValue(platformId, out var task) || task.IsFaulted)
        {
            var installed = Installed;
            task = Task.Run(() => PlatformGames.ScanAsync(Paths, platformId, installed));
            _games[platformId] = task;
        }

        return task;
    }

    public Task<PlatformPackList> GetPacksAsync() => _packs ??= Task.Run(() => Services.Packs.GetPacksAsync(_settings.PackSources));

    public void Update(PlatformInfo platform)
    {
        Platforms = Platforms.Select(p => p.Id.Equals(platform.Id, StringComparison.OrdinalIgnoreCase) ? platform : p).ToArray();
        Rebuild();
    }

    public void Remove(string platformId)
    {
        Platforms = Platforms.Where(p => !p.Id.Equals(platformId, StringComparison.OrdinalIgnoreCase)).ToArray();
        Rebuild();
    }

    public async Task OpenCoreAsync(string coreId, string title)
    {
        if (Host is null)
        {
            return;
        }

        await _cores.EnsureLoadedAsync();
        var detail = new CoreDetailViewModel(_cores, coreId);
        Host.OpenSubPage(title, detail);
        await detail.LoadAsync();
    }

    [RelayCommand]
    private void OpenPlatform(PlatformRowViewModel? row)
    {
        if (row is null || Host is null)
        {
            return;
        }

        var detail = new PlatformDetailViewModel(this, row.Platform);
        Host.OpenSubPage(row.Title, detail);
        _ = detail.LoadAsync();
    }

    [RelayCommand]
    private void ClearSearch()
    {
        SearchText = null;
        SelectedCategory = AllCategories;
        SelectedShow = ShowOptions[0];
    }

    public void ResetView()
    {
        ClearSearch();
        SelectedGroup = GroupOptions[0];
    }

    [RelayCommand(CanExecute = nameof(IsCorelessVisible))]
    private async Task RemoveCorelessAsync()
    {
        var coreless = _rows.Where(r => !r.HasCores).Select(r => r.Platform).ToArray();
        if (coreless.Length == 0)
        {
            return;
        }

        var names = coreless.Length <= 4 ? string.Join(", ", coreless.Select(p => p.DisplayName)) : $"{coreless.Length} platforms";
        if (!await Services.Dialogs.ConfirmAsync(coreless.Length == 1 ? "Remove 1 platform?" : $"Remove {coreless.Length} platforms?", $"Pockit deletes the platform files of {names}. Their games, saves and images stay on the card.", "Remove"))
        {
            return;
        }

        IsErrorOpen = false;
        try
        {
            foreach (var platform in coreless)
            {
                platform.Delete(Paths);
            }

            Notice.Show(coreless.Length == 1 ? "Removed 1 platform" : $"Removed {coreless.Length} platforms", "Their games, saves and images stay on the card.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowCardError();
        }

        await LoadAsync();
    }

    partial void OnSearchTextChanged(string? value) => ApplyFilter();

    partial void OnSelectedCategoryChanged(string value) => ApplyFilter();

    partial void OnSelectedShowChanged(PlatformShowOption value) => ApplyFilter();

    partial void OnSelectedSortChanged(PlatformSortOption value) => ApplyFilter();

    partial void OnSelectedGroupChanged(GroupOption<PlatformRowViewModel> value) => ApplyFilter();

    partial void OnCorelessCountChanged(int value) => OnPropertyChanged(nameof(IsCorelessVisible));

    partial void OnIsLoadingChanged(bool value) => IsEmpty = _rows.Count == 0 && !value;

    private void Rebuild()
    {
        _rows = Platforms.Select(p =>
        {
            var coreCount = Installed.Count(c => c.Metadata.PlatformIds?.Contains(p.Id, StringComparer.OrdinalIgnoreCase) == true);
            return new PlatformRowViewModel(p, coreCount) { LoadImage = () => Services.Images.GetPlatformAsync(Paths, p.Id) };
        }).ToList();
        CorelessCount = _rows.Count(r => !r.HasCores);

        var selected = SelectedCategory;
        Categories.Clear();
        Categories.Add(AllCategories);
        foreach (var category in _rows.Select(CategoryOf).Distinct(StringComparer.CurrentCultureIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase))
        {
            Categories.Add(category);
        }

        SelectedCategory = Categories.Contains(selected) ? selected : AllCategories;
        ApplyFilter();
        RowDetailsLoaded = LoadRowDetailsAsync();
    }

    internal Task RowDetailsLoaded { get; private set; } = Task.CompletedTask;

    private static string CategoryOf(PlatformRowViewModel row) => string.IsNullOrWhiteSpace(row.Category) ? Uncategorised : row.Category;

    private void ApplyFilter()
    {
        var search = SearchText?.Trim();
        var shown = _rows.Where(r => (string.IsNullOrEmpty(search) || r.Matches(search))
                                     && (SelectedCategory == AllCategories || string.Equals(CategoryOf(r), SelectedCategory, StringComparison.CurrentCultureIgnoreCase))
                                     && (SelectedShow?.Matches(r) ?? true));
        var sorted = (SelectedSort?.Apply(shown) ?? shown).ToList();

        var items = new List<object>(sorted.Count + 8);
        foreach (var (title, rows) in (SelectedGroup ?? GroupOption<PlatformRowViewModel>.None).Apply(sorted))
        {
            if (SelectedGroup?.IsNone == false)
            {
                items.Add(new CoreGroupViewModel(title, rows.Count));
            }

            items.AddRange(rows);
        }

        Items = items;
        IsSearchEmpty = sorted.Count == 0 && _rows.Count > 0;
        IsEmpty = _rows.Count == 0 && !IsLoading;
    }

    /// <summary>Loads game counts and file sizes</summary>
    private async Task LoadRowDetailsAsync()
    {
        _detailsCancel?.Cancel();
        using var cancel = new CancellationTokenSource();
        _detailsCancel = cancel;

        foreach (var row in _rows.ToArray())
        {
            if (cancel.IsCancellationRequested)
            {
                return;
            }

            try
            {
                row.Show(await GamesOf(row.Id));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
            {
            }
        }

        if (_detailsCancel == cancel)
        {
            _detailsCancel = null;
        }
    }

    internal void ShowError(string title, string message)
    {
        _readFailed = false;
        ErrorTitle = title;
        ErrorMessage = message;
        IsErrorOpen = true;
    }

    internal void ShowCardError() => ShowError("Can't write to the card", $"Pockit couldn't change files on {Paths.Root}. Check that the card is inserted and isn't write-protected.");

    private static PlatformServices DesignServices()
    {
        var http = new HttpClient();
        var api = new CachedApiClient(http, new ApiCache(Path.GetTempPath()), TimeProvider.System);
        return new PlatformServices(new PlatformPackClient(api, new FileDownloader(http), Path.GetTempPath(), TimeProvider.System), new CoreImages(null), new NoDialogs(), _ => Task.CompletedTask);
    }

    private sealed class NoDialogs : IPlatformDialogs
    {
        public Task<string?> PickPictureAsync() => Task.FromResult<string?>(null);

        public Task<bool> CropAsync(ImageCropViewModel crop) => Task.FromResult(false);

        public Task<bool> ChooseImageAsync(PackImagePickerViewModel picker) => Task.FromResult(false);

        public Task<bool> ChooseDataAsync(PackDataPickerViewModel picker) => Task.FromResult(false);

        public Task<bool> ConfirmAsync(string title, string message, string action) => Task.FromResult(false);
    }
}
