using Pockit.App.ViewModels;
using Pockit.Core.Platforms;
using Pockit.Core.Settings;
using Pockit.Core.Tests;
using Pockit.Core.Updates;

namespace Pockit.App.Tests;

public sealed class SettingsViewModelTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly List<AppTheme> _applied = [];
    private readonly List<string> _opened = [];

    public void Dispose() => _temp.Dispose();

    private AppSettingsStore Store => new(Path.Combine(_temp.Path, "settings.json"));

    private SettingsViewModel Create(AppTheme theme = AppTheme.System, string? dataFolder = null) => new(
        Store, new AppSettings { Theme = theme }, _applied.Add, dataFolder ?? _temp.Path, Path.Combine(_temp.Path, "Save backups"),
        path => { _opened.Add(path); return Task.CompletedTask; });

    private sealed class FakeFolderPicker(string? folder) : Pockit.App.Services.IFolderPicker
    {
        public Task<string?> PickFolderAsync(string title) => Task.FromResult(folder);
    }

    [Fact]
    public void StartsWithTheLoadedTheme_WithoutApplyingOrSavingIt()
    {
        var vm = Create(AppTheme.Dark);

        Assert.Equal(AppTheme.Dark, vm.SelectedTheme.Value);
        Assert.Empty(_applied);
        Assert.False(File.Exists(Store.FilePath));
    }

    [Fact]
    public async Task ChoosingATheme_AppliesAndSavesIt()
    {
        var vm = Create();

        vm.SelectedTheme = vm.ThemeOptions.Single(o => o.Value == AppTheme.Light);
        await vm.LastSave;

        Assert.Equal([AppTheme.Light], _applied);
        Assert.Equal(AppTheme.Light, Store.Load().Theme);
    }

    [Fact]
    public async Task OpenDataFolder_CreatesAndOpensIt()
    {
        var folder = Path.Combine(_temp.Path, "Pockit");
        var vm = Create(dataFolder: folder);

        await vm.OpenDataFolderCommand.ExecuteAsync(null);

        Assert.True(Directory.Exists(folder));
        Assert.Equal([folder], _opened);
    }

    [Fact]
    public void PackSources_StartWithTheBuiltInSource()
    {
        var vm = Create();

        var source = Assert.Single(vm.PackSourceList);
        Assert.True(source.IsBuiltIn);
        Assert.Equal([PlatformPackClient.DefaultSource], vm.PackSources);
    }

    [Fact]
    public async Task AddPackSource_SavesTheNormalizedUrl()
    {
        var vm = Create();
        var changed = 0;
        vm.PackSourcesChanged += (_, _) => changed++;

        vm.NewPackSource = " https://packs.example.test/pocket/ ";
        vm.AddPackSourceCommand.Execute(null);
        await vm.LastSave;

        Assert.Equal([PlatformPackClient.DefaultSource, "https://packs.example.test/pocket"], vm.PackSources);
        Assert.Equal(["https://packs.example.test/pocket"], Store.Load().PackSources);
        Assert.Null(vm.NewPackSource);
        Assert.Equal(1, changed);
    }

    [Theory]
    [InlineData("http://packs.example.test", "Enter a web address that starts with https://")]
    [InlineData("packs", "Enter a web address that starts with https://")]
    [InlineData("https://neil-morrison44.github.io/pocket-sync/", "This source is already in the list")]
    public void AddPackSource_RejectsBadAddresses(string url, string error)
    {
        var vm = Create();

        vm.NewPackSource = url;
        vm.AddPackSourceCommand.Execute(null);

        Assert.Equal(error, vm.PackSourceError);
        Assert.Single(vm.PackSourceList);
    }

    [Fact]
    public async Task BuiltInSource_CanOnlyBeSwitchedOff()
    {
        var vm = Create();
        vm.NewPackSource = "https://packs.example.test";
        vm.AddPackSourceCommand.Execute(null);

        vm.PackSourceList[0].RemoveCommand.Execute(null);
        vm.PackSourceList[0].IsEnabled = false;
        vm.PackSourceList[1].RemoveCommand.Execute(null);
        await vm.LastSave;

        Assert.Single(vm.PackSourceList);
        Assert.Empty(vm.PackSources);
        Assert.False(Store.Load().UseBuiltInPackSource);
        Assert.Equal("No source is on, so no packs are offered", vm.PackSourcesDescription);
    }

    [Fact]
    public async Task SetSaveBackupFolder_SavesIt()
    {
        var vm = Create();
        Assert.Null(vm.SaveBackupFolder);

        vm.SetSaveBackupFolder(_temp.Path);
        await vm.LastSave;

        Assert.Equal(_temp.Path, vm.SaveBackupFolder);
        Assert.Equal(_temp.Path, Store.Load().SaveBackupFolder);
    }

    [Fact]
    public async Task ChangeBackupFolder_SavesItAndTellsTheSavesPage()
    {
        var vm = Create();
        var changed = 0;
        vm.BackupFolderChanged += (_, _) => changed++;
        Assert.Equal(Path.Combine(_temp.Path, "Save backups"), vm.BackupFolder);

        // Cancel, then the same folder again
        vm.FolderPicker = new FakeFolderPicker(null);
        await vm.ChangeBackupFolderCommand.ExecuteAsync(null);
        vm.FolderPicker = new FakeFolderPicker(Path.Combine(_temp.Path, "save backups"));
        await vm.ChangeBackupFolderCommand.ExecuteAsync(null);
        Assert.Equal(0, changed);
        Assert.False(vm.Notice.IsOpen);

        var folder = Path.Combine(_temp.Path, "Elsewhere");
        vm.FolderPicker = new FakeFolderPicker(folder);
        await vm.ChangeBackupFolderCommand.ExecuteAsync(null);
        await vm.LastSave;

        Assert.Equal(1, changed);
        Assert.Equal(folder, vm.BackupFolder);
        Assert.Equal(folder, Store.Load().SaveBackupFolder);
        Assert.Equal("Changed the backup folder", vm.Notice.Title);
        Assert.Contains("are not moved", vm.Notice.Message);

        await vm.Notice.OpenFolderCommand.ExecuteAsync(null);
        Assert.Equal([folder], _opened);
    }

    [Fact]
    public async Task ResetBackupFolder_GoesBackToTheDefault()
    {
        var vm = Create();
        var changed = 0;
        vm.BackupFolderChanged += (_, _) => changed++;
        Assert.False(vm.HasCustomBackupFolder);
        Assert.False(vm.ResetBackupFolderCommand.CanExecute(null));

        var folder = Path.Combine(_temp.Path, "Elsewhere");
        vm.SetSaveBackupFolder(folder);
        Assert.True(vm.HasCustomBackupFolder);
        Assert.True(vm.ResetBackupFolderCommand.CanExecute(null));

        vm.ResetBackupFolderCommand.Execute(null);
        await vm.LastSave;

        Assert.Equal(2, changed);
        Assert.False(vm.HasCustomBackupFolder);
        Assert.Equal(Path.Combine(_temp.Path, "Save backups"), vm.BackupFolder);
        Assert.Null(Store.Load().SaveBackupFolder);
        Assert.Equal("Reset the backup folder", vm.Notice.Title);
        Assert.Contains(folder, vm.Notice.Message);
    }

    [Fact]
    public async Task CheckForUpdates_IsOnUntilSwitchedOff()
    {
        var vm = Create();
        Assert.True(vm.CheckForUpdates);

        vm.CheckForUpdates = false;
        await vm.LastSave;

        Assert.False(Store.Load().CheckForUpdates);
    }

    [Fact]
    public void RememberVersion_NoticesAnUpdateOnce()
    {
        var vm = Create();

        Assert.False(vm.RememberVersion(new AppVersion(1, 0, 0)));
        Assert.True(vm.RememberVersion(new AppVersion(1, 1, 0)));
        Assert.False(vm.RememberVersion(new AppVersion(1, 1, 0)));
    }
}
