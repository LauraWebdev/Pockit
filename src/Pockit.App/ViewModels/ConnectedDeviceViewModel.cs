using System.Windows.Input;
using FluentIcons.Common;
using Pockit.Core.Storage;

namespace Pockit.App.ViewModels;

/// <summary>A connected Pocket or Pocket SD card</summary>
public sealed class ConnectedDeviceViewModel(ConnectedPocket pocket, ICommand open) : ViewModelBase
{
    public string RootPath { get; } = pocket.RootPath;

    public StorageKind Kind { get; } = pocket.Kind;

    public string Name { get; } = pocket.Kind == StorageKind.UsbDevice ? "Analogue Pocket" : pocket.VolumeLabel ?? "Pocket SD card";

    public string Description { get; } = (pocket.Kind == StorageKind.UsbDevice ? "USB mode" : "SD card") + " · " + pocket.RootPath;

    public Symbol Symbol { get; } = pocket.Kind == StorageKind.UsbDevice ? Symbol.Usb : Symbol.Storage;

    public ICommand OpenCommand { get; } = open;
}
