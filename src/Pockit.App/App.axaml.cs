using System;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Pockit.App.ViewModels;
using Pockit.App.Views;
using Pockit.Core.Recents;
using Pockit.Core.Storage;

namespace Pockit.App;

public partial class App : Application
{
    private IClassicDesktopStyleApplicationLifetime? _desktop;
    private RecentFolderStore? _store;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _desktop = desktop;
            _store = new RecentFolderStore(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Pockit", "recent-folders.json"));
            desktop.MainWindow = CreateStartWindow();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private StartWindow CreateStartWindow()
    {
        var start = new StartViewModel(_store!, TimeProvider.System);
        var startWindow = new StartWindow { DataContext = start };

        start.FolderOpened += (_, folder) => SwitchTo(startWindow, CreateMainWindow(folder));
        startWindow.Opened += async (_, _) => await start.LoadAsync();

        // Check removable devices every 2 seconds
        var watcher = new ConnectedPocketWatcher(TimeSpan.FromSeconds(2));
        watcher.Changed += (_, pockets) => Dispatcher.UIThread.Post(() => start.UpdateConnectedDevices(pockets));
        startWindow.Opened += (_, _) => watcher.Start();
        startWindow.Closed += (_, _) => watcher.Dispose();

        return startWindow;
    }

    private MainWindow CreateMainWindow(PocketFolderCheck folder)
    {
        var main = new MainViewModel(folder);
        var mainWindow = new MainWindow { DataContext = main };
        main.BackToStartRequested += (_, _) => SwitchTo(mainWindow, CreateStartWindow());
        return mainWindow;
    }

    private void SwitchTo(Window current, Window next)
    {
        _desktop!.MainWindow = next;
        next.Show();
        current.Close();
    }
}
