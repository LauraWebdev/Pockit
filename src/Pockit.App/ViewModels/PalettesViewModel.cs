using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pockit.App.Services;
using Pockit.Core.Api;
using Pockit.Core.GitHub;
using Pockit.Core.Net;
using Pockit.Core.Palettes;
using Pockit.Core.Storage;

namespace Pockit.App.ViewModels;

/// <summary>What the Palettes pages need</summary>
/// <param name="OpenFolder">Opens the file manager</param>
/// <param name="OpenUri">Opens the browser</param>
/// <param name="CopyText">Puts text on the clipboard</param>
/// <param name="PasteText">Reads text from the clipboard, <see langword="null"/> when there is none</param>
public sealed record PaletteServices(PaletteCatalogClient Catalog, IPaletteDialogs Dialogs, Func<string, Task> OpenFolder, Func<Uri, Task> OpenUri, Func<string, Task> CopyText, Func<Task<string?>> PasteText);

public sealed record PaletteSortOption(string Name, Func<IEnumerable<PaletteItemViewModel>, IEnumerable<PaletteItemViewModel>> Apply)
{
    public override string ToString() => Name;
}

public sealed partial class PalettesViewModel : ViewModelBase
{
    public const string AllFolders = "All folders";

    public static TimeSpan NoticeDuration { get; } = TimeSpan.FromSeconds(7);

    private readonly SettingsViewModel _settings;
    private List<PaletteItemViewModel> _items = [];
    private IReadOnlyList<string> _emptyFolders = [];
    private Task? _firstLoad;
    private int _notice;

    public PalettesViewModel() : this(new PocketPaths(@"E:\"), DesignServices(), new SettingsViewModel())
    {
        _firstLoad = Task.CompletedTask;
        _items =
        [
            Item(new PaletteFile("Classic/DMG Classic.pal", GbPalette.Classic, DateTimeOffset.Now)),
            Item(new PaletteFile("Classic/Pocket Grey.pal", GbPalette.Grays, DateTimeOffset.Now)),
            Item(new PaletteFile("Campfire.pal", GbPalette.Classic with { Sprites1 = GbPalette.Grays.Background }, DateTimeOffset.Now)),
        ];
        Rebuild();
    }

    /// <param name="paths">The card</param>
    /// <param name="services">Clients and dialogs</param>
    /// <param name="settings">Says whether to write .gbp files</param>
    public PalettesViewModel(PocketPaths paths, PaletteServices services, SettingsViewModel settings)
    {
        Library = new PaletteLibrary(paths);
        Services = services;
        _settings = settings;
        SortOptions =
        [
            new PaletteSortOption("Name", items => items.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)),
            new PaletteSortOption("Recently changed", items => items.OrderByDescending(i => i.File.ChangedAt).ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)),
        ];
        SelectedSort = SortOptions[0];
        GroupOptions = [new GroupOption<PaletteItemViewModel>("Folder", i => i.Folder), GroupOption<PaletteItemViewModel>.None];
        SelectedGroup = GroupOptions[0];
    }

    public PaletteLibrary Library { get; }

    public PaletteServices Services { get; }

    public IPageHost? Host { get; set; }

    public IReadOnlyList<PaletteItemViewModel> All => _items;

    [ObservableProperty]
    public partial IReadOnlyList<object> Items { get; private set; } = [];

    [ObservableProperty]
    public partial int Columns { get; set; } = 5;

    public ObservableCollection<string> FolderFilters { get; } = [AllFolders];

    [ObservableProperty]
    public partial string SelectedFolder { get; set; } = AllFolders;

