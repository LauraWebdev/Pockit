using Avalonia.Headless.XUnit;
using Pockit.App.ViewModels;

namespace Pockit.App.Tests;

public sealed class GameSavesViewModelTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 18, 30, 0, TimeSpan.Zero);

    private readonly CoresTestEnvironment _env = new();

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
}
