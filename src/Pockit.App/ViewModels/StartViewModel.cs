using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pockit.App.Services;
using Pockit.Core.Recents;
using Pockit.Core.Storage;

namespace Pockit.App.ViewModels;

/// <summary>The start window with recent folders</summary>
public sealed partial class StartViewModel : ViewModelBase
{
    private readonly RecentFolderStore _store;
    private readonly TimeProvider _time;
    private readonly List<RecentFolderItemViewModel> _all = [];
    private RecentFolderList _list = new();

    public StartViewModel() : this(new RecentFolderStore("design-time.json"), TimeProvider.System)
    {
        var now = DateTimeOffset.Now;
        _list = new RecentFolderList([
            new RecentFolder(@"E:\", now.AddMinutes(-20)),
            new RecentFolder(@"D:\Backups\Pocket backup 2026-11", now.AddDays(-1)),
            new RecentFolder(@"D:\Dev\Pocket\Core testing", now.AddDays(-20)),
        ]);
        Rebuild();
        UpdateConnectedDevices([new ConnectedPocket(@"E:\", StorageKind.UsbDevice, null)]);
    }

    public StartViewModel(RecentFolderStore store, TimeProvider time)
    {
        _store = store;
        _time = time;
        Version = ReadVersion();
    }

    public event EventHandler<PocketFolderCheck>? FolderOpened;

    public IFolderPicker? FolderPicker { get; set; }

    public string Version { get; }

    public ObservableCollection<RecentFolderItemViewModel> Items { get; } = [];

    public ObservableCollection<ConnectedDeviceViewModel> ConnectedDevices { get; } = [];

    public bool HasConnectedDevices => ConnectedDevices.Count > 0;

    [ObservableProperty]
    public partial string Query { get; set; } = string.Empty;

    [ObservableProperty]
    public partial RecentFolderItemViewModel? SelectedItem { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BrowseCommand), nameof(OpenRecentCommand), nameof(OpenSelectedCommand), nameof(OpenDeviceCommand))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string? ErrorTitle { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    public partial bool HasError { get; set; }

    public bool ShowNoResults => _all.Count > 0 && Items.Count == 0;

    public bool ShowEmpty => _all.Count == 0;

    public bool ShowList => Items.Count > 0;

    public string NoResultsText => $"No recent folder matches \"{Query.Trim()}\". Check the spelling or choose \"Open\" to add a folder.";

    public async Task LoadAsync()
    {
        _list = await _store.LoadAsync();
        Rebuild();
        RefreshAvailability();
    }

    public void RefreshAvailability()
    {
        foreach (var item in _all)
        {
            item.RefreshAvailability();
        }
    }

    public void UpdateConnectedDevices(IReadOnlyList<ConnectedPocket> pockets)
    {
        ConnectedDevices.Clear();
        foreach (var pocket in pockets)
        {
            ConnectedDevices.Add(new ConnectedDeviceViewModel(pocket, OpenDeviceCommand));
        }

        OnPropertyChanged(nameof(HasConnectedDevices));
        RefreshAvailability();
    }

    partial void OnQueryChanged(string value) => ApplyFilter();

    [RelayCommand]
    private void ClearQuery() => Query = string.Empty;

    [RelayCommand(CanExecute = nameof(CanOpen))]
    private async Task BrowseAsync()
    {
        if (FolderPicker is null)
        {
            return;
        }

        var path = await FolderPicker.PickFolderAsync("Choose your Pocket's SD card or a folder");
        if (path is not null)
        {
            await OpenAsync(path);
        }
    }

    [RelayCommand(CanExecute = nameof(CanOpen))]
    private Task OpenRecentAsync(RecentFolderItemViewModel? item) => item is null ? Task.CompletedTask : OpenAsync(item.Path);

    [RelayCommand(CanExecute = nameof(CanOpen))]
    private Task OpenDeviceAsync(ConnectedDeviceViewModel? device) => device is null ? Task.CompletedTask : OpenAsync(device.RootPath);

    [RelayCommand(CanExecute = nameof(CanOpen))]
    private Task OpenSelectedAsync() => OpenRecentAsync(SelectedItem);

    [RelayCommand]
    private async Task RemoveAsync(RecentFolderItemViewModel? item)
    {
        if (item is null || !_list.Remove(item.Path))
        {
            return;
        }

        var index = Items.IndexOf(item);
        Rebuild();
        if (Items.Count > 0 && index >= 0)
        {
            SelectedItem = Items[Math.Min(index, Items.Count - 1)];
        }

        await SaveAsync();
    }

    [RelayCommand]
    private Task RemoveSelectedAsync() => RemoveAsync(SelectedItem);

    private bool CanOpen() => !IsBusy;

    /// <summary>Checks <paramref name="path"/>, remembers it and raises <see cref="FolderOpened"/>, or shows why it can't be opened</summary>
    public async Task OpenAsync(string path)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            SetError(null, null);
            var check = await Task.Run(() => PocketFolder.CheckAsync(path));
            if (!check.IsValid)
            {
                ShowProblem(check);
                RefreshAvailability();
                return;
            }

            _list.Touch(check.Path, _time.GetUtcNow());
            Rebuild();
            await SaveAsync();
            FolderOpened?.Invoke(this, check);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ShowProblem(PocketFolderCheck check)
    {
        var path = check.Path;
        switch (check.Problem)
        {
            case PocketFolderProblem.NotFound:
                SetError("Folder not found", $"{path} isn't available. Connect the SD card or check that the folder still exists.");
                break;
            case PocketFolderProblem.AccessDenied:
                SetError("Can't read this folder", $"Pockit has no permission to read {path}. Choose another folder or check its permissions.");
                break;
            case PocketFolderProblem.MissingDeviceFile:
                SetError("Not an Analogue Pocket folder", $"{path} has no Analogue_Pocket.json. Choose the top folder of your Pocket's SD card.");
                break;
            case PocketFolderProblem.MissingFolders:
                var missing = string.Join(" and ", check.MissingFolders ?? []);
                SetError("Not an Analogue Pocket folder", $"{path} has no {missing} folder. Choose the top folder of your Pocket's SD card.");
                break;
            case PocketFolderProblem.InvalidDeviceFile:
                SetError("Can't read the Pocket's device file", $"Analogue_Pocket.json in {path} is damaged. Start your device with this SD card to write it again, or choose another folder.");
                break;
        }
    }

    private void SetError(string? title, string? message)
    {
        ErrorTitle = title;
        ErrorMessage = message;
        HasError = title is not null;
    }

    private async Task SaveAsync()
    {
        try
        {
            await _store.SaveAsync(_list);
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning($"Couldn't save recent folders to {_store.FilePath}: {e.Message}");
        }
    }

    private void Rebuild()
    {
        var now = _time.GetLocalNow();
        var availability = _all.ToDictionary(i => i.Path, i => i.IsAvailable, RecentFolderList.PathComparer);
        _all.Clear();
        foreach (var folder in _list.Items)
        {
            var item = new RecentFolderItemViewModel(folder, OpenRecentCommand, RemoveCommand, now);
            if (availability.TryGetValue(item.Path, out var available))
            {
                item.IsAvailable = available;
            }

            _all.Add(item);
        }

        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var query = Query.Trim();
        var selectedPath = SelectedItem?.Path;
        Items.Clear();
        foreach (var item in _all.Where(i => query.Length == 0 || i.Matches(query)))
        {
            Items.Add(item);
        }

        SelectedItem = Items.FirstOrDefault(i => i.Path == selectedPath);
        OnPropertyChanged(nameof(ShowNoResults));
        OnPropertyChanged(nameof(ShowEmpty));
        OnPropertyChanged(nameof(ShowList));
        OnPropertyChanged(nameof(NoResultsText));
    }

    private static string ReadVersion()
    {
        var assembly = Assembly.GetEntryAssembly() ?? typeof(StartViewModel).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? assembly.GetName().Version?.ToString(3) ?? "0.0.0";
        var plus = version.IndexOf('+');
        return "Version " + (plus >= 0 ? version[..plus] : version);
    }
}
