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
    public async Task Group_None_ShowsAllCardsWithoutFolders()
    {
        var vm = await LoadAsync();

        vm.SelectedGroup = vm.GroupOptions.Single(o => o.IsNone);

        Assert.Empty(Groups(vm.Items));
        Assert.Equal(["Broken", "Campfire", "DMG Classic", "Grays"], Cards(vm).Select(c => c.Name));
        Assert.Equal("Group by: None", vm.GroupingTooltip);
    }

    [AvaloniaFact]
    public async Task SearchAndFolder_Filter()
    {
        var vm = await LoadAsync();

        vm.SearchText = "gray";
        Assert.Equal(["Grays"], Cards(vm).Select(c => c.Name));

        vm.SearchText = "classic";
        Assert.Equal(["DMG Classic", "Grays"], Cards(vm).Select(c => c.Name));

        vm.SearchText = "pal";
        Assert.True(vm.IsSearchEmpty);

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
    public async Task NewPalette_SavesAndOpensTheEditor()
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
        Assert.Equal("Mine", _host.Titles.Single());
        Assert.IsType<PaletteEditorViewModel>(_host.Pages.Single());
        Assert.Contains("Copy of Campfire", _env.Dialogs.Forms.Single().StartOptions.Select(o => o.Title));
    }

    [AvaloniaFact]
    public async Task NewPalette_WritesTheGbpWhenTheSettingIsOn()
    {
        var vm = await LoadAsync();
        _env.Settings.WritePaletteGbp = true;
        _env.Dialogs.OnForm = form =>
        {
            form.Name = "Mine";
            return true;
        };

        await vm.NewPaletteCommand.ExecuteAsync(null);

        Assert.True(File.Exists(_env.Paths.Resolve("Assets/gb/common/Palettes/Mine.gbp")));
        Assert.True(_env.Settings.Settings.WritePaletteGbp);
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
        Assert.True(vm.Notice.IsOpen);
        Assert.Equal("Added Night", vm.Notice.Title);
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
        Assert.Equal("Duplicated", vm.Notice.Title);
    }

    [AvaloniaFact]
    public async Task Delete_AsksFirst()
    {
        var vm = await LoadAsync();
        _env.Dialogs.Answer = false;

        await vm.DeleteCommand.ExecuteAsync(Card(vm, "Grays"));
        Assert.True(_env.HasPalette("Classic/Grays.pal"));
        Assert.False(vm.Notice.IsOpen);

        _env.Dialogs.Answer = true;
        await vm.DeleteCommand.ExecuteAsync(Card(vm, "Grays"));

        Assert.False(_env.HasPalette("Classic/Grays.pal"));
        Assert.Equal(["Delete Grays?", "Delete Grays?"], _env.Dialogs.Asked);
        Assert.DoesNotContain("Grays", Cards(vm).Select(c => c.Name));
        Assert.Equal("Deleted Grays", vm.Notice.Title);
    }

    [AvaloniaFact]
    public async Task CopyShareCode_PutsTheCodeOnTheClipboard()
    {
        var vm = await LoadAsync();

        await vm.CopyShareCodeCommand.ExecuteAsync(Card(vm, "Grays"));

        Assert.Equal(PaletteShareCode.Create(GbPalette.Grays, "Classic/Grays.pal"), _env.Clipboard);
        Assert.Equal("Share code copied", vm.Notice.Title);
    }

    [AvaloniaFact]
    public async Task Edit_OpensTheEditor_ButNotForBrokenFiles()
    {
        var vm = await LoadAsync();

        vm.EditCommand.Execute(Card(vm, "Broken"));
        Assert.Empty(_host.Pages);

        vm.EditCommand.Execute(Card(vm, "Grays"));
        Assert.Equal("Grays", _host.Titles.Single());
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

    // Editor

    private async Task<PaletteEditorViewModel> EditAsync(string name)
    {
        var vm = await LoadAsync();
        vm.EditCommand.Execute(Card(vm, name));
        return (PaletteEditorViewModel)_host.Pages.Single();
    }

    private static PaletteLayerRowViewModel Row(PaletteEditorViewModel editor, PaletteLayer? layer) => editor.Rows.Single(r => r.Layer == layer);

    [AvaloniaFact]
    public async Task Editor_StartsLinkedForSingleSets()
    {
        var editor = await EditAsync("Grays");

        Assert.True(editor.UseBackgroundEverywhere);
        Assert.False(Row(editor, PaletteLayer.Sprites1).IsEditable);
        Assert.Equal(5, editor.Rows.Count);
        Assert.Single(Row(editor, null).Swatches);
    }

    [AvaloniaFact]
    public async Task Editor_BackgroundColorsChangeLinkedLayers()
    {
        var editor = await EditAsync("Grays");

        Row(editor, PaletteLayer.Background).Swatches[1].CommitHex("#FF0000");

        Assert.Equal(new RgbColor(255, 0, 0), editor.Current.Background.Light);
        Assert.Equal(new RgbColor(255, 0, 0), editor.Current.Window.Light);
        Assert.True(editor.IsDirty);
        Assert.Equal("#FF0000", Row(editor, PaletteLayer.Window).Swatches[1].Hex);
    }

    [AvaloniaFact]
    public async Task Editor_UnlinkingBringsBackTheLayers()
    {
        var editor = await EditAsync("Campfire");
        Assert.False(editor.UseBackgroundEverywhere);

        editor.UseBackgroundEverywhere = true;
        Assert.True(editor.Current.IsSingleSet);

        editor.UseBackgroundEverywhere = false;
        Assert.Equal(GbPalette.Grays.Background, editor.Current.Window);
        Assert.False(editor.IsDirty);
    }

    [AvaloniaFact]
    public async Task Editor_LayerMenu()
    {
        var editor = await EditAsync("Campfire");
        var window = Row(editor, PaletteLayer.Window);

        window.ReverseCommand.Execute(null);
        Assert.Equal(GbPalette.Grays.Background.Reversed(), editor.Current.Window);
        Assert.True(window.IsChanged);

        window.UndoCommand.Execute(null);
        Assert.Equal(GbPalette.Grays.Background, editor.Current.Window);

        window.CopyBackgroundCommand.Execute(null);
        Assert.Equal(GbPalette.Classic.Background, editor.Current.Window);
        Assert.False(Row(editor, PaletteLayer.Background).CopyBackgroundCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task Editor_HexMistakesStayInTheField()
    {
        var editor = await EditAsync("Campfire");
        var swatch = Row(editor, PaletteLayer.Background).Swatches[0];

        swatch.CommitHex("#12");

        Assert.True(swatch.HasHexError);
        Assert.Equal("#12", swatch.HexText);
        Assert.False(editor.IsDirty);
    }

    [AvaloniaFact]
    public async Task Editor_PickerAndPaletteColors()
    {
        var editor = await EditAsync("Campfire");
        var swatch = Row(editor, PaletteLayer.Window).Swatches[0];

        swatch.PickCommand.Execute(swatch.PaletteColors.Last());
        Assert.Equal(editor.Current.ScreenOff, editor.Current.Window.Lightest);

        swatch.Hsv = new Avalonia.Media.HsvColor(1, 120, 1, 1);
        Assert.Equal(new RgbColor(0, 255, 0), editor.Current.Window.Lightest);
        Assert.Equal("#00FF00", swatch.HexText);
    }

    [AvaloniaFact]
    public async Task Editor_SaveWritesAndDiscardResets()
    {
        var editor = await EditAsync("Campfire");
        Row(editor, null).Swatches[0].CommitHex("#000000");

        editor.DiscardCommand.Execute(null);
        Assert.False(editor.IsDirty);
        Assert.Equal(GbPalette.Classic.ScreenOff, editor.Current.ScreenOff);

        Row(editor, null).Swatches[0].CommitHex("#000000");
        await editor.SaveCommand.ExecuteAsync(null);

        Assert.False(editor.IsDirty);
        Assert.Equal(RgbColor.Black, GbPalette.Read(_env.ReadPalette("Campfire.pal")).ScreenOff);
        Assert.Equal("Saved", editor.Owner.Notice.Title);
    }

    [AvaloniaFact]
    public async Task Editor_RenameUpdatesTheBreadcrumb()
    {
        var editor = await EditAsync("Campfire");
        _env.Dialogs.OnForm = form =>
        {
            form.Name = "Bonfire";
            return true;
        };

        await editor.RenameCommand.ExecuteAsync(null);

        Assert.Equal("Bonfire", _host.Titles.Single());
        Assert.Equal("Bonfire", editor.Title);
    }

    [AvaloniaFact]
    public async Task Editor_DeleteClosesThePage()
    {
        var editor = await EditAsync("Campfire");

        await editor.DeleteCommand.ExecuteAsync(null);

        Assert.Empty(_host.Pages);
        Assert.False(_env.HasPalette("Campfire.pal"));
    }

    // Get palettes

    private async Task<GetPalettesViewModel> GetAsync()
    {
        var vm = await LoadAsync();
        vm.GetPalettesCommand.Execute(null);
        var page = (GetPalettesViewModel)_host.Pages.Single();
        await page.EnsureLoadedAsync();
        return page;
    }

    private static List<CommunityPaletteViewModel> Community(GetPalettesViewModel page) =>
        page.Items.OfType<PaletteCardRowViewModel>().SelectMany(r => r.Cards).Cast<CommunityPaletteViewModel>().ToList();

    [AvaloniaFact]
    public async Task Get_ShowsTheReleaseAndWhatIsOnTheCard()
    {
        var page = await GetAsync();

        Assert.True(page.IsReady);
        Assert.Equal(["Classic", "Pastel"], Groups(page.Items));
        Assert.Contains("4 palettes", page.SourceText);
        Assert.True(Community(page).Single(c => c.Name == "Grays").IsOnCard);
        Assert.False(Community(page).Single(c => c.Name == "Mint").IsOnCard);
        Assert.Equal("Add 1", page.Items.OfType<PaletteGroupViewModel>().First().AddAllText);
    }

    [AvaloniaFact]
    public async Task Get_AddWritesThePalette()
    {
        var page = await GetAsync();
        var mint = Community(page).Single(c => c.Name == "Mint");

        await page.AddCommand.ExecuteAsync(mint);

        Assert.True(mint.IsOnCard);
        Assert.True(_env.HasPalette("Pastel/Mint.pal"));
        Assert.True(page.Owner.IsOnCard("Pastel/Mint.pal"));
        Assert.Equal("Added Mint", page.Owner.Notice.Title);
    }

    [AvaloniaFact]
    public async Task Get_AddAllAddsTheMissingOnes()
    {
        var page = await GetAsync();
        var classic = page.Items.OfType<PaletteGroupViewModel>().First();

        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)classic.AddAll!).ExecuteAsync(null);

        Assert.True(_env.HasPalette("Classic/Mixed.pal"));
        Assert.Equal(0, classic.MissingCount);
        Assert.False(classic.CanAddAll);
        Assert.Equal("Added 1 palette", page.Owner.Notice.Title);
    }

    [AvaloniaFact]
    public async Task Get_FolderAndSearch()
    {
        var page = await GetAsync();

        page.SelectedFolder = "Pastel";
        Assert.Equal(["Mint"], Community(page).Select(c => c.Name));

        page.SelectedFolder = PalettesViewModel.AllFolders;
        page.SearchText = "dmg";
        Assert.Equal(["DMG Classic"], Community(page).Select(c => c.Name));
    }

    [AvaloniaFact]
    public async Task Get_Offline()
    {
        _env.Offline = true;

        var page = await GetAsync();

        Assert.True(page.IsOffline);
        Assert.False(page.IsReady);

        _env.Offline = false;
        await page.LoadCommand.ExecuteAsync(null);
        Assert.True(page.IsReady);
    }

    [AvaloniaFact]
    public async Task Get_ViewOnGitHub()
    {
        var page = await GetAsync();

        await page.ViewOnGitHubCommand.ExecuteAsync(null);

        Assert.Equal(PaletteCatalogClient.RepositoryUrl, _env.OpenedUris.Single());
    }

    [AvaloniaFact]
    public async Task Settings_GbpIsSaved()
    {
        _env.Settings.WritePaletteGbp = true;
        await _env.Settings.LastSave;

        Assert.Contains("\"writePaletteGbp\": true", File.ReadAllText(Path.Combine(Path.GetDirectoryName(_env.Paths.Root)!, "settings.json")));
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

        public void RenameSubPage(ViewModelBase page, string title) => Titles[Pages.IndexOf(page)] = title;

        public void Navigate(string section)
        {
        }
    }
}
