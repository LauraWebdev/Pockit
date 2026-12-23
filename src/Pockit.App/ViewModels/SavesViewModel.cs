using System.ComponentModel;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pockit.Core.Storage;

namespace Pockit.App.ViewModels;

public sealed partial class SavesViewModel : ViewModelBase, ISection, IHostedPage, IStepBack
{
    public SavesViewModel() : this(new GameSavesViewModel(), new MemoriesViewModel())
    {
    }

    /// <param name="paths">The card</param>
    /// <param name="services">Dialogs and the clock</param>
    /// <param name="settings">For the backup folder</param>
    public SavesViewModel(PocketPaths paths, SaveServices services, SettingsViewModel settings)
        : this(new GameSavesViewModel(paths, services, settings), new MemoriesViewModel(paths, services))
    {
    }

    private SavesViewModel(GameSavesViewModel gameSaves, MemoriesViewModel memories)
    {
        GameSaves = gameSaves;
        Memories = memories;
        GameSaves.PropertyChanged += OnListPropertyChanged;
        Memories.PropertyChanged += OnListPropertyChanged;
    }

    public GameSavesViewModel GameSaves { get; }

    public MemoriesViewModel Memories { get; }

    public IPageHost? Host
    {
        get => GameSaves.Host;
        set => GameSaves.Host = value;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSavesTab), nameof(IsMemoriesTab))]
    public partial int SelectedTab { get; set; }

    public bool IsSavesTab => SelectedTab == 0;

    public bool IsMemoriesTab => SelectedTab == 1;

    public string SavesTabText => $"Saves ({GameSaves.Count})";

    public string MemoriesTabText => $"Memories ({Memories.Count})";

    public bool IsWorking => GameSaves.IsLoading || GameSaves.IsBusy || Memories.IsLoading || Memories.IsBusy;

    public Task EnsureLoadedAsync() => Task.WhenAll(GameSaves.EnsureLoadedAsync(), Memories.EnsureLoadedAsync());

    [RelayCommand]
    public Task LoadAsync() => Task.WhenAll(GameSaves.LoadAsync(), Memories.LoadAsync());

    public bool StepBack() => IsMemoriesTab && Memories.StepBack();

    public void ResetView()
    {
        SelectedTab = 0;
        GameSaves.ResetView();
        Memories.ResetView();
    }

    private void OnListPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(GameSavesViewModel.IsLoading) or nameof(GameSavesViewModel.IsBusy):
                OnPropertyChanged(nameof(IsWorking));
                break;
            case nameof(GameSavesViewModel.Count):
                OnPropertyChanged(sender == GameSaves ? nameof(SavesTabText) : nameof(MemoriesTabText));
                break;
        }
    }
}
