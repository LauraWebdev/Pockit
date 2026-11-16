using System;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using System.Windows.Input;
using Pockit.Core.Recents;

namespace Pockit.App.ViewModels;

/// <summary>One row of the recent folders list</summary>
public sealed partial class RecentFolderItemViewModel : ViewModelBase
{
    public RecentFolderItemViewModel(RecentFolder folder, ICommand open, ICommand remove, DateTimeOffset now)
    {
        Path = folder.Path;
        LastOpened = folder.LastOpened;
        OpenCommand = open;
        RemoveCommand = remove;
        IsDrive = System.IO.Path.GetPathRoot(Path) == Path;
        Name = BuildName(Path, IsDrive);
        LastOpenedText = FormatWhen(folder.LastOpened.ToLocalTime(), now.ToLocalTime());
    }

    public string Path { get; }

    public string Name { get; }

    public bool IsDrive { get; }

    public bool IsFolder => !IsDrive;

    public DateTimeOffset LastOpened { get; }

    public string LastOpenedText { get; }

    /// <summary>False when an SD card is unplugged or the folder is gone</summary>
    [ObservableProperty]
    public partial bool IsAvailable { get; set; } = true;

    public string StatusText => IsAvailable ? LastOpenedText : "Not connected";

    public ICommand OpenCommand { get; }

    public ICommand RemoveCommand { get; }

    partial void OnIsAvailableChanged(bool value) => OnPropertyChanged(nameof(StatusText));

    public void RefreshAvailability()
    {
        IsAvailable = Directory.Exists(Path);
    }

    public bool Matches(string query) {
        return Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) || Path.Contains(query, StringComparison.CurrentCultureIgnoreCase);
    }

    private static string BuildName(string path, bool isDrive)
    {
        if (!isDrive)
        {
            return System.IO.Path.GetFileName(path);
        }

        var drive = path.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
        try
        {
            var info = new DriveInfo(path);
            if (info.IsReady && !string.IsNullOrWhiteSpace(info.VolumeLabel))
            {
                return $"{info.VolumeLabel} ({drive})";
            }
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException)
        {
            // fall back to the drive letter
        }

        return drive.Length == 0 ? path : drive;
    }

    internal static string FormatWhen(DateTimeOffset when, DateTimeOffset now)
    {
        var culture = CultureInfo.CurrentCulture;
        var days = (now.Date - when.Date).Days;
        return days switch
        {
            0 => "Today, " + when.ToString("t", culture),
            1 => "Yesterday",
            _ => when.ToString("d MMM yyyy", culture),
        };
    }
}
