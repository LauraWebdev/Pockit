using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Pockit.App.ViewModels;

namespace Pockit.App.Views;

public partial class ScreenshotViewerView : UserControl
{
    public ScreenshotViewerView()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Focus();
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
