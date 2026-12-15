using System;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Pockit.App.Controls;
using Pockit.App.ViewModels;

namespace Pockit.App.Views;

public partial class ScreenshotsView : UserControl
{
    private ScreenshotsViewModel? _vm;
    private ScreenshotViewerViewModel? _viewer;
    private CancellationTokenSource? _transition;

    public ScreenshotsView()
    {
        InitializeComponent();
        Body.SizeChanged += (_, _) => UpdateWidth();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null)
        {
            _vm.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _vm = DataContext as ScreenshotsViewModel;
        if (_vm is not null)
        {
            _vm.PropertyChanged += OnViewModelPropertyChanged;
        }

        ShowViewer(animate: false);
        UpdateWidth();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ScreenshotsViewModel.Viewer))
        {
            ShowViewer(animate: true);
        }
    }

    private async void ShowViewer(bool animate)
    {
        var viewer = _vm?.Viewer;
        if (viewer == _viewer)
        {
            return;
        }

        var closed = _viewer;
        _viewer = viewer;
        _transition?.Cancel();
        _transition = new CancellationTokenSource();

        Control to = viewer is null ? List : ViewerHost;
        (viewer is null ? ViewerHost : (Control)List).IsVisible = false;
        ViewerHost.Content = viewer;
        to.IsVisible = true;
        if (viewer is null)
        {
            FocusTile(closed?.Current);
        }

        if (animate)
        {
            var kind = viewer is null ? PageTransitionKind.DrillOut : PageTransitionKind.DrillIn;
            await new FluentPageTransition(kind).Start(null, to, viewer is not null, _transition.Token);
        }
    }

    private void FocusTile(ScreenshotItemViewModel? item)
    {
        if (item is not null)
        {
            List.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.CommandParameter == item)?.Focus();
        }
    }

    private void UpdateWidth()
    {
        if (DataContext is ScreenshotsViewModel vm && Body.Bounds.Width > 0)
        {
            vm.AvailableWidth = Body.Bounds.Width;
        }
    }
}
