using CommunityToolkit.Mvvm.ComponentModel;
using Pockit.Core.Net;

namespace Pockit.App.ViewModels;

public sealed partial class DownloadViewModel : ViewModelBase
{
    [ObservableProperty]
    public partial double Percent { get; private set; }

    [ObservableProperty]
    public partial bool IsIndeterminate { get; private set; }

    [ObservableProperty]
    public partial string? SizeText { get; private set; }

    public void Reset()
    {
        Percent = 0;
        IsIndeterminate = false;
        SizeText = null;
    }

    public void Report(DownloadProgress progress)
    {
        Percent = PercentOf(progress);
        IsIndeterminate = progress.TotalBytes is not > 0;
        SizeText = Describe(progress);
    }

    internal static double PercentOf(DownloadProgress progress) => progress.TotalBytes is > 0 and var total ? 100.0 * progress.BytesReceived / total : 0;

    internal static string Describe(DownloadProgress progress)
    {
        var received = MainViewModel.FormatBytes(progress.BytesReceived);
        return progress.TotalBytes is > 0 and var total ? $"{received} of {MainViewModel.FormatBytes(total)}" : received;
    }
}
