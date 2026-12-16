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
using Pockit.App.Services;
using Pockit.Core.Screenshots;
using Pockit.Core.Storage;

namespace Pockit.App.ViewModels;

/// <summary>What the Screenshots page needs</summary>
/// <param name="OpenFolder">Opens the file manager</param>
/// <param name="CopyPicture">Puts a picture on the clipboard</param>
/// <param name="CopyFiles">Puts files on the clipboard</param>
/// <param name="Time">For the date groups</param>
public sealed record ScreenshotServices(
    IScreenshotDialogs Dialogs,
    Func<string, Task> OpenFolder,
    Func<Bitmap, Task> CopyPicture,
    Func<IReadOnlyList<string>, Task> CopyFiles,
    TimeProvider Time);

public enum ScreenshotGrouping
{
    Date,
    Game,
    Platform,
    None,
}

public enum ScreenshotSort
{
    Newest,
    Oldest,
    Game,
}

public sealed partial class ScreenshotsViewModel : ViewModelBase
{
    public const string AllPlatforms = "All platforms";

    public static TimeSpan NoticeDuration { get; } = TimeSpan.FromSeconds(7);

    private List<ScreenshotItemViewModel> _items = [];
    private List<ScreenshotGroupViewModel> _groups = [];
    private Task? _firstLoad;
    private int _notice;
    private bool _isSelecting;

