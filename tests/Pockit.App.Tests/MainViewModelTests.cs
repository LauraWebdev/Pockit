using Pockit.App.ViewModels;
using Pockit.Core.Storage;

namespace Pockit.App.Tests;

public class MainViewModelTests
{
    private static MainViewModel Create() => new(
        new PocketFolderCheck(Path.GetTempPath(), PocketFolderProblem.None, new DeviceInfo(null, null, new FirmwareVersion(2, 5), null)),
        new SettingsViewModel(), new FirmwareViewModel(), new CoresViewModel(), new PlatformsViewModel(), new PalettesViewModel(), new ScreenshotsViewModel(),
        new CameraViewModel(), new SavesViewModel());

    [Fact]
    public void BackToStart_RaisesBackToStartRequested()
    {
        var vm = Create();
        var raised = 0;
        vm.BackToStartRequested += (_, _) => raised++;

        vm.BackToStartCommand.Execute(null);

        Assert.Equal(1, raised);
    }

    [Fact]
    public void StartsOnPlatforms()
    {
        var vm = Create();

        Assert.Equal("Platforms", vm.Header);
        Assert.Same(vm.Platforms, vm.CurrentPage);
        Assert.Equal(["Platforms"], vm.Breadcrumbs);
    }

    [Fact]
    public void Navigate_ToSettings_ShowsTheSharedSettingsPage()
    {
        var vm = Create();

        vm.Navigate("Settings");

        Assert.Equal("Settings", vm.Header);
        Assert.Same(vm.Settings, vm.CurrentPage);
    }

    [Fact]
    public void Navigate_ToAnUnknownSection_KeepsThePage()
    {
        var vm = Create();

        Assert.Throws<ArgumentOutOfRangeException>(() => vm.Navigate("Games"));

        Assert.Equal("Platforms", vm.Header);
        Assert.Same(vm.Platforms, vm.CurrentPage);
        Assert.Equal(["Platforms"], vm.Breadcrumbs);
    }

    [Fact]
    public void Navigate_ToSaves_ShowsTheFirstTabAndResetsTheLists()
    {
        var vm = Create();
        vm.Saves.SelectedTab = 1;
        vm.Saves.GameSaves.SearchText = "emerald";
        vm.Saves.Memories.SearchText = "wario";
        vm.Saves.Memories.SelectedGroup = vm.Saves.Memories.GroupOptions[1];

        vm.Navigate("Saves");

        Assert.Same(vm.Saves, vm.CurrentPage);
        Assert.Equal(0, vm.Saves.SelectedTab);
        Assert.Null(vm.Saves.GameSaves.SearchText);
        Assert.Null(vm.Saves.Memories.SearchText);
        Assert.Same(vm.Saves.Memories.GroupOptions[0], vm.Saves.Memories.SelectedGroup);
    }

    [Fact]
    public void OpeningASave_ExtendsTheBreadcrumb()
    {
        var vm = Create();
        vm.Navigate("Saves");
        var row = vm.Saves.GameSaves.All[0];

        vm.Saves.GameSaves.OpenSaveCommand.Execute(row);

        Assert.Equal(["Saves", row.Game], vm.Breadcrumbs);
        Assert.IsType<SaveDetailViewModel>(vm.CurrentPage);
    }

    [Fact]
    public void SubPages_ExtendTheBreadcrumbAndGoBack()
    {
        var vm = Create();
        vm.Navigate("Cores");
        var detail = new CoreDetailViewModel(vm.Cores, "agg23.SNES");

        vm.OpenSubPage("Super Nintendo", detail);

        Assert.Equal(["Cores", "Super Nintendo"], vm.Breadcrumbs);
        Assert.Same(detail, vm.CurrentPage);

        vm.GoBackTo(0);

        Assert.Equal(["Cores"], vm.Breadcrumbs);
        Assert.Same(vm.Cores, vm.CurrentPage);
    }

    [Fact]
    public void Navigate_ClosesSubPages()
    {
        var vm = Create();
        vm.Navigate("Cores");
        var detail = new CoreDetailViewModel(vm.Cores, "agg23.SNES");
        vm.OpenSubPage("Super Nintendo", detail);

        vm.Navigate("Firmware");
        vm.CloseSubPage(detail);

        Assert.Equal(["Firmware"], vm.Breadcrumbs);
        Assert.Same(vm.Firmware, vm.CurrentPage);
    }

