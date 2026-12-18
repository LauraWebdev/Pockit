using Avalonia.Headless.XUnit;
using Pockit.App.ViewModels;
using Pockit.Core.SaveStates;
using Pockit.Core.Tests.SaveStates;

namespace Pockit.App.Tests;

public sealed class MemoriesViewModelTests : IDisposable
{
    private const string Kristall = "20261207_115242_GBC_E14E0520_Pokemon; Kristall-Edition";
    private const string Wario = "20261214_121846_GB_67AD6FEF_Wario Land II";
    private const string DonkeyKong = "20261215_161550_USR_00000000_Donkey Kong Country (Europe) (En,Fr,De,";

    private static readonly DateTimeOffset Now = new(2026, 12, 15, 18, 30, 0, TimeSpan.Zero);

    private readonly CoresTestEnvironment _env = new();

    public MemoriesViewModelTests()
    {
        _env.WriteSaveState(Kristall + ".sta", SaveStateFiles.Cartridge("Pokemon: Kristall-Edition"), Now.AddDays(-8));
        _env.WriteBytes($"Memories/Save States/{Kristall}.sav", [1, 2, 3]);
        _env.WriteSaveState(Wario + ".sta", SaveStateFiles.Cartridge("Wario Land II"), Now.AddDays(-1));
        _env.WriteSaveState($"BitBird.GBA/{DonkeyKong}.sta",
            SaveStateFiles.Core("BitBird", "GBA", "1.4.0", "Donkey Kong Country (Europe) (En,Fr,De,Es,It).gba", "gba", "Game Boy Advance"), Now.AddHours(-2));
        _env.WriteSaveState("agg23.SNES/broken.sta", [1, 2, 3], Now.AddDays(-40));
    }

    public void Dispose()
    {
        _env.Dispose();
    }

    private async Task<MemoriesViewModel> LoadAsync()
    {
        var vm = new MemoriesViewModel(_env.Paths, _env.SaveServices);
        await vm.LoadAsync();
        return vm;
    }

    private static List<string> Groups(MemoriesViewModel vm) => vm.Groups.Select(g => g.Title).ToList();

    private static List<string> Games(MemoriesViewModel vm) => vm.Shown.Select(i => i.Game).ToList();

    private static MemoryItemViewModel Memory(MemoriesViewModel vm, string game) => vm.All.Single(i => i.Game.StartsWith(game, StringComparison.Ordinal));

    [AvaloniaFact]
    public async Task Load_GroupsByCoreWithCartridgesFirst()
    {
        var vm = await LoadAsync();

        Assert.Equal(["Cartridge", "agg23.SNES", "BitBird.GBA"], Groups(vm));
        Assert.Equal(["Wario Land II", "Pokemon: Kristall-Edition", "broken", "Donkey Kong Country (Europe) (En,Fr,De,Es,It)"], Games(vm));
        Assert.Equal(4, vm.Count);

        var cartridge = vm.Groups[0];
        Assert.Equal(MemoriesViewModel.CartridgeSubtitle, cartridge.Subtitle);
        Assert.Equal("2 of 128 slots", cartridge.SlotText);
        Assert.True(cartridge.HasSlots);
        Assert.Equal("Game Boy Advance", vm.Groups[2].Subtitle);
        Assert.Equal("1 of 128 slots", vm.Groups[2].SlotText);
        Assert.False(vm.Groups[1].HasSubtitle);

        Assert.Equal("Yesterday at " + Now.ToString("t"), Memory(vm, "Wario").Caption);
        Assert.Equal(Now.AddDays(-8).ToString("d"), Memory(vm, "Pokemon").Caption);
        Assert.Equal([MemoriesViewModel.AllPlatforms, "Game Boy", "Game Boy Advance", "Game Boy Color", MemoryItemViewModel.UnknownPlatform], vm.PlatformFilters);
        Assert.False(vm.IsEmpty);
    }

    [AvaloniaFact]
    public async Task Load_IsEmptyWithoutMemories()
    {
        Directory.Delete(_env.Paths.SaveStates, recursive: true);

        var vm = await LoadAsync();

        Assert.True(vm.IsEmpty);
        Assert.False(vm.ShowsFilters);
        Assert.Empty(vm.Groups);
    }

    [AvaloniaFact]
    public async Task Memory_IsShapedLikeTheGamesScreen()
    {
        var vm = await LoadAsync();

        Assert.Equal(240, Memory(vm, "Wario").Width);
        Assert.Equal(324, Memory(vm, "Donkey").Width);
        Assert.Equal(MemoryItemViewModel.PictureHeight, Memory(vm, "Donkey").Height);
        Assert.Equal(186, Memory(vm, "Donkey").DetailsHeight);
        Assert.Equal("BitBird.GBA 1.4.0", Memory(vm, "Donkey").CoreText);
        Assert.Equal("Cartridge", Memory(vm, "Wario").CoreText);
    }