    public IReadOnlyList<PaletteSortOption> SortOptions { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SortTooltip))]
    public partial PaletteSortOption SelectedSort { get; set; }

    public string SortTooltip => "Sort by: " + SelectedSort.Name;

    public IReadOnlyList<GroupOption<PaletteItemViewModel>> GroupOptions { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GroupingTooltip))]
    public partial GroupOption<PaletteItemViewModel> SelectedGroup { get; set; }

    public string GroupingTooltip => "Group by: " + SelectedGroup.Name;

    [ObservableProperty]
    public partial string? SearchText { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPalettes))]
    public partial bool IsEmpty { get; private set; }

    public bool HasPalettes => !IsEmpty;

    [ObservableProperty]
    public partial bool IsSearchEmpty { get; private set; }

    /// <summary>The folders that have palettes or are empty</summary>
    public IReadOnlyList<string> Folders => _items
        .Select(i => i.Folder)
        .Where(f => f.Length > 0)
        .Concat(_emptyFolders)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Order(StringComparer.CurrentCultureIgnoreCase)
        .ToArray();

    // Message bars

    [ObservableProperty]
    public partial bool IsInfoOpen { get; set; } = true;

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

    public Task EnsureLoadedAsync() => _firstLoad ??= LoadAsync();

    /// <summary>Reads the palettes from the card</summary>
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
                var files = await Task.Run(() => Library.LoadAllAsync());
                _emptyFolders = await Task.Run(Library.LoadFolders);
                _items = files.Select(Item).ToList();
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
    }

    public void OpenEditor(PaletteFile file)
    {
        if (Host is null || file.Palette is null)
        {
            return;
        }

        Host.OpenSubPage(file.Name, new PaletteEditorViewModel(this, file));
    }

    public void OpenEditorInstead(PaletteEditorViewModel editor, PaletteFile file)
    {
        Host?.CloseSubPage(editor);
        OpenEditor(file);
    }

    public bool IsOnCard(string relativePath) => _items.Any(i => i.RelativePath.Equals(relativePath, StringComparison.OrdinalIgnoreCase));

    /// <summary>Writes a palette and shows it in the list</summary>
    /// <returns>The file, or <see langword="null"/> when the card can't be written</returns>
    public async Task<PaletteFile?> SaveAsync(string relativePath, GbPalette palette)
    {
        try
        {
            var file = await Library.SaveAsync(relativePath, palette, _settings.WritePaletteGbp);
            var existing = Find(relativePath);
            if (existing is null)
            {
                _items.Add(Item(file));
            }
            else
            {
                existing.Update(file);
            }

            IsErrorOpen = false;
            Rebuild();
            return file;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ShowCardError();
            return null;
        }
    }

    /// <returns>The moved file, or <see langword="null"/> when cancelled or it failed</returns>
    public async Task<PaletteFile?> RenameAsync(PaletteFile file)
    {
        var form = new PaletteFormViewModel(PaletteFormKind.Rename, Library, Folders, current: file);
        if (!await Services.Dialogs.ShowFormAsync(form) || form.RelativePath is not { } path)
        {
            return null;
        }

        try
        {
            var moved = Library.Move(file, path);
            moved = moved with { ChangedAt = File.GetLastWriteTimeUtc(Library.FullPath(path)) };
            Find(file.RelativePath)?.Update(moved);
            _emptyFolders = Library.LoadFolders();
            IsErrorOpen = false;
            Rebuild();
            return moved;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ShowCardError();
            return null;
        }
    }

    public async Task<PaletteFile?> DuplicateAsync(PaletteFile file, GbPalette? colors = null)
    {
        if ((colors ?? file.Palette) is not { } palette)
        {
            return null;
        }

        string path;
        try
        {
            path = PaletteLibrary.PathOf(file.Folder, Library.FreeName(file.Folder, $"{file.Name} copy"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ShowCardError();
            return null;
        }

        var copy = await SaveAsync(path, palette);
        if (copy is not null)
        {
            ShowNotice("Duplicated", $"{copy.Name} is ready to edit.");
        }

        return copy;
    }

    /// <returns><see langword="true"/> when the palette is deleted</returns>
    public async Task<bool> DeleteAsync(PaletteFile file)
    {
        if (!await Services.Dialogs.ConfirmAsync($"Delete {file.Name}?",
                $"Pockit deletes {Library.RelativeFolderPath}/{file.RelativePath} from the card. You can't undo this.", "Delete"))
        {
            return false;
        }

        try
        {
            Library.Delete(file.RelativePath);
            _items.RemoveAll(i => i.RelativePath.Equals(file.RelativePath, StringComparison.OrdinalIgnoreCase));
            _emptyFolders = Library.LoadFolders();
            IsErrorOpen = false;
            Rebuild();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ShowCardError();
            return false;
        }
    }

    public async Task CopyShareCodeAsync(PaletteFile file, GbPalette? colors = null)
    {
        if ((colors ?? file.Palette) is not { } palette)
        {
            return;
        }

        await Services.CopyText(PaletteShareCode.Create(palette, file.RelativePath));
        ShowNotice("Share code copied", "Share it with your friends, it also works with Pocket Sync.");
    }

    public async Task ShowInFolderAsync(PaletteFile file)
    {
        try
        {
            await Services.OpenFolder(Path.GetDirectoryName(Library.FullPath(file.RelativePath))!);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ShowCardError();
        }
    }

    internal void ShowNotice(string title, string message)
    {
        NoticeTitle = title;
        NoticeMessage = message;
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
    private async Task NewPaletteAsync()
    {
        IReadOnlyList<PaletteStartOption> starts =
        [
            new("Game Boy greens", GbPalette.Classic),
            new("Grays", GbPalette.Grays),
            .. _items.Where(i => i.Palette is not null).OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).Select(i => new PaletteStartOption($"Copy of {i.Name}", i.Palette!)),
        ];
        var form = new PaletteFormViewModel(PaletteFormKind.New, Library, Folders, starts);

        if (await Services.Dialogs.ShowFormAsync(form) && form.RelativePath is { } path && form.Palette is { } palette
            && await SaveAsync(path, palette) is { } file)
        {
            OpenEditor(file);
        }
    }

    [RelayCommand]
    private async Task AddFromShareCodeAsync()
    {
        var form = new PaletteFormViewModel(PaletteFormKind.Import, Library, Folders);

        try
        {
            var clipboard = await Services.PasteText();
            if (PaletteShareCode.TryParse(clipboard) is not null)
            {
                form.Code = clipboard!.Trim();
            }
        }
        catch (Exception e) when (e is InvalidOperationException or NotSupportedException)
        {
        }

        if (await Services.Dialogs.ShowFormAsync(form) && form.RelativePath is { } path && form.Palette is { } palette
            && await SaveAsync(path, palette) is { } file)
        {
            ShowNotice($"Added {file.Name}", $"It's in {(file.Folder.Length == 0 ? "the palettes folder" : file.Folder)} on the card.");
        }
    }

    [RelayCommand]
    private void GetPalettes()
    {
        if (Host is null)
        {
            return;
        }

        var page = new GetPalettesViewModel(this);
        Host.OpenSubPage("Get palettes", page);
        _ = page.EnsureLoadedAsync();
    }

    [RelayCommand]
    private void Edit(PaletteItemViewModel? item)
    {
        if (item is not null)
        {
            OpenEditor(item.File);
        }
    }

    [RelayCommand]
    private Task RenameAsync(PaletteItemViewModel? item) => item is null ? Task.CompletedTask : RenameAsync(item.File);

    [RelayCommand]
    private Task DuplicateAsync(PaletteItemViewModel? item) => item is null ? Task.CompletedTask : DuplicateAsync(item.File);

    [RelayCommand]
    private Task CopyShareCodeAsync(PaletteItemViewModel? item) => item is null ? Task.CompletedTask : CopyShareCodeAsync(item.File);

    [RelayCommand]
    private Task ShowInFolderAsync(PaletteItemViewModel? item) => item is null ? Task.CompletedTask : ShowInFolderAsync(item.File);

    [RelayCommand]
    private Task DeleteAsync(PaletteItemViewModel? item) => item is null ? Task.CompletedTask : DeleteAsync(item.File);

    [RelayCommand]
    private void ClearSearch()
    {
        SearchText = null;
        SelectedFolder = AllFolders;
    }

    public void ResetView()
    {
        ClearSearch();
        SelectedGroup = GroupOptions[0];
    }

    partial void OnIsLoadingChanged(bool value) => IsEmpty = _items.Count == 0 && !value;

    partial void OnSearchTextChanged(string? value) => ApplyFilter();

    partial void OnSelectedFolderChanged(string value) => ApplyFilter();

    partial void OnSelectedSortChanged(PaletteSortOption value) => ApplyFilter();

    partial void OnSelectedGroupChanged(GroupOption<PaletteItemViewModel> value) => ApplyFilter();

    partial void OnColumnsChanged(int value) => ApplyFilter();

    private PaletteItemViewModel Item(PaletteFile file) => new(file) { Owner = this };

    private PaletteItemViewModel? Find(string relativePath) =>
        _items.FirstOrDefault(i => i.RelativePath.Equals(relativePath, StringComparison.OrdinalIgnoreCase));

    private void Rebuild()
    {
        var selected = SelectedFolder;
        FolderFilters.Clear();
        FolderFilters.Add(AllFolders);
        foreach (var folder in _items.Select(i => i.Folder).Where(f => f.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase))
        {
            FolderFilters.Add(folder);
        }

        if (_items.Any(i => i.Folder.Length == 0))
        {
            FolderFilters.Add(PaletteFolderOption.NoFolderTitle);
        }

        SelectedFolder = FolderFilters.FirstOrDefault(f => f.Equals(selected, StringComparison.OrdinalIgnoreCase)) ?? AllFolders;
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        if (SelectedSort is null || SelectedGroup is null)
        {
            return;
        }

        var search = SearchText?.Trim();
        var shown = _items.Where(i => (string.IsNullOrEmpty(search) || i.RelativePath.Contains(search, StringComparison.CurrentCultureIgnoreCase)) && (SelectedFolder == AllFolders || (SelectedFolder == PaletteFolderOption.NoFolderTitle ? i.Folder.Length == 0 : i.Folder.Equals(SelectedFolder, StringComparison.OrdinalIgnoreCase))));
        var sorted = SelectedSort.Apply(shown).ToList();

        Items = PaletteRows.Build(sorted, Columns, SelectedGroup.IsNone ? null : (folder, cards) => new PaletteGroupViewModel(folder.Length == 0 ? PaletteFolderOption.NoFolderTitle : folder, cards.Count));
        IsSearchEmpty = sorted.Count == 0 && _items.Count > 0;
        IsEmpty = _items.Count == 0 && !IsLoading;
    }

    private async Task CloseNoticeLaterAsync(int notice)
    {
        await Task.Delay(NoticeDuration);
        if (notice == _notice)
        {
            IsNoticeOpen = false;
        }
    }

    private static PaletteServices DesignServices()
    {
        var http = new HttpClient();
        var api = new CachedApiClient(http, new ApiCache(Path.GetTempPath()), TimeProvider.System);
        return new PaletteServices(new PaletteCatalogClient(new GitHubClient(api, () => null), new FileDownloader(http), Path.GetTempPath()), new NoDialogs(),
            _ => Task.CompletedTask, _ => Task.CompletedTask, _ => Task.CompletedTask, () => Task.FromResult<string?>(null));
    }

    private sealed class NoDialogs : IPaletteDialogs
    {
        public Task<bool> ShowFormAsync(PaletteFormViewModel form) => Task.FromResult(false);

        public Task<bool> ConfirmAsync(string title, string message, string action) => Task.FromResult(false);
    }
}
