using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Pockit.App.Services;
using Pockit.Core.SaveStates;

namespace Pockit.App.ViewModels;

public sealed partial class MemoryItemViewModel(SaveState state) : ViewModelBase
{
    public const string Cartridge = "Cartridge";
    public const string UnknownPlatform = "Unknown platform";

    public const double PictureHeight = 216;
    public const double DetailsWidth = 279;

    private Task<Bitmap?>? _load;
    private Bitmap? _picture;
    private bool _canRead = state.HasPicture;

    public SaveState State { get; } = state;

    public MemoriesViewModel? Owner { get; init; }

    public string Game => State.Game;

    public string Platform => State.Platform.Length > 0 ? State.Platform : UnknownPlatform;

    public string Core => State.CoreId ?? Cartridge;

    public string CoreText => State.CoreVersion is { } version ? $"{Core} {version}" : Core;

    public double Aspect => State is { AspectWidth: > 0, AspectHeight: > 0 } ? (double)State.AspectWidth / State.AspectHeight : 10.0 / 9;

    public double Width => Math.Clamp(Math.Round(PictureHeight * Aspect), 160, 400);

    public double Height => PictureHeight;

    public double DetailsHeight => Math.Round(DetailsWidth / Aspect);

    public string SavedText => (Owner?.Local(State.SavedAt) ?? State.SavedAt).ToString("f", CultureInfo.CurrentCulture);

    public string SizeText => MainViewModel.FormatBytes(State.Size);

    public bool IsBroken => !_canRead;

    public string Tooltip => IsBroken ? $"{State.FileName} isn't a memory Pockit can read" : Game;

    [ObservableProperty]
    public partial string Caption { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial bool IsShown { get; set; }

    public Bitmap? Picture
    {
        get
        {
            _ = LoadPictureAsync();
            return _picture;
        }
    }

    public Task<Bitmap?> LoadPictureAsync() => _load ??= ReadPictureAsync();

    partial void OnIsSelectedChanged(bool value) => Owner?.OnSelectionChanged();

    private async Task<Bitmap?> ReadPictureAsync()
    {
        if (!_canRead)
        {
            return null;
        }

        try
        {
            var pixels = await Task.Run(() => SaveStateLibrary.ReadPictureAsync(State));
            _picture = pixels is null ? null : SaveStatePictures.FromPixels(pixels);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _picture = null;
        }

        if (_picture is null)
        {
            _canRead = false;
            OnPropertyChanged(nameof(IsBroken));
            OnPropertyChanged(nameof(Tooltip));
        }

        OnPropertyChanged(nameof(Picture));
        return _picture;
    }
}

/// <summary>Memories group</summary>
/// <param name="title">Empty when not grouped</param>
/// <param name="used">Used count per group</param>
public sealed partial class MemoryGroupViewModel(string title, string? subtitle, IReadOnlyList<MemoryItemViewModel> items, int? used = null) : ViewModelBase
{
    public string Title { get; } = title;

    public bool HasTitle => Title.Length > 0;

    public string? Subtitle { get; } = subtitle;

    public bool HasSubtitle => !string.IsNullOrEmpty(Subtitle);

    public IReadOnlyList<MemoryItemViewModel> Items { get; } = items;

    public string CountText => MemoriesViewModel.CountText(Items.Count);

    public bool HasSlots => used is not null;

    public bool HasNoSlots => used is null;

    public int UsedSlots => used ?? 0;

    public string SlotText => string.Create(CultureInfo.CurrentCulture, $"{UsedSlots} of {SaveState.SlotLimit} slots");

    public bool IsFull => UsedSlots >= SaveState.SlotLimit;

    public bool? IsChecked
    {
        get => Items.All(i => i.IsSelected) ? true : Items.Any(i => i.IsSelected) ? null : false;
        set
        {
            var select = Items.Any(i => !i.IsSelected);
            foreach (var item in Items)
            {
                item.IsSelected = select;
            }

            OnPropertyChanged();
        }
    }

    public void Refresh() => OnPropertyChanged(nameof(IsChecked));
}
