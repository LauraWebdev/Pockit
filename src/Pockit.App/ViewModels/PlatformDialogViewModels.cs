using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Pockit.App.Services;
using Pockit.Core.Api;
using Pockit.Core.Images;
using Pockit.Core.Platforms;

namespace Pockit.App.ViewModels;

/// <summary>A dialog whose primary button depends on the choice</summary>
public interface IPackChoice : INotifyPropertyChanged
{
    bool CanApply { get; }

    string ApplyText { get; }
}

/// <summary>An image in the From Image Pack dialog</summary>
/// <param name="Pocket">The image to write, <see langword="null"/> for the current one</param>
public sealed record PackImageOptionViewModel(string Title, string By, Bitmap? Image, PocketImage? Pocket, bool IsCurrent);

/// <summary>Picks a platform image from the image packs</summary>
public sealed partial class PackImagePickerViewModel : ViewModelBase, IPackChoice
{
    public PackImagePickerViewModel() : this("Super Nintendo", null)
    {
    }

    /// <param name="current">The image on the card</param>
    public PackImagePickerViewModel(string platformName, Bitmap? current)
    {
        PlatformName = platformName;
        Options.Add(new PackImageOptionViewModel("Current image", "On your SD card", current, null, true));
        Selected = Options[0];
    }

    public string PlatformName { get; }

    public string Title => $"{PlatformName} image";

    public ObservableCollection<PackImageOptionViewModel> Options { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Preview), nameof(CanApply))]
    public partial PackImageOptionViewModel? Selected { get; set; }

    public Bitmap? Preview => Selected?.Image;

    public bool CanApply => Selected is { IsCurrent: false, Pocket: not null };

    public string ApplyText => "Save image";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    public partial string? Status { get; private set; }

    public bool HasStatus => Status is not null;

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    public async Task LoadAsync(PlatformPackClient client, Task<PlatformPackList> packs, string platformId)
    {
        IsLoading = true;
        Status = null;
        var failed = new List<string>();
        try
        {
            var list = await packs;
            failed.AddRange(list.FailedSources);
            foreach (var pack in list.Packs.Where(p => p.HasImage(platformId)))
            {
                try
                {
                    if (await Task.Run(() => client.GetImageAsync(pack, platformId)) is { } image)
                    {
                        Options.Add(new PackImageOptionViewModel(PackTitle(pack), PackBy(pack), CoreImages.ToBitmap(image), image, false));
                    }
                }
                catch (ApiException)
                {
                    if (!failed.Contains(pack.Source))
                    {
                        failed.Add(pack.Source);
                    }
                }
            }
        }
        finally
        {
            IsLoading = false;
        }

        Status = failed.Count > 0 ? $"Couldn't reach {string.Join(", ", failed)}. Check your internet connection and try again."
            : Options.Count == 1 ? $"None of your image packs has an image for {PlatformName}."
            : null;
    }

    internal static string PackTitle(PlatformPack pack) => pack.Repository.Replace('-', ' ').Replace('_', ' ');

    internal static string PackBy(PlatformPack pack) => $"{pack.Owner} · {pack.VariantName}";
}

/// <summary>A name, category, manufacturer or year in the From Data Pack dialog</summary>
public sealed record PlatformFieldChangeViewModel(string Label, string Yours, string Theirs, bool IsChanged)
{
    public bool IsSame => !IsChanged;
}

/// <summary>A data pack in the From Data Pack dialog</summary>
public sealed record PackDataOptionViewModel(string Title, string By, PlatformInfo Data, int ChangeCount)
{
    public bool IsAvailable => ChangeCount > 0;

    public string Summary => ChangeCount switch
    {
        0 => "Same as yours",
        1 => "1 change",
        var count => $"{count} changes",
    };
}

/// <summary>Picks platform details from the data packs</summary>
public sealed partial class PackDataPickerViewModel : ViewModelBase, IPackChoice
{
    public PackDataPickerViewModel() : this(new PlatformInfo("snes", "Super Nintendo", "Console", "Nintendo", 1990))
    {
    }

    public PackDataPickerViewModel(PlatformInfo current)
    {
        Current = current;
        ShowFields();
    }

    public PlatformInfo Current { get; }

    public string Title => $"{Current.DisplayName} details";

    public ObservableCollection<PackDataOptionViewModel> Options { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanApply), nameof(ApplyText))]
    public partial PackDataOptionViewModel? Selected { get; set; }

    public ObservableCollection<PlatformFieldChangeViewModel> Fields { get; } = [];

    public bool CanApply => Selected?.ChangeCount > 0;

    public string ApplyText => Selected?.ChangeCount switch
    {
        1 => "Fill in 1 field",
        > 1 and var count => $"Fill in {count} fields",
        _ => "Fill in",
    };

    /// <summary>The current platform with the details of the chosen pack</summary>
    public PlatformInfo? Result => Selected is { } selected
        ? Current with { Name = selected.Data.Name, Category = selected.Data.Category, Manufacturer = selected.Data.Manufacturer, Year = selected.Data.Year }
        : null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    public partial string? Status { get; private set; }

    public bool HasStatus => Status is not null;

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    public async Task LoadAsync(PlatformPackClient client, Task<PlatformPackList> packs)
    {
        IsLoading = true;
        Status = null;
        var failed = new List<string>();
        try
        {
            var list = await packs;
            failed.AddRange(list.FailedSources);
            foreach (var pack in list.Packs.Where(p => p.HasData(Current.Id)))
            {
                try
                {
                    if (await Task.Run(() => client.GetDataAsync(pack, Current.Id)) is { } data)
                    {
                        Options.Add(new PackDataOptionViewModel(PackImagePickerViewModel.PackTitle(pack), PackImagePickerViewModel.PackBy(pack), data, Changes(data).Count(c => c.IsChanged)));
                    }
                }
                catch (ApiException)
                {
                    if (!failed.Contains(pack.Source))
                    {
                        failed.Add(pack.Source);
                    }
                }
            }
        }
        finally
        {
            IsLoading = false;
        }

        Selected = Options.FirstOrDefault(o => o.IsAvailable);
        Status = failed.Count > 0 ? $"Couldn't reach {string.Join(", ", failed)}. Check your internet connection and try again."
            : Options.Count == 0 ? $"None of your data packs has details for {Current.DisplayName}."
            : Selected is null ? $"Your details for {Current.DisplayName} match every data pack."
            : null;
    }

    partial void OnSelectedChanged(PackDataOptionViewModel? value) => ShowFields();

    private void ShowFields()
    {
        Fields.Clear();
        foreach (var field in Changes(Selected?.Data))
        {
            Fields.Add(field);
        }
    }

    private IEnumerable<PlatformFieldChangeViewModel> Changes(PlatformInfo? theirs)
    {
        yield return Change("Name", Current.Name, theirs?.Name);
        yield return Change("Category", Current.Category, theirs?.Category);
        yield return Change("Manufacturer", Current.Manufacturer, theirs?.Manufacturer);
        yield return Change("Year", Current.Year?.ToString(CultureInfo.CurrentCulture), theirs?.Year?.ToString(CultureInfo.CurrentCulture));

        PlatformFieldChangeViewModel Change(string label, string? yours, string? other) => new(label, Text(yours),
            theirs is null ? "" : Text(other), theirs is not null && !string.Equals(yours?.Trim() ?? "", other?.Trim() ?? "", StringComparison.Ordinal));
    }

    private static string Text(string? value) => string.IsNullOrWhiteSpace(value) ? "—" : value.Trim();
}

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
