using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Pockit.App.Services;
using Pockit.Core.Palettes;

namespace Pockit.App.Controls;

public sealed class ShadeSwatch : Border
{
    public static readonly StyledProperty<PaletteShades> ShadesProperty = AvaloniaProperty.Register<ShadeSwatch, PaletteShades>(nameof(Shades));

    private readonly UniformGrid _cells = new() { Rows = 1 };

    public ShadeSwatch()
    {
        Width = 48;
        Height = 16;
        CornerRadius = new CornerRadius(3);
        ClipToBounds = true;
        BorderThickness = new Thickness(1);
        VerticalAlignment = VerticalAlignment.Center;
        Child = _cells;
        this[!BorderBrushProperty] = this.GetResourceObservable("ControlStrokeColorDefaultBrush").ToBinding();
        Fill();
    }

    public PaletteShades Shades
    {
        get => GetValue(ShadesProperty);
        set => SetValue(ShadesProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ShadesProperty)
        {
            Fill();
        }
    }

    private void Fill()
    {
        _cells.Children.Clear();
        foreach (var color in Shades.All())
        {
            _cells.Children.Add(new Border { Background = new SolidColorBrush(color.ToColor()) });
        }
    }
}
