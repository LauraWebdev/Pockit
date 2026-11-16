using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Pockit.App.Services;
using Pockit.App.ViewModels;

namespace Pockit.App.Views;

public partial class StartWindow : Window
{
    public StartWindow()
    {
        InitializeComponent();

        RecentList.Tapped += OnRecentTapped;
        SearchBox.KeyDown += OnSearchKeyDown;
        Activated += (_, _) => ViewModel?.RefreshAvailability();
        Opened += (_, _) => SearchBox.Focus();
    }

    private StartViewModel? ViewModel => DataContext as StartViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (ViewModel is { } vm)
        {
            vm.FolderPicker = new StorageFolderPicker(this);
        }
    }

    /// <summary>A click on a row opens it. Right-click opens the context menu instead and doesn't raise Tapped.</summary>
    private void OnRecentTapped(object? sender, TappedEventArgs e)
    {
        var item = (e.Source as Control)?.FindAncestorOfType<ListBoxItem>(includeSelf: true);
        if (item?.DataContext is RecentFolderItemViewModel row && ViewModel is { } vm && vm.OpenRecentCommand.CanExecute(row))
        {
            vm.OpenRecentCommand.Execute(row);
        }
    }

    /// <summary>Down in the search box moves into the list</summary>
    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Down || ViewModel is not { Items.Count: > 0 } vm)
        {
            return;
        }

        vm.SelectedItem ??= vm.Items[0];
        RecentList.ContainerFromItem(vm.SelectedItem)?.Focus(NavigationMethod.Directional);
        e.Handled = true;
    }
}
