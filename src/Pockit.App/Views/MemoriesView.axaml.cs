using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Input;
using Pockit.App.ViewModels;

namespace Pockit.App.Views;

public partial class MemoriesView : UserControl
{
    public MemoriesView()
    {
        InitializeComponent();
    }

    // Shortcuts
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        // Ignore while in inputs
        if (e.Handled || e.Source is TextBox || DataContext is not MemoriesViewModel vm)
        {
            return;
        }

        ICommand? command = (e.Key, e.KeyModifiers) switch
        {
            (Key.Escape, KeyModifiers.None) => vm.IsSelecting ? vm.ClearSelectionCommand : vm.IsDetailsOpen ? vm.CloseDetailsCommand : null,
            (Key.A, KeyModifiers.Control) => vm.SelectAllCommand,
            (Key.Delete, KeyModifiers.None) => vm.IsSelecting ? vm.DeleteSelectedCommand : vm.IsDetailsOpen ? vm.DeleteDetailsCommand : null,
            _ => null,
        };

        if (command?.CanExecute(null) == true)
        {
            command.Execute(null);
            e.Handled = true;
        }
    }
}
