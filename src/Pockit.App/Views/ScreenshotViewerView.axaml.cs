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

public partial class ScreenshotViewerView : UserControl
{
    public ScreenshotViewerView()
    {
        InitializeComponent();

        Details.SizeChanged += (_, _) => DetailsContent.IsVisible = Details.Bounds.Width > 0;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Focus();
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        if (!Motion.IsReduced)
        {
            Details.Transitions =
            [
                new DoubleTransition { Property = WidthProperty, Duration = FluentPageTransition.EnterDuration, Easing = new SplineEasing(0, 0, 0, 1) },
                new DoubleTransition { Property = OpacityProperty, Duration = FluentPageTransition.EnterDuration, Easing = new SplineEasing(0, 0, 0, 1) },
            ];
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || DataContext is not ScreenshotViewerViewModel vm)
        {
            return;
        }

        ICommand? command = (e.Key, e.KeyModifiers) switch
        {
            (Key.Escape, KeyModifiers.None) => vm.CloseCommand,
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
}
