using System;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentIcons.Common;
using Pockit.Core.Storage;

namespace Pockit.App.ViewModels;

/// <summary>The main window</summary>
public sealed partial class MainViewModel : ViewModelBase
{
    public MainViewModel() : this(new PocketFolderCheck(@"E:\", PocketFolderProblem.None,
        new DeviceInfo("Analogue Pocket", "2.5", new FirmwareVersion(2, 5), null)), new SettingsViewModel(), new FirmwareViewModel())
    {
        Kind = StorageKind.SdCard;
        TotalBytes = 128L * 1000 * 1000 * 1000;
        FreeBytes = 41_300_000_000;
    }

    public MainViewModel(PocketFolderCheck folder, SettingsViewModel settings, FirmwareViewModel firmware)
    {
        Settings = settings;
        Firmware = firmware;
        RootPath = folder.Path;
        Device = folder.Device!;

        Kind = StorageLocation.Detect(RootPath);
        if (Kind != StorageKind.Folder)
        {
            ReadDriveSpace();
        }
    }

    public event EventHandler? BackToStartRequested;

    public SettingsViewModel Settings { get; }

    public FirmwareViewModel Firmware { get; }

    /// <summary>The page or <see langword="null"/></summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPage))]
    public partial ViewModelBase? CurrentPage { get; set; }

    public bool HasPage => CurrentPage is not null;

    /// <summary>The header above the page</summary>
    [ObservableProperty]
    public partial string Header { get; set; } = "Games";

    public string RootPath { get; }

    public DeviceInfo Device { get; }

    public string Title => $"Pockit - {RootPath}";

    public string DeviceName => string.IsNullOrWhiteSpace(Device.Product) ? "Analogue Pocket" : Device.Product;

    public StorageKind Kind { get; private set; }

    public Symbol KindSymbol => Kind switch
    {
        StorageKind.SdCard => Symbol.Storage,
        StorageKind.UsbDevice => Symbol.Usb,
        _ => Symbol.Folder,
    };

    public long? TotalBytes { get; private set; }

    public long? FreeBytes { get; private set; }

    /// <summary>Storage is hidden for folders</summary>
    public bool HasStorageInfo => Kind != StorageKind.Folder && TotalBytes > 0 && FreeBytes is not null;

    public double UsedPercent => HasStorageInfo ? 100.0 * (TotalBytes!.Value - FreeBytes!.Value) / TotalBytes.Value : 0;

    public string StorageText => HasStorageInfo ? $"{FormatBytes(FreeBytes!.Value)} of {FormatBytes(TotalBytes!.Value)}" : string.Empty;

    /// <summary>Shows the section with a navigation tag like "Cores"</summary>
    public void Navigate(string section)
    {
        Header = section;
        CurrentPage = section switch
        {
            "Settings" => Settings,
            "Firmware" => Firmware,
            _ => null, // TODO: Prepare the other pages
        };

        // Lazily load firmware page data
        if (CurrentPage == Firmware)
        {
            _ = Firmware.EnsureLoadedAsync();
        }
    }

    [RelayCommand]
    private void BackToStart() => BackToStartRequested?.Invoke(this, EventArgs.Empty);

    private void ReadDriveSpace()
    {
        try
        {
            var drive = new DriveInfo(RootPath);
            if (drive.IsReady)
            {
                TotalBytes = drive.TotalSize;
                FreeBytes = drive.AvailableFreeSpace;
            }
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Format a size as decimal (eg: 128GB)</summary>
    internal static string FormatBytes(long bytes)
    {
        string[] units = ["bytes", "KB", "MB", "GB", "TB"];
        double value = bytes;
        var unit = 0;
        while (value >= 1000 && unit < units.Length - 1)
        {
            value /= 1000;
            unit++;
        }

        var format = unit == 0 || value >= 100 ? "0" : "0.#";
        return value.ToString(format, CultureInfo.CurrentCulture) + " " + units[unit];
    }
}
