using Avalonia.Headless.XUnit;
using Pockit.App.ViewModels;
using Pockit.Core.Tests;

namespace Pockit.App.Tests;

public sealed class GameSavesViewModelTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 18, 30, 0, TimeSpan.Zero);

    private readonly CoresTestEnvironment _env = new();
    private readonly TempDirectory _export = new();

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
        Assert.False(vm.HasSaves);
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
        Assert.Equal("Backed up 3 saves", vm.NoticeTitle);
        await vm.OpenNoticeFolderCommand.ExecuteAsync(null);
        Assert.Equal([_env.BackupFolder], _env.OpenedFolders);

        Play("gba/common/Metroid Fusion.sav", "sector 2", Now.AddHours(1));
        _env.Time.Now = Now.AddHours(2);
        await vm.LoadAsync();

        Assert.Equal("1 save isn't backed up yet", vm.BackupTitle);
        Assert.True(vm.BackUpNowCommand.CanExecute(null));
        await vm.BackUpNowCommand.ExecuteAsync(null);
        Assert.Equal("Backed up 1 save", vm.NoticeTitle);
        Assert.Equal("2 versions", Row(vm, "Metroid Fusion").VersionsText);
        Assert.Equal("1 version", Row(vm, "Tetris DX").VersionsText);
    }

    [AvaloniaFact]
    public async Task ChangeBackupFolder_ComparesWithTheNewFolder()
    {
        var vm = await LoadAsync();
        await vm.BackUpNowCommand.ExecuteAsync(null);

        _env.Dialogs.SaveFolder = _export.Path;
        await vm.ChangeBackupFolderCommand.ExecuteAsync(null);
        await _env.Settings.LastSave;

        Assert.Equal(_export.Path, vm.BackupFolder);
        Assert.Equal(_export.Path, _env.Settings.Settings.SaveBackupFolder);
        Assert.Equal("3 saves aren't backed up yet", vm.BackupTitle);
        Assert.Equal("Changed the backup folder", vm.NoticeTitle);

        await vm.OpenBackupFolderCommand.ExecuteAsync(null);
        Assert.Equal([_export.Path], _env.OpenedFolders);
    }
}
