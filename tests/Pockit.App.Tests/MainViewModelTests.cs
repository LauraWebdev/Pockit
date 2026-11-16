using Pockit.App.ViewModels;
using Pockit.Core.Storage;

namespace Pockit.App.Tests;

public class MainViewModelTests
{
    private static MainViewModel Create() => new(
        new PocketFolderCheck(Path.GetTempPath(), PocketFolderProblem.None, new DeviceInfo(null, null, new FirmwareVersion(2, 5), null)));

    [Fact]
    public void BackToStart_RaisesBackToStartRequested()
    {
        var vm = Create();
        var raised = 0;
        vm.BackToStartRequested += (_, _) => raised++;

        vm.BackToStartCommand.Execute(null);

        Assert.Equal(1, raised);
    }
}
