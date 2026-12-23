using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pockit.Core.Firmware;
using Pockit.Core.Text;
using Pockit.Core.Storage;

namespace Pockit.App.ViewModels;

/// <summary>A firmware file in the root of the card</summary>
public sealed class FirmwareFileViewModel(FirmwareUpdate file, ICommand delete) : ViewModelBase
{
    public FirmwareUpdate File { get; } = file;

    public string FileName { get; } = Path.GetFileName(file.FilePath);

    public string Description { get; } = file.Version is { } version ? $"Firmware {version}" : "Unknown firmware version";

    public ICommand DeleteCommand { get; } = delete;
}

/// <summary>One heading, bullet or paragraph of release notes</summary>
public sealed class ReleaseNoteViewModel(MarkdownBlock block) : ViewModelBase
{
    private const double IndentPerLevel = 16;

    public string Text { get; } = block.Text;

    public bool IsHeading { get; } = block.Kind == MarkdownBlockKind.Heading;

    public bool IsBullet { get; } = block.Kind == MarkdownBlockKind.Bullet;

    public Thickness Margin { get; } = new(block.Level * IndentPerLevel, block.Kind == MarkdownBlockKind.Heading ? 8 : 0, 0, 0);

    public static void Show(ObservableCollection<ReleaseNoteViewModel> notes, string? markdown)
    {
        notes.Clear();
        foreach (var block in MarkdownBlocks.Parse(markdown))
        {
            notes.Add(new ReleaseNoteViewModel(block));
        }
    }
}

/// <summary>One row of the release history</summary>
public sealed partial class FirmwareReleaseViewModel : ViewModelBase
{
    private readonly Func<FirmwareReleaseViewModel, Task> _loadNotes;

    public FirmwareReleaseViewModel(FirmwareRelease release, bool isInstalled, ICommand download, Func<FirmwareReleaseViewModel, Task> loadNotes)
    {
        Release = release;
        IsInstalled = isInstalled;
        DownloadCommand = download;
        _loadNotes = loadNotes;
        DateText = release.PublishedAt.ToLocalTime().ToString("d", CultureInfo.CurrentCulture);
    }

    public FirmwareRelease Release { get; }

    public string Name => Release.Name;

    public string Title => $"Firmware {Release.Name}";

    public string DateText { get; }

    public bool IsInstalled { get; }

    public bool CanDownload => !IsInstalled;

    public ICommand DownloadCommand { get; }

    public ObservableCollection<ReleaseNoteViewModel> Notes { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NotesButtonText))]
    public partial bool IsNotesOpen { get; set; }

    /// <summary>"Loading release notes" or why they couldn't be loaded</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotesStatus))]
    public partial string? NotesStatus { get; set; }

    public bool HasNotesStatus => NotesStatus is not null;

    public string NotesButtonText => IsNotesOpen ? "Hide notes" : "Release notes";

    [RelayCommand]
    private async Task ToggleNotesAsync()
    {
        IsNotesOpen = !IsNotesOpen;
        if (IsNotesOpen && Notes.Count == 0)
        {
            await _loadNotes(this);
        }
    }
}
