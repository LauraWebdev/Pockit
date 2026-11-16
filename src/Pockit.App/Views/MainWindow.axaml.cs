using Avalonia.Controls;
using FluentAvalonia.UI.Controls;
using Pockit.App.ViewModels;

namespace Pockit.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Navigation.ItemInvoked += OnNavigationItemInvoked;
    }

    private void OnNavigationItemInvoked(object? sender, FANavigationViewItemInvokedEventArgs e)
    {
        if (e.InvokedItemContainer?.Tag is "BackToStart" && DataContext is MainViewModel vm)
        {
            vm.BackToStartCommand.Execute(null);
        }
    }
}
