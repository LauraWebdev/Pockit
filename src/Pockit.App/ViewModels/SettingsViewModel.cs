using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pockit.App.Services;
using Pockit.Core.Platforms;
using Pockit.Core.Settings;
using Pockit.Core.Updates;

namespace Pockit.App.ViewModels;

public sealed record ThemeOption(AppTheme Value, string Name);

/// <summary>A place to get image and data packs from</summary>
public sealed partial class PackSourceViewModel(SettingsViewModel owner, string url, bool isBuiltIn) : ViewModelBase
{
    public string Url { get; } = url;

    public bool IsBuiltIn { get; } = isBuiltIn;

    public bool IsCustom => !IsBuiltIn;

    public string Title => IsBuiltIn ? "pocket-sync community packs" : Url;

    public string? Description => IsBuiltIn ? Url : null;

    public bool IsEnabled
    {
        get => !IsBuiltIn || owner.Settings.UseBuiltInPackSource;
        set
        {
            if (IsBuiltIn && value != IsEnabled)
            {
                owner.SetBuiltInPackSource(value);
                OnPropertyChanged();
            }
        }
    }

    [RelayCommand]
    private void Remove() => owner.RemovePackSource(this);
}

/// <summary>The settings page</summary>
public sealed partial class SettingsViewModel : ViewModelBase
{
    private readonly AppSettingsStore _store;
    private readonly Action<AppTheme> _applyTheme;
    private readonly Func<string, Task> _openFolder;
    private readonly string _defaultBackupFolder;
    private readonly bool _ready;
    private AppSettings _settings;

    public SettingsViewModel() : this(new AppSettingsStore("design-time.json"), new AppSettings(), _ => { },
        @"C:\Users\You\AppData\Roaming\Pockit", @"C:\Users\You\Documents\Pockit\Save backups", _ => Task.CompletedTask)
    {
    }

    /// <param name="store">Where the settings are saved</param>
    /// <param name="settings">The settings loaded at startup, already applied</param>
    /// <param name="applyTheme">Switches the app theme</param>
    /// <param name="dataFolder">The data folder</param>
    /// <param name="defaultBackupFolder">The saves backup folder</param>
    /// <param name="openFolder">Shows a folder in the system's file manager</param>
    /// <param name="updates">Updates Pockit</param>
    public SettingsViewModel(AppSettingsStore store, AppSettings settings, Action<AppTheme> applyTheme, string dataFolder, string defaultBackupFolder,
        Func<string, Task> openFolder, UpdateViewModel? updates = null)
    {
        Updates = updates ?? new UpdateViewModel();
        _store = store;
        _settings = settings;
        _applyTheme = applyTheme;
        _openFolder = openFolder;
        _defaultBackupFolder = defaultBackupFolder;
        Notice = new NoticeViewModel(openFolder);
        DataFolder = dataFolder;
        SelectedTheme = ThemeOptions.First(o => o.Value == settings.Theme);
        HasGitHubToken = SecretProtector.Unprotect(settings.GitHubToken) is not null;
        WritePaletteGbp = settings.WritePaletteGbp;
        CheckForUpdates = settings.CheckForUpdates;
        foreach (var id in settings.HiddenCores.Order(StringComparer.OrdinalIgnoreCase))
        {
            HiddenCoreList.Add(id);
        }

        PackSourceList.Add(new PackSourceViewModel(this, PlatformPackClient.DefaultSource, true));
        foreach (var url in settings.PackSources)
        {
            PackSourceList.Add(new PackSourceViewModel(this, url, false));
        }

        _ready = true;
    }

    public event EventHandler? HiddenCoresChanged;

    public event EventHandler? PackSourcesChanged;

    public event EventHandler? BackupFolderChanged;

    public IFolderPicker? FolderPicker { get; set; }

    public NoticeViewModel Notice { get; }

    public UpdateViewModel Updates { get; }

    public IReadOnlyList<ThemeOption> ThemeOptions { get; } =
    [
        new(AppTheme.System, "Use system setting"),
        new(AppTheme.Light, "Light"),
        new(AppTheme.Dark, "Dark"),
    ];

    [ObservableProperty]
    public partial ThemeOption SelectedTheme { get; set; }

    public string DataFolder { get; }

    public AppSettings Settings => _settings;

