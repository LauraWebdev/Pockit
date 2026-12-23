using System;
using System.IO;

namespace Pockit.App.Services;

public static class AppPaths
{
    public static string DataFolder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Pockit");

    public static string RecentFoldersFile => Path.Combine(DataFolder, "recent-folders.json");

    public static string SettingsFile => Path.Combine(DataFolder, "settings.json");

    public static string CacheFolder => Path.Combine(DataFolder, "cache");

    public static string DownloadsFolder => Path.Combine(DataFolder, "downloads");

    public static string UpdatesFolder => Path.Combine(DataFolder, "updates");

    public static string SaveBackupsFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Pockit", "Save backups");
}
