using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pockit.Core.Settings;

namespace Pockit.App.ViewModels;

public sealed record ThemeOption(AppTheme Value, string Name);

/// <summary>The settings page</summary>
public sealed partial class SettingsViewModel : ViewModelBase
{
    private readonly AppSettingsStore _store;
    private readonly Action<AppTheme> _applyTheme;
    private readonly Func<string, Task> _openFolder;
    private readonly bool _ready;
    private AppSettings _settings;

    public SettingsViewModel() : this(new AppSettingsStore("design-time.json"), new AppSettings(), _ => { },
        @"C:\Users\You\AppData\Roaming\Pockit", _ => Task.CompletedTask)
    {
    }

    /// <param name="store">Where the settings are saved</param>
    /// <param name="settings">The settings loaded at startup, already applied</param>
    /// <param name="applyTheme">Switches the app theme</param>
    /// <param name="dataFolder">The data folder</param>
    /// <param name="openFolder">Shows a folder in the system's file manager</param>
    public SettingsViewModel(AppSettingsStore store, AppSettings settings, Action<AppTheme> applyTheme, string dataFolder, Func<string, Task> openFolder)
    {
        _store = store;
        _settings = settings;
        _applyTheme = applyTheme;
        _openFolder = openFolder;
        DataFolder = dataFolder;
        SelectedTheme = ThemeOptions.First(o => o.Value == settings.Theme);
        HasGitHubToken = SecretProtector.Unprotect(settings.GitHubToken) is not null;
        foreach (var id in settings.HiddenCores.Order(StringComparer.OrdinalIgnoreCase))
        {
            HiddenCoreList.Add(id);
        }

        _ready = true;
    }

    public event EventHandler? HiddenCoresChanged;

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

    private void OnHiddenCoresChanged()
    {
        OnPropertyChanged(nameof(HiddenCoresDescription));
        LastSave = SaveAsync();
        HiddenCoresChanged?.Invoke(this, EventArgs.Empty);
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