    public Task LastSave { get; private set; } = Task.CompletedTask;

    public IReadOnlySet<string> HiddenCores => _settings.HiddenCores.ToHashSet(StringComparer.OrdinalIgnoreCase);

    public ObservableCollection<string> HiddenCoreList { get; } = [];

    public string HiddenCoresDescription => HiddenCoreList.Count switch
    {
        0 => "Cores you hide appear here",
        1 => "1 core is hidden",
        var count => $"{count} cores are hidden",
    };

    public ObservableCollection<PackSourceViewModel> PackSourceList { get; } = [];

    public string PackSourcesDescription => PackSources.Count switch
    {
        0 => "No source is on, so no packs are offered",
        1 => "Where Pockit finds community images and platform details · 1 source",
        var count => $"Where Pockit finds community images and platform details · {count} sources",
    };

    /// <summary>The base URLs to read packs from</summary>
    public IReadOnlyList<string> PackSources => PackSourceList.Where(s => s.IsEnabled).Select(s => s.Url).ToArray();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddPackSourceCommand))]
    public partial string? NewPackSource { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPackSourceError))]
    public partial string? PackSourceError { get; private set; }

    public bool HasPackSourceError => PackSourceError is not null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveGitHubTokenCommand))]
    public partial string? GitHubTokenInput { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GitHubTokenDescription))]
    [NotifyCanExecuteChangedFor(nameof(RemoveGitHubTokenCommand))]
    public partial bool HasGitHubToken { get; private set; }

    public string GitHubTokenDescription => HasGitHubToken
        ? "A token is saved. GitHub allows more requests for READMEs and release notes"
        : "Optional. Without a token GitHub allows 60 requests per hour for READMEs and release notes";

    [ObservableProperty]
    public partial bool WritePaletteGbp { get; set; }

    [ObservableProperty]
    public partial bool CheckForUpdates { get; set; }

    public string? GetGitHubToken() => SecretProtector.Unprotect(_settings.GitHubToken);

    public void HideCore(string coreId)
    {
        if (HiddenCores.Contains(coreId))
        {
            return;
        }

        _settings = _settings with { HiddenCores = [.. _settings.HiddenCores, coreId] };
        HiddenCoreList.Add(coreId);
        OnHiddenCoresChanged();
    }

    [RelayCommand]
    private void ShowCore(string? coreId)
    {
        if (coreId is null)
        {
            return;
        }

        _settings = _settings with { HiddenCores = _settings.HiddenCores.Where(id => !id.Equals(coreId, StringComparison.OrdinalIgnoreCase)).ToArray() };
        HiddenCoreList.Remove(coreId);
        OnHiddenCoresChanged();
    }

    [RelayCommand(CanExecute = nameof(CanSaveGitHubToken))]
    private void SaveGitHubToken()
    {
        _settings = _settings with { GitHubToken = SecretProtector.Protect(GitHubTokenInput) };
        GitHubTokenInput = null;
        HasGitHubToken = _settings.GitHubToken is not null;
        LastSave = SaveAsync();
    }

    private bool CanSaveGitHubToken() => !string.IsNullOrWhiteSpace(GitHubTokenInput);

    [RelayCommand(CanExecute = nameof(HasGitHubToken))]
    private void RemoveGitHubToken()
    {
        _settings = _settings with { GitHubToken = null };
        HasGitHubToken = false;
        LastSave = SaveAsync();
    }

    [RelayCommand(CanExecute = nameof(CanAddPackSource))]
    private void AddPackSource()
    {
        var text = NewPackSource?.Trim() ?? string.Empty;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            PackSourceError = "Enter a web address that starts with https://";
            return;
        }

        var url = PlatformPackClient.Normalize(uri.AbsoluteUri);
        if (PackSourceList.Any(s => s.Url.Equals(url, StringComparison.OrdinalIgnoreCase)))
        {
            PackSourceError = "This source is already in the list";
            return;
        }

        _settings = _settings with { PackSources = [.. _settings.PackSources, url] };
        PackSourceList.Add(new PackSourceViewModel(this, url, false));
        NewPackSource = null;
        PackSourceError = null;
        OnPackSourcesChanged();
    }

    private bool CanAddPackSource() => !string.IsNullOrWhiteSpace(NewPackSource);

    internal void RemovePackSource(PackSourceViewModel source)
    {
        if (source.IsBuiltIn)
        {
            return;
        }

        _settings = _settings with { PackSources = _settings.PackSources.Where(url => !url.Equals(source.Url, StringComparison.OrdinalIgnoreCase)).ToArray() };
        PackSourceList.Remove(source);
        OnPackSourcesChanged();
    }

    internal void SetBuiltInPackSource(bool enabled)
    {
        _settings = _settings with { UseBuiltInPackSource = enabled };
        OnPackSourcesChanged();
    }

    partial void OnNewPackSourceChanged(string? value) => PackSourceError = null;

    private void OnPackSourcesChanged()
    {
        OnPropertyChanged(nameof(PackSourcesDescription));
        LastSave = SaveAsync();
        PackSourcesChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnHiddenCoresChanged()
    {
        OnPropertyChanged(nameof(HiddenCoresDescription));
        LastSave = SaveAsync();
        HiddenCoresChanged?.Invoke(this, EventArgs.Empty);
    }

    partial void OnWritePaletteGbpChanged(bool value)
    {
        if (!_ready || value == _settings.WritePaletteGbp)
        {
            return;
        }

        _settings = _settings with { WritePaletteGbp = value };
        LastSave = SaveAsync();
    }

    partial void OnCheckForUpdatesChanged(bool value)
    {
        if (!_ready || value == _settings.CheckForUpdates)
        {
            return;
        }

        _settings = _settings with { CheckForUpdates = value };
        LastSave = SaveAsync();
    }

    public bool RememberVersion(AppVersion current)
    {
        var isUpdated = AppVersion.TryParse(_settings.LastVersion, out var last) && current.CompareTo(last) > 0;
        if (_settings.LastVersion != current.ToString())
        {
            _settings = _settings with { LastVersion = current.ToString() };
            LastSave = SaveAsync();
        }

        return isUpdated;
    }

    partial void OnSelectedThemeChanged(ThemeOption value)
    {
        if (!_ready || value is null || value.Value == _settings.Theme)
        {
            return;
        }

        _settings = _settings with { Theme = value.Value };
        _applyTheme(value.Value);
        LastSave = SaveAsync();
    }

    public string? SaveBackupFolder => _settings.SaveBackupFolder;

    public string BackupFolder => _settings.SaveBackupFolder ?? _defaultBackupFolder;

    public bool HasCustomBackupFolder => _settings.SaveBackupFolder is not null;

    public void SetSaveBackupFolder(string? folder)
    {
        if (folder == _settings.SaveBackupFolder)
        {
            return;
        }

        _settings = _settings with { SaveBackupFolder = folder };
        LastSave = SaveAsync();
        OnPropertyChanged(nameof(SaveBackupFolder));
        OnPropertyChanged(nameof(BackupFolder));
        OnPropertyChanged(nameof(HasCustomBackupFolder));
        ResetBackupFolderCommand.NotifyCanExecuteChanged();
        BackupFolderChanged?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private async Task ChangeBackupFolderAsync()
    {
        var old = BackupFolder;
        if (FolderPicker is null || await FolderPicker.PickFolderAsync("Choose where to keep the versions of your saves") is not { } folder
            || string.Equals(Path.GetFullPath(folder), Path.GetFullPath(old), StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        SetSaveBackupFolder(folder);
        Notice.Show("Changed the backup folder", $"New versions go to {folder}. The versions in {old} are not moved.", folder);
    }

    [RelayCommand(CanExecute = nameof(HasCustomBackupFolder))]
    private void ResetBackupFolder()
    {
        var old = BackupFolder;
        SetSaveBackupFolder(null);
        Notice.Show("Reset the backup folder", $"New versions go to {BackupFolder} again. The versions in {old} are not moved.", BackupFolder);
    }

    [RelayCommand]
    private async Task OpenDataFolderAsync()
    {
        Directory.CreateDirectory(DataFolder);
        await _openFolder(DataFolder);
    }

    /// <summary>Saves after the previous save, so the newest settings win</summary>
    private async Task SaveAsync()
    {
        var previous = LastSave;
        var settings = _settings;
        try
        {
            await previous;
            await _store.SaveAsync(settings);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning($"Couldn't save settings to {_store.FilePath}: {e.Message}");
        }
    }
}
