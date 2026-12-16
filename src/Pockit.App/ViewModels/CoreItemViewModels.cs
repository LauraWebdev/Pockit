using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pockit.Core.Cores;
using Pockit.Core.Platforms;

namespace Pockit.App.ViewModels;

public enum TagKind
{
    Neutral,
    Caution,
    Critical,
    Success,
}

/// <summary>A small label next to a core</summary>
public sealed record CoreTagViewModel(string Text, TagKind Kind)
{
    public bool IsNeutral => Kind == TagKind.Neutral;

    public bool IsCaution => Kind == TagKind.Caution;

    public bool IsCritical => Kind == TagKind.Critical;

    public bool IsSuccess => Kind == TagKind.Success;

    public static IEnumerable<CoreTagViewModel> From(CoreHints hints, string? latestVersion, FirmwareText firmware)
    {
        if (hints.HasFlag(CoreHints.Broken))
        {
            yield return new CoreTagViewModel("Can't be read", TagKind.Critical);
        }

        if (hints.HasFlag(CoreHints.UpdateAvailable))
        {
            yield return new CoreTagViewModel($"Update {latestVersion}", TagKind.Caution);
        }

        if (hints.HasFlag(CoreHints.NeedsNewerFirmware))
        {
            yield return new CoreTagViewModel($"Needs firmware {firmware.Required}", TagKind.Critical);
        }

        if (hints.HasFlag(CoreHints.Replaced))
        {
            yield return new CoreTagViewModel("Replaced by newer core", TagKind.Caution);
        }

        if (hints.HasFlag(CoreHints.RequiresLicense))
        {
            yield return new CoreTagViewModel("License required", TagKind.Neutral);
        }

        if (hints.HasFlag(CoreHints.Analogizer))
        {
            yield return new CoreTagViewModel("Analogizer", TagKind.Neutral);
        }
    }
}

public readonly record struct FirmwareText(string? Required);

public sealed record CoreGroupViewModel(string Title, int Count)
{
    public string Text => $"{Title} · {Count}";

    public string CountText => $"· {Count}";
}

/// <summary>One core in the list</summary>
public sealed partial class CoreRowViewModel : ViewModelBase
{
    public CoreRowViewModel(string id, bool isInstalled, string title, string author, PlatformInfo? platform, string? version, string? rightText,
        IEnumerable<CoreTagViewModel> tags, DateOnly? releaseDate)
    {
        Id = id;
        IsInstalled = isInstalled;
        Title = title;
        Author = author;
        Platform = platform;
        Version = version;
        RightText = rightText;
        ReleaseDate = releaseDate;
        foreach (var tag in tags)
        {
            Tags.Add(tag);
        }
    }

    public string Id { get; }

    public bool IsInstalled { get; }

    public string Title { get; }

    public string Author { get; }

    public PlatformInfo? Platform { get; }

    public string? Category => Platform?.Category;

    public string? Version { get; }

    public DateOnly? ReleaseDate { get; }

    public string Subtitle => string.Join(" · ", new[] { Author, Category, Version is null ? null : $"v{Version.TrimStart('v')}" }.Where(s => !string.IsNullOrWhiteSpace(s)));

    public ObservableCollection<CoreTagViewModel> Tags { get; } = [];

    public CoreAiViewModel Ai { get; init; } = CoreAiViewModel.Unknown;

    [ObservableProperty]
    public partial string? RightText { get; set; }

    public Func<Task<Bitmap?>>? LoadImage { get; init; }

    public Bitmap? Image
    {
        get
        {
            if (field is null && !_imageRequested && LoadImage is not null)
            {
                _imageRequested = true;
                _ = ShowImageAsync(LoadImage);
            }

            return field;
        }
        private set => SetProperty(ref field, value);
    }

    private bool _imageRequested;

    private async Task ShowImageAsync(Func<Task<Bitmap?>> load) => Image = await load();

    public bool HasUpdate => Tags.Any(t => t.IsCaution && t.Text.StartsWith("Update", StringComparison.Ordinal));

    public string Initials => new(Title.Where(char.IsLetterOrDigit).Take(3).ToArray());

    public bool Matches(string search) =>
        Title.Contains(search, StringComparison.CurrentCultureIgnoreCase)
        || Id.Contains(search, StringComparison.OrdinalIgnoreCase)
        || Author.Contains(search, StringComparison.CurrentCultureIgnoreCase)
        || (Platform?.Manufacturer?.Contains(search, StringComparison.CurrentCultureIgnoreCase) ?? false);
}

public sealed record CoreFactViewModel(string Label, string Value);

/// <summary>A feature in About</summary>
/// <param name="IsSupported"><see langword="null"/> when unknown</param>
public sealed record CoreFeatureViewModel(string Label, bool? IsSupported)
{
    public bool IsOff => IsSupported != true;

    public string Mark => IsSupported switch { true => "✓", false => "✕", null => "?" };

    public string AccessibleName => $"{Label}: {IsSupported switch { true => "supported", false => "not supported", null => "unknown" }}";
}

/// <summary>A row for Required files</summary>
public sealed record RequiredFileViewModel(RequiredFile File)
{
    public string FileName => File.FileName;

    public string Folder => File.Folder + "/";

    public bool IsPresent => File.IsPresent;

    public bool IsMissing => !File.IsPresent;

    public string Status => File.IsPresent ? "Ready" : File.Required ? "Missing" : "Missing (optional)";

    public string ToolTip => File.AlternateFileNames.Count == 0 ? File.RelativePath : $"{File.RelativePath}\nAlso accepted: {string.Join(", ", File.AlternateFileNames)}";
}

