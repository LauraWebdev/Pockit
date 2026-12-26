using System;
using System.Windows.Input;
using Avalonia.Input;
using Pockit.App.ViewModels;

namespace Pockit.App.Views;

public partial class ScreenshotsView : PictureListView
{
    public ScreenshotsView()
    {
        InitializeComponent();
        Body.SizeChanged += (_, _) => UpdateWidth();
    }

    protected override IPictureViewer? Viewer => (DataContext as ScreenshotsViewModel)?.Viewer;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        UpdateWidth();
    }

    protected override ICommand? Shortcut(Key key, KeyModifiers modifiers) => (key, modifiers, DataContext) switch
    {
        (Key.A, KeyModifiers.Control, ScreenshotsViewModel vm) => vm.SelectAllCommand,
        (Key.C, KeyModifiers.Control, ScreenshotsViewModel vm) => vm.CopySelectedCommand,
        (Key.Delete, KeyModifiers.None, ScreenshotsViewModel vm) => vm.DeleteSelectedCommand,
        _ => null,
    };

    private void UpdateWidth()
    {
        if (DataContext is ScreenshotsViewModel vm && Body.Bounds.Width > 0)
        {
            vm.AvailableWidth = Body.Bounds.Width;
        }
    }
}
