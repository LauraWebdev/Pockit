using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Pockit.App.ViewModels;

namespace Pockit.App.Views;

public partial class ImageCropView : UserControl
{
    private Point? _dragStart;

    public ImageCropView()
    {
        InitializeComponent();
        Frame.PointerPressed += OnPointerPressed;
        Frame.PointerMoved += OnPointerMoved;
        Frame.PointerReleased += (_, _) => _dragStart = null;
        Frame.PointerCaptureLost += (_, _) => _dragStart = null;
        Frame.PointerWheelChanged += OnPointerWheelChanged;
        Frame.KeyDown += OnKeyDown;
    }

    private ImageCropViewModel? Crop => DataContext as ImageCropViewModel;

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(Frame).Properties.IsLeftButtonPressed)
        {
            _dragStart = e.GetPosition(Frame);
            e.Pointer.Capture(Frame);
            Frame.Focus(NavigationMethod.Pointer);
            e.Handled = true;
        }
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragStart is { } start && Crop is { } crop)
        {
            var position = e.GetPosition(Frame);
            crop.Move(position.X - start.X, position.Y - start.Y);
            _dragStart = position;
        }
    }

    private void OnPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (Crop is { } crop)
        {
            crop.Zoom = System.Math.Clamp(crop.Zoom + e.Delta.Y * 0.1, 1, ImageCropViewModel.MaxZoom);
            e.Handled = true;
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (Crop is not { } crop)
        {
            return;
        }

        // Shift moves further
        var step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 10 : 1;
        (double x, double y)? move = e.Key switch
        {
            Key.Left => (step, 0),
            Key.Right => (-step, 0),
            Key.Up => (0, step),
            Key.Down => (0, -step),
            _ => null,
        };

        if (move is { } m)
        {
            crop.Move(m.x, m.y);
            e.Handled = true;
        }
    }
}