    public ScreenshotsViewModel() : this(new PocketPaths(@"E:\"), DesignServices())
    {
        _firstLoad = Task.CompletedTask;
        var now = DateTimeOffset.Now;
        _items =
        [
            Item(new Screenshot(@"E:\Memories\Screenshots\1.png", now.AddHours(-1), 4096, 160, 144, 1600, 1440,
                new ScreenshotMetadata("Spiritualized", "GB", "Pokémon Gold.gbc", "Game Boy"))),
            Item(new Screenshot(@"E:\Memories\Screenshots\2.png", now.AddDays(-1), 8192, 256, 224, 1600, 1400,
                new ScreenshotMetadata("agg23", "SNES", "Super Metroid.sfc", "Super Nintendo"))),
            Item(new Screenshot(@"E:\Memories\Screenshots\3.png", now.AddDays(-40), 8192, 240, 160, 1600, 1067,
                new ScreenshotMetadata("Spiritualized", "GBA", "Metroid Fusion.gba", "Game Boy Advance"))),
        ];
        Rebuild();
    }

    /// <param name="paths">The card</param>
    /// <param name="services">Dialogs and the clipboard</param>
    public ScreenshotsViewModel(PocketPaths paths, ScreenshotServices services)
    {
        Library = new ScreenshotLibrary(paths);
        Services = services;
        ExportAll = Choices(ExportAllHeading, []);
        ExportSelection = Choices(ExportSelectionHeading, []);
    }

    public ScreenshotLibrary Library { get; }

    public ScreenshotServices Services { get; }

    public IReadOnlyList<ScreenshotItemViewModel> All => _items;

    public IReadOnlyList<ScreenshotItemViewModel> Shown { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<object> Items { get; private set; } = [];

    [ObservableProperty]
    public partial double AvailableWidth { get; set; } = 1000;

    [ObservableProperty]
    public partial string? SearchText { get; set; }

    public ObservableCollection<string> PlatformFilters { get; } = [AllPlatforms];

    [ObservableProperty]
    public partial string SelectedPlatform { get; set; } = AllPlatforms;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GroupingTooltip), nameof(IsGroupedByDate), nameof(IsGroupedByGame), nameof(IsGroupedByPlatform), nameof(IsNotGrouped))]
    public partial ScreenshotGrouping Grouping { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SortTooltip), nameof(IsSortedByNewest), nameof(IsSortedByOldest), nameof(IsSortedByGame))]
    public partial ScreenshotSort Sort { get; set; }

    public string GroupingTooltip => "Group by: " + Grouping switch
    {
        ScreenshotGrouping.Game => "Game",
        ScreenshotGrouping.Platform => "Platform",
        ScreenshotGrouping.None => "None",
        _ => "Date",
    };

    public string SortTooltip => "Sort by: " + Sort switch
    {
        ScreenshotSort.Oldest => "Oldest first",
        ScreenshotSort.Game => "Game name",
        _ => "Newest first",
    };

    public bool IsGroupedByDate => Grouping == ScreenshotGrouping.Date;

    public bool IsGroupedByGame => Grouping == ScreenshotGrouping.Game;

    public bool IsGroupedByPlatform => Grouping == ScreenshotGrouping.Platform;

    public bool IsNotGrouped => Grouping == ScreenshotGrouping.None;

    public bool IsSortedByNewest => Sort == ScreenshotSort.Newest;

    public bool IsSortedByOldest => Sort == ScreenshotSort.Oldest;

    public bool IsSortedByGame => Sort == ScreenshotSort.Game;

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    [ObservableProperty]
    public partial bool IsExporting { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasScreenshots))]
    public partial bool IsEmpty { get; private set; }

    public bool HasScreenshots => !IsEmpty;

    [ObservableProperty]
    public partial bool IsSearchEmpty { get; private set; }

    // Selection

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSelecting), nameof(ShowsFilters), nameof(SelectionText))]
    [NotifyCanExecuteChangedFor(nameof(CopySelectedCommand), nameof(DeleteSelectedCommand))]
    public partial int SelectedCount { get; private set; }

    public bool IsSelecting => SelectedCount > 0;

    public bool ShowsFilters => HasScreenshots && !IsSelecting;

    public string SelectionText => string.Create(CultureInfo.CurrentCulture, $"{SelectedCount} selected");

    public IReadOnlyList<ScreenshotItemViewModel> Selected => Shown.Where(i => i.IsSelected).ToList();

    // Export menus

    [ObservableProperty]
    public partial ScreenshotExportChoices ExportAll { get; private set; }

    [ObservableProperty]
    public partial ScreenshotExportChoices ExportSelection { get; private set; }

    // Viewer

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsViewing))]
    public partial ScreenshotViewerViewModel? Viewer { get; private set; }

    public bool IsViewing => Viewer is not null;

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

    public static string CountText(int count) => count == 1 ? "1 screenshot" : string.Create(CultureInfo.CurrentCulture, $"{count} screenshots");

    public Task EnsureLoadedAsync() => _firstLoad ??= LoadAsync();

    /// <summary>Reads the screenshots</summary>
    [RelayCommand]
    public async Task LoadAsync()
    {
        if (IsLoading)
        {
            return;
        }

        IsLoading = true;
        try
        {
            try
            {
                var screenshots = await Task.Run(() => Library.LoadAllAsync());
                _items = screenshots.Select(Item).ToList();
                IsErrorOpen = false;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _items = [];
                ShowError("Can't read the card", $"Pockit couldn't read {Library.FolderPath}. Check that the card is inserted.");
            }

            Viewer = null;
            Rebuild();
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>Opens the viewer, or selects when selecting</summary>
    [RelayCommand]
    public void Open(ScreenshotItemViewModel? item)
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

        Viewer = new ScreenshotViewerViewModel(this, Shown, item);
    }

    public void CloseViewer() => Viewer = null;

    /// <summary>Exports at <paramref name="size"/> to a folder the user picks</summary>
    public async Task ExportAsync(IReadOnlyList<Screenshot> screenshots, ScreenshotExportSize size)
    {
        var pictures = screenshots.Where(s => s.IsPicture).ToList();
        if (pictures.Count == 0 || await Services.Dialogs.PickExportFolderAsync() is not { } folder)
        {
            return;
        }

        IsExporting = true;
        try
        {
            await Task.Run(() =>
            {
                foreach (var screenshot in pictures)
                {
                    ScreenshotPictures.Export(screenshot, size, folder);
                }
            });

            ShowNotice(pictures.Count == 1 ? "Exported 1 screenshot" : $"Exported {pictures.Count} screenshots", $"They're in {folder}.", folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            ShowError("Can't export the screenshots", $"Pockit couldn't save them to {folder}. {e.Message}");
        }
        finally
        {
            IsExporting = false;
        }
    }

    public async Task CopyAsync(IReadOnlyList<ScreenshotItemViewModel> items)
    {
        var pictures = items.Where(i => !i.IsBroken).ToList();
        try
        {
            if (pictures.Count == 1)
            {
                var screenshot = pictures[0].Screenshot;
                var picture = await Task.Run(() => ScreenshotPictures.Render(screenshot, ScreenshotExportSize.PocketDisplay));
                await Services.CopyPicture(picture);
                ShowNotice("Copied", "Paste the screenshot into any app.");
            }
            else if (pictures.Count > 1)
            {
                await Services.CopyFiles(pictures.Select(i => i.Screenshot.Path).ToList());
                ShowNotice($"Copied {pictures.Count} screenshots", "Paste them into a folder.");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            ShowError("Can't copy", $"Pockit couldn't read the screenshot. {e.Message}");
        }
    }

    /// <returns><see langword="true"/> when the screenshots are deleted</returns>
    public async Task<bool> DeleteAsync(IReadOnlyList<ScreenshotItemViewModel> items)
    {
        if (items.Count == 0)
        {
            return false;
        }

        var (title, message) = items.Count == 1
            ? ("Delete this screenshot?", "Pockit deletes it from the card. You can't undo this.")
            : ($"Delete {items.Count} screenshots?", "Pockit deletes them from the card. You can't undo this.");
        if (!await Services.Dialogs.ConfirmAsync(title, message, "Delete"))
        {
            return false;
        }

        var deleted = new List<ScreenshotItemViewModel>();
        try
        {
            foreach (var item in items)
            {
                Library.Delete(item.Screenshot);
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

        Viewer?.Remove(deleted);
        Rebuild();
        return deleted.Count == items.Count;
    }

    internal void OnSelectionChanged()
    {
        if (_isSelecting)
        {
            return;
        }

        var selected = Selected;
        SelectedCount = selected.Count;
        foreach (var group in _groups)
        {
            group.Refresh();
        }

        ExportSelection = Choices(ExportSelectionHeading, selected);
    }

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

    internal ScreenshotExportChoices Choices(Func<int, string> heading, IReadOnlyList<ScreenshotItemViewModel> items)
    {
        var screenshots = items.Where(i => !i.IsBroken).Select(i => i.Screenshot).ToList();
        return new ScreenshotExportChoices(heading(screenshots.Count), screenshots, ExportAsync);
    }

    internal DateTimeOffset Local(DateTimeOffset time) => TimeZoneInfo.ConvertTime(time, Services.Time.LocalTimeZone);

    // Commands

    [RelayCommand]
    private void GroupBy(ScreenshotGrouping grouping) => Grouping = grouping;

    [RelayCommand]
    private void SortBy(ScreenshotSort sort) => Sort = sort;

    [RelayCommand]
    private void ClearSearch()
    {
        SearchText = null;
        SelectedPlatform = AllPlatforms;
    }

    public void ResetView()
    {
        ClearSearch();
        Grouping = ScreenshotGrouping.Date;
    }

    [RelayCommand]
    private void SelectAll() => SetSelected(Shown, true);

    [RelayCommand]
    private void ClearSelection() => SetSelected(_items, false);

    [RelayCommand(CanExecute = nameof(IsSelecting))]
    private Task CopySelectedAsync() => CopyAsync(Selected);

    [RelayCommand(CanExecute = nameof(IsSelecting))]
    private Task DeleteSelectedAsync() => DeleteAsync(Selected);

    [RelayCommand]
    private async Task OpenNoticeFolderAsync()
    {
        if (NoticeFolder is { } folder)
        {
            await Services.OpenFolder(folder);
        }
    }

    partial void OnIsLoadingChanged(bool value) => IsEmpty = _items.Count == 0 && !value;

    partial void OnIsEmptyChanged(bool value) => OnPropertyChanged(nameof(ShowsFilters));

    partial void OnSearchTextChanged(string? value) => ApplyFilter();

    partial void OnSelectedPlatformChanged(string value) => ApplyFilter();

    partial void OnGroupingChanged(ScreenshotGrouping value) => ApplyFilter();

    partial void OnSortChanged(ScreenshotSort value) => ApplyFilter();

    partial void OnAvailableWidthChanged(double value) => Layout();

    private ScreenshotItemViewModel Item(Screenshot screenshot) => new(screenshot) { Owner = this };

    private void SetSelected(IEnumerable<ScreenshotItemViewModel> items, bool selected)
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
        foreach (var platform in _items.Select(i => i.Platform).Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase))
        {
            PlatformFilters.Add(platform);
        }

        SelectedPlatform = PlatformFilters.FirstOrDefault(p => p.Equals(selected, StringComparison.OrdinalIgnoreCase)) ?? AllPlatforms;
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var search = SearchText?.Trim();
        var shown = _items.Where(i =>
            (string.IsNullOrEmpty(search) || i.Game.Contains(search, StringComparison.CurrentCultureIgnoreCase) || i.Platform.Contains(search, StringComparison.CurrentCultureIgnoreCase))
            && (SelectedPlatform == AllPlatforms || i.Platform.Equals(SelectedPlatform, StringComparison.OrdinalIgnoreCase)));

        var byName = StringComparer.CurrentCultureIgnoreCase;
        var sorted = Sort switch
        {
            ScreenshotSort.Oldest => shown.OrderBy(i => i.Screenshot.TakenAt),
            ScreenshotSort.Game => shown.OrderBy(i => i.Game, byName).ThenByDescending(i => i.Screenshot.TakenAt),
            _ => shown.OrderByDescending(i => i.Screenshot.TakenAt),
        };

        // Hidden screenshots don't stay selected
        var list = sorted.ToList();
        _isSelecting = true;
        foreach (var item in _items.Except(list))
        {
            item.IsSelected = false;
        }

        _isSelecting = false;

        var today = Services.Time.GetLocalNow().Date;
        foreach (var item in list)
        {
            var taken = Local(item.Screenshot.TakenAt);
            var time = taken.Date == today || taken.Date == today.AddDays(-1) ? taken.ToString("t", CultureInfo.CurrentCulture) : taken.ToString("d", CultureInfo.CurrentCulture);
            item.Caption = item.Platform.Length > 0 ? $"{item.Platform} · {time}" : time;
        }

        _groups = Grouping switch
        {
            ScreenshotGrouping.Game => list.GroupBy(i => i.Game, byName).OrderBy(g => g.Key, byName)
                .Select(g => new ScreenshotGroupViewModel(g.Key, g.ToList())).ToList(),
            ScreenshotGrouping.Platform => list.GroupBy(i => i.Platform.Length > 0 ? i.Platform : "Unknown platform", byName).OrderBy(g => g.Key, byName)
                .Select(g => new ScreenshotGroupViewModel(g.Key, g.ToList())).ToList(),
            ScreenshotGrouping.None => list.Count > 0 ? [new ScreenshotGroupViewModel(string.Empty, list)] : [],
            _ => DateGroups(list, today).Select(g => new ScreenshotGroupViewModel(g.Key, g.ToList())).ToList(),
        };

        Shown = _groups.SelectMany(g => g.Items).ToList();
        IsSearchEmpty = Shown.Count == 0 && _items.Count > 0;
        IsEmpty = _items.Count == 0 && !IsLoading;
        ExportAll = Choices(ExportAllHeading, _items);
        OnSelectionChanged();
        Layout();
    }

    private void Layout()
    {
        var items = new List<object>();
        foreach (var group in _groups)
        {
            if (Grouping != ScreenshotGrouping.None)
            {
                items.Add(group);
            }

            items.AddRange(ScreenshotRows.Build(group.Items, AvailableWidth));
        }

        Items = items;
    }

    private IEnumerable<IGrouping<string, ScreenshotItemViewModel>> DateGroups(List<ScreenshotItemViewModel> items, DateTime today)
    {
        var groups = items.GroupBy(i => DateTitle(Local(i.Screenshot.TakenAt), today));
        return Sort == ScreenshotSort.Oldest
            ? groups.OrderBy(g => g.Min(i => i.Screenshot.TakenAt))
            : groups.OrderByDescending(g => g.Max(i => i.Screenshot.TakenAt));
    }

    private static string DateTitle(DateTimeOffset taken, DateTime today) => taken.Date == today ? "Today" : taken.Date == today.AddDays(-1) ? "Yesterday" : taken.ToString("MMMM yyyy", CultureInfo.CurrentCulture);

    private static string ExportAllHeading(int count) => count == 1 ? "Export 1 screenshot at" : string.Create(CultureInfo.CurrentCulture, $"Export all {count} screenshots at");

    private static string ExportSelectionHeading(int count) => $"Export {CountText(count)} at";

    private async Task CloseNoticeLaterAsync(int notice)
    {
        await Task.Delay(NoticeDuration);
        if (notice == _notice)
        {
            IsNoticeOpen = false;
        }
    }

    private static ScreenshotServices DesignServices() => new(new NoDialogs(), _ => Task.CompletedTask, _ => Task.CompletedTask, _ => Task.CompletedTask, TimeProvider.System);

    private sealed class NoDialogs : IScreenshotDialogs
    {
        public Task<string?> PickExportFolderAsync() => Task.FromResult<string?>(null);

        public Task<bool> ConfirmAsync(string title, string message, string action) => Task.FromResult(false);
    }
}