/// <summary>A button label for the input mapping</summary>
public sealed record InputViewModel(InputMapping Mapping)
{
    public string Button => Mapping.Button switch
    {
        PocketButton.L => "L",
        PocketButton.R => "R",
        PocketButton.Start => "Start",
        PocketButton.Select => "Select",
        var b => b.ToString(),
    };

    public string Action => Mapping.Name;
}

/// <summary>A display mode check box</summary>
public sealed partial class DisplayModeViewModel(DisplayMode mode, bool isEnabled, Func<DisplayModeViewModel, Task> changed) : ViewModelBase
{
    private bool _silent;

    public DisplayMode Mode { get; } = mode;

    public string Name => Mode.Name;

    public string Group => Mode.Group;

    public string ToolTip => $"{Mode.Name} ({Mode.HexId})";

    [ObservableProperty]
    public partial bool IsEnabled { get; set; } = isEnabled;

    [ObservableProperty]
    public partial bool CanChange { get; set; } = true;

    public void Set(bool value)
    {
        _silent = true;
        IsEnabled = value;
        _silent = false;
    }

    partial void OnIsEnabledChanged(bool value)
    {
        if (!_silent)
        {
            _ = changed(this);
        }
    }
}

/// <summary>A link in the Related section</summary>
public sealed record CoreLinkViewModel(string Text, Uri Url, ICommand Open);

/// <summary>A release in the release history</summary>
public sealed partial class CoreReleaseViewModel : ViewModelBase
{
    public CoreReleaseViewModel(CoreRelease release, bool isLatest, bool isInstalled, bool hasInstalledCore, string? notes, ICommand install)
    {
        Release = release;
        IsLatest = isLatest;
        IsInstalled = isInstalled;
        InstallCommand = install;
        DateText = release.Metadata.ReleaseDate?.ToString("d", CultureInfo.CurrentCulture) ?? "Unknown date";
        ActionText = hasInstalledCore ? (isLatest ? "Update" : "Install") : "Install";
        foreach (var block in Pockit.Core.Text.MarkdownBlocks.Parse(notes))
        {
            Notes.Add(new ReleaseNoteViewModel(block));
        }
    }

    public CoreRelease Release { get; }

    public string Title => $"v{Release.Version.TrimStart('v')}";

    public string DateText { get; }

    public bool IsLatest { get; }

    public bool IsInstalled { get; }

    public bool CanInstall => !IsInstalled;

    public string ActionText { get; }

    public ICommand InstallCommand { get; }

    public ObservableCollection<ReleaseNoteViewModel> Notes { get; } = [];

    public bool HasNotes => Notes.Count > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NotesButtonText))]
    public partial bool IsNotesOpen { get; set; }

    public string NotesButtonText => IsNotesOpen ? "Hide release notes" : "Release notes";

    [RelayCommand]
    private void ToggleNotes() => IsNotesOpen = !IsNotesOpen;
}

/// <summary>An operation progress</summary>
public sealed partial class CoreOperationViewModel : ViewModelBase
{
    [ObservableProperty]
    public partial bool IsActive { get; private set; }

    [ObservableProperty]
    public partial string? Title { get; private set; }

    [ObservableProperty]
    public partial string? Status { get; set; }

    [ObservableProperty]
    public partial double Progress { get; set; }

    [ObservableProperty]
    public partial bool IsIndeterminate { get; set; } = true;

    [ObservableProperty]
    public partial bool IsSlow { get; private set; }

    public string SlowMessage => "The card is writing slowly. A worn or low-quality USB cable is a common cause, so try another cable or USB port.";

    public void Start(string title, string status)
    {
        Title = title;
        Status = status;
        Progress = 0;
        IsIndeterminate = true;
        IsSlow = false;
        IsActive = true;
    }

    public void Report(ReleaseInstallProgress progress)
    {
        if (progress.Download is { } download)
        {
            IsIndeterminate = download.TotalBytes is not > 0;
            Progress = download.TotalBytes is > 0 and var total ? 100.0 * download.BytesReceived / total : 0;
            Status = download.TotalBytes is > 0 and var size
                ? $"Downloading · {MainViewModel.FormatBytes(download.BytesReceived)} of {MainViewModel.FormatBytes(size)}"
                : $"Downloading · {MainViewModel.FormatBytes(download.BytesReceived)}";
        }
        else if (progress.Install is { } install)
        {
            IsIndeterminate = false;
            Progress = install.BytesTotal > 0 ? 100.0 * install.BytesDone / install.BytesTotal
                : install.FilesTotal == 0 ? 100 : 100.0 * install.FilesDone / install.FilesTotal;
            Status = InstallStatus(install);
            IsSlow |= install.IsSlow;
        }
    }

    private static string InstallStatus(InstallProgress install)
    {
        var status = $"Copying files to the card · {install.FilesDone} of {install.FilesTotal}";
        if (install.BytesTotal <= 0)
        {
            return status;
        }

        status += $" · {MainViewModel.FormatBytes(install.BytesDone)} of {MainViewModel.FormatBytes(install.BytesTotal)}";
        if (install.BytesPerSecond is not { } speed || speed <= 0)
        {
            return status;
        }

        status += $" · {MainViewModel.FormatBytes((long)speed)}/s";
        var seconds = (install.BytesTotal - install.BytesDone) / speed;
        return seconds switch
        {
            < 10 => status,
            < 60 => status + $" · about {Math.Ceiling(seconds / 10) * 10:0} seconds left",
            < 90 => status + " · about 1 minute left",
            _ => status + $" · about {Math.Round(seconds / 60, MidpointRounding.AwayFromZero):0} minutes left",
        };
    }

    public void Wait(string status)
    {
        Status = status;
        IsIndeterminate = true;
    }

    public void Finish() => IsActive = false;
}
