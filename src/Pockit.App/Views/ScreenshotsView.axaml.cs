using System;
using Avalonia.Controls;
using Pockit.App.ViewModels;

namespace Pockit.App.Views;

public partial class ScreenshotsView : UserControl
{
    public ScreenshotsView()
    {
        InitializeComponent();
        Body.SizeChanged += (_, _) => UpdateWidth();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        UpdateWidth();
    }

    private void UpdateWidth()
    {
        if (DataContext is ScreenshotsViewModel vm && Body.Bounds.Width > 0)
        {
            vm.AvailableWidth = Body.Bounds.Width;
        }
    }
}
