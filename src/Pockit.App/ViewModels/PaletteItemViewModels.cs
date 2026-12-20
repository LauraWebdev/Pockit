using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Pockit.App.Services;
using Pockit.Core.Palettes;

namespace Pockit.App.ViewModels;

public abstract partial class PaletteCardViewModel(string relativePath, GbPalette? palette) : ViewModelBase
{
    private Bitmap? _picture;

    public string RelativePath { get; protected set; } = relativePath;

    public string Name => PaletteLibrary.NameOf(RelativePath);

    public string Folder => PaletteLibrary.FolderOf(RelativePath);

    public bool Matches(string search) => Name.Contains(search, StringComparison.CurrentCultureIgnoreCase) || Folder.Contains(search, StringComparison.CurrentCultureIgnoreCase);

    public GbPalette? Palette { get; protected set; } = palette;

    public bool HasPalette => Palette is not null;

    public string Caption => CaptionOf(Palette);

    public Bitmap? Picture => Palette is null ? null : _picture ??= PalettePictures.Render(Palette);

    public static string CaptionOf(GbPalette? palette) => palette switch
    {
        null => "Can't be read",
        { IsSingleSet: true } => "1 color set",
        _ => string.Create(CultureInfo.CurrentCulture, $"{palette.SetCount} color sets"),
    };

    protected void Show(string relativePath, GbPalette? palette)
    {
        RelativePath = relativePath;
        Palette = palette;
        _picture = null;
        OnPropertyChanged(string.Empty);
    }
}

public sealed partial class PaletteItemViewModel(PaletteFile file) : PaletteCardViewModel(file.RelativePath, file.Palette)
{
    public PaletteFile File { get; private set; } = file;

    public PalettesViewModel? Owner { get; init; }

    public bool IsBroken => File.Palette is null;

    public string Tooltip => IsBroken ? $"{File.RelativePath} isn't a palette file" : File.RelativePath;

    public void Update(PaletteFile file)
    {
        File = file;
        Show(file.RelativePath, file.Palette);
    }
}

public sealed partial class CommunityPaletteViewModel(CommunityPalette palette, bool isOnCard) : PaletteCardViewModel(palette.RelativePath, palette.Palette)
{
    public CommunityPalette Community { get; } = palette;

    public GetPalettesViewModel? Owner { get; init; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAdd))]
    public partial bool IsOnCard { get; set; } = isOnCard;

    public bool CanAdd => !IsOnCard;
}

public sealed partial class PaletteGroupViewModel(string title, int count, ICommand? addAll = null) : ViewModelBase
{
    public string Title { get; } = title;

    public int Count { get; } = count;

    public ICommand? AddAll { get; } = addAll;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AddAllText), nameof(CanAddAll))]
    public partial int MissingCount { get; set; }

    public bool HasAddAll => AddAll is not null;

    public bool CanAddAll => MissingCount > 0;

    public string AddAllText => MissingCount switch
    {
        0 => "All on card",
        1 => "Add 1",
        var n => string.Create(CultureInfo.CurrentCulture, $"Add all {n}"),
    };
}

public sealed record PaletteCardRowViewModel(IReadOnlyList<PaletteCardViewModel> Cards);

public static class PaletteRows
{
    public const double CardWidth = 184;

    public const double CardSpacing = 12;

    /// <summary>How many cards fit next to each other</summary>
    public static int ColumnsFor(double width) => Math.Max(1, (int)((width + CardSpacing) / (CardWidth + CardSpacing)));

    /// <param name="cards">Sorted cards</param>
    /// <param name="group">Makes the heading of a folder</param>
    public static List<object> Build<T>(IEnumerable<T> cards, int columns, Func<string, IReadOnlyList<T>, PaletteGroupViewModel>? group)
        where T : PaletteCardViewModel
    {
        var items = new List<object>();
        if (group is null)
        {
            items.AddRange(cards.Chunk(columns).Select(chunk => new PaletteCardRowViewModel(chunk)));
            return items;
        }

        foreach (var folder in cards
                     .GroupBy(c => c.Folder, StringComparer.CurrentCultureIgnoreCase)
                     .OrderBy(g => g.Key.Length == 0)
                     .ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
        {
            var list = folder.ToList();
            items.Add(group(folder.Key, list));
            items.AddRange(list.Chunk(columns)
                 .Select(chunk => new PaletteCardRowViewModel(chunk)));
        }

        return items;
    }
}
