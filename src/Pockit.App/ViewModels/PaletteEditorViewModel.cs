using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pockit.App.Services;
using Pockit.Core.Palettes;

namespace Pockit.App.ViewModels;

/// <summary>One color of a layer</summary>
public sealed partial class PaletteSwatchViewModel : ViewModelBase
{
    private static readonly string[] ShadeNames = ["lightest", "light", "dark", "darkest"];

    private bool _showing;

    public PaletteSwatchViewModel(PaletteLayerRowViewModel row, int shade, Color color)
    {
        Row = row;
        Shade = shade;
        Show(color);
    }

    public PaletteLayerRowViewModel Row { get; }

    public int Shade { get; }

    public string Label => Row.IsScreenOff ? Row.Name : $"{Row.Name}, {ShadeNames[Shade]}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Brush), nameof(Hex), nameof(Tooltip))]
    public partial Color Color { get; private set; }

    public IBrush Brush => new SolidColorBrush(Color);

    public string Hex => Color.ToRgb().Hex;

    public string Tooltip => $"{Label}: {Hex}";

    [ObservableProperty]
    public partial HsvColor Hsv { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HexError), nameof(HasHexError))]
    public partial string? HexText { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHexError))]
    public partial string? HexError { get; private set; }

    public bool HasHexError => HexError is not null;

    public IReadOnlyList<PaletteColorChoice> PaletteColors => Row.Editor.ColorChoices;

    public void Show(Color color)
    {
        _showing = true;
        Color = color;
        if (Hsv.ToRgb() != color)
        {
            Hsv = color.ToHsv();
        }

        HexText = Hex;
        HexError = null;
        _showing = false;
    }

    /// <summary>Reads the hex field</summary>
    /// <param name="text">The text of the field</param>
    [RelayCommand]
    public void CommitHex(string? text)
    {
        if (text is not null)
        {
            _showing = true;
            HexText = text;
            _showing = false;
        }

        if (RgbColor.TryParse(HexText, out var rgb))
        {
            Set(rgb.ToColor());
        }
        else
        {
            HexError = "Enter a color like #8BAC0F.";
        }
    }

    [RelayCommand]
    private void Pick(PaletteColorChoice? choice)
    {
        if (choice is not null)
        {
            Set(choice.Color);
        }
    }

    public void RefreshChoices() => OnPropertyChanged(nameof(PaletteColors));

    partial void OnHsvChanged(HsvColor value)
    {
        if (!_showing)
        {
            Set(value.ToRgb(), keepHsv: true);
        }
    }

    partial void OnHexTextChanged(string? value)
    {
        if (!_showing)
        {
            CommitHex(null);
        }
    }

    private void Set(Color color, bool keepHsv = false)
    {
        color = Color.FromRgb(color.R, color.G, color.B);
        if (!keepHsv)
        {
            _showing = true;
            Hsv = color.ToHsv();
            _showing = false;
        }

        Row.Editor.SetColor(Row, Shade, color);
    }
}

public sealed record PaletteColorChoice(Color Color)
{
    public IBrush Brush { get; } = new SolidColorBrush(Color);

    public string Hex => Color.ToRgb().Hex;
}

/// <summary>A layer of the palette</summary>
public sealed partial class PaletteLayerRowViewModel : ViewModelBase
{
    public PaletteLayerRowViewModel(PaletteEditorViewModel editor, PaletteLayer? layer)
    {
        Editor = editor;
        Layer = layer;
        (Name, Tag, Description) = layer switch
        {
            PaletteLayer.Background => ("Background", null, "Scenery, levels and tiles"),
            PaletteLayer.Sprites1 => ("Sprites 1", "OBJ0", "Most characters"),
            PaletteLayer.Sprites2 => ("Sprites 2", "OBJ1", "Other characters and items"),
            PaletteLayer.Window => ("Window", null, "Status bars, menus and text boxes"),
            _ => ("Screen off", (string?)null, "Shown while the screen is off, like between scene transitions"),
        };

        Swatches = layer is { } l
            ? Enumerable.Range(0, PaletteShades.Count).Select(shade => new PaletteSwatchViewModel(this, shade, editor.Current[l][shade].ToColor())).ToArray()
            : [new PaletteSwatchViewModel(this, 0, editor.Current.ScreenOff.ToColor())];
    }

