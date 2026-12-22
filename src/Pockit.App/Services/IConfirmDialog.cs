using System.Threading.Tasks;

namespace Pockit.App.Services;

public interface IConfirmDialog
{
    /// <returns><see langword="true"/> if the user chooses <paramref name="action"/></returns>
    Task<bool> ConfirmAsync(string title, string message, string action);
}
