using System.Threading.Tasks;
using Pockit.App.ViewModels;
using Pockit.App.Views;

namespace Pockit.App.Services;

public interface IPaletteDialogs
{
    /// <summary>New palette, Add from share code, and Rename or move</summary>
    /// <returns><see langword="true"/> if applied</returns>
    Task<bool> ShowFormAsync(PaletteFormViewModel form);

    Task<bool> ConfirmAsync(string title, string message, string action);
}

public sealed partial class ContentDialogs : IPaletteDialogs
{
    public async Task<bool> ShowFormAsync(PaletteFormViewModel form) =>
        await ShowWideAsync(form.Title, new PaletteFormView { DataContext = form }, form.ApplyText, form) == FluentAvalonia.UI.Controls.FAContentDialogResult.Primary;
}
