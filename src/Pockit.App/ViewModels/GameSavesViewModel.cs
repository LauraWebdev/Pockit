using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pockit.App.Services;
using Pockit.Core.Platforms;
using Pockit.Core.Saves;
using Pockit.Core.Storage;

namespace Pockit.App.ViewModels;

/// <summary>What the Saves page needs</summary>
/// <param name="OpenFolder">Opens the file manager</param>
/// <param name="Time">Current time</param>
/// <param name="DefaultBackupFolder">Path where backups should be written</param>
public sealed record SaveServices(ISaveDialogs Dialogs, Func<string, Task> OpenFolder, TimeProvider Time, string DefaultBackupFolder);

public sealed record SaveSortOption(string Name, Func<IEnumerable<SaveRowViewModel>, IEnumerable<SaveRowViewModel>> Apply)
{
    public override string ToString() => Name;
}

public sealed partial class GameSavesViewModel : ViewModelBase
{
    public const string AllPlatforms = "All platforms";

    public static TimeSpan NoticeDuration { get; } = TimeSpan.FromSeconds(7);

    private readonly SettingsViewModel _settings;
    private List<SaveRowViewModel> _rows = [];
    private DateTimeOffset? _lastBackup;
    private Task? _firstLoad;
    private bool _reloadPending;
    private int _notice;