    [AvaloniaFact]
    public async Task Picture_LoadsAndMarksFilesWithoutOne()
    {
        var vm = await LoadAsync();

        var picture = await Memory(vm, "Donkey").LoadPictureAsync();
        Assert.Equal(new Avalonia.PixelSize(SaveStatePicture.Width, SaveStatePicture.Height), picture!.PixelSize);
        Assert.False(Memory(vm, "Donkey").IsBroken);

        Assert.Null(await Memory(vm, "broken").LoadPictureAsync());
        Assert.True(Memory(vm, "broken").IsBroken);
    }

    [AvaloniaFact]
    public async Task SearchFilterGroupAndSort_ChangeTheList()
    {
        var vm = await LoadAsync();

        vm.SearchText = "wario";
        Assert.Equal(["Wario Land II"], Games(vm));
        // Hidden memories still take slots
        Assert.Equal("2 of 128 slots", vm.Groups[0].SlotText);

        vm.SearchText = "bitbird";
        Assert.Equal(["Donkey Kong Country (Europe) (En,Fr,De,Es,It)"], Games(vm));

        vm.SearchText = null;
        vm.SelectedPlatform = "Game Boy Color";
        Assert.Equal(["Pokemon: Kristall-Edition"], Games(vm));

        vm.SearchText = "nothing";
        Assert.True(vm.IsSearchEmpty);
        vm.ClearSearchCommand.Execute(null);
        Assert.Equal(4, vm.Shown.Count);

        vm.SelectedGroup = vm.GroupOptions[1];
        Assert.Equal(["Game Boy", "Game Boy Advance", "Game Boy Color", MemoryItemViewModel.UnknownPlatform], Groups(vm));
        Assert.False(vm.Groups[0].HasSlots);
        Assert.Equal("1 memory", vm.Groups[0].CountText);
        Assert.Equal("Group by: Platform", vm.GroupingTooltip);

        vm.SelectedGroup = vm.GroupOptions[3];
        vm.SelectedSort = vm.SortOptions[1];
        Assert.False(Assert.Single(vm.Groups).HasTitle);
        Assert.Equal(["broken", "Pokemon: Kristall-Edition", "Wario Land II", "Donkey Kong Country (Europe) (En,Fr,De,Es,It)"], Games(vm));
        Assert.Equal("Sort by: Oldest first", vm.SortTooltip);
    }

    [AvaloniaFact]
    public async Task Open_ShowsTheDetailsUntilSelecting()
    {
        var vm = await LoadAsync();
        var wario = Memory(vm, "Wario");
        var donkey = Memory(vm, "Donkey");

        vm.OpenCommand.Execute(donkey);
        Assert.Same(donkey, vm.Details);
        Assert.True(donkey.IsShown);
        Assert.Equal(Now.AddHours(-2).ToString("f"), donkey.SavedText);

        vm.OpenCommand.Execute(wario);
        Assert.Same(wario, vm.Details);
        Assert.False(donkey.IsShown);

        wario.IsSelected = true;
        Assert.Null(vm.Details);
        Assert.True(vm.IsSelecting);
        Assert.False(vm.ShowsFilters);
        Assert.Equal("1 selected", vm.SelectionText);

        vm.OpenCommand.Execute(donkey);
        Assert.True(donkey.IsSelected);
        Assert.Null(vm.Details);

        vm.SelectAllCommand.Execute(null);
        Assert.Equal(4, vm.SelectedCount);
        vm.ClearSelectionCommand.Execute(null);
        Assert.False(vm.IsSelecting);
    }

    [AvaloniaFact]
    public async Task Selection_GroupCheckboxSelectsTheGroup()
    {
        var vm = await LoadAsync();
        var cartridge = vm.Groups[0];

        Memory(vm, "Wario").IsSelected = true;
        Assert.Null(cartridge.IsChecked);

        cartridge.IsChecked = false;
        Assert.True(cartridge.IsChecked);
        Assert.Equal(2, vm.SelectedCount);

        vm.SearchText = "wario";
        Assert.Equal(1, vm.SelectedCount);
    }

    [AvaloniaFact]
    public async Task Reload_KeepsTheDetailsOpen()
    {
        var vm = await LoadAsync();
        vm.OpenCommand.Execute(Memory(vm, "Wario"));

        await vm.LoadAsync();

        Assert.Equal("Wario Land II", vm.Details!.Game);
        Assert.True(vm.Details.IsShown);

        await vm.ShowDetailsInFolderCommand.ExecuteAsync(null);
        Assert.Equal([_env.Paths.SaveStates], _env.OpenedFolders);
        vm.CloseDetailsCommand.Execute(null);
        Assert.Null(vm.Details);
    }
}
