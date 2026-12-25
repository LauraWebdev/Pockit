using System.Linq;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using FluentAvalonia.UI.Controls;
using Pockit.App.ViewModels;
using Pockit.App.Views;

namespace Pockit.App.Services;

public interface IScreenshotDialogs : IConfirmDialog
{
    /// <returns>The local path or <see langword="null"/> when the user cancels</returns>
    Task<string?> PickExportFolderAsync();

    Task<bool> EditColorsAsync(CameraColorsViewModel colors);
}

public sealed partial class ContentDialogs : IScreenshotDialogs
{
    public async Task<string?> PickExportFolderAsync()
    {
        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choose where to export the screenshots",
            AllowMultiple = false,
            SuggestedStartLocation = await topLevel.StorageProvider.TryGetWellKnownFolderAsync(WellKnownFolder.Pictures),
        });

        return folders.FirstOrDefault()?.TryGetLocalPath();
    }

    public async Task<bool> EditColorsAsync(CameraColorsViewModel colors) =>
        await ShowWideAsync("Custom colors", new CameraColorsView { DataContext = colors }, "Apply", null) == FAContentDialogResult.Primary;
}
