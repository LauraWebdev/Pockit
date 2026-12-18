using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Pockit.App.ViewModels;

public sealed partial class SaveDetailViewModel : ViewModelBase
{
    public SaveDetailViewModel() : this(new GameSavesViewModel(), new GameSavesViewModel().All[0])
    {
    }

    public SaveDetailViewModel(GameSavesViewModel owner, SaveRowViewModel row)
    {
        Owner = owner;
        Row = row;
        Rebuild();
    }

    public GameSavesViewModel Owner { get; }

    public SaveRowViewModel Row { get; }

    public string Title => Row.Game;

    [ObservableProperty]
    public partial string Subtitle { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<SaveVersionRowViewModel> Versions { get; private set; } = [];

    public string FileName => Row.Save.FileName;

    public string Folder => Owner.Paths.Relative(Path.GetDirectoryName(Row.Save.Path)!);

    [ObservableProperty]
    public partial string SizeText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string ChangedText { get; private set; } = string.Empty;

    public async Task RestoreAsync(SaveVersionRowViewModel version)
    {
        if (version.Version is { } stored)
        {
            await Owner.RestoreAsync(Row, stored);
            Rebuild();
        }
    }

    public Task ExportVersionAsync(SaveVersionRowViewModel version) => Owner.ExportAsync(Row, version.Version);

    [RelayCommand]
    private Task ExportAsync() => Owner.ExportAsync(Row);

    [RelayCommand]
    private async Task BackUpAsync()
    {
        await Owner.BackUpAsync([Row]);
        Rebuild();
    }

    [RelayCommand]
    private async Task ReplaceAsync()
    {
        await Owner.ReplaceAsync(Row);
        Rebuild();
    }

    [RelayCommand]
    private Task ShowInFolderAsync() => Owner.ShowInFolderAsync(Row);

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (await Owner.DeleteAsync(Row))
        {
            Owner.Host?.CloseSubPage(this);
        }
    }

    private void Rebuild()
    {
        var today = Owner.Today;
        var save = Row.Save;
        var changed = RelativeDate.Long(Owner.Local(save.ChangedAt), today);
        Subtitle = $"{Row.Platform} · {Row.SizeText} · changed {changed}";
        
        SizeText = save.Size < 1000 ? Row.SizeText : string.Create(CultureInfo.CurrentCulture, $"{Row.SizeText} ({save.Size:N0} bytes)");
        ChangedText = RelativeDate.Capitalize(changed);

        var rows = new List<SaveVersionRowViewModel>();
        if (!Row.IsBackedUp)
        {
            rows.Add(new SaveVersionRowViewModel(this, null, RelativeDate.Capitalize(changed), "Not yet", true));
        }

        var current = Row.Status.Current;
        rows.AddRange(Row.Status.Versions.Select(version => new SaveVersionRowViewModel(
            this, version,
            RelativeDate.Capitalize(RelativeDate.Long(Owner.Local(version.ChangedAt), today)),
            RelativeDate.Capitalize(RelativeDate.Long(Owner.Local(version.BackedUpAt), today)),
            version == current)));
        Versions = rows;
    }
}
