using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pockit.Core.Screenshots;
using Pockit.Core.Storage;

namespace Pockit.App.ViewModels;

/// <summary>What the Screenshots page needs</summary>
/// <param name="Time">For the date groups</param>
public sealed record ScreenshotServices(TimeProvider Time);

public sealed partial class ScreenshotsViewModel : ViewModelBase
{
    private List<ScreenshotItemViewModel> _items = [];
    private List<ScreenshotGroupViewModel> _groups = [];
    private Task? _firstLoad;

    public ScreenshotsViewModel() : this(new PocketPaths(@"E:\"), DesignServices())
    {
        _firstLoad = Task.CompletedTask;
        var now = DateTimeOffset.Now;
        _items =
        [
            Item(new Screenshot(@"E:\Memories\Screenshots\1.png", now.AddHours(-1), 4096, 160, 144, 1600, 1440,
                new ScreenshotMetadata("Spiritualized", "GB", "Pokémon Gold.gbc", "Game Boy"))),
            Item(new Screenshot(@"E:\Memories\Screenshots\2.png", now.AddDays(-1), 8192, 256, 224, 1600, 1400,
                new ScreenshotMetadata("agg23", "SNES", "Super Metroid.sfc", "Super Nintendo"))),
            Item(new Screenshot(@"E:\Memories\Screenshots\3.png", now.AddDays(-40), 8192, 240, 160, 1600, 1067,
                new ScreenshotMetadata("Spiritualized", "GBA", "Metroid Fusion.gba", "Game Boy Advance"))),
        ];
        Rebuild();
    }

    /// <param name="paths">The card</param>
    /// <param name="services">The clock</param>
    public ScreenshotsViewModel(PocketPaths paths, ScreenshotServices services)
    {
        Library = new ScreenshotLibrary(paths);
        Services = services;
    }

    public ScreenshotLibrary Library { get; }

    public ScreenshotServices Services { get; }

    public IReadOnlyList<ScreenshotItemViewModel> All => _items;

    public IReadOnlyList<ScreenshotItemViewModel> Shown { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<object> Items { get; private set; } = [];

    [ObservableProperty]
    public partial double AvailableWidth { get; set; } = 1000;

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    // Message bars

    [ObservableProperty]
    public partial bool IsErrorOpen { get; set; }

    [ObservableProperty]
    public partial string? ErrorTitle { get; private set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; private set; }

    public static string CountText(int count) => count == 1 ? "1 screenshot" : string.Create(CultureInfo.CurrentCulture, $"{count} screenshots");

    public Task EnsureLoadedAsync() => _firstLoad ??= LoadAsync();

    /// <summary>Reads the screenshots</summary>
    [RelayCommand]
    public async Task LoadAsync()
    {
        if (IsLoading)
        {
            return;
        }

        IsLoading = true;
        try
        {
            try
            {
                var screenshots = await Task.Run(() => Library.LoadAllAsync());
                _items = screenshots.Select(Item).ToList();
                IsErrorOpen = false;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _items = [];
                ShowError("Can't read the card", $"Pockit couldn't read {Library.FolderPath}. Check that the card is inserted.");
            }

            Rebuild();
        }
        finally
        {
            IsLoading = false;
        }
    }

    internal void ShowError(string title, string message)
    {
        ErrorTitle = title;
        ErrorMessage = message;
        IsErrorOpen = true;
    }

    internal DateTimeOffset Local(DateTimeOffset time) => TimeZoneInfo.ConvertTime(time, Services.Time.LocalTimeZone);

    partial void OnIsLoadingChanged(bool value) => IsEmpty = _items.Count == 0 && !value;

    partial void OnAvailableWidthChanged(double value) => Layout();

    private static ScreenshotItemViewModel Item(Screenshot screenshot) => new(screenshot);

    private void Rebuild()
    {
        var list = _items.OrderByDescending(i => i.Screenshot.TakenAt).ToList();

        var today = Services.Time.GetLocalNow().Date;
        foreach (var item in list)
        {
            var taken = Local(item.Screenshot.TakenAt);
            var time = taken.Date == today || taken.Date == today.AddDays(-1) ? taken.ToString("t", CultureInfo.CurrentCulture) : taken.ToString("d", CultureInfo.CurrentCulture);
            item.Caption = item.Platform.Length > 0 ? $"{item.Platform} · {time}" : time;
        }

        _groups = DateGroups(list, today).Select(g => new ScreenshotGroupViewModel(g.Key, g.ToList())).ToList();

        Shown = _groups.SelectMany(g => g.Items).ToList();
        IsEmpty = _items.Count == 0 && !IsLoading;
        Layout();
    }

    private void Layout()
    {
        var items = new List<object>();
        foreach (var group in _groups)
        {
            items.Add(group);
            items.AddRange(ScreenshotRows.Build(group.Items, AvailableWidth));
        }

        Items = items;
    }

    private IEnumerable<IGrouping<string, ScreenshotItemViewModel>> DateGroups(List<ScreenshotItemViewModel> items, DateTime today)
    {
        var groups = items.GroupBy(i => DateTitle(Local(i.Screenshot.TakenAt), today));
        return groups.OrderByDescending(g => g.Max(i => i.Screenshot.TakenAt));
    }

    private static string DateTitle(DateTimeOffset taken, DateTime today) => taken.Date == today ? "Today" : taken.Date == today.AddDays(-1) ? "Yesterday" : taken.ToString("MMMM yyyy", CultureInfo.CurrentCulture);

    private static ScreenshotServices DesignServices() => new(TimeProvider.System);
}