    public GameSavesViewModel() : this(new PocketPaths(@"E:\"), DesignServices(), new SettingsViewModel())
    {
        _firstLoad = Task.CompletedTask;
        var now = DateTimeOffset.Now;
        var emerald = new SaveFile(@"E:\Saves\gba\common\Pokemon - Emerald Version.sav", "gba/common/Pokemon - Emerald Version.sav", now.AddHours(-2), 131072);
        var crystal = new SaveFile(@"E:\Saves\gbc\common\Pokemon - Crystal Version.sav", "gbc/common/Pokemon - Crystal Version.sav", now.AddDays(-3), 32768);
        var version = new SaveVersion(@"C:\Backups\1.sav", now.AddDays(-1), now.AddDays(-3), 32768);
        _rows =
        [
            new SaveRowViewModel(new SaveBackupStatus(emerald, [version], null), "Game Boy Advance"),
            new SaveRowViewModel(new SaveBackupStatus(crystal, [version], version), "Game Boy Color"),
        ];
        Refresh();
    }

    public GameSavesViewModel(PocketPaths paths, SaveServices services, SettingsViewModel settings)
    {
        Paths = paths;
        Library = new SaveLibrary(paths);
        Services = services;
        _settings = settings;

        var byName = StringComparer.CurrentCultureIgnoreCase;
        SortOptions =
        [
            new SaveSortOption("Last changed", rows => rows.OrderByDescending(r => r.Save.ChangedAt).ThenBy(r => r.Game, byName)),
            new SaveSortOption("Game name", rows => rows.OrderBy(r => r.Game, byName)),
            new SaveSortOption("Size", rows => rows.OrderByDescending(r => r.Save.Size).ThenBy(r => r.Game, byName)),
        ];
        SelectedSort = SortOptions[0];
        GroupOptions =
        [
            new GroupOption<SaveRowViewModel>("Platform", r => r.Platform),
            GroupOption<SaveRowViewModel>.None,
        ];
        SelectedGroup = GroupOptions[0];
    }

    public PocketPaths Paths { get; }

    public SaveLibrary Library { get; }

    public SaveServices Services { get; }

    public IPageHost? Host { get; set; }

    public IReadOnlyList<SaveRowViewModel> All => _rows;

    public string BackupFolder => _settings.SaveBackupFolder ?? Services.DefaultBackupFolder;

    public SaveBackupStore Store => new(BackupFolder);

    [ObservableProperty]
    public partial IReadOnlyList<object> Items { get; private set; } = [];

    [ObservableProperty]
    public partial int Count { get; private set; }

    public ObservableCollection<string> PlatformFilters { get; } = [AllPlatforms];

    public IReadOnlyList<SaveSortOption> SortOptions { get; }

    public IReadOnlyList<GroupOption<SaveRowViewModel>> GroupOptions { get; }

    public string GroupingTooltip => "Group by: " + SelectedGroup.Name;

    public string SortTooltip => "Sort by: " + SelectedSort.Name;

    [ObservableProperty]
    public partial string? SearchText { get; set; }

    [ObservableProperty]
    public partial string SelectedPlatform { get; set; } = AllPlatforms;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SortTooltip))]
    public partial SaveSortOption SelectedSort { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GroupingTooltip))]
    public partial GroupOption<SaveRowViewModel> SelectedGroup { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BackUpNowCommand))]
    public partial bool IsLoading { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BackUpNowCommand))]
    public partial bool IsBusy { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSaves))]
    public partial bool IsEmpty { get; private set; }

    public bool HasSaves => !IsEmpty;

    [ObservableProperty]
    public partial bool IsSearchEmpty { get; private set; }

    // Backup

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBackupNeeded), nameof(BackupTitle))]
    [NotifyCanExecuteChangedFor(nameof(BackUpNowCommand))]
    public partial int UnbackedCount { get; private set; }

    public bool IsBackupNeeded => UnbackedCount > 0;

    public string BackupTitle => UnbackedCount switch
    {
        0 => "All saves are backed up",
        1 => "1 save isn't backed up yet",
        var count => string.Create(CultureInfo.CurrentCulture, $"{count} saves aren't backed up yet"),
    };

    [ObservableProperty]
    public partial string BackupCaption { get; private set; } = string.Empty;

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

    public Task EnsureLoadedAsync() => _firstLoad ??= LoadAsync();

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
                var store = Store;
                var (statuses, platforms, backupFailed) = await Task.Run(async () =>
                {
                    var saves = Library.LoadAll();
                    var names = (await PlatformInfo.LoadAllAsync(Paths)).ToDictionary(p => p.Id, p => p.DisplayName, StringComparer.OrdinalIgnoreCase);
                    var list = new List<SaveBackupStatus>(saves.Count);
                    var failed = false;
                    foreach (var save in saves)
                    {
                        try
                        {
                            list.Add(await store.StatusAsync(save));
                        }
                        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
                        {
                            list.Add(new SaveBackupStatus(save, [], null));
                            failed = true;
                        }
                    }

                    return (list, names, failed);
                });

                _rows = statuses.Select(s => new SaveRowViewModel(s, platforms.GetValueOrDefault(s.Save.PlatformId) ?? s.Save.PlatformId)).ToList();
                IsErrorOpen = false;
                if (backupFailed)
                {
                    ShowError("Can't check the backups", $"Pockit couldn't compare the saves with {store.Folder}. Check that the folder can be read.");
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _rows = [];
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

    public async Task<bool> BackUpAsync(IReadOnlyList<SaveRowViewModel> rows)
    {
        var store = Store;
        var now = Services.Time.GetUtcNow();
        var done = 0;
        IsBusy = true;
        try
        {
            foreach (var row in rows.Where(r => !r.IsBackedUp))
            {
                var save = row.Save;
                row.Status = await Task.Run(async () =>
                {
                    var (version, _) = await store.BackUpAsync(save, now);
                    return new SaveBackupStatus(save, store.Versions(save), version);
                });
                done++;
            }

            if (done > 0)
            {
                ShowNotice(done == 1 ? "Backed up 1 save" : $"Backed up {done} saves", $"The versions are in {store.Folder}.", store.Folder);
            }

            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ShowError("Can't back up the saves", $"Pockit couldn't copy the saves to {store.Folder}. Check that the card is inserted and that the folder can be written.");
            return false;
        }
        finally
        {
            IsBusy = false;
            Refresh();
        }
    }

    public async Task<bool> RestoreAsync(SaveRowViewModel row, SaveVersion version)
    {
        var time = RelativeDate.Long(Local(version.ChangedAt), Today);
        var message = $"Pockit puts this version of {row.Game} on the card in place of the current save.";
        if (!row.IsBackedUp)
        {
            message += " The current save isn't backed up yet. Pockit keeps it as a version first, so you can go back to it.";
        }

        if (!await Services.Dialogs.ConfirmAsync($"Restore the save from {time}?", message, "Restore"))
        {
            return false;
        }

        var done = await ChangeAsync(row, (store, now) => store.RestoreAsync(Library, row.Save, version, now));
        if (done)
        {
            ShowNotice("Restored the save", $"{row.Game} is back to the version from {time}.");
        }

        return done;
    }

    public async Task<bool> ReplaceAsync(SaveRowViewModel row)
    {
        if (await Services.Dialogs.PickSaveFileAsync($"Replace the save of {row.Game}") is not { } file)
        {
            return false;
        }

        var done = await ChangeAsync(row, async (store, now) =>
        {
            await store.BackUpAsync(row.Save, now);
            return await Library.ReplaceAsync(row.Save, file);
        });
        if (done)
        {
            ShowNotice("Replaced the save", $"{row.Game} now has the save from {Path.GetFileName(file)}. The save before is kept as a version.");
        }

        return done;
    }

    public async Task ExportAsync(SaveRowViewModel row, SaveVersion? version = null)
    {
        if (await Services.Dialogs.PickSaveFolderAsync("Choose where to export the save") is not { } folder)
        {
            return;
        }

        try
        {
            var save = row.Save;
            var zone = Services.Time.LocalTimeZone;
            await Task.Run(() => version is null ? Library.Export(save, folder) : SaveBackupStore.Export(save, version, folder, zone));
            ShowNotice("Exported the save", $"It's in {folder}.", folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowError("Can't export the save", $"Pockit couldn't copy it to {folder}. {e.Message}");
        }
    }

    /// <returns><see langword="true"/> when the save is deleted</returns>
    public async Task<bool> DeleteAsync(SaveRowViewModel row)
    {
        var message = row.Status switch
        {
            { IsBackedUp: true } => "Pockit deletes it from the card. The backup stays on this computer.",
            { Versions.Count: > 0 } => "Pockit deletes it from the card. It isn't backed up yet, only older versions stay on this computer.",
            _ => "Pockit deletes it from the card. It isn't backed up, so you can't undo this.",
        };
        if (!await Services.Dialogs.ConfirmAsync($"Delete the save of {row.Game}?", message, "Delete"))
        {
            return false;
        }

        try
        {
            Library.Delete(row.Save);
            IsErrorOpen = false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ShowCardError();
            return false;
        }

        _rows.Remove(row);
        Rebuild();
        return true;
    }

    public Task ShowInFolderAsync(SaveRowViewModel row) => Services.OpenFolder(Path.GetDirectoryName(row.Save.Path)!);

    internal DateTimeOffset Local(DateTimeOffset time) => TimeZoneInfo.ConvertTime(time, Services.Time.LocalTimeZone);

    internal DateTime Today => Services.Time.GetLocalNow().Date;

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

    internal void ShowCardError() => ShowError("Can't write to the card", $"Pockit couldn't change files on {Paths.Root}. Check that the card is inserted and isn't write-protected.");

    // Commands

    [RelayCommand]
    private void OpenSave(SaveRowViewModel? row)
    {
        if (row is not null && Host is not null)
        {
            IsNoticeOpen = false;
            IsErrorOpen = false;
            Host.OpenSubPage(row.Game, new SaveDetailViewModel(this, row));
        }
    }

    [RelayCommand(CanExecute = nameof(CanBackUp))]
    private Task BackUpNowAsync() => BackUpAsync(_rows);

    private bool CanBackUp() => IsBackupNeeded && !IsBusy && !IsLoading;

    [RelayCommand]
    private async Task OpenBackupFolderAsync()
    {
        try
        {
            Directory.CreateDirectory(BackupFolder);
            await Services.OpenFolder(BackupFolder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowError("Can't open the backup folder", $"Pockit couldn't create {BackupFolder}. {e.Message}");
        }
    }

    [RelayCommand]
    private async Task ChangeBackupFolderAsync()
    {
        var old = BackupFolder;
        if (await Services.Dialogs.PickSaveFolderAsync("Choose where to keep the versions of your saves") is not { } folder
            || string.Equals(Path.GetFullPath(folder), Path.GetFullPath(old), StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _settings.SetSaveBackupFolder(folder);
        await LoadAsync();
        ShowNotice("Changed the backup folder", $"New versions go to {folder}. The versions in {old} are not moved.", folder);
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

    partial void OnIsLoadingChanged(bool value) => IsEmpty = _rows.Count == 0 && !value;

    partial void OnSearchTextChanged(string? value) => ApplyFilter();

    partial void OnSelectedPlatformChanged(string value) => ApplyFilter();

    partial void OnSelectedSortChanged(SaveSortOption value) => ApplyFilter();

    partial void OnSelectedGroupChanged(GroupOption<SaveRowViewModel> value) => ApplyFilter();

    private async Task<bool> ChangeAsync(SaveRowViewModel row, Func<SaveBackupStore, DateTimeOffset, Task<SaveFile>> change)
    {
        var store = Store;
        var now = Services.Time.GetUtcNow();
        IsBusy = true;
        try
        {
            row.Status = await Task.Run(async () => await store.StatusAsync(await change(store, now)));
            IsErrorOpen = false;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ShowCardError();
            return false;
        }
        finally
        {
            IsBusy = false;
            Refresh();
        }
    }

    private void Rebuild()
    {
        var selected = SelectedPlatform;
        PlatformFilters.Clear();
        PlatformFilters.Add(AllPlatforms);
        foreach (var platform in _rows.Select(r => r.Platform).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase))
        {
            PlatformFilters.Add(platform);
        }

        SelectedPlatform = PlatformFilters.FirstOrDefault(p => p.Equals(selected, StringComparison.OrdinalIgnoreCase)) ?? AllPlatforms;
        Refresh();
    }

    private void Refresh()
    {
        Count = _rows.Count;
        UnbackedCount = _rows.Count(r => !r.IsBackedUp);
        _lastBackup = _rows.SelectMany(r => r.Status.Versions).Select(v => (DateTimeOffset?)v.BackedUpAt).Max();
        BackupCaption = _lastBackup is { } last ? $"Last backup {RelativeDate.Long(Local(last), Today)} · Versions are kept in {BackupFolder}" : $"No backup yet · Versions are kept in {BackupFolder}";
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var search = SearchText?.Trim();
        var shown = _rows.Where(r => (string.IsNullOrEmpty(search) || r.Matches(search))
                                     && (SelectedPlatform == AllPlatforms || r.Platform.Equals(SelectedPlatform, StringComparison.OrdinalIgnoreCase)));
        var sorted = (SelectedSort?.Apply(shown) ?? shown).ToList();

        var today = Today;
        var items = new List<object>(sorted.Count + 8);
        foreach (var (title, rows) in (SelectedGroup ?? GroupOption<SaveRowViewModel>.None).Apply(sorted))
        {
            if (SelectedGroup?.IsNone == false)
            {
                items.Add(new CoreGroupViewModel(title, rows.Count));
            }

            foreach (var row in rows)
            {
                row.Caption = "Changed " + RelativeDate.Short(Local(row.Save.ChangedAt), today);
            }

            items.AddRange(rows);
        }

        Items = items;
        IsSearchEmpty = sorted.Count == 0 && _rows.Count > 0;
        IsEmpty = _rows.Count == 0 && !IsLoading;
    }

    private async Task CloseNoticeLaterAsync(int notice)
    {
        await Task.Delay(NoticeDuration);
        if (notice == _notice)
        {
            IsNoticeOpen = false;
        }
    }

    internal static SaveServices DesignServices() => new(new NoDialogs(), _ => Task.CompletedTask, TimeProvider.System, @"C:\Users\You\Documents\Pockit\Save backups");

    private sealed class NoDialogs : ISaveDialogs
    {
        public Task<string?> PickSaveFolderAsync(string title) => Task.FromResult<string?>(null);

        public Task<string?> PickSaveFileAsync(string title) => Task.FromResult<string?>(null);

        public Task<IReadOnlyList<string>> PickSaveStatesAsync() => Task.FromResult<IReadOnlyList<string>>([]);

        public Task<bool> ConfirmAsync(string title, string message, string action) => Task.FromResult(false);
    }
}
