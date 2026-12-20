using Avalonia.Headless.XUnit;
using Pockit.App.ViewModels;
using Pockit.Core.SaveStates;
using Pockit.Core.Tests;
using Pockit.Core.Tests.SaveStates;

namespace Pockit.App.Tests;

public sealed class MemoriesViewModelTests : IDisposable
{
    private const string Kristall = "20261207_115242_GBC_E14E0520_Pokemon; Kristall-Edition";
    private const string Wario = "20261214_121846_GB_67AD6FEF_Wario Land II";
    private const string DonkeyKong = "20261215_161550_USR_00000000_Donkey Kong Country (Europe) (En,Fr,De,";

    private static readonly DateTimeOffset Now = new(2026, 12, 15, 18, 30, 0, TimeSpan.Zero);

    private readonly CoresTestEnvironment _env = new();
    private readonly TempDirectory _export = new();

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
        _export.Dispose();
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
        Assert.False(vm.ExportAllCommand.CanExecute(null));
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
    public async Task Export_CopiesTheMemoriesAndCartridgeSaves()
    {
        var vm = await LoadAsync();

        await vm.ExportAllCommand.ExecuteAsync(null);
        Assert.Empty(Directory.GetFiles(_export.Path));

        _env.Dialogs.SaveFolder = _export.Path;
        Memory(vm, "Pokemon").IsSelected = true;
        await vm.ExportSelectedCommand.ExecuteAsync(null);

        Assert.Equal([Kristall + ".sav", Kristall + ".sta"], Directory.GetFiles(_export.Path).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal("Exported 1 memory", vm.Notice.Title);

        await vm.ExportAllCommand.ExecuteAsync(null);
        Assert.Equal(5, Directory.GetFiles(_export.Path).Length);
        Assert.Equal("Exported 4 memories", vm.Notice.Title);
        await vm.Notice.OpenFolderCommand.ExecuteAsync(null);
        Assert.Equal([_export.Path], _env.OpenedFolders);
    }

    [AvaloniaFact]
    public async Task Import_CopiesMemoriesToTheCard()
    {
        var vm = await LoadAsync();
        var metroid = Path.Combine(_export.Path, "20261201_100000_USR_00000000_Super Metroid.sta");
        File.WriteAllBytes(metroid, SaveStateFiles.Core("agg23", "SNES", "0.5.0", "Super Metroid.sfc", "snes", "Super Nintendo"));
        var other = Path.Combine(_export.Path, "notes.sta");
        File.WriteAllText(other, "not a memory");

        await vm.ImportCommand.ExecuteAsync(null);
        Assert.Equal(4, vm.Count);

        _env.Dialogs.SaveStates = [metroid, other, _env.Paths.Resolve($"Memories/Save States/{Wario}.sta")];
        await vm.ImportCommand.ExecuteAsync(null);

        Assert.Equal(5, vm.Count);
        Assert.True(File.Exists(_env.Paths.Resolve("Memories/Save States/agg23.SNES/20261201_100000_USR_00000000_Super Metroid.sta")));
        Assert.Equal("Imported 1 memory", vm.Notice.Title);
        Assert.Equal("Skipped: 1 is already on the card, 1 isn't a Pocket memory.", vm.Notice.Message);
        Assert.Equal("2 of 128 slots", vm.Groups.Single(g => g.Title == "agg23.SNES").SlotText);

        _env.Dialogs.SaveStates = [other];
        await vm.ImportCommand.ExecuteAsync(null);
        Assert.Equal("Nothing was imported", vm.ErrorTitle);
        Assert.Equal("Skipped: 1 isn't a Pocket memory.", vm.ErrorMessage);
    }

    [AvaloniaFact]
    public async Task Delete_AsksAndRemovesTheMemories()
    {
        var vm = await LoadAsync();
        vm.OpenCommand.Execute(Memory(vm, "Pokemon"));

        _env.Dialogs.Answer = false;
        await vm.DeleteDetailsCommand.ExecuteAsync(null);
        Assert.Equal(4, vm.Count);

        _env.Dialogs.Answer = true;
        await vm.DeleteDetailsCommand.ExecuteAsync(null);

        Assert.Null(vm.Details);
        Assert.Equal("Deleted 1 memory", vm.Notice.Title);
        Assert.False(File.Exists(_env.Paths.Resolve($"Memories/Save States/{Kristall}.sta")));
        Assert.False(File.Exists(_env.Paths.Resolve($"Memories/Save States/{Kristall}.sav")));
        Assert.Equal("1 of 128 slots", vm.Groups[0].SlotText);

        Memory(vm, "Wario").IsSelected = true;
        Memory(vm, "broken").IsSelected = true;
        await vm.DeleteSelectedCommand.ExecuteAsync(null);

        Assert.Equal(["Delete this memory?", "Delete this memory?", "Delete 2 memories?"], _env.Dialogs.Asked);
        Assert.Equal(["Donkey Kong Country (Europe) (En,Fr,De,Es,It)"], Games(vm));
        Assert.False(vm.IsSelecting);
        Assert.Equal(1, vm.Count);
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
