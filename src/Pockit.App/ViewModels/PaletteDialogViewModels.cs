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
    Import,
    Rename,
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
    private readonly string? _currentPath;
    private bool _nameTouched;
    private bool _settingName;

    public PaletteFormViewModel() : this(PaletteFormKind.New, new PaletteLibrary(new PocketPaths(@"E:\")), ["Classic", "Colorful"], [new PaletteStartOption("Game Boy greens", GbPalette.Classic), new PaletteStartOption("Grays", GbPalette.Grays)])
    {
    }

    /// <param name="folders">The folders on the card</param>
    /// <param name="startOptions">For <see cref="PaletteFormKind.New"/></param>
    /// <param name="current">For <see cref="PaletteFormKind.Rename"/>: the palette to rename</param>
    public PaletteFormViewModel(PaletteFormKind kind, PaletteLibrary library, IReadOnlyList<string> folders, IReadOnlyList<PaletteStartOption>? startOptions = null, PaletteFile? current = null)
    {
        Kind = kind;
        _library = library;
        _currentPath = current?.RelativePath;
        StartOptions = startOptions ?? [];
        StartOption = StartOptions.FirstOrDefault();

        FolderOptions =
        [
            new PaletteFolderOption(PaletteFolderOption.NoFolderTitle, string.Empty),
            .. folders.Order(StringComparer.CurrentCultureIgnoreCase).Select(f => new PaletteFolderOption(f, f)),
            new PaletteFolderOption("New folder", null),
        ];
        SelectedFolder = FolderOptions.FirstOrDefault(f => current is not null && string.Equals(f.Value, current.Folder, StringComparison.OrdinalIgnoreCase)) ?? FolderOptions[0];
        if (current is not null)
        {
            _settingName = true;
            Name = current.Name;
            _settingName = false;
        }
    }

    public PaletteFormKind Kind { get; }

    public bool IsNew => Kind == PaletteFormKind.New;

    public bool IsImport => Kind == PaletteFormKind.Import;

    public bool IsRename => Kind == PaletteFormKind.Rename;

    public string Title => Kind switch
    {
        PaletteFormKind.New => "New palette",
        PaletteFormKind.Import => "Add from share code",
        _ => "Rename or move",
    };

    public string ApplyText => Kind switch
    {
        PaletteFormKind.New => "Create",
        PaletteFormKind.Import => "Add",
        _ => "Save",
    };

    // Share code
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CodeError), nameof(HasCodeError), nameof(CanApply), nameof(Preview), nameof(HasPreview))]
    public partial string? Code { get; set; }

    public SharedPalette? Shared => PaletteShareCode.TryParse(Code);

    public string? CodeError => !string.IsNullOrWhiteSpace(Code) && Shared is null ? "This isn't a palette share code. Check that you copied all of it." : null;

    public bool HasCodeError => CodeError is not null;

    // Start colors
    public IReadOnlyList<PaletteStartOption> StartOptions { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Preview), nameof(HasPreview))]
    public partial PaletteStartOption? StartOption { get; set; }

    public GbPalette? Palette => Kind switch
    {
        PaletteFormKind.New => StartOption?.Palette,
        PaletteFormKind.Import => Shared?.Palette,
        _ => null,
    };

    public Bitmap? Preview => Palette is { } palette ? PalettePictures.Render(palette) : null;

    public bool HasPreview => Palette is not null;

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

    public bool HasClash => RelativePath is { } path && !string.Equals(path, _currentPath, StringComparison.OrdinalIgnoreCase) && Exists(path);

    public string? ClashText => !HasClash ? null : IsImport ? "A palette with this name is already in that folder. Adding replaces it." : "A palette with this name is already in that folder. Choose another name.";

    public bool CanApply => RelativePath is not null && (IsImport || !HasClash) && Kind switch
    {
        PaletteFormKind.New => StartOption is not null,
        PaletteFormKind.Import => Shared is not null,
        _ => !string.Equals(RelativePath, _currentPath, StringComparison.Ordinal),
    };

    partial void OnCodeChanged(string? value)
    {
        // Uses the shared name until the user types one
        if (Shared?.Name is { } name && (!_nameTouched || string.IsNullOrWhiteSpace(Name)))
        {
            _settingName = true;
            Name = name;
            _settingName = false;
        }
    }

    partial void OnNameChanged(string? value)
    {
        if (!_settingName)
        {
            _nameTouched = true;
        }
    }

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
