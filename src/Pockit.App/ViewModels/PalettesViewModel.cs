using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pockit.App.Services;
using Pockit.Core.Palettes;
using Pockit.Core.Storage;

namespace Pockit.App.ViewModels;

/// <summary>What the Palettes pages need</summary>
/// <param name="OpenFolder">Opens the file manager</param>
public sealed record PaletteServices(IPaletteDialogs Dialogs, Func<string, Task> OpenFolder);

public sealed partial class PalettesViewModel : ViewModelBase
{
    private List<PaletteItemViewModel> _items = [];
    private Task? _firstLoad;

    public PalettesViewModel() : this(new PocketPaths(@"E:\"), DesignServices())
    {
        _firstLoad = Task.CompletedTask;
        _items =
        [
            Item(new PaletteFile("Classic/DMG Classic.pal", GbPalette.Classic, DateTimeOffset.Now)),
            Item(new PaletteFile("Classic/Pocket Grey.pal", GbPalette.Grays, DateTimeOffset.Now)),
            Item(new PaletteFile("Campfire.pal", GbPalette.Classic with { Sprites1 = GbPalette.Grays.Background }, DateTimeOffset.Now)),
        ];
        Rebuild();
    }

    /// <param name="paths">The card</param>
    /// <param name="services">Clients and dialogs</param>
    public PalettesViewModel(PocketPaths paths, PaletteServices services)
    {
        Library = new PaletteLibrary(paths);
        Services = services;
    }

    public PaletteLibrary Library { get; }

    public PaletteServices Services { get; }

    public IPageHost? Host { get; set; }

    public IReadOnlyList<PaletteItemViewModel> All => _items;

    [ObservableProperty]
    public partial IReadOnlyList<object> Items { get; private set; } = [];

    [ObservableProperty]
    public partial int Columns { get; set; } = 5;

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPalettes))]
    public partial bool IsEmpty { get; private set; }

    public bool HasPalettes => !IsEmpty;

    // Message bars

    [ObservableProperty]
    public partial bool IsInfoOpen { get; set; } = true;

    [ObservableProperty]
    public partial bool IsErrorOpen { get; set; }

    [ObservableProperty]
    public partial string? ErrorTitle { get; private set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; private set; }

    public Task EnsureLoadedAsync() => _firstLoad ??= LoadAsync();

    /// <summary>Reads the palettes from the card</summary>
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
                var files = await Task.Run(() => Library.LoadAllAsync());
                _items = files.Select(Item).ToList();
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

    /// <returns><see langword="true"/> when the palette is deleted</returns>
    public async Task<bool> DeleteAsync(PaletteFile file)
    {
        if (!await Services.Dialogs.ConfirmAsync($"Delete {file.Name}?",
                $"Pockit deletes {Library.RelativeFolderPath}/{file.RelativePath} from the card. You can't undo this.", "Delete"))
        {
            return false;
        }

        try
        {
            Library.Delete(file.RelativePath);
            _items.RemoveAll(i => i.RelativePath.Equals(file.RelativePath, StringComparison.OrdinalIgnoreCase));
            IsErrorOpen = false;
            Rebuild();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ShowCardError();
            return false;
        }
    }

    public async Task ShowInFolderAsync(PaletteFile file)
    {
        try
        {
            await Services.OpenFolder(Path.GetDirectoryName(Library.FullPath(file.RelativePath))!);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ShowCardError();
        }
    }

    internal void ShowError(string title, string message)
    {
        ErrorTitle = title;
        ErrorMessage = message;
        IsErrorOpen = true;
    }

    internal void ShowCardError() => ShowError("Can't write to the card", $"Pockit couldn't change files on {Library.Paths.Root}. Check that the card is inserted and isn't write-protected.");

    // Commands

    [RelayCommand]
    private Task ShowInFolderAsync(PaletteItemViewModel? item) => item is null ? Task.CompletedTask : ShowInFolderAsync(item.File);

    [RelayCommand]
    private Task DeleteAsync(PaletteItemViewModel? item) => item is null ? Task.CompletedTask : DeleteAsync(item.File);

    partial void OnIsLoadingChanged(bool value) => IsEmpty = _items.Count == 0 && !value;

    partial void OnColumnsChanged(int value) => Rebuild();

    private PaletteItemViewModel Item(PaletteFile file) => new(file) { Owner = this };

    private void Rebuild()
    {
        var sorted = _items.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        Items = PaletteRows.Build(sorted, Columns, (folder, cards) => new PaletteGroupViewModel(folder.Length == 0 ? PaletteFolderOption.NoFolderTitle : folder, cards.Count));
        IsEmpty = _items.Count == 0 && !IsLoading;
    }

    private static PaletteServices DesignServices()
    {
        return new PaletteServices(new NoDialogs(), _ => Task.CompletedTask);
    }

    private sealed class NoDialogs : IPaletteDialogs
    {
        public Task<bool> ConfirmAsync(string title, string message, string action) => Task.FromResult(false);
    }
}
