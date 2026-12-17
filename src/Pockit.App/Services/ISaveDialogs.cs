using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;

namespace Pockit.App.Services;

public interface ISaveDialogs
{
    Task<string?> PickSaveFolderAsync(string title);

    Task<string?> PickSaveFileAsync(string title);
    
    Task<IReadOnlyList<string>> PickSaveStatesAsync();

    Task<bool> ConfirmAsync(string title, string message, string action);
}

public sealed partial class ContentDialogs : ISaveDialogs
{
    public async Task<string?> PickSaveFolderAsync(string title)
    {
        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            SuggestedStartLocation = await topLevel.StorageProvider.TryGetWellKnownFolderAsync(WellKnownFolder.Documents),
        });

        return folders.FirstOrDefault()?.TryGetLocalPath();
    }

    public async Task<string?> PickSaveFileAsync(string title)
    {
        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Saves") { Patterns = ["*.sav", "*.srm"] }, FilePickerFileTypes.All],
        });

        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    public async Task<IReadOnlyList<string>> PickSaveStatesAsync()
    {
        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import memories",
            AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType("Pocket memories") { Patterns = ["*.sta"] }],
        });

        return files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
    }
}
