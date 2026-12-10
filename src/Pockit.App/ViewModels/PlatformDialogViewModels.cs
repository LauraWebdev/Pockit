using System;
using Avalonia;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Pockit.App.Services;
using Pockit.Core.Images;

namespace Pockit.App.ViewModels;

/// <summary>Places a picture in the frame</summary>
public sealed partial class ImageCropViewModel : ViewModelBase
{
    public const double FrameWidth = PocketImage.PlatformWidth;
    public const double FrameHeight = PocketImage.PlatformHeight;
    public const double MaxZoom = 4;

    private bool _clamping;

    /// <param name="source">The greyscale picture</param>
    public ImageCropViewModel(string platformName, Bitmap source)
    {
        PlatformName = platformName;
        Source = source;
        MinScale = Math.Max(FrameWidth / source.PixelSize.Width, FrameHeight / source.PixelSize.Height);
        OffsetX = (FrameWidth - source.PixelSize.Width * MinScale) / 2;
        OffsetY = (FrameHeight - source.PixelSize.Height * MinScale) / 2;
    }

    public string PlatformName { get; }

    public string Title => $"Import image for {PlatformName}";

    public Bitmap Source { get; }

    /// <summary>The scale that covers the frame</summary>
    public double MinScale { get; }

    public double Scale => MinScale * Zoom;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Scale), nameof(ZoomText), nameof(ImageWidth), nameof(ImageHeight))]
    public partial double Zoom { get; set; } = 1;

    public double ImageWidth => Source.PixelSize.Width * Scale;

    public double ImageHeight => Source.PixelSize.Height * Scale;

    public string ZoomText => $"{Zoom * 100:0}%";

    /// <summary>The left of the picture in px, 0 or less</summary>
    [ObservableProperty]
    public partial double OffsetX { get; set; }

    /// <summary>The top of the picture in px, 0 or less</summary>
    [ObservableProperty]
    public partial double OffsetY { get; set; }

    public void Move(double x, double y)
    {
        OffsetX += x;
        OffsetY += y;
    }

    public PocketImage Result() => PlatformPictures.Crop(Source, Scale, new Point(OffsetX, OffsetY));

    partial void OnZoomChanged(double oldValue, double newValue)
    {
        var oldScale = MinScale * oldValue;
        var centerX = (FrameWidth / 2 - OffsetX) / oldScale;
        var centerY = (FrameHeight / 2 - OffsetY) / oldScale;
        OffsetX = FrameWidth / 2 - centerX * Scale;
        OffsetY = FrameHeight / 2 - centerY * Scale;
        Clamp();
    }

    partial void OnOffsetXChanged(double value) => Clamp();

    partial void OnOffsetYChanged(double value) => Clamp();

    /// <summary>Clamps the frame</summary>
    private void Clamp()
    {
        if (_clamping)
        {
            return;
        }

        _clamping = true;
        OffsetX = Math.Clamp(OffsetX, Math.Min(0, FrameWidth - Source.PixelSize.Width * Scale), 0);
        OffsetY = Math.Clamp(OffsetY, Math.Min(0, FrameHeight - Source.PixelSize.Height * Scale), 0);
        _clamping = false;
    }
}
