using System;
using System.Collections.Generic;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pockit.Core.Saves;

namespace Pockit.App.ViewModels;

public static class RelativeDate
{
    /// <returns>"today at 16:09", "yesterday at 16:09" or the date</returns>
    public static string Short(DateTimeOffset local, DateTime today) => Day(local, today) is { } day ? $"{day} at {Time(local)}" : local.ToString("d", CultureInfo.CurrentCulture);

    /// <returns>"today at 16:09", "yesterday at 16:09" or the date and time</returns>
    public static string Long(DateTimeOffset local, DateTime today) => $"{Day(local, today) ?? local.ToString("d", CultureInfo.CurrentCulture)} at {Time(local)}";

    public static string Capitalize(string text) => text.Length > 0 ? char.ToUpper(text[0], CultureInfo.CurrentCulture) + text[1..] : text;

    private static string? Day(DateTimeOffset local, DateTime today) => local.Date == today ? "today" : local.Date == today.AddDays(-1) ? "yesterday" : null;

    private static string Time(DateTimeOffset local) => local.ToString("t", CultureInfo.CurrentCulture);
}

/// <summary>A save in the list</summary>
public sealed partial class SaveRowViewModel : ViewModelBase
{
    public SaveRowViewModel(SaveBackupStatus status, string platform)
    {
        Status = status;
        Platform = platform;
    }

    public string Platform { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Save), nameof(IsBackedUp), nameof(Tags), nameof(SizeText), nameof(VersionsText))]
    public partial SaveBackupStatus Status { get; set; }

    [ObservableProperty]
    public partial string Caption { get; set; } = string.Empty;

    public SaveFile Save => Status.Save;

    public string Game => Save.Game;

    public bool IsBackedUp => Status.IsBackedUp;

    public IReadOnlyList<CoreTagViewModel> Tags => IsBackedUp ? [] : [new CoreTagViewModel("Not backed up", TagKind.Caution)];

    public string SizeText => MainViewModel.FormatBytes(Save.Size);

    public string VersionsText => Status.Versions.Count switch
    {
        0 => "No versions",
        1 => "1 version",
        var count => string.Create(CultureInfo.CurrentCulture, $"{count} versions"),
    };

    public bool Matches(string search) =>
        Game.Contains(search, StringComparison.CurrentCultureIgnoreCase) || Platform.Contains(search, StringComparison.CurrentCultureIgnoreCase);
}

public sealed class SaveVersionRowViewModel
{
    /// <param name="version">The version, <see langword="null"/> for a save without backedup</param>
    /// <param name="title">When the game saved it</param>
    /// <param name="isCurrent">The card has this version</param>
    public SaveVersionRowViewModel(SaveDetailViewModel owner, SaveVersion? version, string title, string backedUpText, bool isCurrent)
    {
        Version = version;
        Title = title;
        BackedUpText = backedUpText;
        IsCurrent = isCurrent;
        RestoreCommand = new AsyncRelayCommand(() => owner.RestoreAsync(this), () => CanRestore);
        ExportCommand = new AsyncRelayCommand(() => owner.ExportVersionAsync(this), () => IsStored);
    }

    public SaveVersion? Version { get; }

    public string Title { get; }

    public string BackedUpText { get; }

    public bool IsCurrent { get; }

    public bool IsStored => Version is not null;

    public bool CanRestore => IsStored && !IsCurrent;

    public bool CanBackUp => !IsStored;

    public IReadOnlyList<CoreTagViewModel> Tags => (IsCurrent, IsStored) switch
    {
        (true, true) => [new CoreTagViewModel("Backed up", TagKind.Success)],
        (true, false) => [new CoreTagViewModel("Not backed up", TagKind.Caution)],
        _ => [],
    };

    public IAsyncRelayCommand RestoreCommand { get; }

    public IAsyncRelayCommand ExportCommand { get; }
}
