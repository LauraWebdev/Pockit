using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pockit.Core.SaveStates;
using Pockit.Core.Storage;

namespace Pockit.App.ViewModels;

public sealed record MemorySortOption(string Name, Func<IEnumerable<MemoryItemViewModel>, IEnumerable<MemoryItemViewModel>> Apply)
{
    public override string ToString() => Name;
}

public sealed partial class MemoriesViewModel : ViewModelBase
{
    public const string AllPlatforms = "All platforms";
    public const string CartridgeSubtitle = "Games played from a cartridge";

    private List<MemoryItemViewModel> _items = [];
    private Task? _firstLoad;
    private bool _reloadPending;

    public MemoriesViewModel() : this(new PocketPaths(@"E:\"), GameSavesViewModel.DesignServices())
    {
        _firstLoad = Task.CompletedTask;
        var now = DateTimeOffset.Now;
        _items =
        [
            Item(new SaveState(@"E:\Memories\Save States\1.sta", now.AddHours(-1), 136412, "Pokemon: Kristall-Edition", null, null, "Game Boy Color", 10, 9, false)),
            Item(new SaveState(@"E:\Memories\Save States\2.sta", now.AddDays(-1), 78924, "Wario Land II", null, null, "Game Boy", 10, 9, false)),
            Item(new SaveState(@"E:\Memories\Save States\BitBird.GBA\3.sta", now.AddDays(-9), 588888, "Donkey Kong Country", "BitBird.GBA", "1.4.0", "Game Boy Advance", 3, 2, false)),
        ];
        Rebuild();
    }

    /// <param name="paths">The card</param>
    /// <param name="services">Dialogs and the clock</param>
    public MemoriesViewModel(PocketPaths paths, SaveServices services)
    {
        Library = new SaveStateLibrary(paths);
        Services = services;

        var byName = StringComparer.CurrentCultureIgnoreCase;
        GroupOptions =
        [
            new GroupOption<MemoryItemViewModel>("Core", i => i.Core, title => title == MemoryItemViewModel.Cartridge ? 0 : 1),
            new GroupOption<MemoryItemViewModel>("Platform", i => i.Platform, GroupOption<MemoryItemViewModel>.Last(MemoryItemViewModel.UnknownPlatform)),
            new GroupOption<MemoryItemViewModel>("Game", i => i.Game),
            GroupOption<MemoryItemViewModel>.None,
        ];
        SortOptions =
        [
            new MemorySortOption("Newest first", items => items.OrderByDescending(i => i.State.SavedAt)),
            new MemorySortOption("Oldest first", items => items.OrderBy(i => i.State.SavedAt)),
            new MemorySortOption("Game name", items => items.OrderBy(i => i.Game, byName).ThenByDescending(i => i.State.SavedAt)),
        ];
        SelectedGroup = GroupOptions[0];
        SelectedSort = SortOptions[0];
    }

    public SaveStateLibrary Library { get; }

    public SaveServices Services { get; }

    public IReadOnlyList<MemoryItemViewModel> All => _items;

    public IReadOnlyList<MemoryItemViewModel> Shown { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<MemoryGroupViewModel> Groups { get; private set; } = [];

    [ObservableProperty]
    public partial int Count { get; private set; }

    [ObservableProperty]
    public partial string? SearchText { get; set; }

    public ObservableCollection<string> PlatformFilters { get; } = [AllPlatforms];

    [ObservableProperty]
    public partial string SelectedPlatform { get; set; } = AllPlatforms;

    public IReadOnlyList<MemorySortOption> SortOptions { get; }

    public IReadOnlyList<GroupOption<MemoryItemViewModel>> GroupOptions { get; }

    public string GroupingTooltip => "Group by: " + SelectedGroup.Name;

    public string SortTooltip => "Sort by: " + SelectedSort.Name;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SortTooltip))]
    public partial MemorySortOption SelectedSort { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GroupingTooltip))]
    public partial GroupOption<MemoryItemViewModel> SelectedGroup { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMemories))]
    public partial bool IsEmpty { get; private set; }

    public bool HasMemories => !IsEmpty;

    [ObservableProperty]
    public partial bool IsSearchEmpty { get; private set; }

    // Message bars

    [ObservableProperty]
    public partial bool IsErrorOpen { get; set; }

    [ObservableProperty]
    public partial string? ErrorTitle { get; private set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; private set; }

    public static string CountText(int count) => count == 1 ? "1 memory" : string.Create(CultureInfo.CurrentCulture, $"{count} memories");

    public Task EnsureLoadedAsync() => _firstLoad ??= LoadAsync();

    /// <summary>Reads the memories</summary>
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
                var states = await Task.Run(() => Library.LoadAllAsync());
                _items = states.Select(Item).ToList();
                IsErrorOpen = false;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _items = [];
                ShowError("Can't read the card", $"Pockit couldn't read {Library.FolderPath}. Check that the card is inserted.");
            }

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

    internal DateTimeOffset Local(DateTimeOffset time) => TimeZoneInfo.ConvertTime(time, Services.Time.LocalTimeZone);

    internal void ShowError(string title, string message)
    {
        ErrorTitle = title;
        ErrorMessage = message;
        IsErrorOpen = true;
    }

    // Commands

    [RelayCommand]
    private void ClearSearch()
    {
        SearchText = null;
        SelectedPlatform = AllPlatforms;
    }
    
    public void ResetView()
    {
        ClearSearch();
        SelectedGroup = GroupOptions[0];
    }

    partial void OnIsLoadingChanged(bool value) => IsEmpty = _items.Count == 0 && !value;

    partial void OnSearchTextChanged(string? value) => ApplyFilter();

    partial void OnSelectedPlatformChanged(string value) => ApplyFilter();

    partial void OnSelectedSortChanged(MemorySortOption value) => ApplyFilter();

    partial void OnSelectedGroupChanged(GroupOption<MemoryItemViewModel> value) => ApplyFilter();

    private MemoryItemViewModel Item(SaveState state) => new(state) { Owner = this };

    private void Rebuild()
    {
        var selected = SelectedPlatform;
        PlatformFilters.Clear();
        PlatformFilters.Add(AllPlatforms);
        foreach (var platform in _items.Select(i => i.Platform).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase))
        {
            PlatformFilters.Add(platform);
        }

        SelectedPlatform = PlatformFilters.FirstOrDefault(p => p.Equals(selected, StringComparison.OrdinalIgnoreCase)) ?? AllPlatforms;
        Count = _items.Count;
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var search = SearchText?.Trim();
        var shown = _items.Where(i =>
            (string.IsNullOrEmpty(search) || i.Game.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                                          || i.Platform.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                                          || i.Core.Contains(search, StringComparison.CurrentCultureIgnoreCase))
            && (SelectedPlatform == AllPlatforms || i.Platform.Equals(SelectedPlatform, StringComparison.OrdinalIgnoreCase)));
        var sorted = (SelectedSort?.Apply(shown) ?? shown).ToList();

        var today = Services.Time.GetLocalNow().Date;
        foreach (var item in sorted)
        {
            item.Caption = RelativeDate.Capitalize(RelativeDate.Short(Local(item.State.SavedAt), today));
        }

        var group = SelectedGroup ?? GroupOption<MemoryItemViewModel>.None;
        var byCore = group == GroupOptions[0];
        Groups = group.Apply(sorted).Select(g => new MemoryGroupViewModel(
            g.Title,
            !byCore ? null : g.Title == MemoryItemViewModel.Cartridge ? CartridgeSubtitle : g.Rows[0].State.Platform,
            g.Rows,
            // Hidden memories are counted too
            byCore ? _items.Count(i => i.Core.Equals(g.Title, StringComparison.OrdinalIgnoreCase)) : null)).ToList();

        Shown = Groups.SelectMany(g => g.Items).ToList();
        IsSearchEmpty = Shown.Count == 0 && _items.Count > 0;
        IsEmpty = _items.Count == 0 && !IsLoading;
    }
}
