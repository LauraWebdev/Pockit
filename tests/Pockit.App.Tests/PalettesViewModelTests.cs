using Avalonia.Headless.XUnit;
using Pockit.App.ViewModels;
using Pockit.Core.Palettes;

namespace Pockit.App.Tests;

public sealed class PalettesViewModelTests : IDisposable
{
    private readonly CoresTestEnvironment _env = new();
    private readonly RecordingHost _host = new();

    public PalettesViewModelTests()
    {
        _env.WritePalette("Classic/DMG Classic.pal", GbPalette.Classic);
        _env.WritePalette("Classic/Grays.pal", GbPalette.Grays);
        _env.WritePalette("Campfire.pal", GbPalette.Classic with { Window = GbPalette.Grays.Background });
        _env.WriteBytes("Assets/gb/common/Palettes/Broken.pal", [1, 2, 3]);
    }

    public void Dispose() => _env.Dispose();

    private async Task<PalettesViewModel> LoadAsync()
    {
        var vm = _env.CreatePalettes();
        vm.Host = _host;
        await vm.LoadAsync();
        return vm;
    }

    private static List<PaletteCardViewModel> Cards(PalettesViewModel vm) =>
        vm.Items.OfType<PaletteCardRowViewModel>().SelectMany(r => r.Cards).ToList();

    private static List<string> Groups(IReadOnlyList<object> items) => items.OfType<PaletteGroupViewModel>().Select(g => g.Title).ToList();

    private static PaletteItemViewModel Card(PalettesViewModel vm, string name) => vm.All.Single(i => i.Name == name);

    [AvaloniaFact]
    public async Task Load_GroupsByFolderWithLooseOnesLast()
    {
        var vm = await LoadAsync();

        Assert.Equal(["Classic", PaletteFolderOption.NoFolderTitle], Groups(vm.Items));
        Assert.Equal(["DMG Classic", "Grays", "Broken", "Campfire"], Cards(vm).Select(c => c.Name));
        Assert.Equal("1 color set", Card(vm, "Grays").Caption);
        Assert.Equal("2 color sets", Card(vm, "Campfire").Caption);
        Assert.Equal("Can't be read", Card(vm, "Broken").Caption);
        Assert.Null(Card(vm, "Broken").Picture);
        Assert.NotNull(Card(vm, "Grays").Picture);
        Assert.Equal([PalettesViewModel.AllFolders, "Classic", PaletteFolderOption.NoFolderTitle], vm.FolderFilters);
    }

    [AvaloniaFact]
    public async Task Rows_HoldAsManyCardsAsColumns()
    {
        var vm = await LoadAsync();

        vm.Columns = 1;

        Assert.All(vm.Items.OfType<PaletteCardRowViewModel>(), r => Assert.Single(r.Cards));
        Assert.Equal(1, PaletteRows.ColumnsFor(100));
        Assert.Equal(5, PaletteRows.ColumnsFor(1000));
    }

    [AvaloniaFact]
    public async Task SearchAndFolder_Filter()
    {
        var vm = await LoadAsync();

        vm.SearchText = "gray";
        Assert.Equal(["Grays"], Cards(vm).Select(c => c.Name));

        vm.SearchText = null;
        vm.SelectedFolder = PaletteFolderOption.NoFolderTitle;
        Assert.Equal(["Broken", "Campfire"], Cards(vm).Select(c => c.Name));

        vm.SearchText = "nothing";
        Assert.True(vm.IsSearchEmpty);
        vm.ClearSearchCommand.Execute(null);
        Assert.Equal(4, Cards(vm).Count);
    }

    [AvaloniaFact]
    public async Task Empty_ShowsTheEmptyState()
    {
        _env.Dispose();
        using var env = new CoresTestEnvironment();
        var vm = env.CreatePalettes();
        await vm.LoadAsync();

        Assert.True(vm.IsEmpty);
        Assert.False(vm.HasPalettes);
    }

    [AvaloniaFact]
    public async Task NewPalette_Saves()
    {
        var vm = await LoadAsync();
        _env.Dialogs.OnForm = form =>
        {
            form.Name = "Mine";
            form.StartOption = form.StartOptions.Single(o => o.Title == "Grays");
            form.SelectedFolder = form.FolderOptions.Single(f => f.Value == "Classic");
            return true;
        };

        await vm.NewPaletteCommand.ExecuteAsync(null);

        Assert.Equal(GbPalette.Grays.ToBytes(), _env.ReadPalette("Classic/Mine.pal"));
        Assert.Contains("Copy of Campfire", _env.Dialogs.Forms.Single().StartOptions.Select(o => o.Title));
    }

    [AvaloniaFact]
    public async Task AddFromShareCode_FillsInACopiedCode()
    {
        var vm = await LoadAsync();
        var palette = GbPalette.Classic with { ScreenOff = RgbColor.Black };
        _env.Clipboard = PaletteShareCode.Create(palette, "Shared/Night.pal");
        _env.Dialogs.OnForm = _ => true;

        await vm.AddFromShareCodeCommand.ExecuteAsync(null);

        var form = _env.Dialogs.Forms.Single();
        Assert.Equal("Night", form.Name);
        Assert.Equal(palette.ToBytes(), _env.ReadPalette("Night.pal"));
        Assert.True(vm.IsNoticeOpen);
        Assert.Equal("Added Night", vm.NoticeTitle);
    }

    [AvaloniaFact]
    public async Task Rename_MovesTheFile()
    {
        var vm = await LoadAsync();
        _env.Dialogs.OnForm = form =>
        {
            form.Name = "Gray Mono";
            form.SelectedFolder = form.FolderOptions.Single(f => f.IsNew);
            form.NewFolder = "Mono";
            return true;
        };

        await vm.RenameCommand.ExecuteAsync(Card(vm, "Grays"));

        Assert.True(_env.HasPalette("Mono/Gray Mono.pal"));
        Assert.False(_env.HasPalette("Classic/Grays.pal"));
        Assert.Contains("Mono", Groups(vm.Items));
    }

