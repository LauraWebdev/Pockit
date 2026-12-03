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
        Breadcrumb.ItemClicked += (_, e) => (DataContext as MainViewModel)?.GoBackTo(e.Index);
    }

    private void OnNavigationItemInvoked(object? sender, FANavigationViewItemInvokedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || e.InvokedItemContainer?.Tag is not string tag)
        {
            return;
        }

        if (tag == "BackToStart")
        {
            vm.BackToStartCommand.Execute(null);
        }
        else
        {
            vm.Navigate(tag);
        }
    }
}
