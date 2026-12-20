using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pockit.Core.Api;
using Pockit.Core.Palettes;

namespace Pockit.App.ViewModels;

public sealed partial class GetPalettesViewModel : ViewModelBase
{
    private List<CommunityPaletteViewModel> _cards = [];
    private readonly Dictionary<string, PaletteGroupViewModel> _groups = new(StringComparer.OrdinalIgnoreCase);
    private Task? _firstLoad;

    public GetPalettesViewModel() : this(new PalettesViewModel())
    {
        _cards =
        [
            new CommunityPaletteViewModel(new CommunityPalette("Classic/DMG Classic.pal", GbPalette.Classic), true) { Owner = this },
            new CommunityPaletteViewModel(new CommunityPalette("Classic/Grays.pal", GbPalette.Grays), false) { Owner = this },
        ];
        SourceText = "Community palettes from GitHub · 2 palettes";
        ApplyFilter();
    }

    public GetPalettesViewModel(PalettesViewModel owner)
    {
        Owner = owner;
        Stale = new StaleListViewModel("GitHub", LoadAsync);
    }

    public PalettesViewModel Owner { get; }

    public string RepositoryName => PaletteCatalogClient.Repository;

    [ObservableProperty]
    public partial string? SourceText { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReady))]
    public partial bool IsLoading { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReady))]
    public partial bool IsOffline { get; private set; }

    public StaleListViewModel Stale { get; }

    public bool IsReady => !IsLoading && !IsOffline;

    [ObservableProperty]
    public partial IReadOnlyList<object> Items { get; private set; } = [];

    [ObservableProperty]
    public partial int Columns { get; set; } = 5;

    public ObservableCollection<string> FolderFilters { get; } = [PalettesViewModel.AllFolders];

    [ObservableProperty]
    public partial string SelectedFolder { get; set; } = PalettesViewModel.AllFolders;

    [ObservableProperty]
    public partial string? SearchText { get; set; }

    [ObservableProperty]
    public partial bool IsSearchEmpty { get; private set; }

    public Task EnsureLoadedAsync() => _firstLoad ??= LoadAsync();

    /// <summary>Reads the newest release, or the cached one when GitHub can't be reached</summary>
    [RelayCommand]
    public async Task LoadAsync()
    {
        if (IsLoading)
        {
            return;
        }

        IsLoading = true;
        IsOffline = false;
        try
        {
            var catalog = await Owner.Services.Catalog.GetAsync();
            _cards = catalog.Palettes.Select(p => new CommunityPaletteViewModel(p, Owner.IsOnCard(p.RelativePath)) { Owner = this }).ToList();
            Stale.Update(catalog.IsStale, catalog.FetchedAt);

            var date = catalog.Release.PublishedAt is { } published ? $" · release of {published.ToLocalTime():d}" : string.Empty;
            SourceText = string.Create(CultureInfo.CurrentCulture, $"Community palettes from GitHub{date} · {_cards.Count} palettes");

            FolderFilters.Clear();
            FolderFilters.Add(PalettesViewModel.AllFolders);
            foreach (var folder in _cards.Select(c => TopFolder(c.Folder)).Where(f => f.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase))
            {
                FolderFilters.Add(folder);
            }

            SelectedFolder = PalettesViewModel.AllFolders;
        }
        catch (ApiException e)
        {
            System.Diagnostics.Trace.TraceWarning($"Couldn't get the palettes: {e.Message}");
            _cards = [];
            Stale.Close();
            IsOffline = true;
        }
        finally
        {
            IsLoading = false;
        }

        ApplyFilter();
    }

    [RelayCommand]
    private Task ViewOnGitHubAsync() => Owner.Services.OpenUri(PaletteCatalogClient.RepositoryUrl);

    [RelayCommand]
    private async Task AddAsync(CommunityPaletteViewModel? card)
    {
        if (card is null || card.IsOnCard)
        {
            return;
        }

        if (await AddOneAsync(card))
        {
            Owner.Notice.Show($"Added {card.Name}", "Choose it on your Pocket under Load Custom.");
        }
    }

    /// <summary>Adds the palettes of a folder that aren't on the card yet</summary>
    private async Task AddFolderAsync(string folder)
    {
        var missing = _cards.Where(c => !c.IsOnCard && c.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase)).ToList();
        var added = 0;
        foreach (var card in missing)
        {
            if (!await AddOneAsync(card))
            {
                break;
            }

            added++;
        }

        if (added > 0)
        {
            Owner.Notice.Show(added == 1 ? "Added 1 palette" : string.Create(CultureInfo.CurrentCulture, $"Added {added} palettes"), $"They're in {folder} on the card.");
        }
    }

    [RelayCommand]
    private void ClearSearch()
    {
        SearchText = null;
        SelectedFolder = PalettesViewModel.AllFolders;
    }

    partial void OnSearchTextChanged(string? value) => ApplyFilter();

    partial void OnSelectedFolderChanged(string value) => ApplyFilter();

    partial void OnColumnsChanged(int value) => ApplyFilter();

    private async Task<bool> AddOneAsync(CommunityPaletteViewModel card)
    {
        if (await Owner.SaveAsync(card.RelativePath, card.Community.Palette) is null)
        {
            return false;
        }

        card.IsOnCard = true;
        if (_groups.TryGetValue(card.Folder, out var group))
        {
            group.MissingCount--;
        }

        return true;
    }

    private static string TopFolder(string folder) => folder.Split('/')[0];

    private void ApplyFilter()
    {
        var search = SearchText?.Trim();
        var shown = _cards
            .Where(c => (string.IsNullOrEmpty(search) || c.RelativePath.Contains(search, StringComparison.CurrentCultureIgnoreCase)) && (SelectedFolder == PalettesViewModel.AllFolders || TopFolder(c.Folder).Equals(SelectedFolder, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        _groups.Clear();
        Items = PaletteRows.Build(shown, Columns, (folder, cards) =>
        {
            var group = new PaletteGroupViewModel(folder.Length == 0 ? PaletteFolderOption.NoFolderTitle : folder, cards.Count, new AsyncRelayCommand(() => AddFolderAsync(folder)))
            {
                MissingCount = _cards.Count(c => !c.IsOnCard && c.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase)),
            };
            _groups[folder] = group;
            return group;
        });
        IsSearchEmpty = shown.Count == 0 && _cards.Count > 0;
    }
}
