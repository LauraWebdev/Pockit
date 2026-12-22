using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pockit.Core.Cores;
using Pockit.Core.Storage;

namespace Pockit.App.ViewModels;

/// <summary>One setting of the core's menu</summary>
public sealed partial class CoreSettingViewModel : ViewModelBase
{
    private readonly Func<CoreSettingViewModel, long, Task> _changed;
    private bool _silent;

    public CoreSettingViewModel(InteractVariable variable, long value, Func<CoreSettingViewModel, long, Task> changed)
    {
        Variable = variable;
        _changed = changed;
        Options = variable.Options.Select(o => o.Name).ToArray();
        Load(value);
    }

    public InteractVariable Variable { get; }

    public string Name => Variable.Name;

    public bool IsCheck => Variable.Type == InteractType.Check;

    public bool IsRadio => Variable.Type == InteractType.Radio;

    public bool IsList => Variable.Type == InteractType.List;

    public bool IsSlider => Variable.Type == InteractType.Slider;

    public string RadioGroup => IsRadio ? $"interact-group-{Variable.Group}" : $"interact-single-{Variable.Id}";

    public IReadOnlyList<string> Options { get; }

    public double Minimum => Variable.Slider?.Min ?? 0;

    public double Maximum => Variable.Slider?.Max ?? 0;

    public double SmallChange => Variable.Slider?.SmallStep ?? 1;

    public double LargeChange => Variable.Slider?.LargeStep ?? 1;

    [ObservableProperty]
    public partial bool IsOn { get; set; }

    [ObservableProperty]
    public partial int SelectedIndex { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SliderText))]
    public partial double SliderValue { get; set; }

    public string SliderText => Variable.Slider?.Signed == true && SliderValue > 0 ? "+" + SliderValue.ToString("0", CultureInfo.CurrentCulture) : SliderValue.ToString("0", CultureInfo.CurrentCulture);

    /// <summary>Shows a value without saving</summary>
    public void Load(long value)
    {
        _silent = true;
        IsOn = value != 0;
        SelectedIndex = (int)Math.Clamp(value, 0, Math.Max(0, Options.Count - 1));
        SliderValue = value;
        _silent = false;
    }

    partial void OnIsOnChanged(bool value)
    {
        // Unchecking through a different radio button
        if (!_silent && (IsCheck || (IsRadio && value)))
        {
            _ = _changed(this, value ? 1 : 0);
        }
    }

    partial void OnSelectedIndexChanged(int value)
    {
        if (!_silent && IsList && value >= 0)
        {
            _ = _changed(this, value);
        }
    }

    partial void OnSliderValueChanged(double value)
    {
        if (!_silent && IsSlider)
        {
            var step = Math.Max(1, SmallChange);
            var snapped = (long)(Math.Round((value - Minimum) / step) * step + Minimum);
            _ = _changed(this, snapped);
        }
    }
}

public sealed partial class CoreSettingsSectionViewModel : ViewModelBase
{
    private const string CoreMenu = "Core";

    private readonly PocketPaths _paths;
    private readonly string _coreId;
    private readonly Func<string, string, string, Task<bool>> _confirm;
    private readonly Action<string, string> _error;
    private CoreSettings? _settings;
    private int _loads;

    public CoreSettingsSectionViewModel(PocketPaths paths, string coreId, Func<string, string, string, Task<bool>> confirm, Action<string, string> error)
    {
        _paths = paths;
        _coreId = coreId;
        _confirm = confirm;
        _error = error;
        Presets.Add(CoreMenu);
        foreach (var preset in CoreSettings.ListPresets(paths, coreId))
        {
            Presets.Add(preset);
        }

        SelectedPreset = CoreMenu;
    }

    public ObservableCollection<string> Presets { get; } = [];

    public bool HasPresets => Presets.Count > 1;

    [ObservableProperty]
    public partial string SelectedPreset { get; set; }

    public ObservableCollection<CoreSettingViewModel> Settings { get; } = [];

    public bool HasSettings => Settings.Count > 0;

    [ObservableProperty]
    public partial IReadOnlyList<object> Rows { get; private set; } = [];

    [ObservableProperty]
    public partial string Description { get; private set; } = "Saved to the card and used the next time the core starts";