    public PaletteEditorViewModel Editor { get; }

    /// <summary><see langword="null"/> for the screen-off color</summary>
    public PaletteLayer? Layer { get; }

    public bool IsScreenOff => Layer is null;

    public bool IsBackground => Layer == PaletteLayer.Background;

    public bool HasLayerMenu => !IsScreenOff;

    public bool CanCopyBackground => !IsScreenOff && !IsBackground;

    public string Name { get; }

    public string? Tag { get; }

    public bool HasTag => Tag is not null;

    public string Description { get; }

    public IReadOnlyList<PaletteSwatchViewModel> Swatches { get; }

    public bool IsLinked => Editor.UseBackgroundEverywhere && !IsBackground && !IsScreenOff;

    public bool IsEditable => !IsLinked;

    public bool IsChanged => Layer is { } layer ? Editor.Current[layer] != Editor.Saved[layer] : Editor.Current.ScreenOff != Editor.Saved.ScreenOff;

    public void Refresh()
    {
        for (var shade = 0; shade < Swatches.Count; shade++)
        {
            var color = Layer is { } layer ? Editor.Current[layer][shade] : Editor.Current.ScreenOff;
            if (Swatches[shade].Color.ToRgb() != color)
            {
                Swatches[shade].Show(color.ToColor());
            }
        }

        OnPropertyChanged(nameof(IsLinked));
        OnPropertyChanged(nameof(IsEditable));
        OnPropertyChanged(nameof(IsChanged));
        UndoCommand.NotifyCanExecuteChanged();
        CopyBackgroundCommand.NotifyCanExecuteChanged();
        ReverseCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanEditLayer))]
    private void CopyBackground()
    {
        if (Layer is { } layer)
        {
            Editor.SetLayer(layer, Editor.Current.Background);
        }
    }

    [RelayCommand(CanExecute = nameof(IsEditable))]
    private void Reverse()
    {
        if (Layer is { } layer)
        {
            Editor.SetLayer(layer, Editor.Current[layer].Reversed());
        }
    }

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        if (Layer is { } layer)
        {
            Editor.SetLayer(layer, Editor.Saved[layer]);
        }
        else
        {
            Editor.SetScreenOff(Editor.Saved.ScreenOff);
        }
    }

    private bool CanEditLayer() => IsEditable && CanCopyBackground;

    private bool CanUndo() => IsEditable && IsChanged;
}

public sealed partial class PaletteEditorViewModel : ViewModelBase, IUnsavedChanges
{
    private readonly PalettesViewModel _owner;
    private GbPalette? _beforeLink;
    private bool _updating;

