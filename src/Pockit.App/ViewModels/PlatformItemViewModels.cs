using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Pockit.Core.Platforms;

namespace Pockit.App.ViewModels;

/// <summary>One platform in the list</summary>
public sealed partial class PlatformRowViewModel : ViewModelBase
{
    private bool _imageRequested;

    /// <param name="coreCount">Installed cores that list the platform</param>
    public PlatformRowViewModel(PlatformInfo platform, int coreCount)
    {
        Platform = platform;
        CoreCount = coreCount;
        if (!HasCores)
        {
            Tags.Add(new CoreTagViewModel("No core", TagKind.Caution));
        }

        if (platform.IsArchived)
        {
            Tags.Add(new CoreTagViewModel("Archived", TagKind.Neutral));
        }
    }

    public PlatformInfo Platform { get; }

    public string Id => Platform.Id;

    public string Title => Platform.DisplayName;

    public string? Category => Platform.Category;

    public bool IsArchived => Platform.IsArchived;

    public int CoreCount { get; }

    public bool HasCores => CoreCount > 0;

    public string Subtitle => string.Join(" · ", new[]
    {
        Platform.Manufacturer,
        Platform.Year?.ToString(CultureInfo.CurrentCulture),
        HasCores ? CoreCount == 1 ? "1 core" : $"{CoreCount} cores" : null,
    }.Where(s => !string.IsNullOrWhiteSpace(s)));

    public ObservableCollection<CoreTagViewModel> Tags { get; } = [];

    [ObservableProperty]
    public partial string? ExtensionsText { get; set; }

    [ObservableProperty]
    public partial string? GamesText { get; set; }

    [ObservableProperty]
    public partial string? SizeText { get; set; }

    public Func<Task<Bitmap?>>? LoadImage { get; init; }

    public Bitmap? Image
    {
        get
        {
            if (field is null && !_imageRequested && LoadImage is not null)
            {
                _imageRequested = true;
                _ = ShowImageAsync(LoadImage);
            }

            return field;
        }
        private set => SetProperty(ref field, value);
    }

    public void Show(PlatformGames games)
    {
        ExtensionsText = FormatExtensions(games.Extensions);
        GamesText = games.HasCores ? FormatGames(games.GameCount) : null;
        SizeText = games.Bytes > 0 ? MainViewModel.FormatBytes(games.Bytes) : "Empty";
    }

    public bool Matches(string search) =>
        Title.Contains(search, StringComparison.CurrentCultureIgnoreCase)
        || Id.Contains(search, StringComparison.OrdinalIgnoreCase)
        || (Platform.Manufacturer?.Contains(search, StringComparison.CurrentCultureIgnoreCase) ?? false)
        || (Category?.Contains(search, StringComparison.CurrentCultureIgnoreCase) ?? false);

    internal static string FormatExtensions(IEnumerable<string> extensions) => string.Join(" ", extensions.Select(e => "." + e));

    internal static string FormatGames(int count) => count == 1 ? "1 game" : $"{count.ToString("N0", CultureInfo.CurrentCulture)} games";

    private async Task ShowImageAsync(Func<Task<Bitmap?>> load) => Image = await load();
}

/// <summary>A folder in Games on the detail page</summary>
public sealed record GameFolderViewModel(GameFolder Folder, string Description, ICommand Open)
{
    public string Path => Folder.RelativePath;
}

/// <summary>A core in Cores using this platform</summary>
public sealed record PlatformCoreViewModel(PlatformCore Core, string Title, ICommand Open)
{
    public string Id => Core.Core.Id;

    public string Subtitle => Core.Core.Metadata.Version is { } version ? $"{Id} · {version.TrimStart('v')}" : Id;

    public string Initials => new string(Core.Core.Author.Where(char.IsLetterOrDigit).Take(2).ToArray()).ToUpperInvariant();

    public string ExtensionsText => PlatformRowViewModel.FormatExtensions(Core.Extensions);

    public string FolderText => Core.Extensions.Count == 0 ? $"Games in Assets/{Core.Core.Metadata.MainPlatformId}" : Core.HasOwnFolder ? "Own folder" : "Shared folder";
}
