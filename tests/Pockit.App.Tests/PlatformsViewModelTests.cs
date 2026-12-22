using Avalonia.Headless.XUnit;
using Pockit.App.ViewModels;
using Pockit.Core.Platforms;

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
        await vm.RowDetailsLoaded;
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
    public async Task Group_ByManufacturerOrNone()
    {
        var vm = await LoadAsync();

        vm.SelectedGroup = vm.GroupOptions.Single(o => o.Name == "Manufacturer");
        Assert.Equal(["Atari", "Bandai", "Nintendo"], vm.Items.OfType<CoreGroupViewModel>().Select(g => g.Title));
        Assert.Equal(["Lynx", "WonderSwan", "Super Nintendo"], Rows(vm).Select(r => r.Title));
        Assert.Equal("Group by: Manufacturer", vm.GroupingTooltip);

        vm.SelectedGroup = vm.GroupOptions.Single(o => o.IsNone);
        Assert.Empty(vm.Items.OfType<CoreGroupViewModel>());
        Assert.Equal(["Lynx", "Super Nintendo", "WonderSwan"], Rows(vm).Select(r => r.Title));
    }

    [AvaloniaFact]
    public async Task Sort_ByYear()
    {
        var vm = await LoadAsync();

        vm.SelectedSort = vm.SortOptions.Single(o => o.Name == "Year");

        Assert.Equal(["Super Nintendo", "Lynx", "WonderSwan"], Rows(vm).Select(r => r.Title));
        Assert.Equal(1989, Rows(vm)[1].Platform.Year);
        Assert.Equal("Sort by: Year", vm.SortTooltip);
    }

    [AvaloniaFact]
    public async Task InstallingAndUninstallingCores_UpdatesTheList()
    {
        _env.Write("Platforms/gg.json", """{"platform":{"category":"Handheld","name":"Game Gear","manufacturer":"Sega","year":1990}}""");
        var cores = _env.CreateCores();
        await cores.LoadAsync(refresh: false);
        var vm = new PlatformsViewModel(_env.Paths, _env.PlatformServices, _env.Settings, cores);
        await vm.EnsureLoadedAsync();
        Assert.Equal(3, vm.CorelessCount);

        var gg = cores.Catalog.Single(c => c.Id == "spiritualized.GG");
        await cores.InstallReleaseAsync(gg, gg.Latest);
        await vm.EnsureLoadedAsync();

        Assert.Equal(2, vm.CorelessCount);
        Assert.DoesNotContain("No core", Rows(vm).Single(r => r.Title == "Game Gear").Tags.Select(t => t.Text));

        await cores.UninstallAsync("spiritualized.GG");
        await vm.EnsureLoadedAsync();

        Assert.Equal(3, vm.CorelessCount);
    }

    [AvaloniaFact]
    public async Task RemoveCoreless_DeletesTheFilesAfterAsking()
    {
        var vm = await LoadAsync();

        await vm.RemoveCorelessCommand.ExecuteAsync(null);

        Assert.Equal(["Remove 2 platforms?"], _env.Dialogs.Asked);
        Assert.Equal("Removed 2 platforms", vm.Notice.Title);
        Assert.False(File.Exists(_env.Paths.Platform("ws")));
        Assert.False(File.Exists(_env.Paths.ArchivedPlatform("lynx")));
        Assert.True(File.Exists(_env.Paths.Platform("snes")));
        Assert.Equal(0, vm.CorelessCount);
    }

    [AvaloniaFact]
    public async Task ImportImage_NotAPicture_NamesTheProblem()
    {
        var vm = await LoadAsync();
        var detail = new PlatformDetailViewModel(vm, vm.Platforms.Single(p => p.Id == "snes"));
        _env.Write("notes.png");
        _env.Dialogs.PictureToPick = _env.Paths.Resolve("notes.png");

        await detail.ImportImageCommand.ExecuteAsync(null);

        Assert.True(detail.IsErrorOpen);
        Assert.Equal("Can't open the picture", detail.ErrorTitle);
        Assert.Equal("notes.png can't be opened. Choose a PNG or JPG picture.", detail.ErrorMessage);
    }

    [AvaloniaFact]
    public async Task RemoveCoreless_KeepsTheErrorAfterReloading()
    {
        var vm = await LoadAsync();

        File.Delete(_env.Paths.Platform("ws"));
        _env.Write("Platforms/ws.json/locked.txt");

        await vm.RemoveCorelessCommand.ExecuteAsync(null);

        Assert.True(vm.IsErrorOpen);
        Assert.Equal("Can't write to the card", vm.ErrorTitle);
        Assert.False(vm.IsLoading);
    }

    [AvaloniaFact]
    public async Task Load_WithoutPlatforms_ShowsTheEmptyMessage()
    {
        Directory.Delete(_env.Paths.Platforms, recursive: true);
        Directory.CreateDirectory(_env.Paths.Platforms);
        var vm = _env.CreatePlatforms();

        await vm.LoadAsync();

        Assert.True(vm.IsEmpty);
        Assert.False(vm.IsSearchEmpty);
    }

    [AvaloniaFact]
    public async Task RemoveCoreless_KeepsFilesWhenCancelled()
    {
        var vm = await LoadAsync();
        _env.Dialogs.Answer = false;

        await vm.RemoveCorelessCommand.ExecuteAsync(null);

        Assert.True(File.Exists(_env.Paths.Platform("ws")));
    }

    [AvaloniaFact]
    public async Task GetPacks_ReadsTheSourcesFromSettings()
    {
        var vm = await LoadAsync();

        var packs = await vm.GetPacksAsync();

        Assert.Equal(["Platform-Images", "Retro-Logos"], packs.Packs.Select(p => p.Repository));
    }

    [AvaloniaFact]
    public async Task GetPacks_WithoutSources_HasNoPacks()
    {
        var vm = await LoadAsync();
        await vm.GetPacksAsync();

        _env.Settings.PackSourceList[0].IsEnabled = false;

        Assert.Empty((await vm.GetPacksAsync()).Packs);
    }
}