    public PaletteEditorViewModel() : this(new PalettesViewModel(), new PaletteFile("Colorful/Berry Soda.pal",
        GbPalette.Classic with { Sprites1 = GbPalette.Grays.Background }, new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero)))
    {
    }

    public PaletteEditorViewModel(PalettesViewModel owner, PaletteFile file)
    {
        _owner = owner;
        File = file;
        Saved = file.Palette ?? GbPalette.Grays;
        Current = Saved;
        _updating = true;
        UseBackgroundEverywhere = Current.IsSingleSet;
        _updating = false;

        Rows =
        [
            .. GbPalette.Layers.Select(layer => new PaletteLayerRowViewModel(this, layer)),
            new PaletteLayerRowViewModel(this, null),
        ];
        Preview = Render();
    }

    public PalettesViewModel Owner => _owner;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    public partial PaletteFile File { get; private set; }

    /// <summary>The colors on the card</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDirty))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(DiscardCommand))]
    public partial GbPalette Saved { get; private set; }

    /// <summary>The colors being edited</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDirty))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(DiscardCommand))]
    public partial GbPalette Current { get; private set; }

    public bool IsDirty => Current != Saved;

    public string Title => File.Name;

    public IReadOnlyList<PaletteLayerRowViewModel> Rows { get; }

    public IReadOnlyList<PaletteColorChoice> ColorChoices => GbPalette.Layers
        .SelectMany(l => Current[l].All())
        .Append(Current.ScreenOff)
        .Distinct()
        .Select(c => new PaletteColorChoice(c.ToColor()))
        .ToArray();

    [ObservableProperty]
    public partial bool UseBackgroundEverywhere { get; set; }

    [ObservableProperty]
    public partial Bitmap Preview { get; private set; }

    public void SetColor(PaletteLayerRowViewModel row, int shade, Color color)
    {
        if (_updating)
        {
            return;
        }

        if (row.Layer is { } layer)
        {
            SetLayer(layer, Current[layer].With(shade, color.ToRgb()));
        }
        else
        {
            SetScreenOff(color.ToRgb());
        }
    }

    public void SetLayer(PaletteLayer layer, PaletteShades shades)
    {
        var palette = Current.With(layer, shades);
        if (UseBackgroundEverywhere)
        {
            palette = GbPalette.Same(palette.Background, palette.ScreenOff);
        }

        Show(palette);
    }

    public void SetScreenOff(RgbColor color) => Show(Current with { ScreenOff = color });

    [RelayCommand(CanExecute = nameof(IsDirty))]
    private async Task SaveAsync()
    {
        var palette = Current;
        if (await _owner.SaveAsync(File.RelativePath, palette) is { } file)
        {
            File = file;
            Saved = palette;
            _beforeLink = null;
            RefreshRows();
            _owner.Notice.Show("Saved", $"{file.Name} is on the card. Choose it on your Pocket under Load Custom.");
        }
    }

    [RelayCommand(CanExecute = nameof(IsDirty))]
    private void Discard()
    {
        _beforeLink = null;
        _updating = true;
        UseBackgroundEverywhere = Saved.IsSingleSet;
        _updating = false;
        Show(Saved);
    }

    [RelayCommand]
    private async Task RenameAsync()
    {
        if (await _owner.RenameAsync(File) is { } moved)
        {
            File = moved;
            _owner.Host?.RenameSubPage(this, moved.Name);
        }
    }

    [RelayCommand]
    private async Task DuplicateAsync()
    {
        if (await _owner.DuplicateAsync(File, Current) is { } copy)
        {
            _owner.OpenEditorInstead(this, copy);
        }
    }

    [RelayCommand]
    private Task CopyShareCodeAsync() => _owner.CopyShareCodeAsync(File, Current);

    [RelayCommand]
    private Task ShowInFolderAsync() => _owner.ShowInFolderAsync(File);

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (await _owner.DeleteAsync(File))
        {
            _owner.Host?.CloseSubPage(this);
        }
    }

    partial void OnUseBackgroundEverywhereChanged(bool value)
    {
        if (_updating)
        {
            return;
        }

        if (value)
        {
            _beforeLink = Current;
            Show(GbPalette.Same(Current.Background, Current.ScreenOff));
        }
        else
        {
            var before = _beforeLink ?? Saved;
            _beforeLink = null;
            Show(Current with { Sprites1 = before.Sprites1, Sprites2 = before.Sprites2, Window = before.Window });
        }
    }

    private void Show(GbPalette palette)
    {
        Current = palette;
        RefreshRows();
    }

    private void RefreshRows()
    {
        _updating = true;
        foreach (var row in Rows)
        {
            row.Refresh();
            foreach (var swatch in row.Swatches)
            {
                swatch.RefreshChoices();
            }
        }

        _updating = false;
        OnPropertyChanged(nameof(ColorChoices));
        Preview = Render();
    }

    private WriteableBitmap Render() => PalettePictures.Render(Current);
}
