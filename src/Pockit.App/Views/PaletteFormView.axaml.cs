using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Pockit.App.ViewModels;

namespace Pockit.App.Views;

public partial class PaletteFormView : UserControl
{
    public PaletteFormView()
    {
        InitializeComponent();
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        Dispatcher.UIThread.Post(() =>
        {
            if (DataContext is PaletteFormViewModel { IsImport: true, Shared: null })
            {
                CodeBox.Focus();
            }
            else
            {
                NameBox.Focus();
                NameBox.SelectAll();
            }
        }, DispatcherPriority.Input);
    }
}
