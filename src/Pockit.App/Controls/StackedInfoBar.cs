using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using FluentAvalonia.UI.Controls;

namespace Pockit.App.Controls;

/// <summary>
/// An info bar with content vertically
/// </summary>
public sealed class StackedInfoBar : FAInfoBar
{
    public static readonly StyledProperty<string?> HeadingProperty = AvaloniaProperty.Register<StackedInfoBar, string?>(nameof(Heading));

    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<StackedInfoBar, string?>(nameof(Text));

    public static readonly StyledProperty<object?> ActionsProperty = AvaloniaProperty.Register<StackedInfoBar, object?>(nameof(Actions));

    public StackedInfoBar()
    {
        Classes.Add("stacked");
        Classes.Set("closed", !IsOpen);

        var heading = new TextBlock { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        heading.Bind(TextBlock.TextProperty, this.GetObservable(HeadingProperty));

        var text = new TextBlock { TextWrapping = TextWrapping.Wrap };
        text.Bind(TextBlock.TextProperty, this.GetObservable(TextProperty));

        var actions = new ContentControl { Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        actions.Bind(ContentProperty, this.GetObservable(ActionsProperty));
        actions.Bind(IsVisibleProperty, this.GetObservable(ActionsProperty, a => a is not null));

        Content = new StackPanel { Spacing = 2, Margin = new Thickness(0, 0, 0, 14), Children = { heading, text, actions } };
        this.Bind(AutomationProperties.NameProperty, this.GetObservable(HeadingProperty));
    }

    protected override Type StyleKeyOverride => typeof(FAInfoBar);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == IsOpenProperty)
        {
            Classes.Set("closed", !IsOpen);
        }
    }

    public string? Heading
    {
        get => GetValue(HeadingProperty);
        set => SetValue(HeadingProperty, value);
    }

    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>Buttons below the message</summary>
    public object? Actions
    {
        get => GetValue(ActionsProperty);
        set => SetValue(ActionsProperty, value);
    }
}
