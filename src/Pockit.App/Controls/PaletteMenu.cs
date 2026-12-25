using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using FluentIcons.Avalonia;
using FluentIcons.Common;
using Pockit.App.ViewModels;

namespace Pockit.App.Controls;

public sealed class PaletteMenu : MenuFlyout
{
    public static readonly StyledProperty<IReadOnlyList<CameraPalette>?> PalettesProperty =
        AvaloniaProperty.Register<PaletteMenu, IReadOnlyList<CameraPalette>?>(nameof(Palettes));

    public static readonly StyledProperty<CameraPalette?> SelectedProperty =
        AvaloniaProperty.Register<PaletteMenu, CameraPalette?>(nameof(Selected), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<ICommand?> CustomCommandProperty =
        AvaloniaProperty.Register<PaletteMenu, ICommand?>(nameof(CustomCommand));

    public IReadOnlyList<CameraPalette>? Palettes
    {
        get => GetValue(PalettesProperty);
        set => SetValue(PalettesProperty, value);
    }

    public CameraPalette? Selected
    {
        get => GetValue(SelectedProperty);
        set => SetValue(SelectedProperty, value);
    }

    public ICommand? CustomCommand
    {
        get => GetValue(CustomCommandProperty);
        set => SetValue(CustomCommandProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PalettesProperty || change.Property == SelectedProperty || change.Property == CustomCommandProperty)
        {
            Fill();
        }
    }

    private void Fill()
    {
        Items.Clear();
        var palettes = Palettes ?? [];
        foreach (var palette in palettes.Where(p => p.Kind == CameraPaletteKind.BuiltIn))
        {
            Items.Add(Choice(palette));
        }

        var onCard = palettes.Where(p => p.Kind == CameraPaletteKind.Card).ToList();
        if (onCard.Count > 0)
        {
            Items.Add(new Separator());
            Items.Add(new MenuItem { Header = "From your card", IsEnabled = false });
            foreach (var palette in onCard)
            {
                Items.Add(Choice(palette));
            }
        }

        Items.Add(new Separator());
        if (Selected is { Kind: CameraPaletteKind.Custom } custom)
        {
            Items.Add(Choice(custom));
        }

        Items.Add(new MenuItem { Header = "Custom colors...", Icon = new SymbolIcon { Symbol = Symbol.Edit }, Command = CustomCommand });
    }

    private MenuItem Choice(CameraPalette palette)
    {
        var item = new MenuItem
        {
            Header = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 12,
                MinWidth = 220,
                Children = { new ShadeSwatch { Shades = palette.Shades }, new TextBlock { Text = palette.Name } },
            },
            ToggleType = MenuItemToggleType.Radio,
            IsChecked = palette == Selected,
        };
        AutomationProperties.SetName(item, palette.Name);
        item.Click += (_, _) => SetCurrentValue(SelectedProperty, palette);
        return item;
    }
}
