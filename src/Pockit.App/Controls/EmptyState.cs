using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using FluentIcons.Avalonia;
using FluentIcons.Common;

namespace Pockit.App.Controls;

public sealed class EmptyState : StackPanel
{
    public static readonly StyledProperty<Symbol> SymbolProperty = AvaloniaProperty.Register<EmptyState, Symbol>(nameof(Symbol));

    public static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<EmptyState, string?>(nameof(Title));

    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<EmptyState, string?>(nameof(Text));

    public EmptyState()
    {
        Spacing = 12;
        Margin = new Thickness(0, 64);
        MaxWidth = 420;
        HorizontalAlignment = HorizontalAlignment.Center;

        var icon = new SymbolIcon { FontSize = 40, HorizontalAlignment = HorizontalAlignment.Center };
        icon.Bind(SymbolIcon.SymbolProperty, this.GetObservable(SymbolProperty));
        icon.Bind(SymbolIcon.ForegroundProperty, this.GetResourceObservable("TextFillColorSecondaryBrush"));

        var title = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center };
        title.Bind(ThemeProperty, this.GetResourceObservable("SubtitleTextBlockStyle"));
        title.Bind(TextBlock.TextProperty, this.GetObservable(TitleProperty));

        var text = new TextBlock { TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
        text.Classes.Add("secondary");
        text.Bind(TextBlock.TextProperty, this.GetObservable(TextProperty));

        Children.AddRange([icon, title, text]);
    }

    public Symbol Symbol
    {
        get => GetValue(SymbolProperty);
        set => SetValue(SymbolProperty, value);
    }

    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }
}