    public async Task LoadAsync()
    {
        // Prevent changes while loading
        var load = ++_loads;
        try
        {
            var settings = await CoreSettings.LoadAsync(_paths, _coreId, SelectedPreset == CoreMenu ? null : SelectedPreset);
            if (load != _loads)
            {
                return;
            }

            _settings = settings;
            Settings.Clear();
            foreach (var variable in settings.Variables.Where(v => v.IsEditable))
            {
                Settings.Add(new CoreSettingViewModel(variable, settings.GetValue(variable), ChangeAsync));
            }

            Description = Settings.Count == 0 ? "This core has no settings that are saved": "Saved to the card and used the next time the core starts";
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            if (load != _loads)
            {
                return;
            }

            _settings = null;
            Settings.Clear();
            Description = "The settings file of this core can't be read";
        }

        OnPropertyChanged(nameof(HasSettings));
        Rows = HasSettings ? [.. Settings, new CoreSettingsResetViewModel(this)] : [];
        ResetAllCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedPresetChanged(string value)
    {
        if (_loads > 0)
        {
            _ = LoadAsync();
        }
    }

    [RelayCommand(CanExecute = nameof(HasSettings))]
    private async Task ResetAllAsync()
    {
        var preset = SelectedPreset == CoreMenu ? string.Empty : $" of {SelectedPreset}";
        if (_settings is null || !await _confirm("Reset all core settings?", $"Pockit removes the saved values{preset}, so the core starts with its defaults. You can't undo this.", "Reset all"))
        {
            return;
        }

        _settings.ResetAll();
        await SaveAsync();
        Refresh();
    }

    private async Task ChangeAsync(CoreSettingViewModel setting, long value)
    {
        if (_settings is null)
        {
            return;
        }

        try
        {
            _settings.SetValue(setting.Variable, value);
        }
        catch (ArgumentOutOfRangeException)
        {
        }

        await SaveAsync();
        Refresh();
    }

    private async Task SaveAsync()
    {
        try
        {
            await _settings!.SaveAsync();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _error("Can't write to the card", "Pockit couldn't save the settings to the card. Check that the card is inserted and isn't write-protected.");
        }
    }

    private void Refresh()
    {
        foreach (var setting in Settings)
        {
            setting.Load(_settings!.GetValue(setting.Variable));
        }
    }
}

public sealed partial class CoreInputsSectionViewModel : ViewModelBase
{
    private const string CoreInputs = "Core";

    private readonly PocketPaths _paths;
    private readonly string _coreId;
    private int _loads;

    public CoreInputsSectionViewModel(PocketPaths paths, string coreId)
    {
        _paths = paths;
        _coreId = coreId;
        Presets.Add(CoreInputs);
        foreach (var preset in Pockit.Core.Cores.CoreInputs.ListPresets(paths, coreId))
        {
            Presets.Add(preset);
        }

        SelectedPreset = CoreInputs;
    }

    public ObservableCollection<string> Presets { get; } = [];

    public bool HasPresets => Presets.Count > 1;

    [ObservableProperty]
    public partial string SelectedPreset { get; set; }

    public ObservableCollection<InputViewModel> Inputs { get; } = [];

    public bool HasInputs => Inputs.Count > 0;

    public async Task LoadAsync()
    {
        var load = ++_loads;
        IReadOnlyList<InputMapping> mappings;
        try
        {
            mappings = await Pockit.Core.Cores.CoreInputs.LoadAsync(_paths, _coreId, SelectedPreset == CoreInputs ? null : SelectedPreset);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            mappings = [];
        }

        if (load != _loads)
        {
            return;
        }

        Inputs.Clear();
        foreach (var mapping in mappings)
        {
            Inputs.Add(new InputViewModel(mapping));
        }

        OnPropertyChanged(nameof(HasInputs));
    }

    partial void OnSelectedPresetChanged(string value)
    {
        if (_loads > 0)
        {
            _ = LoadAsync();
        }
    }
}

public sealed partial class DisplayModesSectionViewModel : ViewModelBase
{
    private readonly PocketPaths _paths;
    private readonly string _coreId;
    private readonly Func<string, string, string, Task<bool>> _confirm;
    private readonly Action<string, string> _error;
    private CoreDisplayModes? _file;

    public DisplayModesSectionViewModel(PocketPaths paths, string coreId, Func<string, string, string, Task<bool>> confirm, Action<string, string> error)
    {
        _paths = paths;
        _coreId = coreId;
        _confirm = confirm;
        _error = error;
    }

    public ObservableCollection<DisplayModeViewModel> Modes { get; } = [];

    [ObservableProperty]
    public partial string CountText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsOverLimit { get; private set; }

    public async Task LoadAsync()
    {
        Modes.Clear();
        try
        {
            _file = await CoreDisplayModes.LoadAsync(_paths, _coreId);
            foreach (var mode in DisplayMode.All)
            {
                Modes.Add(new DisplayModeViewModel(mode, _file.Enabled.Contains(mode.Id), ChangeAsync));
            }
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            _file = null;
        }

        UpdateCount();
    }

    private async Task ChangeAsync(DisplayModeViewModel mode)
    {
        if (_file is null)
        {
            return;
        }

        if (mode.IsEnabled && mode.Mode.NeedsConfirmation && !await _confirm($"Turn on {mode.Name}?", "Original Game Boy display modes are made for Game Boy cores. Other cores may look wrong with them.", "Turn on"))
        {
            mode.Set(false);
            return;
        }

        try
        {
            await _file.SaveAsync(Modes.Where(m => m.IsEnabled).Select(m => m.Mode.Id));
        }
        catch (ArgumentException)
        {
            mode.Set(!mode.IsEnabled);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            mode.Set(!mode.IsEnabled);
            _error("Can't write to the card", "Pockit couldn't save the display modes to the card. Check that the card is inserted and isn't write-protected.");
        }

        UpdateCount();
    }

    private void UpdateCount()
    {
        var count = Modes.Count(m => m.IsEnabled);
        var max = CoreDisplayModes.MaxModes;
        IsOverLimit = count > max;
        CountText = count switch
        {
            _ when count > max => $"{count} of {max} on · Turn some off, the Pocket supports up to {max}",
            _ when count == max => $"{count} of {max} on · Turn one off to pick another",
            _ => $"{count} of {max} on",
        };

        foreach (var mode in Modes)
        {
            mode.CanChange = mode.IsEnabled || count < max;
        }
    }
}

public sealed record CoreSettingsResetViewModel(CoreSettingsSectionViewModel Section);
