using System;
using System.ComponentModel;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using FluentAvalonia.UI.Controls;
using Pockit.App.Controls;
using Pockit.App.ViewModels;

namespace Pockit.App.Views;

public partial class MainWindow : Window
{
    private MainViewModel? _vm;

    public MainWindow()
    {
        InitializeComponent();
        Navigation.ItemInvoked += OnNavigationItemInvoked;
        Breadcrumb.ItemClicked += async (_, e) =>
        {
            if (_vm is not null)
            {
                await _vm.GoBackToAsync(e.Index);
            }
        };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null)
        {
            _vm.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _vm = DataContext as MainViewModel;
        if (_vm is not null)
        {
            _vm.PropertyChanged += OnViewModelPropertyChanged;
        }

        PageHost.PageTransition = null;
        PageHost.Content = _vm?.CurrentPage;
    }

    // Shortcuts
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || _vm is null)
        {
            return;
        }

        if (e.Key == Key.F2 && e.KeyModifiers == KeyModifiers.None && _vm.CurrentPage is PaletteEditorViewModel editor && editor.RenameCommand.CanExecute(null))
        {
            editor.RenameCommand.Execute(null);
            e.Handled = true;
        }
        else if ((e.Key, e.KeyModifiers) is (Key.Escape, KeyModifiers.None) or (Key.Left, KeyModifiers.Alt))
        {
            _vm.StepBackCommand.Execute(null);
            e.Handled = true;
        }
    }

    // The mouse back button
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.Handled && _vm is not null && e.GetCurrentPoint(this).Properties.PointerUpdateKind == PointerUpdateKind.XButton1Pressed)
        {
            _vm.StepBackCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.Header) && _vm is not null)
        {
            SelectSection(_vm.Header);
        }

        if (e.PropertyName != nameof(MainViewModel.CurrentPage) || _vm is null)
        {
            return;
        }

        PageHost.PageTransition = new FluentPageTransition(_vm.LastNavigation switch
        {
            PageNavigation.Forward => PageTransitionKind.DrillIn,
            PageNavigation.Back => PageTransitionKind.DrillOut,
            _ => PageTransitionKind.Entrance,
        });
        PageHost.Content = _vm.CurrentPage;
    }

    private async void OnNavigationItemInvoked(object? sender, FANavigationViewItemInvokedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || e.InvokedItemContainer?.Tag is not string tag)
        {
            return;
        }

        if (tag == "BackToStart")
        {
            vm.BackToStartCommand.Execute(null);
        }
        else if (!await vm.NavigateAsync(tag))
        {
            SelectSection(vm.Header);
        }
    }

    private void SelectSection(string section) => Navigation.SelectedItem = Navigation.MenuItems.Concat(Navigation.FooterMenuItems).OfType<FANavigationViewItem>().FirstOrDefault(i => i.Tag as string == section);
}
