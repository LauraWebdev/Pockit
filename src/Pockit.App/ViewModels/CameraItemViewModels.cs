using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pockit.App.Services;
using Pockit.Core.Camera;
using Pockit.Core.Palettes;
using Pockit.Core.Screenshots;

namespace Pockit.App.ViewModels;

public enum CameraPaletteKind
{
    BuiltIn,
    Card,
    Custom,
}

public sealed record CameraPalette(string Name, PaletteShades Shades, CameraPaletteKind Kind = CameraPaletteKind.BuiltIn)
{
    public static CameraPalette BlackAndWhite { get; } = new("Black & white", new(RgbColor.White, new(192, 192, 192), new(96, 96, 96), RgbColor.Black));

    public static IReadOnlyList<CameraPalette> BuiltIn { get; } =
    [
        BlackAndWhite,
        new("Game Boy", new(new(155, 188, 15), new(139, 172, 15), new(48, 98, 48), new(15, 56, 15))),
        new("Game Boy Player", new(RgbColor.White, new(255, 192, 0), new(160, 96, 0), RgbColor.Black)),
    ];

    public static CameraPalette Custom(PaletteShades shades) => new("Custom colors", shades, CameraPaletteKind.Custom);

    public override string ToString() => Name;
}

public sealed partial class CameraPhotoViewModel(CameraViewModel owner, CameraRoll roll, CameraPhoto photo, string platform) : ViewModelBase, ISelectable
{
    private Bitmap? _picture;

    public CameraViewModel Owner { get; } = owner;

    public CameraRoll Roll { get; } = roll;

    public CameraPhoto Photo { get; } = photo;

    public string Title => Photo.Kind == CameraPhotoKind.GameFace ? "Game face" : string.Create(CultureInfo.CurrentCulture, $"Photo {Photo.Number}");

    public string State => Photo.Kind switch
    {
        CameraPhotoKind.Deleted => "Deleted",
        CameraPhotoKind.GameFace => "Minigame Faces",
        _ => "In the album",
    };

    public string Game => Roll.Game;

    public string Platform { get; } = platform;

    public string Position => string.Create(CultureInfo.CurrentCulture, $"{Photo.Number} of {Roll.Photos.Count}");

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public Bitmap Picture => _picture ??= CameraPictures.Render(Photo, Owner.SelectedPalette.Shades);

    internal void Repaint()
    {
        _picture = null;
        OnPropertyChanged(nameof(Picture));
    }

    partial void OnIsSelectedChanged(bool value) => Owner.OnSelectionChanged();
}

public sealed class CameraGroupViewModel(CameraRoll roll, CameraPhotoKind kind, IReadOnlyList<CameraPhotoViewModel> items) : SelectionGroupViewModel<CameraPhotoViewModel>(items)
{
    public string Title => kind switch
    {
        CameraPhotoKind.Deleted => $"{roll.Game} · Deleted",
        CameraPhotoKind.GameFace => $"{roll.Game} · Game face",
        _ => roll.Game,
    };
}

public sealed class CameraExportChoices : ViewModelBase, IExportChoices
{
    public CameraExportChoices(string heading, IReadOnlyList<CameraPhotoViewModel> photos, Func<IReadOnlyList<CameraPhotoViewModel>, ScreenshotExportSize, Task> export)
    {
        Heading = heading;
        Photos = photos;
        ExportCommand = new AsyncRelayCommand<ScreenshotExportSize>(size => export(Photos, size), _ => Photos.Count > 0);
    }

    public string Heading { get; }

    public IReadOnlyList<CameraPhotoViewModel> Photos { get; }

    public bool HasPhotos => Photos.Count > 0;

    public IAsyncRelayCommand<ScreenshotExportSize> ExportCommand { get; }

    public string Pixels(ScreenshotExportSize size)
    {
        var (width, height) = CameraLibrary.ExportSize(size);
        return ScreenshotExportChoices.PixelText(width, height);
    }
}

public sealed partial class CameraColorsViewModel(PaletteShades shades, CameraPhoto? sample) : ViewModelBase
{
    public CameraColorsViewModel() : this(CameraPalette.BlackAndWhite.Shades, null)
    {
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Preview))]
    public partial Color Lightest { get; set; } = shades.Lightest.ToColor();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Preview))]
    public partial Color Light { get; set; } = shades.Light.ToColor();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Preview))]
    public partial Color Dark { get; set; } = shades.Dark.ToColor();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Preview))]
    public partial Color Darkest { get; set; } = shades.Darkest.ToColor();

    public PaletteShades Shades => new(Lightest.ToRgb(), Light.ToRgb(), Dark.ToRgb(), Darkest.ToRgb());

    public bool HasPreview => sample is not null;

    public Bitmap? Preview => sample is null ? null : CameraPictures.Render(sample, Shades);
}
