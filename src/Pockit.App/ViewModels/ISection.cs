using System.Threading.Tasks;

namespace Pockit.App.ViewModels;

public interface ISection
{
    Task EnsureLoadedAsync();

    void ResetView()
    {
    }
}

public interface IHostedPage
{
    IPageHost? Host { get; set; }
}

public interface IPageHost
{
    void Navigate(string section);

    void OpenSubPage(string title, ViewModelBase page);

    void CloseSubPage(ViewModelBase page);

    void RenameSubPage(ViewModelBase page, string title);
}
