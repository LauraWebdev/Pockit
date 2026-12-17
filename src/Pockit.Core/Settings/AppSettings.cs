using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pockit.Core.Settings;

public enum AppTheme
{
    System,
    Light,
    Dark,
}

/// <summary>The user's settings</summary>
public sealed record AppSettings
{
    public AppTheme Theme { get; init; } = AppTheme.System;

    public IReadOnlyList<string> HiddenCores { get; init; } = [];

    public string? GitHubToken { get; init; }

    public IReadOnlyList<string> PackSources { get; init; } = [];

    public bool UseBuiltInPackSource { get; init; } = true;

    public bool WritePaletteGbp { get; init; }

    public string? SaveBackupFolder { get; init; }
}

/// <summary>Encrypts secrets in the settings file</summary>
public static class SecretProtector
{
    private const string WindowsPrefix = "dpapi:";
    private const string PlainPrefix = "plain:";

    private static readonly byte[] Entropy = "Pockit.Settings"u8.ToArray();

    public static string? Protect(string? secret)
    {
        if (string.IsNullOrWhiteSpace(secret))
        {
            return null;
        }

        var bytes = System.Text.Encoding.UTF8.GetBytes(secret.Trim());
        return OperatingSystem.IsWindows() ? WindowsPrefix + Convert.ToBase64String(
        System.Security.Cryptography.ProtectedData.Protect(bytes, Entropy, System.Security.Cryptography.DataProtectionScope.CurrentUser)
        ) : PlainPrefix + Convert.ToBase64String(bytes);
    }

    /// <returns>The secret, or <see langword="null"/> when there is none</returns>
    public static string? Unprotect(string? stored)
    {
        try
        {
            if (stored?.StartsWith(WindowsPrefix, StringComparison.Ordinal) == true && OperatingSystem.IsWindows())
            {
                var bytes = System.Security.Cryptography.ProtectedData.Unprotect(
                    Convert.FromBase64String(stored[WindowsPrefix.Length..]), Entropy,
                    System.Security.Cryptography.DataProtectionScope.CurrentUser
                );
                return System.Text.Encoding.UTF8.GetString(bytes);
            }

            if (stored?.StartsWith(PlainPrefix, StringComparison.Ordinal) == true)
            {
                return System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(stored[PlainPrefix.Length..]));
            }
        }
        catch (Exception e) when (e is FormatException or System.Security.Cryptography.CryptographicException)
        {
            System.Diagnostics.Trace.TraceWarning($"The stored secret can't be read: {e.Message}");
        }

        return null;
    }
}

/// <summary>Reads and writes <see cref="AppSettings"/> as a JSON file</summary>
public sealed class AppSettingsStore(string filePath)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    public string FilePath { get; } = filePath;

    public AppSettings Load()
    {
        try
        {
            using var stream = File.OpenRead(FilePath);
            return JsonSerializer.Deserialize<AppSettings>(stream, JsonOptions) ?? new AppSettings();
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException or JsonException or IOException or UnauthorizedAccessException)
        {
            return new AppSettings();
        }
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        var directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // Write into a temp file so a broken write doesn't get written
        var tempPath = FilePath + ".tmp";
        await using (var stream = File.Create(tempPath))
        {
            await JsonSerializer.SerializeAsync(stream, settings, JsonOptions, cancellationToken).ConfigureAwait(false);
        }

        File.Move(tempPath, FilePath, overwrite: true);
    }
}
