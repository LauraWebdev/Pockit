using System;
using System.Windows.Input;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Pockit.App.Controls;
using Pockit.App.Services;
using Pockit.App.ViewModels;

namespace Pockit.App.Views;

public abstract class PictureViewerView : UserControl
{
    private Border? _details;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Focus();
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        if (_details is not null || this.FindControl<Border>("Details") is not { } details)
        {
            return;
        }

        _details = details;
        details.SizeChanged += OnDetailsSizeChanged;
        if (!Motion.IsReduced)
        {
            details.Transitions =
            [
                new DoubleTransition { Property = WidthProperty, Duration = FluentPageTransition.EnterDuration, Easing = new SplineEasing(0, 0, 0, 1) },
                new DoubleTransition { Property = OpacityProperty, Duration = FluentPageTransition.EnterDuration, Easing = new SplineEasing(0, 0, 0, 1) },
            ];
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || DataContext is not IPictureViewer vm)
        {
            return;
        }

        ICommand? command = (e.Key, e.KeyModifiers) switch
        {
            (Key.Left, KeyModifiers.None) => vm.PreviousCommand,
            (Key.Right, KeyModifiers.None) => vm.NextCommand,
            (Key.C, KeyModifiers.Control) => vm.CopyCommand,
            (Key.Delete, KeyModifiers.None) => vm.DeleteCommand,
            (Key.Enter, KeyModifiers.Alt) => vm.ToggleDetailsCommand,
            _ => null,
        };

        if (command?.CanExecute(null) == true)
        {
            command.Execute(null);
            e.Handled = true;
        }
    }

    private void OnDetailsSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (this.FindControl<Control>("DetailsContent") is { } content)
        {
            content.IsVisible = _details!.Bounds.Width > 0;
        }
    }
}
