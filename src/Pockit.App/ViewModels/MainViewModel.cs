using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentIcons.Common;
using Pockit.Core.Storage;

namespace Pockit.App.ViewModels;

/// <summary>The main window</summary>
public sealed partial class MainViewModel : ViewModelBase, IPageHost
{
    private readonly List<ViewModelBase> _pages = [];

    public MainViewModel() : this(new PocketFolderCheck(@"E:\", PocketFolderProblem.None,
        new DeviceInfo("Analogue Pocket", "2.5", new FirmwareVersion(2, 5), null)), new SettingsViewModel(), new FirmwareViewModel(), new CoresViewModel(),
        new PlatformsViewModel(), new PalettesViewModel(), new ScreenshotsViewModel(), new SavesViewModel())
    {
        Kind = StorageKind.SdCard;
        TotalBytes = 128L * 1000 * 1000 * 1000;
        FreeBytes = 41_300_000_000;
    }

    public MainViewModel(PocketFolderCheck folder, SettingsViewModel settings, FirmwareViewModel firmware, CoresViewModel cores, PlatformsViewModel platforms,
        PalettesViewModel palettes, ScreenshotsViewModel screenshots, SavesViewModel saves)
    {
        Settings = settings;
        Firmware = firmware;
        Cores = cores;
        Cores.Host = this;
        Platforms = platforms;
        Platforms.Host = this;
        Palettes = palettes;
        Palettes.Host = this;
        Screenshots = screenshots;
        Screenshots.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ScreenshotsViewModel.IsViewing))
            {
                OnPropertyChanged(nameof(IsHeaderVisible));
            }
        };
        Saves = saves;
        Saves.Host = this;
        RootPath = folder.Path;
        Device = folder.Device!;

        Kind = StorageLocation.Detect(RootPath);
        if (Kind != StorageKind.Folder)
        {
            ReadDriveSpace();
        }

        Navigate(StartSection);
    }

    public const string StartSection = "Platforms";

    public event EventHandler? BackToStartRequested;

    public Func<string, Task<LeaveChoice>>? AskToLeave { get; set; }

    public SettingsViewModel Settings { get; }

    public FirmwareViewModel Firmware { get; }

    public CoresViewModel Cores { get; }

    public PlatformsViewModel Platforms { get; }

    public PalettesViewModel Palettes { get; }

    public ScreenshotsViewModel Screenshots { get; }

    public SavesViewModel Saves { get; }

    public ObservableCollection<string> Breadcrumbs { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHeaderVisible))]
    public partial ViewModelBase CurrentPage { get; set; }

    public bool IsHeaderVisible => CurrentPage != Screenshots || !Screenshots.IsViewing;

    public PageNavigation LastNavigation { get; private set; }

    [ObservableProperty]
    public partial string Header { get; set; } = StartSection;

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
    /// <exception cref="ArgumentOutOfRangeException">There is no such section</exception>
    public void Navigate(string section)
    {
        ViewModelBase page = section switch
        {
            "Settings" => Settings,
            "Firmware" => Firmware,
            "Cores" => Cores,
            "Platforms" => Platforms,
            "Palettes" => Palettes,
            "Screenshots" => Screenshots,
            "Saves" => Saves,
            _ => throw new ArgumentOutOfRangeException(nameof(section), section, "There is no such section."),
        };

        Header = section;
        if (_pages.Count == 0 || _pages[0] != page)
        {
            ResetView(page);
        }

        _pages.Clear();
        _pages.Add(page);
        Breadcrumbs.Clear();
        Breadcrumbs.Add(section);
        LastNavigation = PageNavigation.Section;
        CurrentPage = page;

        // Lazily load page data
        if (CurrentPage == Firmware)
        {
            _ = Firmware.EnsureLoadedAsync();
        }
        else if (CurrentPage == Cores)
        {
            _ = Cores.EnsureLoadedAsync();
        }
        else if (CurrentPage == Platforms)
        {
            _ = Platforms.EnsureLoadedAsync();
        }
        else if (CurrentPage == Palettes)
        {
            _ = Palettes.EnsureLoadedAsync();
        }
        else if (CurrentPage == Screenshots)
        {
            _ = Screenshots.EnsureLoadedAsync();
        }
        else if (CurrentPage == Saves)
        {
            _ = Saves.EnsureLoadedAsync();
        }
    }

    public async Task<bool> NavigateAsync(string section)
    {
        if (!await CanLeaveAsync(0))
        {
            return false;
        }

        Navigate(section);
        return true;
    }

    public async Task<bool> GoBackToAsync(int index)
    {
        if (index < 0 || index >= _pages.Count - 1 || !await CanLeaveAsync(index + 1))
        {
            return false;
        }

        GoBackTo(index);
        return true;
    }

    [RelayCommand]
    private async Task StepBackAsync()
    {
        if (CurrentPage is IStepBack page && page.StepBack())
        {
            return;
        }

        await GoBackToAsync(_pages.Count - 2);
    }

    private async Task<bool> CanLeaveAsync(int from)
    {
        for (var i = _pages.Count - 1; i >= from; i--)
        {
            if (_pages[i] is not IUnsavedChanges { IsDirty: true } page || AskToLeave is null)
            {
                continue;
            }

            switch (await AskToLeave(Breadcrumbs[i]))
            {
                case LeaveChoice.Save when page.SaveCommand.CanExecute(null):
                    await page.SaveCommand.ExecuteAsync(null);
                    if (page.IsDirty)
                    {
                        return false;
                    }

                    break;
                case LeaveChoice.DontSave:
                    page.DiscardCommand.Execute(null);
                    break;
                default:
                    return false;
            }
        }

        return true;
    }

    public void OpenSubPage(string title, ViewModelBase page)
    {
        _pages.Add(page);
        Breadcrumbs.Add(title);
        LastNavigation = PageNavigation.Forward;
        CurrentPage = page;
    }

    public void CloseSubPage(ViewModelBase page)
    {
        var index = _pages.IndexOf(page);
        if (index > 0)
        {
            GoBackTo(index - 1);
        }
    }

    public void RenameSubPage(ViewModelBase page, string title)
    {
        var index = _pages.IndexOf(page);
        if (index > 0)
        {
            Breadcrumbs[index] = title;
        }
    }

    public void GoBackTo(int index)
    {
        if (index < 0 || index >= _pages.Count - 1)
        {
            return;
        }

        _pages.RemoveRange(index + 1, _pages.Count - index - 1);
        while (Breadcrumbs.Count > index + 1)
        {
            Breadcrumbs.RemoveAt(Breadcrumbs.Count - 1);
        }

        LastNavigation = PageNavigation.Back;
        CurrentPage = _pages[index];
    }

    private void ResetView(ViewModelBase page)
    {
        if (page == Cores)
        {
            Cores.ResetView();
        }
        else if (page == Platforms)
        {
            Platforms.ResetView();
        }
        else if (page == Palettes)
        {
            Palettes.ResetView();
        }
        else if (page == Screenshots)
        {
            Screenshots.ResetView();
        }
        else if (page == Saves)
        {
            Saves.ResetView();
        }
    }

    [RelayCommand]
    private async Task BackToStartAsync()
    {
        if (await CanLeaveAsync(0))
        {
            BackToStartRequested?.Invoke(this, EventArgs.Empty);
        }
    }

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

/// <summary>How a page was reached</summary>
public enum PageNavigation
{
    Section,
    Forward,
    Back,
}