public sealed class PlatformDetailViewModelTests : IDisposable
{
    private readonly CoresTestEnvironment _env = new();

    public PlatformDetailViewModelTests()
    {
        _env.Write("Cores/agg23.SNES/data.json", """
            {"data":{"data_slots":[{"name":"Cartridge","id":0,"required":true,"parameters":0,"extensions":["sfc","smc"]}]}}
            """);
    }

    public void Dispose() => _env.Dispose();

    private async Task<(PlatformsViewModel List, PlatformDetailViewModel Detail)> OpenAsync(string id = "snes")
    {
        var list = _env.CreatePlatforms();
        await list.LoadAsync();
        var detail = new PlatformDetailViewModel(list, list.Platforms.Single(p => p.Id == id));
        await detail.LoadAsync();
        return (list, detail);
    }

    [AvaloniaFact]
    public async Task Load_ShowsGamesFoldersAndCores()
    {
        var (_, detail) = await OpenAsync();

        Assert.Equal("Nintendo · 1990 · snes", detail.Subtitle);
        Assert.Equal("1", detail.GamesText);
        Assert.Equal([".sfc", ".smc"], detail.Extensions);
        Assert.Equal("Assets/snes/common", Assert.Single(detail.Folders).Path);
        Assert.Equal(["agg23.SNES", "me.Homebrew"], detail.Cores.Select(c => c.Id));
        Assert.False(detail.CanRemove);
    }

    [AvaloniaFact]
    public async Task Save_WritesTheDetailsAndUpdatesTheList()
    {
        var (list, detail) = await OpenAsync();

        detail.Name = "Super Famicom";
        detail.Year = "1991";
        Assert.True(detail.IsDirty);
        await detail.SaveCommand.ExecuteAsync(null);

        Assert.False(detail.IsDirty);
        Assert.Equal(new PlatformInfo("snes", "Super Famicom", "Console", "Nintendo", 1991), await PlatformInfo.LoadAsync(_env.Paths, "snes"));
        Assert.Contains(list.Items.OfType<PlatformRowViewModel>(), r => r.Title == "Super Famicom");
        Assert.True(list.Notice.IsOpen);
        Assert.Equal("Saved", detail.Notice.Title);
    }

    [AvaloniaFact]
    public async Task Save_RenamesTheBreadcrumb()
    {
        var (list, detail) = await OpenAsync();
        var host = new RecordingHost();
        list.Host = host;
        host.OpenSubPage(detail.Title, detail);

        detail.Name = "Super Famicom";
        await detail.SaveCommand.ExecuteAsync(null);

        Assert.Equal(["Super Famicom"], host.Titles);
    }

    [AvaloniaFact]
    public async Task Discard_RestoresTheDetails()
    {
        var (_, detail) = await OpenAsync();
        detail.Manufacturer = "Sony";

        detail.DiscardCommand.Execute(null);

        Assert.Equal("Nintendo", detail.Manufacturer);
        Assert.False(detail.IsDirty);
    }

