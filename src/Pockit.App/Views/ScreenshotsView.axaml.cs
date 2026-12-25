using System;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Pockit.App.Controls;
using Pockit.App.ViewModels;

namespace Pockit.App.Views;

public partial class ScreenshotsView : UserControl
{
    private ScreenshotsViewModel? _vm;
    private ViewModelBase? _viewer;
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

    // Shortcuts
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        // Ignore while in inputs
        if (e.Handled || e.Source is TextBox || _vm is null || _vm.OpenViewer is not null)
        {
            return;
        }

        ICommand? command = (e.Key, e.KeyModifiers, _vm.IsCameraTab) switch
        {
            (Key.A, KeyModifiers.Control, false) => _vm.SelectAllCommand,
            (Key.C, KeyModifiers.Control, false) => _vm.CopySelectedCommand,
            (Key.Delete, KeyModifiers.None, false) => _vm.DeleteSelectedCommand,
            (Key.A, KeyModifiers.Control, true) => _vm.Camera.SelectAllCommand,
            (Key.C, KeyModifiers.Control, true) => _vm.Camera.CopySelectedCommand,
            _ => null,
        };

        if (command?.CanExecute(null) == true)
        {
            command.Execute(null);
            e.Handled = true;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ScreenshotsViewModel.OpenViewer))
        {
            ShowViewer(animate: true);
        }
    }

    private async void ShowViewer(bool animate)
    {
        var viewer = _vm?.OpenViewer;
        if (viewer == _viewer)
        {
            return;
        }

        var closed = _viewer;
        _viewer = viewer;
        _transition?.Cancel();
        _transition = new CancellationTokenSource();

        Control to = viewer is null ? Page : ViewerHost;
        (viewer is null ? ViewerHost : (Control)Page).IsVisible = false;
        ViewerHost.Content = viewer;
        to.IsVisible = true;
        if (viewer is null)
        {
            FocusTile((closed as ScreenshotViewerViewModel)?.Current ?? (object?)(closed as CameraViewerViewModel)?.Current);
        }

        if (animate)
        {
            var kind = viewer is null ? PageTransitionKind.DrillOut : PageTransitionKind.DrillIn;
            await new FluentPageTransition(kind).Start(null, to, viewer is not null, _transition.Token);
        }
    }

    private void FocusTile(object? item)
    {
        if (item is not null)
        {
            Page.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.CommandParameter == item)?.Focus();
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
