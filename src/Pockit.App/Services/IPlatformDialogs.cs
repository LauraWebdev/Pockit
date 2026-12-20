using System.ComponentModel;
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

    Task<bool> ChooseImageAsync(PackImagePickerViewModel picker);

    Task<bool> ChooseDataAsync(PackDataPickerViewModel picker);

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
        await ShowWideAsync(crop.Title, new ImageCropView { DataContext = crop }, "Save", null) == FAContentDialogResult.Primary;

    public async Task<bool> ChooseImageAsync(PackImagePickerViewModel picker) =>
        await ShowWideAsync(picker.Title, new PackImagePickerView { DataContext = picker }, picker.ApplyText, picker) == FAContentDialogResult.Primary;

    public async Task<bool> ChooseDataAsync(PackDataPickerViewModel picker) =>
        await ShowWideAsync(picker.Title, new PackDataPickerView { DataContext = picker }, picker.ApplyText, picker) == FAContentDialogResult.Primary;

    /// <param name="choice">Turns the primary button on and off</param>
    private async Task<FAContentDialogResult> ShowWideAsync(string title, Control content, string primary, IPackChoice? choice)
    {
        var dialog = new FAContentDialog
        {
            Title = title,
            Content = content,
            PrimaryButtonText = choice?.ApplyText ?? primary,
            CloseButtonText = "Cancel",
            DefaultButton = FAContentDialogButton.Primary,
            IsPrimaryButtonEnabled = choice?.CanApply ?? true,
        };
        dialog.Resources["ContentDialogMaxWidth"] = WideDialogWidth;

        if (choice is not null)
        {
            void Update(object? sender, PropertyChangedEventArgs e)
            {
                dialog.IsPrimaryButtonEnabled = choice.CanApply;
                dialog.PrimaryButtonText = choice.ApplyText;
            }

            choice.PropertyChanged += Update;
            try
            {
                return await dialog.ShowAsync(topLevel);
            }
            finally
            {
                choice.PropertyChanged -= Update;
            }
        }

        return await dialog.ShowAsync(topLevel);
    }
}
