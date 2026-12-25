using System.Collections.Generic;
using System.Threading.Tasks;
using Pockit.App.ViewModels;

namespace Pockit.App.Services;

internal sealed class NoDialogs : ICoreDialogs, IPlatformDialogs, IPaletteDialogs, IScreenshotDialogs, ISaveDialogs
{
    public Task<bool> ConfirmAsync(string title, string message, string action) => Task.FromResult(false);

    public Task<string?> PickZipAsync() => Task.FromResult<string?>(null);

    public Task<bool> ConfirmPackageAsync(InstallPackageViewModel package) => Task.FromResult(false);

    public Task<string?> PickPictureAsync() => Task.FromResult<string?>(null);

    public Task<bool> CropAsync(ImageCropViewModel crop) => Task.FromResult(false);

    public Task<bool> ChooseImageAsync(PackImagePickerViewModel picker) => Task.FromResult(false);

    public Task<bool> ChooseDataAsync(PackDataPickerViewModel picker) => Task.FromResult(false);

    public Task<bool> ShowFormAsync(PaletteFormViewModel form) => Task.FromResult(false);

    public Task<string?> PickExportFolderAsync() => Task.FromResult<string?>(null);

    public Task<bool> EditColorsAsync(CameraColorsViewModel colors) => Task.FromResult(false);

    public Task<string?> PickSaveFolderAsync(string title) => Task.FromResult<string?>(null);

    public Task<string?> PickSaveFileAsync(string title) => Task.FromResult<string?>(null);

    public Task<IReadOnlyList<string>> PickSaveStatesAsync() => Task.FromResult<IReadOnlyList<string>>([]);
}
