using Pockit.App.ViewModels;
using Pockit.Core.Platforms;
using Pockit.Core.Settings;
using Pockit.Core.Tests;

namespace Pockit.App.Tests;

public sealed class SettingsViewModelTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly List<AppTheme> _applied = [];
    private readonly List<string> _opened = [];

    public void Dispose() => _temp.Dispose();

    private AppSettingsStore Store => new(Path.Combine(_temp.Path, "settings.json"));

    private SettingsViewModel Create(AppTheme theme = AppTheme.System, string? dataFolder = null) => new(
        Store, new AppSettings { Theme = theme }, _applied.Add, dataFolder ?? _temp.Path,
        path => { _opened.Add(path); return Task.CompletedTask; });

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
    public void ThemeOptions_OfferSystemLightAndDark()
    {
        Assert.Equal([AppTheme.System, AppTheme.Light, AppTheme.Dark], Create().ThemeOptions.Select(o => o.Value));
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
}
