using Pockit.App.ViewModels;
using Pockit.Core.Storage;

namespace Pockit.App.Tests;

public class MainViewModelTests
{
    private static MainViewModel Create() => new(
        new PocketFolderCheck(Path.GetTempPath(), PocketFolderProblem.None, new DeviceInfo(null, null, new FirmwareVersion(2, 5), null)),
        new SettingsViewModel(), new FirmwareViewModel());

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
    public void StartsOnGamesWithoutAPage()
    {
        var vm = Create();

        Assert.Equal("Games", vm.Header);
        Assert.False(vm.HasPage);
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

        vm.Navigate("Cores");

        Assert.Equal("Cores", vm.Header);
        Assert.Null(vm.CurrentPage);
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