    [AvaloniaFact]
    public async Task Duplicate_AddsACopy()
    {
        var vm = await LoadAsync();

        await vm.DuplicateCommand.ExecuteAsync(Card(vm, "Grays"));
        await vm.DuplicateCommand.ExecuteAsync(Card(vm, "Grays"));

        Assert.True(_env.HasPalette("Classic/Grays copy.pal"));
        Assert.True(_env.HasPalette("Classic/Grays copy 2.pal"));
        Assert.Equal("Duplicated", vm.NoticeTitle);
    }

    [AvaloniaFact]
    public async Task Delete_AsksFirst()
    {
        var vm = await LoadAsync();
        _env.Dialogs.Answer = false;

        await vm.DeleteCommand.ExecuteAsync(Card(vm, "Grays"));
        Assert.True(_env.HasPalette("Classic/Grays.pal"));

        _env.Dialogs.Answer = true;
        await vm.DeleteCommand.ExecuteAsync(Card(vm, "Grays"));

        Assert.False(_env.HasPalette("Classic/Grays.pal"));
        Assert.Equal(["Delete Grays?", "Delete Grays?"], _env.Dialogs.Asked);
        Assert.DoesNotContain("Grays", Cards(vm).Select(c => c.Name));
    }

    [AvaloniaFact]
    public async Task CopyShareCode_PutsTheCodeOnTheClipboard()
    {
        var vm = await LoadAsync();

        await vm.CopyShareCodeCommand.ExecuteAsync(Card(vm, "Grays"));

        Assert.Equal(PaletteShareCode.Create(GbPalette.Grays, "Classic/Grays.pal"), _env.Clipboard);
        Assert.Equal("Share code copied", vm.NoticeTitle);
    }

    [AvaloniaFact]
    public async Task ShowInFolder_OpensTheFolderOfThePalette()
    {
        var vm = await LoadAsync();

        await vm.ShowInFolderCommand.ExecuteAsync(Card(vm, "Grays"));

        Assert.Equal(_env.Paths.Resolve("Assets/gb/common/Palettes/Classic"), _env.OpenedFolders.Single());
    }

    // Form

    [AvaloniaFact]
    public async Task Form_ChecksNameFolderAndClashes()
    {
        var vm = await LoadAsync();
        var form = new PaletteFormViewModel(PaletteFormKind.New, vm.Library, vm.Folders, [new PaletteStartOption("Grays", GbPalette.Grays)]);

        Assert.False(form.CanApply);

        form.Name = "a:b";
        Assert.True(form.HasNameError);
        Assert.False(form.CanApply);

        form.Name = "Grays";
        form.SelectedFolder = form.FolderOptions.Single(f => f.Value == "Classic");
        Assert.True(form.HasClash);
        Assert.False(form.CanApply);

        form.Name = "Fresh";
        Assert.True(form.CanApply);
        Assert.Equal("Saved as Assets/gb/common/Palettes/Classic/Fresh.pal", form.PathText);

        form.SelectedFolder = form.FolderOptions.Single(f => f.IsNew);
        Assert.False(form.CanApply);
        form.NewFolder = "Bad|Name";
        Assert.True(form.HasFolderError);
    }

    [AvaloniaFact]
    public async Task ImportForm_AllowsReplacingAndExplains()
    {
        var vm = await LoadAsync();
        var form = new PaletteFormViewModel(PaletteFormKind.Import, vm.Library, vm.Folders) { Code = "not a code" };

        Assert.True(form.HasCodeError);
        Assert.False(form.CanApply);

        form.Code = PaletteShareCode.Create(GbPalette.Grays, "Campfire.pal");

        Assert.Equal("Campfire", form.Name);
        Assert.True(form.HasClash);
        Assert.Contains("Adding replaces it", form.ClashText);
        Assert.True(form.CanApply);
        Assert.NotNull(form.Preview);
    }

    [AvaloniaFact]
    public async Task ImportForm_KeepsATypedName()
    {
        var vm = await LoadAsync();
        var form = new PaletteFormViewModel(PaletteFormKind.Import, vm.Library, vm.Folders) { Name = "Typed" };

        form.Code = PaletteShareCode.Create(GbPalette.Grays, "Shared.pal");

        Assert.Equal("Typed", form.Name);
    }

    [AvaloniaFact]
    public async Task RenameForm_NeedsAChange_AndAllowsChangingTheCase()
    {
        var vm = await LoadAsync();
        var form = new PaletteFormViewModel(PaletteFormKind.Rename, vm.Library, vm.Folders, current: Card(vm, "Grays").File);

        Assert.Equal("Grays", form.Name);
        Assert.Equal("Classic", form.SelectedFolder.Value);
        Assert.False(form.CanApply);

        form.Name = "grays";
        Assert.False(form.HasClash);
        Assert.True(form.CanApply);

        form.Name = "DMG Classic";
        Assert.True(form.HasClash);
        Assert.False(form.CanApply);
    }

    private sealed class RecordingHost : IPageHost
    {
        public List<string> Titles { get; } = [];

        public List<ViewModelBase> Pages { get; } = [];

        public void OpenSubPage(string title, ViewModelBase page)
        {
            Titles.Add(title);
            Pages.Add(page);
        }

        public void CloseSubPage(ViewModelBase page)
        {
            var index = Pages.IndexOf(page);
            if (index >= 0)
            {
                Pages.RemoveAt(index);
                Titles.RemoveAt(index);
            }
        }
    }
}
