using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Pockit.App.Views;

public partial class CoreDetailView : UserControl
{
    public CoreDetailView()
    {
        InitializeComponent();
    }

    private void OnConfirmUninstallClick(object? sender, RoutedEventArgs e)
    {
        UninstallButton.Flyout?.Hide();
    }
}
