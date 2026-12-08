using Avalonia.Headless.XUnit;
using Pockit.App.ViewModels;

namespace Pockit.App.Tests;

public sealed class PlatformsViewModelTests : IDisposable
{
    private readonly CoresTestEnvironment _env = new();

    public PlatformsViewModelTests()
    {
        _env.Write("Cores/agg23.SNES/data.json", """
            {"data":{"data_slots":[
              {"name":"Cartridge","id":0,"required":true,"parameters":0,"extensions":["sfc","smc"]},
              {"name":"BIOS","id":1,"required":true,"parameters":0,"filename":"bios.bin"}]}}
            """);
        _env.Write("Assets/snes/common/other.smc", "xyz");
        _env.Write("Platforms/ws.json", """{"platform":{"category":"Handheld","name":"WonderSwan","manufacturer":"Bandai","year":1999}}""");
        _env.Write("Platforms/_archive/lynx.json", """{"platform":{"category":"Handheld","name":"Lynx","manufacturer":"Atari","year":1989}}""");
    }

    public void Dispose() => _env.Dispose();

    private async Task<PlatformsViewModel> LoadAsync()
    {
        var vm = _env.CreatePlatforms();
        await vm.LoadAsync();
        return vm;
    }

    private static List<PlatformRowViewModel> Rows(PlatformsViewModel vm) => vm.Items.OfType<PlatformRowViewModel>().ToList();

    [AvaloniaFact]
    public async Task Load_GroupsByCategoryAndTagsCorelessAndArchived()
    {
        var vm = await LoadAsync();

        Assert.Equal(["Console", "Handheld"], vm.Items.OfType<CoreGroupViewModel>().Select(g => g.Title));
        Assert.Equal(["Super Nintendo", "Lynx", "WonderSwan"], Rows(vm).Select(r => r.Title));
        Assert.Equal(["No core", "Archived"], Rows(vm)[1].Tags.Select(t => t.Text));
        Assert.Equal(2, vm.CorelessCount);
        Assert.Equal("2 platforms have no installed core.", vm.CorelessTitle);
    }

    [AvaloniaFact]
    public async Task Load_ShowsGamesOfEachRow()
    {
        var vm = await LoadAsync();

        var snes = Rows(vm)[0];
        await vm.GamesOf("snes");
        Assert.Equal(".sfc .smc", snes.ExtensionsText);
        Assert.Equal("2 games", snes.GamesText);
        Assert.Equal("Nintendo · 1990 · 2 cores", snes.Subtitle);
    }

    [AvaloniaFact]
    public async Task Filters_SearchCategoryAndShow()
    {
        var vm = await LoadAsync();

        vm.SearchText = "bandai";
        Assert.Equal(["WonderSwan"], Rows(vm).Select(r => r.Title));

        vm.SearchText = null;
        vm.SelectedShow = vm.ShowOptions.Single(o => o.Name == "Archived");
        Assert.Equal(["Lynx"], Rows(vm).Select(r => r.Title));

        vm.SelectedShow = vm.ShowOptions[0];
        vm.SelectedCategory = "Console";
        Assert.Equal(["Super Nintendo"], Rows(vm).Select(r => r.Title));

        vm.SearchText = "nothing";
        Assert.True(vm.IsSearchEmpty);
        vm.ClearSearchCommand.Execute(null);
        Assert.Equal(3, Rows(vm).Count);
    }

    [AvaloniaFact]
    public async Task Sort_ByYear()
    {
        var vm = await LoadAsync();

        vm.SelectedSort = vm.SortOptions.Single(o => o.Name == "Year");

        Assert.Equal(["Super Nintendo", "Lynx", "WonderSwan"], Rows(vm).Select(r => r.Title));
        Assert.Equal(1989, Rows(vm)[1].Platform.Year);
    }

    [AvaloniaFact]
    public async Task RemoveCoreless_DeletesTheFilesAfterAsking()
    {
        var vm = await LoadAsync();

        await vm.RemoveCorelessCommand.ExecuteAsync(null);

        Assert.Equal(["Remove 2 platforms?"], _env.Dialogs.Asked);
        Assert.False(File.Exists(_env.Paths.Platform("ws")));
        Assert.False(File.Exists(_env.Paths.ArchivedPlatform("lynx")));
        Assert.True(File.Exists(_env.Paths.Platform("snes")));
        Assert.Equal(0, vm.CorelessCount);
    }

    [AvaloniaFact]
    public async Task RemoveCoreless_KeepsFilesWhenCancelled()
    {
        var vm = await LoadAsync();
        _env.Dialogs.Answer = false;

        await vm.RemoveCorelessCommand.ExecuteAsync(null);

        Assert.True(File.Exists(_env.Paths.Platform("ws")));
    }
}
