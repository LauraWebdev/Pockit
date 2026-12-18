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

    public static TimeSpan NoticeDuration { get; } = TimeSpan.FromSeconds(7);

    private List<MemoryItemViewModel> _items = [];
    private Task? _firstLoad;
    private bool _reloadPending;
    private int _notice;
    private bool _isSelecting;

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
    [NotifyCanExecuteChangedFor(nameof(ExportAllCommand))]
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
    public partial bool IsBusy { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMemories))]
    public partial bool IsEmpty { get; private set; }

    public bool HasMemories => !IsEmpty;

    [ObservableProperty]
    public partial bool IsSearchEmpty { get; private set; }

    // Selection

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSelecting), nameof(ShowsFilters), nameof(SelectionText))]
    [NotifyCanExecuteChangedFor(nameof(ExportSelectedCommand), nameof(DeleteSelectedCommand))]
    public partial int SelectedCount { get; private set; }

    public bool IsSelecting => SelectedCount > 0;

    public bool ShowsFilters => HasMemories && !IsSelecting;

    public string SelectionText => string.Create(CultureInfo.CurrentCulture, $"{SelectedCount} selected");

    public IReadOnlyList<MemoryItemViewModel> Selected => Shown.Where(i => i.IsSelected).ToList();

    // Details

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDetailsOpen))]
    public partial MemoryItemViewModel? Details { get; private set; }

    public bool IsDetailsOpen => Details is not null;

    // Message bars

    [ObservableProperty]
    public partial bool IsErrorOpen { get; set; }

    [ObservableProperty]
    public partial string? ErrorTitle { get; private set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; private set; }

    [ObservableProperty]
    public partial bool IsNoticeOpen { get; set; }

    [ObservableProperty]
    public partial string? NoticeTitle { get; private set; }

    [ObservableProperty]
    public partial string? NoticeMessage { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoticeFolder))]
    public partial string? NoticeFolder { get; private set; }

    public bool HasNoticeFolder => NoticeFolder is not null;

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
            var shown = Details?.State.Path;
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
            Details = Shown.FirstOrDefault(i => i.State.Path == shown);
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

    [RelayCommand]
    public void Open(MemoryItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        if (IsSelecting)
        {
            item.IsSelected = !item.IsSelected;
            return;
        }

        Details = item == Details ? null : item;
    }

    public async Task ExportAsync(IReadOnlyList<MemoryItemViewModel> items)
    {
        if (items.Count == 0 || await Services.Dialogs.PickSaveFolderAsync("Choose where to export the memories") is not { } folder)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var states = items.Select(i => i.State).ToList();
            await Task.Run(() =>
            {
                foreach (var state in states)
                {
                    SaveStateLibrary.Export(state, folder);
                }
            });

            ShowNotice("Exported " + CountText(items.Count), $"Exported to {folder}.", folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowError("Can't export the memories", $"Pockit couldn't copy them to {folder}. {e.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task<bool> DeleteAsync(IReadOnlyList<MemoryItemViewModel> items)
    {
        if (items.Count == 0)
        {
            return false;
        }

        var (title, message) = items.Count == 1 ? ("Delete this memory?", "Pockit deletes it from the card. You can't undo this.") : ($"Delete {items.Count} memories?", "Pockit deletes them from the card. You can't undo this.");
        if (!await Services.Dialogs.ConfirmAsync(title, message, "Delete"))
        {
            return false;
        }

        var deleted = new List<MemoryItemViewModel>();
        try
        {
            foreach (var item in items)
            {
                Library.Delete(item.State);
                deleted.Add(item);
            }

            IsErrorOpen = false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ShowCardError();
        }

        _items.RemoveAll(deleted.Contains);
        foreach (var item in deleted)
        {
            item.IsSelected = false;
        }

        if (Details is { } shown && deleted.Contains(shown))
        {
            Details = null;
        }

        Rebuild();
        return deleted.Count == items.Count;
    }

    internal void OnSelectionChanged()
    {
        if (_isSelecting)
        {
            return;
        }

        SelectedCount = Selected.Count;
        foreach (var group in Groups)
        {
            group.Refresh();
        }

        // The details are about one memory
        if (IsSelecting)
        {
            Details = null;
        }
    }

    internal DateTimeOffset Local(DateTimeOffset time) => TimeZoneInfo.ConvertTime(time, Services.Time.LocalTimeZone);

    internal void ShowNotice(string title, string message, string? folder = null)
    {
        NoticeTitle = title;
        NoticeMessage = message;
        NoticeFolder = folder;
        IsNoticeOpen = true;
        var notice = ++_notice;
        _ = CloseNoticeLaterAsync(notice);
    }

    internal void ShowError(string title, string message)
    {
        ErrorTitle = title;
        ErrorMessage = message;
        IsErrorOpen = true;
    }

    internal void ShowCardError() => ShowError("Can't write to the card", $"Pockit couldn't change files on {Library.Paths.Root}. Check that the card is inserted and isn't write-protected.");

    // Commands

    [RelayCommand]
    private async Task ImportAsync()
    {
        var files = await Services.Dialogs.PickSaveStatesAsync();
        if (files.Count == 0)
        {
            return;
        }

        var results = new Dictionary<SaveStateImport, int>();
        var failed = false;
        IsBusy = true;
        try
        {
            foreach (var file in files)
            {
                var result = await Task.Run(() => Library.ImportAsync(file));
                results[result] = results.GetValueOrDefault(result) + 1;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            failed = true;
        }
        finally
        {
            IsBusy = false;
        }

        await LoadAsync();
        var imported = results.GetValueOrDefault(SaveStateImport.Imported);
        var skipped = SkippedText(results);
        if (failed)
        {
            ShowCardError();
        }
        else if (imported == 0)
        {
            ShowError("Nothing was imported", skipped);
        }
        else
        {
            ShowNotice("Imported " + CountText(imported), skipped.Length > 0 ? skipped : "You find them in the Memories menu of your Analogue Pocket.");
        }
    }

    [RelayCommand(CanExecute = nameof(HasAny))]
    private Task ExportAllAsync() => ExportAsync(_items);

    private bool HasAny() => Count > 0;

    [RelayCommand(CanExecute = nameof(IsSelecting))]
    private Task ExportSelectedAsync() => ExportAsync(Selected);

    [RelayCommand(CanExecute = nameof(IsSelecting))]
    private Task DeleteSelectedAsync() => DeleteAsync(Selected);

    [RelayCommand]
    private void SelectAll() => SetSelected(Shown, true);

    [RelayCommand]
    private void ClearSelection() => SetSelected(_items, false);

    [RelayCommand]
    private void CloseDetails() => Details = null;

    [RelayCommand]
    private async Task ExportDetailsAsync()
    {
        if (Details is { } item)
        {
            await ExportAsync([item]);
        }
    }

    [RelayCommand]
    private async Task DeleteDetailsAsync()
    {
        if (Details is { } item)
        {
            await DeleteAsync([item]);
        }
    }

    [RelayCommand]
    private async Task ShowDetailsInFolderAsync()
    {
        if (Details is { } item)
        {
            await Services.OpenFolder(Path.GetDirectoryName(item.State.Path)!);
        }
    }

    [RelayCommand]
    private void ClearSearch()
    {
        SearchText = null;
        SelectedPlatform = AllPlatforms;
    }
    
    public void ResetView()
    {
        ClearSearch();
        ClearSelection();
        Details = null;
        SelectedGroup = GroupOptions[0];
    }

    [RelayCommand]
    private async Task OpenNoticeFolderAsync()
    {
        if (NoticeFolder is { } folder)
        {
            await Services.OpenFolder(folder);
        }
    }

    partial void OnDetailsChanged(MemoryItemViewModel? oldValue, MemoryItemViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.IsShown = false;
        }

        if (newValue is not null)
        {
            newValue.IsShown = true;
        }
    }

    partial void OnIsLoadingChanged(bool value) => IsEmpty = _items.Count == 0 && !value;

    partial void OnIsEmptyChanged(bool value) => OnPropertyChanged(nameof(ShowsFilters));

    partial void OnSearchTextChanged(string? value) => ApplyFilter();

    partial void OnSelectedPlatformChanged(string value) => ApplyFilter();

    partial void OnSelectedSortChanged(MemorySortOption value) => ApplyFilter();

    partial void OnSelectedGroupChanged(GroupOption<MemoryItemViewModel> value) => ApplyFilter();

    private MemoryItemViewModel Item(SaveState state) => new(state) { Owner = this };

    private static string SkippedText(Dictionary<SaveStateImport, int> results)
    {
        var parts = new List<string>();
        if (results.GetValueOrDefault(SaveStateImport.AlreadyOnCard) is > 0 and var already)
        {
            parts.Add(already == 1 ? "1 is already on the card" : $"{already} are already on the card");
        }

        if (results.GetValueOrDefault(SaveStateImport.NotASaveState) is > 0 and var other)
        {
            parts.Add(other == 1 ? "1 isn't a Pocket memory" : $"{other} aren't Pocket memories");
        }

        if (results.GetValueOrDefault(SaveStateImport.NoSlotLeft) is > 0 and var full)
        {
            parts.Add(full == 1 ? "1 has no free slot on the card" : $"{full} have no free slot on the card");
        }

        return parts.Count > 0 ? "Skipped: " + string.Join(", ", parts) + "." : string.Empty;
    }

    private void SetSelected(IEnumerable<MemoryItemViewModel> items, bool selected)
    {
        _isSelecting = true;
        try
        {
            foreach (var item in items)
            {
                item.IsSelected = selected;
            }
        }
        finally
        {
            _isSelecting = false;
        }

        OnSelectionChanged();
    }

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

        _isSelecting = true;
        foreach (var item in _items.Except(sorted))
        {
            item.IsSelected = false;
        }

        _isSelecting = false;
        if (Details is { } details && !sorted.Contains(details))
        {
            Details = null;
        }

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
        OnSelectionChanged();
    }

    private async Task CloseNoticeLaterAsync(int notice)
    {
        await Task.Delay(NoticeDuration);
        if (notice == _notice)
        {
            IsNoticeOpen = false;
        }
    }
}
