using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Pockit.App.ViewModels;

/// <param name="Scale">Zoom factor, 0 to fit the window</param>
public sealed record ScreenshotZoom(string Name, int Scale)
{
    public override string ToString() => Name;
}

public sealed partial class ScreenshotViewerViewModel : ViewModelBase
{
    private const string ExportHeading = "Export this screenshot at";

    private static readonly List<ScreenshotZoom> ZoomSteps =
    [
        new("Fit", 0),
        new("100%", 1),
        new("200%", 2),
        new("300%", 3),
        new("400%", 4),
    ];

    public static IReadOnlyList<ScreenshotZoom> Zooms => ZoomSteps;

    /// <param name="items">The screenshots in the order of the list</param>
    public ScreenshotViewerViewModel(ScreenshotsViewModel owner, IEnumerable<ScreenshotItemViewModel> items, ScreenshotItemViewModel current)
    {
        Owner = owner;
        Items = new ObservableCollection<ScreenshotItemViewModel>(items);
        Current = current;
        Export = owner.Choices(_ => ExportHeading, [current]);
    }

    public ScreenshotsViewModel Owner { get; }

    public ObservableCollection<ScreenshotItemViewModel> Items { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Selected), nameof(Subtitle), nameof(Taken), nameof(Core), nameof(PixelSize), nameof(FileSize), nameof(ImageWidth), nameof(ImageHeight),
        nameof(FitWidth), nameof(FitHeight))]
    public partial ScreenshotItemViewModel Current { get; set; }

    public ScreenshotItemViewModel? Selected
    {
        get => Current;
        set
        {
            if (value is not null)
            {
                Current = value;
            }
        }
    }

    [ObservableProperty]
    public partial ScreenshotExportChoices Export { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFit), nameof(IsZoomed), nameof(ImageWidth), nameof(ImageHeight))]
    [NotifyCanExecuteChangedFor(nameof(ZoomInCommand), nameof(ZoomOutCommand))]
    public partial ScreenshotZoom Zoom { get; set; } = ZoomSteps[0];

    public bool IsFit => Zoom.Scale == 0;

    public bool IsZoomed => !IsFit;

    [ObservableProperty]
    public partial bool IsDetailsOpen { get; set; } = true;

    public bool HasMany => Items.Count > 1;

    public string Subtitle
    {
        get
        {
            var taken = Taken;
            return Current.Platform.Length > 0 ? $"{Current.Platform} · {taken}" : taken;
        }
    }

    public string Taken => Owner.Local(Current.Screenshot.TakenAt).ToString("f", CultureInfo.CurrentCulture);

    public string Core => Current.Screenshot.Metadata.CoreId ?? "Unknown";

    public string PixelSize => ScreenshotExportChoices.PixelText(Current.Screenshot.Width, Current.Screenshot.Height);

    public string FileSize => MainViewModel.FormatBytes(Current.Screenshot.Size);

    public double FitWidth => Current.Screenshot.DisplayWidth;

    public double FitHeight => Current.Screenshot.DisplayHeight;

    public double ImageHeight => Current.Screenshot.Height * Math.Max(1, Zoom.Scale);

    public double ImageWidth => Math.Round(ImageHeight * Current.Aspect);

    [RelayCommand]
    private void Close() => Owner.CloseViewer();

    [RelayCommand]
    private void Previous() => Step(-1);

    [RelayCommand]
    private void Next() => Step(1);

    [RelayCommand(CanExecute = nameof(CanZoomIn))]
    private void ZoomIn() => Zoom = ZoomSteps[ZoomSteps.IndexOf(Zoom) + 1];

    [RelayCommand(CanExecute = nameof(CanZoomOut))]
    private void ZoomOut() => Zoom = ZoomSteps[ZoomSteps.IndexOf(Zoom) - 1];

    [RelayCommand]
    private void ToggleDetails() => IsDetailsOpen = !IsDetailsOpen;

    [RelayCommand]
    private Task CopyAsync() => Owner.CopyAsync([Current]);

    [RelayCommand]
    private Task DeleteAsync() => Owner.DeleteAsync([Current]);

    internal void Remove(IReadOnlyList<ScreenshotItemViewModel> deleted)
    {
        var index = Items.IndexOf(Current);
        foreach (var item in deleted)
        {
            Items.Remove(item);
        }

        if (Items.Count == 0)
        {
            Owner.CloseViewer();
            return;
        }

        if (deleted.Contains(Current))
        {
            Current = Items[Math.Min(index, Items.Count - 1)];
        }

        OnPropertyChanged(nameof(HasMany));
    }

    partial void OnCurrentChanged(ScreenshotItemViewModel value) => Export = Owner.Choices(_ => ExportHeading, [value]);

    private bool CanZoomIn() => ZoomSteps.IndexOf(Zoom) < Zooms.Count - 1;

    private bool CanZoomOut() => ZoomSteps.IndexOf(Zoom) > 0;

    // Wraps around at the start/end
    private void Step(int by)
    {
        if (Items.Count > 0)
        {
            Current = Items[((Items.IndexOf(Current) + by) % Items.Count + Items.Count) % Items.Count];
        }
    }
}
