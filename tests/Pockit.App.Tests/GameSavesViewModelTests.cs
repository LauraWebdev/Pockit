using Avalonia.Headless.XUnit;
using Pockit.App.ViewModels;
using Pockit.Core.Tests;

namespace Pockit.App.Tests;

public sealed class GameSavesViewModelTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 18, 30, 0, TimeSpan.Zero);

    private readonly CoresTestEnvironment _env = new();
    private readonly TempDirectory _export = new();
    private readonly FakeHost _host = new();

    public GameSavesViewModelTests()
    {
        _env.Write("Platforms/gba.json", """{"platform":{"category":"Handheld","name":"Game Boy Advance","manufacturer":"Nintendo","year":2001}}""");
        _env.WriteSave("gba/common/Metroid Fusion.sav", "sector 1", Now.AddHours(-2));
        _env.WriteSave("gba/common/Advance Wars.sav", "day 3", Now.AddDays(-1));
        _env.WriteSave("gbc/common/Tetris DX.sav", "lines", Now.AddDays(-40));
        _env.Write("Saves/gba/common/Metroid Fusion.gbkstat");
    }

    public void Dispose()
    {
        _env.Dispose();
        _export.Dispose();
    }

    private async Task<GameSavesViewModel> LoadAsync()
    {
        var vm = new GameSavesViewModel(_env.Paths, _env.SaveServices, _env.Settings);
        vm.Host = _host;
        await vm.LoadAsync();
        return vm;
    }

    private static List<string> Groups(GameSavesViewModel vm) => vm.Items.OfType<CoreGroupViewModel>().Select(g => g.Title).ToList();

    private static List<string> Games(GameSavesViewModel vm) => vm.Items.OfType<SaveRowViewModel>().Select(r => r.Game).ToList();

    private static SaveRowViewModel Row(GameSavesViewModel vm, string game) => vm.All.Single(r => r.Game == game);

    private static string Time(DateTimeOffset time) => time.ToString("t");

    private void Play(string relativePath, string content, DateTimeOffset changedAt) => _env.WriteSave(relativePath, content, changedAt);

    [AvaloniaFact]
    public async Task Load_ListsTheSavesByPlatform()
    {
        var vm = await LoadAsync();

        Assert.Equal(["Game Boy Advance", "gbc"], Groups(vm));
        Assert.Equal(["Metroid Fusion", "Advance Wars", "Tetris DX"], Games(vm));
        Assert.Equal(3, vm.Count);
        Assert.Equal($"Changed today at {Time(Now.AddHours(-2))}", Row(vm, "Metroid Fusion").Caption);
        Assert.Equal($"Changed yesterday at {Time(Now)}", Row(vm, "Advance Wars").Caption);
        Assert.Equal("Changed " + Now.AddDays(-40).ToString("d"), Row(vm, "Tetris DX").Caption);
        Assert.Equal("No versions", Row(vm, "Tetris DX").VersionsText);
        Assert.Equal("Not backed up", Assert.Single(Row(vm, "Tetris DX").Tags).Text);
        Assert.Equal([GameSavesViewModel.AllPlatforms, "Game Boy Advance", "gbc"], vm.PlatformFilters);
        Assert.False(vm.IsEmpty);
    }

    [AvaloniaFact]
    public async Task Load_IsEmptyWithoutSaves()
    {
        Directory.Delete(_env.Paths.Saves, recursive: true);

        var vm = await LoadAsync();

        Assert.True(vm.IsEmpty);
        Assert.False(vm.HasItems);
        Assert.Empty(vm.Items);
        Assert.False(vm.BackUpNowCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task SearchFilterGroupAndSort_ChangeTheList()
    {
        var vm = await LoadAsync();

        vm.SearchText = "advance";
        Assert.Equal(["Metroid Fusion", "Advance Wars"], Games(vm));

        vm.SearchText = "wars";
        Assert.Equal(["Advance Wars"], Games(vm));

        vm.SearchText = null;
        vm.SelectedPlatform = "gbc";
        Assert.Equal(["Tetris DX"], Games(vm));

        vm.SearchText = "nothing";
        Assert.True(vm.IsSearchEmpty);
        vm.ClearSearchCommand.Execute(null);
        Assert.Equal(GameSavesViewModel.AllPlatforms, vm.SelectedPlatform);

        vm.SelectedGroup = vm.GroupOptions[1];
        vm.SelectedSort = vm.SortOptions[1];
        Assert.Empty(Groups(vm));
        Assert.Equal(["Advance Wars", "Metroid Fusion", "Tetris DX"], Games(vm));
        Assert.Equal("Group by: None", vm.GroupingTooltip);
        Assert.Equal("Sort by: Game name", vm.SortTooltip);
    }

    [AvaloniaFact]
    public async Task BackUpNow_KeepsAVersionOfEverySaveThatChanged()
    {
        var vm = await LoadAsync();
        Assert.Equal("3 saves aren't backed up yet", vm.BackupTitle);
        Assert.Equal($"No backup yet · Versions are kept in {_env.BackupFolder}", vm.BackupCaption);

        await vm.BackUpNowCommand.ExecuteAsync(null);

        Assert.Equal("All saves are backed up", vm.BackupTitle);
        Assert.Equal($"Last backup today at {Time(Now)} · Versions are kept in {_env.BackupFolder}", vm.BackupCaption);
        Assert.False(vm.BackUpNowCommand.CanExecute(null));
        Assert.Equal("sector 1", File.ReadAllText(Path.Combine(_env.BackupFolder, "gba", "common", "Metroid Fusion.sav", "20261215T183000Z.sav")));
        Assert.Empty(Row(vm, "Metroid Fusion").Tags);
        Assert.Equal("1 version", Row(vm, "Metroid Fusion").VersionsText);
        Assert.Equal("Backed up 3 saves", vm.Notice.Title);
        await vm.Notice.OpenFolderCommand.ExecuteAsync(null);
        Assert.Equal([_env.BackupFolder], _env.OpenedFolders);

        Play("gba/common/Metroid Fusion.sav", "sector 2", Now.AddHours(1));
        _env.Time.Now = Now.AddHours(2);
        await vm.LoadAsync();

        Assert.Equal("1 save isn't backed up yet", vm.BackupTitle);
        Assert.True(vm.BackUpNowCommand.CanExecute(null));
        await vm.BackUpNowCommand.ExecuteAsync(null);
        Assert.Equal("Backed up 1 save", vm.Notice.Title);
        Assert.Equal("2 versions", Row(vm, "Metroid Fusion").VersionsText);
        Assert.Equal("1 version", Row(vm, "Tetris DX").VersionsText);
    }

    [AvaloniaFact]
    public async Task OpenSave_ShowsTheSaveAndItsVersions()
    {
        var vm = await LoadAsync();
        await vm.BackUpNowCommand.ExecuteAsync(null);
        Play("gba/common/Metroid Fusion.sav", "sector 22", Now.AddMinutes(-10));
        await vm.LoadAsync();

        vm.OpenSaveCommand.Execute(Row(vm, "Metroid Fusion"));

        var (title, page) = Assert.Single(_host.Opened);
        var detail = Assert.IsType<SaveDetailViewModel>(page);
        Assert.Equal("Metroid Fusion", title);
        Assert.Equal($"Game Boy Advance · 9 bytes · changed today at {Time(Now.AddMinutes(-10))}", detail.Subtitle);
        Assert.Equal("Metroid Fusion.sav", detail.FileName);
        Assert.Equal("Saves/gba/common", detail.Folder);
        Assert.Equal("9 bytes", detail.SizeText);
        Assert.False(vm.Notice.IsOpen);

        Assert.Equal(2, detail.Versions.Count);
        var onCard = detail.Versions[0];
        Assert.Equal($"Today at {Time(Now.AddMinutes(-10))}", onCard.Title);
        Assert.Equal(["Not backed up"], onCard.Tags.Select(t => t.Text));
        Assert.True(onCard.CanBackUp);
        Assert.False(onCard.CanRestore);
        var stored = detail.Versions[1];
        Assert.Equal($"Today at {Time(Now.AddHours(-2))}", stored.Title);
        Assert.Equal($"Today at {Time(Now)}", stored.BackedUpText);
        Assert.True(stored.CanRestore);

        _env.Time.Now = Now.AddMinutes(5);
        await detail.BackUpCommand.ExecuteAsync(null);

        Assert.Equal(2, detail.Versions.Count);
        Assert.Equal(["Backed up"], detail.Versions[0].Tags.Select(t => t.Text));
        Assert.False(detail.Versions[0].CanRestore);
        Assert.Equal("All saves are backed up", vm.BackupTitle);
    }

    [AvaloniaFact]
    public async Task Restore_AsksAndKeepsTheCurrentSaveAsAVersion()
    {
        var vm = await LoadAsync();
        await vm.BackUpNowCommand.ExecuteAsync(null);
        Play("gba/common/Metroid Fusion.sav", "sector 22", Now.AddMinutes(-10));
        _env.Time.Now = Now.AddHours(1);
        await vm.LoadAsync();
        var row = Row(vm, "Metroid Fusion");
        var detail = new SaveDetailViewModel(vm, row);
        var path = _env.Paths.Resolve("Saves/gba/common/Metroid Fusion.sav");

        _env.Dialogs.Answer = false;
        await detail.Versions[1].RestoreCommand.ExecuteAsync(null);
        Assert.Equal("sector 22", File.ReadAllText(path));

        _env.Dialogs.Answer = true;
        await detail.Versions[1].RestoreCommand.ExecuteAsync(null);

        Assert.Equal("sector 1", File.ReadAllText(path));
        Assert.Equal($"Restore the save from today at {Time(Now.AddHours(-2))}?", _env.Dialogs.Asked[^1]);
        Assert.Contains("Pockit keeps it as a version first", _env.Dialogs.Messages[^1]);
        Assert.True(row.IsBackedUp);
        Assert.Equal("2 versions", row.VersionsText);
        Assert.Equal("Restored the save", vm.Notice.Title);

        Assert.Equal(2, detail.Versions.Count);
        Assert.True(detail.Versions[0].CanRestore);
        Assert.Equal(["Backed up"], detail.Versions[1].Tags.Select(t => t.Text));
        Assert.Equal("sector 22", File.ReadAllText(detail.Versions[0].Version!.Path));
    }

    [AvaloniaFact]
    public async Task Replace_PutsTheFileOnTheCardAndKeepsTheSaveBefore()
    {
        var vm = await LoadAsync();
        var row = Row(vm, "Tetris DX");
        var detail = new SaveDetailViewModel(vm, row);
        var file = Path.Combine(_export.Path, "from a friend.sav");
        File.WriteAllText(file, "40 lines");

        await detail.ReplaceCommand.ExecuteAsync(null);
        Assert.Equal("lines", _env.Read("Saves/gbc/common/Tetris DX.sav"));

        _env.Dialogs.SaveFile = file;
        await detail.ReplaceCommand.ExecuteAsync(null);

        Assert.Equal("40 lines", _env.Read("Saves/gbc/common/Tetris DX.sav"));
        Assert.Equal("Replaced the save", vm.Notice.Title);
        Assert.Equal("8 bytes", detail.SizeText);
        Assert.False(row.IsBackedUp);
        Assert.Equal("lines", File.ReadAllText(Assert.Single(row.Status.Versions).Path));
        Assert.Equal(2, detail.Versions.Count);
    }

    [AvaloniaFact]
    public async Task Export_CopiesTheSaveOrAVersion()
    {
        var vm = await LoadAsync();
        await vm.BackUpNowCommand.ExecuteAsync(null);
        var detail = new SaveDetailViewModel(vm, Row(vm, "Tetris DX"));

        await detail.ExportCommand.ExecuteAsync(null);
        Assert.Empty(Directory.GetFiles(_export.Path));

        _env.Dialogs.SaveFolder = _export.Path;
        await detail.ExportCommand.ExecuteAsync(null);
        await detail.Versions[0].ExportCommand.ExecuteAsync(null);

        Assert.Equal(["Tetris DX (20261105_183000).sav", "Tetris DX.sav"], Directory.GetFiles(_export.Path).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal("Exported the save", vm.Notice.Title);
        Assert.Equal(_export.Path, vm.Notice.Folder);
    }

    [AvaloniaFact]
    public async Task Delete_AsksAndGoesBackToTheList()
    {
        var vm = await LoadAsync();
        var detail = new SaveDetailViewModel(vm, Row(vm, "Tetris DX"));

        _env.Dialogs.Answer = false;
        await detail.DeleteCommand.ExecuteAsync(null);
        Assert.Equal(3, vm.Count);
        Assert.Empty(_host.Closed);

        _env.Dialogs.Answer = true;
        await detail.DeleteCommand.ExecuteAsync(null);

        Assert.Equal("Delete the save of Tetris DX?", _env.Dialogs.Asked[^1]);
        Assert.Contains("It isn't backed up, so you can't undo this.", _env.Dialogs.Messages[^1]);
        Assert.False(File.Exists(_env.Paths.Resolve("Saves/gbc/common/Tetris DX.sav")));
        Assert.Equal(["Metroid Fusion", "Advance Wars"], Games(vm));
        Assert.Equal("2 saves aren't backed up yet", vm.BackupTitle);
        Assert.Equal([detail], _host.Closed);
        Assert.Equal("Deleted the save of Tetris DX", vm.Notice.Title);
    }

    [AvaloniaFact]
    public async Task Delete_TellsThatTheVersionsStay()
    {
        var vm = await LoadAsync();
        await vm.BackUpNowCommand.ExecuteAsync(null);

        await vm.DeleteAsync(Row(vm, "Tetris DX"));

        Assert.Contains("The backup stays on this computer.", _env.Dialogs.Messages[^1]);
        Assert.True(File.Exists(Path.Combine(_env.BackupFolder, "gbc", "common", "Tetris DX.sav", "20261215T183000Z.sav")));
    }

    [AvaloniaFact]
    public async Task BackupFolder_ChangedInTheSettings_ComparesWithTheNewFolder()
    {
        var vm = await LoadAsync();
        await vm.BackUpNowCommand.ExecuteAsync(null);

        _env.Settings.SetSaveBackupFolder(_export.Path);
        await vm.EnsureLoadedAsync();
        while (vm.IsLoading)
        {
            await Task.Delay(10);
        }

        Assert.Equal(_export.Path, vm.BackupFolder);
        Assert.Equal("3 saves aren't backed up yet", vm.BackupTitle);
        Assert.Contains(_export.Path, vm.BackupCaption);

        await vm.OpenBackupFolderCommand.ExecuteAsync(null);
        Assert.Equal([_export.Path], _env.OpenedFolders);
    }

    [AvaloniaFact]
    public async Task ChangeBackupFolder_ShowsTheSettings()
    {
        var vm = await LoadAsync();
        var host = new FakeHost();
        vm.Host = host;

        vm.ShowBackupSettingsCommand.Execute(null);

        Assert.Equal(["Settings"], host.Sections);
    }

    private sealed class FakeHost : IPageHost
    {
        public List<(string Title, ViewModelBase Page)> Opened { get; } = [];

        public List<ViewModelBase> Closed { get; } = [];

        public List<string> Sections { get; } = [];

        public void Navigate(string section) => Sections.Add(section);

        public void OpenSubPage(string title, ViewModelBase page) => Opened.Add((title, page));

        public void CloseSubPage(ViewModelBase page) => Closed.Add(page);

        public void RenameSubPage(ViewModelBase page, string title)
        {
        }
    }
}
