using System.Threading.Tasks;

namespace Pockit.App.Services;

public interface IPaletteDialogs
{
    Task<bool> ConfirmAsync(string title, string message, string action);
}

public sealed partial class ContentDialogs : IPaletteDialogs;
