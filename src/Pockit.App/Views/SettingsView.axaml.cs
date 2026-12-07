using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Pockit.App.ViewModels;

namespace Pockit.App.Views;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
    }

    private void OnAddPackSourceClick(object? sender, RoutedEventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (DataContext is SettingsViewModel { HasPackSourceError: false })
            {
                AddPackSourceButton.Flyout?.Hide();
            }
        });
    }
}
