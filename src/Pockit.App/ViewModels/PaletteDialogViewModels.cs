using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Pockit.App.Services;
using Pockit.Core.Palettes;
using Pockit.Core.Storage;

namespace Pockit.App.ViewModels;

public enum PaletteFormKind
{
    New,
}

/// <summary>A folder in the folder box</summary>
/// <param name="Value">The folder below the palettes folder, empty for none, <see langword="null"/> for a new folder</param>
public sealed record PaletteFolderOption(string Title, string? Value)
{
    public const string NoFolderTitle = "Not in a folder";

    public bool IsNew => Value is null;
}

/// <summary>Colors to start a new palette with</summary>
public sealed record PaletteStartOption(string Title, GbPalette Palette)
{
    private Bitmap? _picture;

    public Bitmap Picture => _picture ??= PalettePictures.Render(Palette);
}

public sealed partial class PaletteFormViewModel : ViewModelBase, IPackChoice
{
    private readonly PaletteLibrary _library;

    public PaletteFormViewModel() : this(PaletteFormKind.New, new PaletteLibrary(new PocketPaths(@"E:\")), ["Classic", "Colorful"], [new PaletteStartOption("Game Boy greens", GbPalette.Classic), new PaletteStartOption("Grays", GbPalette.Grays)])
    {
    }

    /// <param name="folders">The folders on the card</param>
    /// <param name="startOptions">For <see cref="PaletteFormKind.New"/></param>
    public PaletteFormViewModel(PaletteFormKind kind, PaletteLibrary library, IReadOnlyList<string> folders, IReadOnlyList<PaletteStartOption>? startOptions = null)
    {
        Kind = kind;
        _library = library;
        StartOptions = startOptions ?? [];
        StartOption = StartOptions.FirstOrDefault();

        FolderOptions =
        [
            new PaletteFolderOption(PaletteFolderOption.NoFolderTitle, string.Empty),
            .. folders.Order(StringComparer.CurrentCultureIgnoreCase).Select(f => new PaletteFolderOption(f, f)),
            new PaletteFolderOption("New folder", null),
        ];
        SelectedFolder = FolderOptions[0];
    }

    public PaletteFormKind Kind { get; }

    public bool IsNew => Kind == PaletteFormKind.New;

    public string Title => "New palette";

    public string ApplyText => "Create";

    // Start colors
    public IReadOnlyList<PaletteStartOption> StartOptions { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Preview))]
    public partial PaletteStartOption? StartOption { get; set; }

    public GbPalette? Palette => StartOption?.Palette;

    public Bitmap? Preview => Palette is { } palette ? PalettePictures.Render(palette) : null;

    // Name and folder
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NameError), nameof(HasNameError), nameof(RelativePath), nameof(PathText), nameof(ClashText), nameof(HasClash), nameof(CanApply))]
    public partial string? Name { get; set; }

    public IReadOnlyList<PaletteFolderOption> FolderOptions { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNewFolder), nameof(Folder), nameof(RelativePath), nameof(PathText), nameof(ClashText), nameof(HasClash), nameof(CanApply), nameof(FolderError), nameof(HasFolderError))]
    public partial PaletteFolderOption SelectedFolder { get; set; }

    public bool IsNewFolder => SelectedFolder.IsNew;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Folder), nameof(RelativePath), nameof(PathText), nameof(ClashText), nameof(HasClash), nameof(CanApply), nameof(FolderError), nameof(HasFolderError))]
    public partial string? NewFolder { get; set; }

    public string? Folder => SelectedFolder.IsNew ? NewFolder?.Trim() : SelectedFolder.Value;

    public string? NameError => !string.IsNullOrWhiteSpace(Name) && !PaletteLibrary.IsValidName(Name) ? $"Use a name without {PaletteLibrary.InvalidNameCharacters}." : null;

    public bool HasNameError => NameError is not null;

    public string? FolderError => IsNewFolder && !string.IsNullOrWhiteSpace(NewFolder) && !PaletteLibrary.IsValidFolder(NewFolder) ? $"Use a folder name without {PaletteLibrary.InvalidNameCharacters.Replace("/ ", string.Empty)} and not ending in a dot. Use / for a folder in a folder." : null;

    public bool HasFolderError => FolderError is not null;

    public string? RelativePath => PaletteLibrary.IsValidName(Name) && PaletteLibrary.IsValidFolder(Folder) && !(IsNewFolder && string.IsNullOrWhiteSpace(NewFolder)) ? PaletteLibrary.PathOf(Folder, Name!) : null;

    public string? PathText => RelativePath is { } path ? $"Saved as {_library.RelativeFolderPath}/{path}" : null;

    public bool HasClash => RelativePath is { } path && Exists(path);

    public string? ClashText => !HasClash ? null : "A palette with this name is already in that folder. Choose another name.";

    public bool CanApply => RelativePath is not null && !HasClash && StartOption is not null;

    private bool Exists(string path)
    {
        try
        {
            return _library.Exists(path);
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
