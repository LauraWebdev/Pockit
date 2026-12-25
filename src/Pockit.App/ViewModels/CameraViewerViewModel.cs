using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pockit.Core.Camera;

namespace Pockit.App.ViewModels;

public sealed partial class CameraViewerViewModel : PictureViewerViewModel<CameraPhotoViewModel>
{
    private const string ExportHeading = "Export this photo at";

    /// <param name="items">The photos in the order of the list</param>
    public CameraViewerViewModel(CameraViewModel owner, IEnumerable<CameraPhotoViewModel> items, CameraPhotoViewModel current)
        : base(items, current)
    {
        Owner = owner;
        Export = owner.Choices(_ => ExportHeading, [current]);
    }

    public CameraViewModel Owner { get; }

    [ObservableProperty]
    public partial CameraExportChoices Export { get; private set; }

    public string Subtitle => $"{Current.Game} · {Current.Position}";

    public string PixelSize => ScreenshotExportChoices.PixelText(CameraPhoto.Width, CameraPhoto.Height);

    public string SaveFolder => System.IO.Path.GetDirectoryName("Saves/" + Current.Roll.Save.RelativePath)!.Replace('\\', '/');

    public string FileSize => MainViewModel.FormatBytes(Current.Roll.Save.Size);

    public double FitWidth => CameraPhoto.Width * CameraLibrary.DisplayScale;

    public double FitHeight => CameraPhoto.Height * CameraLibrary.DisplayScale;

    public override double ImageWidth => CameraPhoto.Width * Zoom.Scale;

    public override double ImageHeight => CameraPhoto.Height * Zoom.Scale;

    [RelayCommand]
    private void Close() => Owner.CloseViewer();

    protected override void CurrentChanged()
    {
        Export = Owner.Choices(_ => ExportHeading, [Current]);
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(SaveFolder));
        OnPropertyChanged(nameof(FileSize));
    }

    protected override Task CopyCurrentAsync() => Owner.CopyAsync([Current]);
}
