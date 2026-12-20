using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pockit.App.Services;
using Pockit.Core.Screenshots;

namespace Pockit.App.ViewModels;

public sealed partial class ScreenshotItemViewModel(Screenshot screenshot) : ViewModelBase
{
    public const string UnknownGame = "Unknown game";

    private Task<Bitmap?>? _load;
    private Bitmap? _picture;
    private bool _canRead = screenshot.IsPicture;

    public Screenshot Screenshot { get; } = screenshot;

    public ScreenshotsViewModel? Owner { get; init; }

    public string Game => Screenshot.Metadata.GameName is { Length: > 0 } game ? game : UnknownGame;

    public string Platform => PlatformLabel.Of(Screenshot.Metadata.Platform);

    public bool HasPlatform => Platform != PlatformLabel.Unknown;

    /// <summary>The id of the core, empty when unknown</summary>
    public string Core => Screenshot.Metadata.CoreId ?? string.Empty;

    public bool IsBroken => !_canRead;

    public double Aspect => Screenshot is { DisplayWidth: > 0, DisplayHeight: > 0 } ? (double)Screenshot.DisplayWidth / Screenshot.DisplayHeight : 10.0 / 9;

    public double StripWidth => Math.Round(Aspect * 60);

    [ObservableProperty]
    public partial string Caption { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public Bitmap? Picture
    {
        get
        {
            _ = LoadPictureAsync();
            return _picture;
        }
    }

    public string Tooltip => IsBroken ? $"{Screenshot.FileName} isn't a picture Pockit can read" : Game;

    public Task<Bitmap?> LoadPictureAsync() => _load ??= ReadPictureAsync();

    partial void OnIsSelectedChanged(bool value) => Owner?.OnSelectionChanged();

    private async Task<Bitmap?> ReadPictureAsync()
    {
        if (!_canRead)
        {
            return null;
        }

        try
        {
            _picture = await Task.Run(() => ScreenshotPictures.Open(Screenshot.Path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _canRead = false;
            OnPropertyChanged(nameof(IsBroken));
            OnPropertyChanged(nameof(Tooltip));
        }

        OnPropertyChanged(nameof(Picture));
        return _picture;
    }
}

public sealed partial class ScreenshotGroupViewModel(string title, IReadOnlyList<ScreenshotItemViewModel> items) : ViewModelBase
{
    public string Title { get; } = title;

    public IReadOnlyList<ScreenshotItemViewModel> Items { get; } = items;

    public string CountText => ScreenshotsViewModel.CountText(Items.Count);

    /// <summary><see langword="null"/> when some are selected</summary>
    public bool? IsChecked
    {
        get => Items.All(i => i.IsSelected) ? true : Items.Any(i => i.IsSelected) ? null : false;
        set
        {
            // Partly selected groups get selected in full
            var select = Items.Any(i => !i.IsSelected);
            foreach (var item in Items)
            {
                item.IsSelected = select;
            }

            OnPropertyChanged();
        }
    }

    public void Refresh() => OnPropertyChanged(nameof(IsChecked));
}

public sealed record ScreenshotTileViewModel(ScreenshotItemViewModel Item, double Width, double Height);

public sealed record ScreenshotRowViewModel(IReadOnlyList<ScreenshotTileViewModel> Tiles);

public static class ScreenshotRows
{
    public const double RowHeight = 150;

    public const double Spacing = 12;

    public static List<ScreenshotRowViewModel> Build(IReadOnlyList<ScreenshotItemViewModel> items, double width)
    {
        var rows = new List<ScreenshotRowViewModel>();
        var row = new List<ScreenshotItemViewModel>();
        var aspects = 0.0;
        foreach (var item in items)
        {
            row.Add(item);
            aspects += item.Aspect;
            if (aspects * RowHeight + Spacing * (row.Count - 1) >= width)
            {
                rows.Add(Row(row, (width - Spacing * (row.Count - 1)) / aspects));
                row.Clear();
                aspects = 0;
            }
        }

        if (row.Count > 0)
        {
            rows.Add(Row(row, RowHeight));
        }

        return rows;
    }

    private static ScreenshotRowViewModel Row(List<ScreenshotItemViewModel> items, double height) =>
        new(items.Select(i => new ScreenshotTileViewModel(i, Math.Floor(i.Aspect * height), Math.Floor(height))).ToList());
}

public sealed partial class ScreenshotExportChoices : ViewModelBase
{
    public const string Varies = "Varies";

    public ScreenshotExportChoices(string heading, IReadOnlyList<Screenshot> screenshots, Func<IReadOnlyList<Screenshot>, ScreenshotExportSize, Task> export)
    {
        Heading = heading;
        Screenshots = screenshots;
        ExportCommand = new AsyncRelayCommand<ScreenshotExportSize>(size => export(Screenshots, size), _ => Screenshots.Count > 0);
    }

    public string Heading { get; }

    public IReadOnlyList<Screenshot> Screenshots { get; }

    public bool HasScreenshots => Screenshots.Count > 0;

    public IAsyncRelayCommand<ScreenshotExportSize> ExportCommand { get; }

    public string Original => Pixels(ScreenshotExportSize.Original);

    public string PocketDisplay => Pixels(ScreenshotExportSize.PocketDisplay);

    public string Double => Pixels(ScreenshotExportSize.Double);

    public string Triple => Pixels(ScreenshotExportSize.Triple);

    public string Quadruple => Pixels(ScreenshotExportSize.Quadruple);

    public string Pixels(ScreenshotExportSize size)
    {
        var sizes = Screenshots
            .Select(s => ScreenshotLibrary.ExportSize(s, size))
            .Distinct()
            .Take(2)
            .ToList();
        return sizes.Count == 1 ? PixelText(sizes[0].Width, sizes[0].Height) : Varies;
    }

    public static string PixelText(int width, int height) => string.Create(CultureInfo.CurrentCulture, $"{width}x{height} px");
}
