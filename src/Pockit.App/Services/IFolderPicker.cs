using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace Pockit.App.Services;

/// <summary>Lets the user choose a folder</summary>
public interface IFolderPicker
{
    /// <returns>The local path, or <see langword="null"/> when the user cancels</returns>
    Task<string?> PickFolderAsync(string title);
}

public sealed class StorageFolderPicker(TopLevel topLevel) : IFolderPicker
{
    public async Task<string?> PickFolderAsync(string title)
    {
        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
        });

        return folders.FirstOrDefault()?.TryGetLocalPath();
    }
}
