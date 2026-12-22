using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pockit.App.Services;
using Pockit.Core.Images;
using Pockit.Core.Platforms;

namespace Pockit.App.ViewModels;

/// <summary>The detail page of a platform</summary>
public sealed partial class PlatformDetailViewModel : ViewModelBase, IUnsavedChanges
{
    private readonly PlatformsViewModel _owner;
    private bool _showing;
    private bool _gamesLoaded;

    public PlatformDetailViewModel() : this(new PlatformsViewModel(), new PlatformInfo("snes", "Super Nintendo", "Console", "Nintendo", 1990))
    {
        GamesText = "214";
        SizeText = "412 MB";
        Extensions.Add(".sfc");
        Extensions.Add(".smc");
        HasCores = true;
    }

    public PlatformDetailViewModel(PlatformsViewModel owner, PlatformInfo platform)
    {
        _owner = owner;
        Platform = platform;
        ShowPlatform();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title), nameof(Subtitle), nameof(IsArchived), nameof(ArchivedMessage))]
    public partial PlatformInfo Platform { get; private set; }

    public string Id => Platform.Id;

    public string Title => Platform.DisplayName;

    public string Subtitle => string.Join(" · ", new[] { Platform.Manufacturer, Platform.Year?.ToString(CultureInfo.CurrentCulture), Platform.Id }.Where(s => !string.IsNullOrWhiteSpace(s)));

    public bool IsArchived => Platform.IsArchived;

    public string ArchivedMessage => $"{Title} games still play from the core's own menu entry, and nothing on the SD card is removed.";

    public ObservableCollection<CoreTagViewModel> Tags { get; } = [];

    [ObservableProperty]
    public partial Bitmap? Banner { get; private set; }

    public NoticeViewModel Notice => _owner.Notice;

    [ObservableProperty]
    public partial bool IsErrorOpen { get; set; }

    [ObservableProperty]
    public partial string? ErrorTitle { get; private set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; private set; }

    // Games

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoCores), nameof(CanRemove))]
    [NotifyCanExecuteChangedFor(nameof(OpenGamesFolderCommand), nameof(RemoveCommand))]
    public partial bool HasCores { get; private set; }

    public bool HasNoCores => !HasCores;

    [ObservableProperty]
    public partial string? GamesText { get; private set; }

    [ObservableProperty]
    public partial string? SizeText { get; private set; }

    public ObservableCollection<string> Extensions { get; } = [];

    public ObservableCollection<GameFolderViewModel> Folders { get; } = [];

    public ObservableCollection<PlatformCoreViewModel> Cores { get; } = [];

    public string CoresCountText => Cores.Count.ToString(CultureInfo.CurrentCulture);

    // In the Pocket menu

    public bool IsShownOnPocket
    {
        get => !Platform.IsArchived;
        set
        {
            if (value != IsShownOnPocket)
            {
                SetArchived(!value);
            }
        }
    }

    // Details

    public IReadOnlyList<string> Categories => _owner.KnownCategories;

    [ObservableProperty]
    public partial string? Name { get; set; }

    [ObservableProperty]
    public partial string? Category { get; set; }

    [ObservableProperty]
    public partial string? Manufacturer { get; set; }

    [ObservableProperty]
    public partial string? Year { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(DiscardCommand))]
    public partial bool IsDirty { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool HasYearError { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool HasNameError { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool HasCategoryError { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool HasManufacturerError { get; private set; }

    public string TooLongText { get; } = $"Use up to {PlatformInfo.MaxTextLength} characters";

    public bool CanSave => IsDirty && !HasYearError && !HasNameError && !HasCategoryError && !HasManufacturerError;

    public bool CanRemove => !HasCores;

    public async Task LoadAsync()
    {
        Banner = await _owner.Services.Images.GetPlatformAsync(_owner.Paths, Id);
        try
        {
            ShowGames(await _owner.GamesOf(Id));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowError("Can't read the card", $"Pockit couldn't read the games of {Title}. Check that the card is inserted.");
        }
    }

    [RelayCommand(CanExecute = nameof(HasCores))]
    private Task OpenGamesFolderAsync()
    {
        var folder = Folders.FirstOrDefault()?.Folder.RelativePath;
        return OpenAsync(folder is null ? Path.Combine(_owner.Paths.Assets, Id) : _owner.Paths.Resolve(folder));
    }

    [RelayCommand]
    private Task OpenPlatformsFolderAsync() => OpenAsync(IsArchived ? _owner.Paths.ArchivedPlatforms : _owner.Paths.Platforms);

    [RelayCommand(CanExecute = nameof(CanRemove))]
    private async Task RemoveAsync()
    {
        if (!await _owner.Services.Dialogs.ConfirmAsync($"Remove {Title}?", $"No installed core uses {Title}. Pockit deletes its platform file. Its games, saves and image stay on the card.", "Remove"))
        {
            return;
        }

        try
        {
            Platform.Delete(_owner.Paths);
            _owner.Remove(Id);
            _owner.Host?.CloseSubPage(this);
            Notice.Show($"Removed {Title}", "Its games, saves and image stay on the card.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowCardError();
        }
    }

    [RelayCommand]
    private async Task ImportImageAsync()
    {
        if (await _owner.Services.Dialogs.PickPictureAsync() is not { } path)
        {
            return;
        }

        Bitmap picture;
        try
        {
            picture = await Task.Run(() => PlatformPictures.OpenGreyscale(path));
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            ShowError("Can't open the picture", $"{Path.GetFileName(path)} can't be opened. Choose a PNG or JPG picture.");
            return;
        }

        var crop = new ImageCropViewModel(Title, picture);
        if (await _owner.Services.Dialogs.CropAsync(crop))
        {
            await WriteImageAsync(crop.Result());
        }
    }

    [RelayCommand]
    private async Task FromImagePackAsync()
    {
        var picker = new PackImagePickerViewModel(Title, Banner);
        _ = picker.LoadAsync(_owner.Services.Packs, _owner.GetPacksAsync(), Id);
        if (await _owner.Services.Dialogs.ChooseImageAsync(picker) && picker.Selected?.Pocket is { } image)
        {
            await WriteImageAsync(image);
        }
    }

    [RelayCommand]
    private async Task FromDataPackAsync()
    {
        var picker = new PackDataPickerViewModel(Platform);
        _ = picker.LoadAsync(_owner.Services.Packs, _owner.GetPacksAsync());
        if (await _owner.Services.Dialogs.ChooseDataAsync(picker) && picker.Result is { } result)
        {
            // Fills the form, Save writes it
            ShowFields(result);
        }
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task SaveAsync() => SaveAsync(Platform with { Name = Name?.Trim(), Category = Category?.Trim(), Manufacturer = Manufacturer?.Trim(), Year = ParseYear(Year) });

    [RelayCommand(CanExecute = nameof(IsDirty))]
    private void Discard() => ShowPlatform();

    [RelayCommand]
    private Task OpenFolderAsync(GameFolderViewModel? folder) => folder is null ? Task.CompletedTask : OpenAsync(_owner.Paths.Resolve(folder.Path));

    [RelayCommand]
    private Task OpenCoreAsync(PlatformCoreViewModel? core) => core is null ? Task.CompletedTask : _owner.OpenCoreAsync(core.Id, core.Title);

    partial void OnNameChanged(string? value) => UpdateDirty();

    partial void OnCategoryChanged(string? value) => UpdateDirty();

    partial void OnManufacturerChanged(string? value) => UpdateDirty();

    partial void OnYearChanged(string? value) => UpdateDirty();

    partial void OnIsDirtyChanged(bool value) => OnPropertyChanged(nameof(CanSave));

    partial void OnHasYearErrorChanged(bool value) => OnPropertyChanged(nameof(CanSave));

    partial void OnHasNameErrorChanged(bool value) => OnPropertyChanged(nameof(CanSave));

    partial void OnHasCategoryErrorChanged(bool value) => OnPropertyChanged(nameof(CanSave));

    partial void OnHasManufacturerErrorChanged(bool value) => OnPropertyChanged(nameof(CanSave));

    private async Task SaveAsync(PlatformInfo changed)
    {
        try
        {
            await changed.SaveAsync(_owner.Paths);
            Platform = changed;
            ShowPlatform();
            _owner.Update(changed);
            _owner.Host?.RenameSubPage(this, Title);
            IsErrorOpen = false;
            Notice.Show("Saved", $"The details of {Title} are on the card.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            ShowCardError();
        }
    }

    private void SetArchived(bool archived)
    {
        try
        {
            Platform = Platform.MoveTo(_owner.Paths, archived);
            _owner.Update(Platform);
            IsErrorOpen = false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowCardError();
        }

        OnPropertyChanged(nameof(IsShownOnPocket));
        ShowTags();
    }

    private async Task WriteImageAsync(PocketImage image)
    {
        try
        {
            await image.SaveAsync(_owner.Paths.PlatformImage(Id));
            _owner.Services.Images.ForgetPlatform(_owner.Paths, Id);
            Banner = await _owner.Services.Images.GetPlatformAsync(_owner.Paths, Id);
            _owner.Update(Platform);
            IsErrorOpen = false;
            Notice.Show("Saved the image", $"Your Pocket shows it for {Title}.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowCardError();
        }
    }

    private async Task OpenAsync(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            await _owner.Services.OpenFolder(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowCardError();
        }
    }

    private void ShowPlatform()
    {
        _showing = true;
        ShowFields(Platform);
        _showing = false;
        UpdateDirty();
        ShowTags();
    }

    private void ShowTags()
    {
        Tags.Clear();
        if (!string.IsNullOrWhiteSpace(Platform.Category))
        {
            Tags.Add(new CoreTagViewModel(Platform.Category, TagKind.Neutral));
        }

        if (IsArchived)
        {
            Tags.Add(new CoreTagViewModel("Archived", TagKind.Neutral));
        }

        if (_gamesLoaded && !HasCores)
        {
            Tags.Add(new CoreTagViewModel("No core", TagKind.Caution));
        }
    }

    private void ShowGames(PlatformGames games)
    {
        HasCores = games.HasCores;
        GamesText = games.GameCount.ToString("N0", CultureInfo.CurrentCulture);
        SizeText = games.Bytes > 0 ? MainViewModel.FormatBytes(games.Bytes) : "Empty";

        Extensions.Clear();
        foreach (var extension in games.Extensions)
        {
            Extensions.Add("." + extension);
        }

        Folders.Clear();
        foreach (var folder in games.Folders)
        {
            var who = folder.CoreId is null ? $"Shared by all {Title} cores" : $"Only for {folder.CoreId}";
            var size = folder.Bytes > 0 ? MainViewModel.FormatBytes(folder.Bytes) : "empty";
            Folders.Add(new GameFolderViewModel(folder, $"{who} · {PlatformRowViewModel.FormatGames(folder.GameCount)} · {size}", OpenFolderCommand));
        }

        Cores.Clear();
        foreach (var core in games.Cores)
        {
            Cores.Add(new PlatformCoreViewModel(core, core.Core.Metadata.Shortname ?? core.Core.Name, OpenCoreCommand));
        }

        OnPropertyChanged(nameof(CoresCountText));
        _gamesLoaded = true;
        ShowTags();
    }

    private void UpdateDirty()
    {
        if (_showing)
        {
            return;
        }

        var year = ParseYear(Year);
        HasYearError = !string.IsNullOrWhiteSpace(Year) && year is null;
        HasNameError = !PlatformInfo.FitsTextLimit(Name);
        HasCategoryError = !PlatformInfo.FitsTextLimit(Category);
        HasManufacturerError = !PlatformInfo.FitsTextLimit(Manufacturer);
        IsDirty = !Same(Name, Platform.Name) || !Same(Category, Platform.Category) || !Same(Manufacturer, Platform.Manufacturer) || (HasYearError ? Year?.Trim() : year?.ToString(CultureInfo.InvariantCulture)) != Platform.Year?.ToString(CultureInfo.InvariantCulture);
    }

    private void ShowFields(PlatformInfo platform)
    {
        Name = platform.Name;
        Category = platform.Category;
        Manufacturer = platform.Manufacturer;
        Year = platform.Year?.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>A four-digit year, <see langword="null"/> when empty or not a year</summary>
    private static int? ParseYear(string? text) => int.TryParse(text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var year) && year is >= 1000 and <= 9999 ? year : null;

    private static bool Same(string? a, string? b) => string.Equals(a?.Trim() ?? "", b?.Trim() ?? "", StringComparison.Ordinal);

    private void ShowError(string title, string message)
    {
        ErrorTitle = title;
        ErrorMessage = message;
        IsErrorOpen = true;
    }

    private void ShowCardError() =>
        ShowError("Can't write to the card", $"Pockit couldn't change files on {_owner.Paths.Root}. Check that the card is inserted and isn't write-protected.");
}
