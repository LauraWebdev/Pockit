using System.Threading.Tasks;

namespace Pockit.App.Services;

public interface IPlatformDialogs
{
    Task<bool> ConfirmAsync(string title, string message, string action);
}