    [Fact]
    public void Navigate_ToAnotherSection_ResetsSearchFiltersAndGrouping()
    {
        var vm = Create();
        vm.Navigate("Cores");
        vm.Cores.SearchText = "snes";
        vm.Cores.SelectedCategory = "Console";
        vm.Cores.SelectedAiFilter = vm.Cores.AiFilterOptions[1];
        vm.Cores.SelectedGroup = vm.Cores.GroupOptions[1];
        vm.Platforms.SearchText = "nintendo";
        vm.Platforms.SelectedShow = vm.Platforms.ShowOptions[1];
        vm.Platforms.SelectedGroup = vm.Platforms.GroupOptions[1];

        vm.Navigate("Platforms");

        Assert.Null(vm.Platforms.SearchText);
        Assert.Same(vm.Platforms.ShowOptions[0], vm.Platforms.SelectedShow);
        Assert.Same(vm.Platforms.GroupOptions[0], vm.Platforms.SelectedGroup);

        vm.Navigate("Cores");

        Assert.Null(vm.Cores.SearchText);
        Assert.Equal(CoresViewModel.AllCategories, vm.Cores.SelectedCategory);
        Assert.Same(vm.Cores.AiFilterOptions[0], vm.Cores.SelectedAiFilter);
        Assert.Same(vm.Cores.GroupOptions[0], vm.Cores.SelectedGroup);
    }

    [Fact]
    public void Navigate_ToPalettesAndScreenshots_ResetsSearchAndGrouping()
    {
        var vm = Create();
        vm.Palettes.SearchText = "mint";
        vm.Palettes.SelectedGroup = vm.Palettes.GroupOptions[1];
        vm.Screenshots.SearchText = "zelda";
        vm.Screenshots.SelectedGroup = vm.Screenshots.GroupOptions[1];

        vm.Navigate("Palettes");
        vm.Navigate("Screenshots");

        Assert.Null(vm.Palettes.SearchText);
        Assert.Same(vm.Palettes.GroupOptions[0], vm.Palettes.SelectedGroup);
        Assert.Null(vm.Screenshots.SearchText);
        Assert.Same(vm.Screenshots.GroupOptions[0], vm.Screenshots.SelectedGroup);
    }

    [Fact]
    public void Navigate_ToScreenshots_ClearsTheSelectionAndClosesTheViewer()
    {
        var vm = Create();
        vm.Navigate("Screenshots");
        vm.Screenshots.OpenCommand.Execute(vm.Screenshots.All[0]);
        vm.Screenshots.All[1].IsSelected = true;

        vm.Navigate("Palettes");
        vm.Navigate("Screenshots");

        Assert.False(vm.Screenshots.IsViewing);
        Assert.Equal(0, vm.Screenshots.SelectedCount);
    }

    [Fact]
    public void Navigate_ToTheCamera_ClearsTheSelectionAndClosesTheViewer()
    {
        var vm = Create();
        vm.Navigate("Game Boy Camera");
        vm.Camera.OpenCommand.Execute(vm.Camera.All[0]);
        vm.Camera.All[1].IsSelected = true;
        Assert.False(vm.IsHeaderVisible);

        vm.Navigate("Platforms");
        vm.Navigate("Game Boy Camera");

        Assert.Equal(["Game Boy Camera"], vm.Breadcrumbs);
        Assert.True(vm.IsHeaderVisible);
        Assert.Equal(0, vm.Camera.SelectedCount);
    }

    [Fact]
    public void Navigate_ToTheSameSection_KeepsTheSearch()
    {
        var vm = Create();
        vm.Navigate("Cores");
        vm.Cores.SearchText = "snes";
        vm.OpenSubPage("Super Nintendo", new CoreDetailViewModel(vm.Cores, "agg23.SNES"));

        vm.Navigate("Cores");

        Assert.Equal("snes", vm.Cores.SearchText);
    }

    [Fact]
    public void Navigate_ToFirmware_ShowsTheFirmwarePage()
    {
        var vm = Create();

        vm.Navigate("Firmware");

        Assert.Equal("Firmware", vm.Header);
        Assert.Same(vm.Firmware, vm.CurrentPage);
    }
}
