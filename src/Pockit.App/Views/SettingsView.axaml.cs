using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Pockit.App.Services;
using Pockit.App.ViewModels;

namespace Pockit.App.Views;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        SetFolderPicker();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        SetFolderPicker();
    }

    private void SetFolderPicker()
    {
        if (DataContext is SettingsViewModel vm && TopLevel.GetTopLevel(this) is { } topLevel)
        {
            vm.FolderPicker = new StorageFolderPicker(topLevel);
        }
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
