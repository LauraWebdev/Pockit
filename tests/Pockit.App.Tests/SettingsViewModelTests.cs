using Pockit.App.ViewModels;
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
}
