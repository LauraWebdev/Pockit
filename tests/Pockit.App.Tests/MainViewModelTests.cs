using Pockit.App.ViewModels;
using Pockit.Core.Storage;

namespace Pockit.App.Tests;

public class MainViewModelTests
{
    private static MainViewModel Create() => new(
        new PocketFolderCheck(Path.GetTempPath(), PocketFolderProblem.None, new DeviceInfo(null, null, new FirmwareVersion(2, 5), null)),
        new SettingsViewModel(), new FirmwareViewModel(), new CoresViewModel(), new PlatformsViewModel(), new PalettesViewModel(), new ScreenshotsViewModel());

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
    public void Navigate_ToASectionWithoutAPage_ShowsThePlaceholder()
    {
        var vm = Create();
        vm.Navigate("Settings");

        vm.Navigate("Saves");

        Assert.Equal("Saves", vm.Header);
        Assert.Null(vm.CurrentPage);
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
    public void Navigate_ToFirmware_ShowsTheFirmwarePage()
    {
        var vm = Create();

        vm.Navigate("Firmware");

        Assert.Equal("Firmware", vm.Header);
        Assert.Same(vm.Firmware, vm.CurrentPage);
    }
}