    [AvaloniaFact]
    public async Task Year_NotAYear_BlocksSave()
    {
        var (_, detail) = await OpenAsync();

        detail.Year = "19x";

        Assert.True(detail.HasYearError);
        Assert.False(detail.SaveCommand.CanExecute(null));

        detail.Year = "";
        Assert.False(detail.HasYearError);
        Assert.True(detail.SaveCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task TextOver31Characters_BlocksSave()
    {
        var (_, detail) = await OpenAsync();

        detail.Manufacturer = new string('N', 32);

        Assert.True(detail.HasManufacturerError);
        Assert.False(detail.HasNameError);
        Assert.False(detail.SaveCommand.CanExecute(null));

        detail.Manufacturer = " " + new string('N', 31) + " ";
        Assert.False(detail.HasManufacturerError);
        Assert.True(detail.SaveCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task ShowOnPocket_Off_ArchivesThePlatform()
    {
        var (_, detail) = await OpenAsync();

        detail.IsShownOnPocket = false;

        Assert.True(detail.IsArchived);
        Assert.True(File.Exists(_env.Paths.ArchivedPlatform("snes")));
        Assert.Contains(detail.Tags, t => t.Text == "Archived");

        detail.IsShownOnPocket = true;
        Assert.True(File.Exists(_env.Paths.Platform("snes")));
    }

    [AvaloniaFact]
    public async Task FromDataPack_AppliesTheChosenPack()
    {
        var (_, detail) = await OpenAsync();
        PackDataPickerViewModel? shown = null;
        _env.Dialogs.OnDataPicker = async picker =>
        {
            shown = picker;
            while (picker.IsLoading || picker.Options.Count == 0)
            {
                await Task.Delay(10);
            }

            return true;
        };

        await detail.FromDataPackCommand.ExecuteAsync(null);

        Assert.Equal(["1 change", "Same as yours"], shown!.Options.Select(o => o.Summary));
        Assert.Equal("Fill in 1 field", shown.ApplyText);
        Assert.Equal(["Name"], shown.Fields.Where(f => f.IsChanged).Select(f => f.Label));
        Assert.Equal("Super Famicom", detail.Name);
        Assert.True(detail.SaveCommand.CanExecute(null));

        detail.Manufacturer = "Nintendo Co.";
        await detail.SaveCommand.ExecuteAsync(null);

        Assert.Equal(new PlatformInfo("snes", "Super Famicom", "Console", "Nintendo Co.", 1990), await PlatformInfo.LoadAsync(_env.Paths, "snes"));
    }

    [AvaloniaFact]
    public async Task FromImagePack_WritesThePackImage()
    {
        var (_, detail) = await OpenAsync();
        _env.Dialogs.OnImagePicker = async picker =>
        {
            Assert.False(picker.CanApply);
            Assert.Equal("Save image", picker.ApplyText);
            while (picker.IsLoading || picker.Options.Count < 2)
            {
                await Task.Delay(10);
            }

            picker.Selected = picker.Options[1];
            return picker.CanApply;
        };

        await detail.FromImagePackCommand.ExecuteAsync(null);

        Assert.Equal(CoresTestEnvironment.PlatformBanner(), File.ReadAllBytes(_env.Paths.PlatformImage("snes")));
        Assert.NotNull(detail.Banner);
        Assert.Equal("Saved the image", detail.Notice.Title);
    }

    [AvaloniaFact]
    public async Task Remove_OnlyForPlatformsWithoutCores()
    {
        _env.Write("Platforms/ws.json", """{"platform":{"name":"WonderSwan"}}""");
        var (list, detail) = await OpenAsync("ws");

        Assert.True(detail.CanRemove);
        await detail.RemoveCommand.ExecuteAsync(null);

        Assert.False(File.Exists(_env.Paths.Platform("ws")));
        Assert.DoesNotContain(list.Platforms, p => p.Id == "ws");
        Assert.Equal("Removed WonderSwan", list.Notice.Title);
    }

    private sealed class RecordingHost : IPageHost
    {
        public List<string> Titles { get; } = [];

        public List<ViewModelBase> Pages { get; } = [];

        public void OpenSubPage(string title, ViewModelBase page)
        {
            Titles.Add(title);
            Pages.Add(page);
        }

        public void CloseSubPage(ViewModelBase page) => Pages.Remove(page);

        public void RenameSubPage(ViewModelBase page, string title) => Titles[Pages.IndexOf(page)] = title;

        public void Navigate(string section)
        {
        }
    }
}

public class ImageCropViewModelTests
{
    [AvaloniaFact]
    public void Crop_CoversTheFrameAndClampsMoves()
    {
        var source = new Avalonia.Media.Imaging.WriteableBitmap(new Avalonia.PixelSize(1042, 660), new Avalonia.Vector(96, 96));
        var crop = new ImageCropViewModel("Test", source);

        Assert.Equal(0.5, crop.MinScale);
        Assert.Equal(0, crop.OffsetX);
        Assert.Equal(-82.5, crop.OffsetY);

        crop.Move(100, -1000);
        Assert.Equal(0, crop.OffsetX);
        Assert.Equal(165 - 330, crop.OffsetY);

        crop.Zoom = 2;
        Assert.Equal(1042, crop.ImageWidth);
        Assert.InRange(crop.OffsetX, 521 - 1042, 0);

        var image = crop.Result();
        Assert.Equal(521, image.Width);
        Assert.Equal(165, image.Height);
    }
}
