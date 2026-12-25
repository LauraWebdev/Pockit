using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pockit.App.Services;
using Pockit.Core.Camera;
using Pockit.Core.Palettes;
using Pockit.Core.Platforms;
using Pockit.Core.Saves;
using Pockit.Core.Screenshots;
using Pockit.Core.Storage;

namespace Pockit.App.ViewModels;

/// <summary>The Game Boy Camera photos on the card</summary>
public sealed partial class CameraViewModel : SelectionPageViewModel<CameraPhotoViewModel>, IStepBack
{
    private readonly PocketPaths _paths;
    private List<CameraRoll> _rolls = [];

    public CameraViewModel() : this(new PocketPaths(@"E:\"), ScreenshotsViewModel.DesignServices())
    {
        SkipLoading();
        var photos = Enumerable.Range(1, 6)
            .Select(n => new CameraPhoto(n, Enumerable.Range(0, CameraPhoto.Width * CameraPhoto.Height).Select(i => (byte)((i / CameraPhoto.Width / 8 + i % CameraPhoto.Width / 8 + n) % 4)).ToArray()))
            .ToList();
        Show([new CameraRoll(new SaveFile(@"E:\Saves\gb\common\Game Boy Camera (USA, Europe).sav", "gb/common/Game Boy Camera (USA, Europe).sav", DateTimeOffset.Now, CameraSave.Length), photos)], []);
        Rebuild();
    }

    /// <param name="paths">The card</param>
    /// <param name="services">Dialogs and the clipboard</param>
    public CameraViewModel(PocketPaths paths, ScreenshotServices services)
        : base(paths.Root, new NoticeViewModel(services.OpenFolder))
    {
        _paths = paths;
        Library = new CameraLibrary(paths);
        Services = services;
        ExportAll = Choices(ExportAllHeading, []);
        ExportSelection = Choices(ExportSelectionHeading, []);
    }

    public CameraLibrary Library { get; }

    public ScreenshotServices Services { get; }

    [ObservableProperty]
    public partial IReadOnlyList<CameraGroupViewModel> Groups { get; private set; } = [];

    [ObservableProperty]
    public partial int Count { get; private set; }

    [ObservableProperty]
    public partial bool HasSaves { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<CameraPalette> Palettes { get; private set; } = CameraPalette.BuiltIn;

    [ObservableProperty]
    public partial CameraPalette SelectedPalette { get; set; } = CameraPalette.BlackAndWhite;

    [ObservableProperty]
    public partial bool IsExporting { get; private set; }

    [ObservableProperty]
    public partial CameraExportChoices ExportAll { get; private set; }

    [ObservableProperty]
    public partial CameraExportChoices ExportSelection { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsViewing))]
    public partial CameraViewerViewModel? Viewer { get; private set; }

    public bool IsViewing => Viewer is not null;

    public static string CountText(int count) => count == 1 ? "1 photo" : string.Create(CultureInfo.CurrentCulture, $"{count} photos");

    protected override string FolderPath => Library.FolderPath;

    protected override IReadOnlyList<CameraGroupViewModel> SelectionGroups => Groups;

    protected override async Task ReadAsync()
    {
        var (rolls, palettes, platforms) = await Task.Run(async () =>
        {
            var found = await Library.LoadAllAsync();
            IReadOnlyList<PaletteFile> files = [];
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            
            if (found.Count > 0)
            {
                files = await new PaletteLibrary(_paths).LoadAllAsync();
                names = (await PlatformInfo.LoadAllAsync(_paths)).ToDictionary(p => p.Id, p => p.DisplayName, StringComparer.OrdinalIgnoreCase);
            }

            return (found, files, names);
        });

        Show(rolls, palettes, platforms);
        IsErrorOpen = false;
    }

    protected override async Task ReadPageAsync()
    {
        await base.ReadPageAsync();
        CloseViewer();
    }

    protected override void Clear()
    {
        base.Clear();
        _rolls = [];
    }

    [RelayCommand]
    public void Open(CameraPhotoViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        if (IsSelecting)
        {
            item.IsSelected = !item.IsSelected;
            return;
        }

        Viewer = new CameraViewerViewModel(this, Shown, item);
    }

    public void CloseViewer() => Viewer = null;

    public async Task ExportAsync(IReadOnlyList<CameraPhotoViewModel> photos, ScreenshotExportSize size)
    {
        if (photos.Count == 0 || await Services.Dialogs.PickExportFolderAsync() is not { } folder)
        {
            return;
        }

        IsExporting = true;
        try
        {
            await WriteAsync(photos, size, folder);
            Notice.Show($"Exported {CountText(photos.Count)}", $"They're in {folder}.", folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowError("Can't export the photos", $"Pockit couldn't save them to {folder}. {e.Message}");
        }
        finally
        {
            IsExporting = false;
        }
    }

    public async Task CopyAsync(IReadOnlyList<CameraPhotoViewModel> photos)
    {
        try
        {
            if (photos.Count == 1)
            {
                await Services.CopyPicture(CameraPictures.Render(photos[0].Photo, SelectedPalette.Shades, ScreenshotExportSize.PocketDisplay));
                Notice.Show("Copied", "Paste the photo into any app.");
            }
            else if (photos.Count > 1)
            {
                var folder = Path.Combine(Path.GetTempPath(), "Pockit", "Camera");
                Directory.CreateDirectory(folder);
                await Services.CopyFiles(await WriteAsync(photos, ScreenshotExportSize.PocketDisplay, folder));
                Notice.Show($"Copied {CountText(photos.Count)}", "Paste them into a folder.");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowError("Can't copy", $"Pockit couldn't prepare the photos. {e.Message}");
        }
    }

    public bool StepBack()
    {
        if (IsViewing)
        {
            CloseViewer();
            return true;
        }

        if (IsSelecting)
        {
            ClearSelection();
            return true;
        }

        return false;
    }

    public override void ResetView()
    {
        ClearSelection();
        CloseViewer();
    }

    protected override void OnSelected()
    {
        CopySelectedCommand.NotifyCanExecuteChanged();
        ExportSelection = Choices(ExportSelectionHeading, Selected);
    }

    protected override void Rebuild()
    {
        Groups = _rolls
            .Select(roll => new CameraGroupViewModel(roll, All.Where(i => i.Roll == roll).ToList()))
            .Where(g => g.Items.Count > 0)
            .ToList();
        Count = All.Count;
        HasSaves = _rolls.Count > 0;
        ExportAll = Choices(ExportAllHeading, All);
        UpdateShown();
    }

    internal CameraExportChoices Choices(Func<int, string> heading, IReadOnlyList<CameraPhotoViewModel> photos) => new(heading(photos.Count), photos, ExportAsync);

    [RelayCommand(CanExecute = nameof(IsSelecting))]
    private Task CopySelectedAsync() => CopyAsync(Selected);

    [RelayCommand]
    private async Task CustomColorsAsync()
    {
        var colors = new CameraColorsViewModel(SelectedPalette.Shades, (Viewer?.Current ?? All.FirstOrDefault())?.Photo);
        if (await Services.Dialogs.EditColorsAsync(colors))
        {
            SelectedPalette = CameraPalette.Custom(colors.Shades);
        }
    }

    partial void OnSelectedPaletteChanged(CameraPalette value)
    {
        foreach (var item in All)
        {
            item.Repaint();
        }
    }

    private void Show(IReadOnlyList<CameraRoll> rolls, IReadOnlyList<PaletteFile> palettes, Dictionary<string, string>? platforms = null)
    {
        _rolls = rolls.ToList();
        SetItems(rolls.SelectMany(roll => roll.Photos.Select(photo =>
            new CameraPhotoViewModel(this, roll, photo, PlatformLabel.Of(platforms?.GetValueOrDefault(roll.Save.PlatformId), roll.Save.PlatformId)))));
        Palettes =
        [
            .. CameraPalette.BuiltIn,
            .. palettes.Where(p => p.Palette is not null)
                .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(p => new CameraPalette(p.Name, p.Palette!.Background, CameraPaletteKind.Card)),
        ];
    }

    private Task<List<string>> WriteAsync(IReadOnlyList<CameraPhotoViewModel> photos, ScreenshotExportSize size, string folder)
    {
        var shades = SelectedPalette.Shades;
        return Task.Run(() =>
        {
            var paths = new List<string>(photos.Count);
            foreach (var item in photos)
            {
                var path = Path.Combine(folder, CameraLibrary.ExportFileName(item.Roll.Save, item.Photo));
                CameraPictures.Export(item.Photo, shades, size, path);
                paths.Add(path);
            }

            return paths;
        });
    }

    private static string ExportAllHeading(int count) => count == 1 ? "Export 1 photo at" : string.Create(CultureInfo.CurrentCulture, $"Export all {count} photos at");

    private static string ExportSelectionHeading(int count) => $"Export {CountText(count)} at";
}
