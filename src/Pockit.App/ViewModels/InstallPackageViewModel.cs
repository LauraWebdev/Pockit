using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Pockit.Core.Cores;

namespace Pockit.App.ViewModels;

/// <summary>A file or folder in the install dialog</summary>
public sealed partial class PackageNodeViewModel : ViewModelBase
{
    private readonly Action _changed;
    private bool _updating;

    public PackageNodeViewModel(string name, PackageFile? file, PackageNodeViewModel? parent, Action changed)
    {
        Name = name;
        File = file;
        Parent = parent;
        _changed = changed;
        IsExpanded = parent is null;
        if (file is not null)
        {
            IsChecked = file.SelectedByDefault;
        }
    }

    public string Name { get; }

    /// <summary>The file, or <see langword="null"/> for folders</summary>
    public PackageFile? File { get; }

    public PackageNodeViewModel? Parent { get; }

    public ObservableCollection<PackageNodeViewModel> Children { get; } = [];

    public bool IsFolder => File is null;

    public string? Note => File switch
    {
        null => null,
        { IsJunk: true } => "Not needed on the Pocket",
        { IsOutsidePocketFolders: true } => "Not in a Pocket folder",
        { IsPlatformFile: true, Exists: true } => "Already on the card",
        { Exists: true } => "Replaces the file on the card",
        _ => null,
    };

    public bool HasNote => Note is not null;

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    [ObservableProperty]
    public partial bool? IsChecked { get; set; }

    public IEnumerable<PackageNodeViewModel> Files => IsFolder ? Children.SelectMany(c => c.Files) : [this];

    partial void OnIsCheckedChanged(bool? value)
    {
        if (_updating)
        {
            return;
        }

        // A click on a partly checked folder checks everything
        if (IsFolder && value is { } check)
        {
            foreach (var child in Children)
            {
                child.SetFromParent(check);
            }
        }

        Parent?.UpdateFromChildren();
        _changed();
    }

    /// <summary>Sets the folder's box from its children</summary>
    internal void UpdateFromChildren()
    {
        var states = Children.Select(c => c.IsChecked).Distinct().ToArray();
        _updating = true;
        IsChecked = states.Length == 1 ? states[0] : null;
        _updating = false;
        Parent?.UpdateFromChildren();
    }

    private void SetFromParent(bool value)
    {
        _updating = true;
        IsChecked = value;
        _updating = false;
        foreach (var child in Children)
        {
            child.SetFromParent(value);
        }
    }
}

/// <summary>The install dialog</summary>
public sealed partial class InstallPackageViewModel : ViewModelBase
{
    public InstallPackageViewModel() : this("Install core.zip", [
        new PackageFile("Cores/agg23.SNES/core.json", 1200, true, false, "Cores/agg23.SNES/core.json"),
        new PackageFile("Cores/agg23.SNES/bitstream.rbf_r", 2_400_000, true, false, "Cores/agg23.SNES/bitstream.rbf_r"),
        new PackageFile("Platforms/snes.json", 200, true, false, "Platforms/snes.json"),
        new PackageFile("README.md", 4000, false, true, "README.md"),
    ])
    {
    }

    /// <param name="title">The dialog title</param>
    /// <param name="files">The package files</param>
    public InstallPackageViewModel(string title, IReadOnlyList<PackageFile> files)
    {
        Title = title;
        foreach (var file in files)
        {
            Add(file);
        }

        foreach (var folder in Roots.Where(r => r.IsFolder))
        {
            UpdateFolders(folder);
        }

        Update();
    }

    public string Title { get; }

    public ObservableCollection<PackageNodeViewModel> Roots { get; } = [];

    /// <summary>Remove older copies that the new version moved</summary>
    [ObservableProperty]
    public partial bool RemoveMovedFiles { get; set; } = true;

    [ObservableProperty]
    public partial string Summary { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasSelection { get; private set; }

    public IReadOnlySet<string> SelectedPaths => Roots.SelectMany(r => r.Files)
        .Where(n => n.IsChecked == true)
        .Select(n => n.File!.Path)
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private void Add(PackageFile file)
    {
        var parts = file.Path.Split('/');
        var siblings = Roots;
        PackageNodeViewModel? parent = null;
        for (var i = 0; i < parts.Length - 1; i++)
        {
            var folder = siblings.FirstOrDefault(n => n.IsFolder && n.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
            if (folder is null)
            {
                folder = new PackageNodeViewModel(parts[i], null, parent, Update);
                siblings.Add(folder);
            }

            parent = folder;
            siblings = folder.Children;
        }

        siblings.Add(new PackageNodeViewModel(parts[^1], file, parent, Update));
    }

    private static void UpdateFolders(PackageNodeViewModel folder)
    {
        foreach (var child in folder.Children.Where(c => c.IsFolder))
        {
            UpdateFolders(child);
        }

        if (folder.Children.Count > 0 && folder.Children.All(c => !c.IsFolder))
        {
            folder.Children[0].Parent!.UpdateFromChildren();
        }
    }

    private void Update()
    {
        var files = Roots.SelectMany(r => r.Files).ToArray();
        var selected = files.Count(f => f.IsChecked == true);
        HasSelection = selected > 0;
        Summary = $"{selected} of {files.Length} files selected";
    }
}
