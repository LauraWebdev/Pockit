namespace Pockit.App.ViewModels;

/// <summary>A folder in the folder box</summary>
/// <param name="Value">The folder below the palettes folder, empty for none, <see langword="null"/> for a new folder</param>
public sealed record PaletteFolderOption(string Title, string? Value)
{
    public const string NoFolderTitle = "Not in a folder";

    public bool IsNew => Value is null;
}
