using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using FluentAvalonia.UI.Controls;
using Pockit.App.ViewModels;
using Pockit.App.Views;

namespace Pockit.App.Services;

public interface ICoreDialogs
{
    Task<string?> PickZipAsync();

    Task<bool> ConfirmPackageAsync(InstallPackageViewModel package);

    Task<bool> ConfirmAsync(string title, string message, string action);
}

public sealed partial class ContentDialogs(TopLevel topLevel) : ICoreDialogs, IPlatformDialogs
{
    public async Task<string?> PickZipAsync()
    {
        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Install a core from a ZIP file",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("ZIP files") { Patterns = ["*.zip"] }],
        });

        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    public async Task<bool> ConfirmPackageAsync(InstallPackageViewModel package)
    {
        var dialog = new FAContentDialog
        {
            Title = package.Title,
            Content = new InstallPackageView { DataContext = package },
            PrimaryButtonText = "Install",
            CloseButtonText = "Cancel",
            DefaultButton = FAContentDialogButton.Primary,
        };

        dialog.IsPrimaryButtonEnabled = package.HasSelection;
        package.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(InstallPackageViewModel.HasSelection))
            {
                dialog.IsPrimaryButtonEnabled = package.HasSelection;
            }
        };

        return await dialog.ShowAsync(topLevel) == FAContentDialogResult.Primary;
    }

    public async Task<bool> ConfirmAsync(string title, string message, string action)
    {
        var dialog = new FAContentDialog
        {
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MaxWidth = 460 },
            PrimaryButtonText = action,
            CloseButtonText = "Cancel",
            DefaultButton = FAContentDialogButton.Close,
        };

        return await dialog.ShowAsync(topLevel) == FAContentDialogResult.Primary;
    }
}
