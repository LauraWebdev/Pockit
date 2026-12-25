using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Pockit.App.ViewModels;

public sealed partial class ScreenshotViewerViewModel : PictureViewerViewModel<ScreenshotItemViewModel>
{
    private const string ExportHeading = "Export this screenshot at";

    public static IReadOnlyList<ScreenshotZoom> Zooms => ScreenshotZoom.Steps;

    /// <param name="items">The screenshots in the order of the list</param>
    public ScreenshotViewerViewModel(ScreenshotsViewModel owner, IEnumerable<ScreenshotItemViewModel> items, ScreenshotItemViewModel current)
        : base(items, current)
    {
        Owner = owner;
        Export = owner.Choices(_ => ExportHeading, [current]);
    }

    public ScreenshotsViewModel Owner { get; }

    [ObservableProperty]
    public partial ScreenshotExportChoices Export { get; private set; }

    public string Subtitle
    {
        get
        {
            var taken = Taken;
            return Current.HasPlatform ? $"{Current.Platform} · {taken}" : taken;
        }
    }

    public string Taken => Owner.Local(Current.Screenshot.TakenAt).ToString("f", CultureInfo.CurrentCulture);

    public string Core => Current.Screenshot.Metadata.CoreId ?? "Unknown";

    public string PixelSize => ScreenshotExportChoices.PixelText(Current.Screenshot.Width, Current.Screenshot.Height);

    public string FileSize => MainViewModel.FormatBytes(Current.Screenshot.Size);

    public double FitWidth => Current.Screenshot.DisplayWidth;

    public double FitHeight => Current.Screenshot.DisplayHeight;

    public override double ImageHeight => Current.Screenshot.Height * Math.Max(1, Zoom.Scale);

    public override double ImageWidth => Math.Round(ImageHeight * Current.Aspect);

    [RelayCommand]
    private void Close() => Owner.CloseViewer();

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

    protected override void CurrentChanged()
    {
        Export = Owner.Choices(_ => ExportHeading, [Current]);
        foreach (var property in (string[])[nameof(Subtitle), nameof(Taken), nameof(Core), nameof(PixelSize), nameof(FileSize), nameof(FitWidth), nameof(FitHeight)])
        {
            OnPropertyChanged(property);
        }
    }

    protected override Task CopyCurrentAsync() => Owner.CopyAsync([Current]);

    protected override Task DeleteCurrentAsync() => Owner.DeleteAsync([Current]);
}
