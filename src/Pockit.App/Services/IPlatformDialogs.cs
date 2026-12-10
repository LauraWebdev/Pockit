using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using FluentAvalonia.UI.Controls;
using Pockit.App.ViewModels;
using Pockit.App.Views;

namespace Pockit.App.Services;

public interface IPlatformDialogs
{
    /// <returns>The local path, or <see langword="null"/> when the user cancels</returns>
    Task<string?> PickPictureAsync();

    Task<bool> CropAsync(ImageCropViewModel crop);

    Task<bool> ConfirmAsync(string title, string message, string action);
}

public sealed partial class ContentDialogs
{
    private const double WideDialogWidth = 600;

    public async Task<string?> PickPictureAsync()
    {
        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import a platform image",
            AllowMultiple = false,
            FileTypeFilter = [FilePickerFileTypes.ImageAll],
        });

        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    public async Task<bool> CropAsync(ImageCropViewModel crop) =>
        await ShowWideAsync(crop.Title, new ImageCropView { DataContext = crop }, "Save") == FAContentDialogResult.Primary;

    private async Task<FAContentDialogResult> ShowWideAsync(string title, Control content, string primary)
    {
        var dialog = new FAContentDialog
        {
            Title = title,
            Content = content,
            PrimaryButtonText = primary,
            CloseButtonText = "Cancel",
            DefaultButton = FAContentDialogButton.Primary,
        };
        dialog.Resources["ContentDialogMaxWidth"] = WideDialogWidth;
        return await dialog.ShowAsync(topLevel);
    }
}
