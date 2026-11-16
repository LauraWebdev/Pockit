using System;
using System.IO;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Pockit.App.ViewModels;
using Pockit.App.Views;
using Pockit.Core.Recents;

namespace Pockit.App;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var store = new RecentFolderStore(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Pockit", "recent-folders.json"));
            var start = new StartViewModel(store, TimeProvider.System);
            var startWindow = new StartWindow { DataContext = start };

            start.FolderOpened += (_, folder) =>
            {
                var main = new MainWindow { DataContext = new MainViewModel(folder) };
                desktop.MainWindow = main;
                main.Show();
                startWindow.Close();
            };
            startWindow.Opened += async (_, _) => await start.LoadAsync();

            desktop.MainWindow = startWindow;
        }

        base.OnFrameworkInitializationCompleted();
    }
}
