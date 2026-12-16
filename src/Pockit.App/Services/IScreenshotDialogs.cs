using System.Linq;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;

namespace Pockit.App.Services;

public interface IScreenshotDialogs
{
    /// <returns>The local path or <see langword="null"/> when the user cancels</returns>
    Task<string?> PickExportFolderAsync();

    Task<bool> ConfirmAsync(string title, string message, string action);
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
}
