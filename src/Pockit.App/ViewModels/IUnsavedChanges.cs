using CommunityToolkit.Mvvm.Input;

namespace Pockit.App.ViewModels;

public interface IUnsavedChanges
{
    bool IsDirty { get; }

    IAsyncRelayCommand SaveCommand { get; }

    IRelayCommand DiscardCommand { get; }
}

public enum LeaveChoice
{
    Save,
    DontSave,
    Cancel,
}
