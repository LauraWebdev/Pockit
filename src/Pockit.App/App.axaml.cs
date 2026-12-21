using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Pockit.App.Services;
using Pockit.App.ViewModels;
using Pockit.App.Views;
using Pockit.Core.Api;
using Pockit.Core.Cores;
using Pockit.Core.Firmware;
using Pockit.Core.GitHub;
using Pockit.Core.Net;
using Pockit.Core.Palettes;
using Pockit.Core.Recents;
using Pockit.Core.Platforms;
using Pockit.Core.Settings;
using Pockit.Core.Storage;

namespace Pockit.App;

public partial class App : Application
{
    private IClassicDesktopStyleApplicationLifetime? _desktop;
    private RecentFolderStore? _store;
    private SettingsViewModel? _settings;
    private AnalogueFirmwareClient? _firmwareClient;
    private FirmwareDownloader? _firmwareDownloader;
    private CoreCatalogClient? _catalog;
    private AiCheckClient? _aiCheck;
    private GitHubClient? _gitHub;
    private CoreReleaseInstaller? _releaseInstaller;
    private CoreImages? _coreImages;
    private PlatformPackClient? _packs;
    private PaletteCatalogClient? _paletteCatalog;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _desktop = desktop;
            _store = new RecentFolderStore(AppPaths.RecentFoldersFile);

            var settingsStore = new AppSettingsStore(AppPaths.SettingsFile);
            var settings = settingsStore.Load();
            ApplyTheme(settings.Theme);
            _settings = new SettingsViewModel(settingsStore, settings, ApplyTheme, AppPaths.DataFolder, OpenFolderAsync);

            // Reusable Http client for all APIs
            var http = CreateHttpClient();
            var api = new CachedApiClient(http, new ApiCache(AppPaths.CacheFolder), TimeProvider.System);
            var downloader = new FileDownloader(http);
            _firmwareClient = new AnalogueFirmwareClient(api);
            _firmwareDownloader = new FirmwareDownloader(downloader);
            _catalog = new CoreCatalogClient(api);
            _aiCheck = new AiCheckClient(api);
            _gitHub = new GitHubClient(api, _settings.GetGitHubToken);
            _releaseInstaller = new CoreReleaseInstaller(downloader, AppPaths.DownloadsFolder);
            _coreImages = new CoreImages(_catalog);
            _packs = new PlatformPackClient(api, downloader, AppPaths.CacheFolder, TimeProvider.System);
            _paletteCatalog = new PaletteCatalogClient(_gitHub, downloader, AppPaths.CacheFolder);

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
        var mainWindow = new MainWindow();
        var dialogs = new ContentDialogs(mainWindow);
        var firmware = new FirmwareViewModel(folder.Path, folder.Device!, _firmwareClient!, _firmwareDownloader!, OpenUriAsync, dialogs.ConfirmAsync);
        var paths = new PocketPaths(folder.Path);
        var services = new CoreServices(_catalog!, _aiCheck!, _gitHub!, _releaseInstaller!, _coreImages!, dialogs, OpenUriAsync, OpenFolderAsync);
        var cores = new CoresViewModel(paths, folder.Device!, services, _settings!);
        var platforms = new PlatformsViewModel(paths, new PlatformServices(_packs!, _coreImages!, dialogs, OpenFolderAsync), _settings!, cores);
        var palettes = new PalettesViewModel(paths, new PaletteServices(_paletteCatalog!, dialogs, OpenFolderAsync, OpenUriAsync,
            text => mainWindow.Clipboard?.SetTextAsync(text) ?? Task.CompletedTask,
            () => mainWindow.Clipboard?.TryGetTextAsync() ?? Task.FromResult<string?>(null)), _settings!);
        var screenshots = new ScreenshotsViewModel(paths, new ScreenshotServices(dialogs, OpenFolderAsync,
            picture => mainWindow.Clipboard?.SetBitmapAsync(picture) ?? Task.CompletedTask,
            files => CopyFilesAsync(mainWindow, files), TimeProvider.System));
        var saves = new SavesViewModel(paths, new SaveServices(dialogs, OpenFolderAsync, TimeProvider.System, AppPaths.SaveBackupsFolder), _settings!);
        var main = new MainViewModel(folder, _settings!, firmware, cores, platforms, palettes, screenshots, saves) { AskToLeave = dialogs.AskToLeaveAsync };
        mainWindow.DataContext = main;
        main.BackToStartRequested += (_, _) => SwitchTo(mainWindow, CreateStartWindow());
        return mainWindow;
    }

    private void ApplyTheme(AppTheme theme) => RequestedThemeVariant = theme switch
    {
        AppTheme.Light => ThemeVariant.Light,
        AppTheme.Dark => ThemeVariant.Dark,
        _ => ThemeVariant.Default,
    };

    /// <summary>Opens a folder</summary>
    private async Task OpenFolderAsync(string path)
    {
        if (_desktop?.MainWindow is { } window)
        {
            await window.Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(path));
        }
    }

    /// <summary>Puts files on the clipboard</summary>
    private static async Task CopyFilesAsync(TopLevel topLevel, IReadOnlyList<string> paths)
    {
        var files = new List<IStorageItem>();
        foreach (var path in paths)
        {
            if (await topLevel.StorageProvider.TryGetFileFromPathAsync(path) is { } file)
            {
                files.Add(file);
            }
        }

        if (topLevel.Clipboard is { } clipboard)
        {
            await clipboard.SetFilesAsync(files);
        }
    }

    /// <summary>Opens a web page in the browser</summary>
    private async Task OpenUriAsync(Uri uri)
    {
        if (_desktop?.MainWindow is { } window)
        {
            await window.Launcher.LaunchUriAsync(uri);
        }
    }

    private static HttpClient CreateHttpClient()
    {
        var version = typeof(App).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Pockit", version));
        return http;
    }

    private void SwitchTo(Window current, Window next)
    {
        _desktop!.MainWindow = next;
        next.Show();
        current.Close();
    }
}
