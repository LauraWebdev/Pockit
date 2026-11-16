using Pockit.Core.Storage;

namespace Pockit.App.ViewModels;

/// <summary>The main window for an opened Pocket folder</summary>
public sealed class MainViewModel : ViewModelBase
{
    public MainViewModel() : this(new PocketFolderCheck(@"E:\", PocketFolderProblem.None,
        new DeviceInfo("Analogue Pocket", "2.5", new FirmwareVersion(2, 5), null)))
    {
    }

    public MainViewModel(PocketFolderCheck folder)
    {
        RootPath = folder.Path;
        Device = folder.Device!;
    }

    public string RootPath { get; }

    public DeviceInfo Device { get; }

    public string Title => $"Pockit - {RootPath}";

    public string FirmwareText => $"Firmware {Device.FirmwareVersion}";
}
