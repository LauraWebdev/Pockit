using System;
using System.Collections.Generic;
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
        _ready = true;
    }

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

    private async Task SaveAsync()
    {
        try
        {
            await _store.SaveAsync(_settings);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning($"Couldn't save settings to {_store.FilePath}: {e.Message}");
        }
    }
}
