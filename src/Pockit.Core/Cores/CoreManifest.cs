using System.Text.Json;
using System.Text.Json.Serialization;
using Pockit.Core.Json;
using Pockit.Core.Storage;

namespace Pockit.Core.Cores;

/// <summary><c>core.metadata</c> of <c>core.json</c></summary>
public sealed record CoreMetadata
{
    public IReadOnlyList<string>? PlatformIds { get; init; }

    public string? Shortname { get; init; }

    public string? Description { get; init; }

    public string? Author { get; init; }

    public string? Url { get; init; }

    public string? Version { get; init; }

    public string? DateRelease { get; init; }

    /// <summary>The first platform, defines folder names in <c>Assets</c> and <c>Saves</c></summary>
    [JsonIgnore]
    public string? MainPlatformId => PlatformIds?.FirstOrDefault();

    [JsonIgnore]
    public DateOnly? ReleaseDate => DateOnly.TryParseExact(DateRelease, "yyyy-MM-dd", out var date) ? date : null;
}

/// <summary><c>core.framework</c> of <c>core.json</c></summary>
public sealed record CoreFramework
{
    public string? VersionRequired { get; init; }

    public bool SleepSupported { get; init; }

    public CoreDock? Dock { get; init; }

    public CoreHardware? Hardware { get; init; }

    /// <summary>The oldest firmware the core runs on, or <see langword="null"/> when unknown</summary>
    [JsonIgnore]
    public FirmwareVersion? RequiredFirmware => FirmwareVersion.TryParse(VersionRequired, out var version) ? version : null;
}

public sealed record CoreDock(bool Supported, bool AnalogOutput);

public sealed record CoreHardware
{
    public bool LinkPort { get; init; }

    [JsonConverter(typeof(NullablePocketNumberConverter))]
    public long? CartridgeAdapter { get; init; }
}

/// <summary><c>updaters.json</c> of a core</summary>
public sealed record CoreUpdaters
{
    public IReadOnlyList<CoreReference>? Previous { get; init; }

    /// <summary>The license file the core needs at the root of the card</summary>
    public CoreLicense? License { get; init; }

    /// <summary>Whether the core used AI. Empty or missing when none</summary>
    public IReadOnlyList<string>? DeclareAi { get; init; }
}

/// <summary>Names a core by author and short name</summary>
public sealed record CoreReference(string? Author, string? Shortname, string? PlatformId)
{
    public string? Id => string.IsNullOrWhiteSpace(Author) || string.IsNullOrWhiteSpace(Shortname) ? null : $"{Author}.{Shortname}";
}

public sealed record CoreLicense(string? Filename);

/// <summary>What a core supports, from <see cref="CoreFramework"/></summary>
/// <param name="CartridgeAdapter"><see langword="null"/> when unknown</param>
public sealed record CoreFeatures(bool SleepAndSaveStates, bool Dock, bool AnalogDockOutput, bool? CartridgeAdapter)
{
    // Bit 31 of cartridge_adapter means "Leave cart power off". The Pocket turns -1 into 0x80000000
    private const long CartPowerOffBit = 1L << 31;

    public static CoreFeatures From(CoreFramework framework) => new(
        framework.SleepSupported,
        framework.Dock?.Supported == true,
        framework.Dock?.AnalogOutput == true,
        framework.Hardware?.CartridgeAdapter is { } adapter ? (adapter & CartPowerOffBit) == 0 : null);
}

/// <summary>Reads the JSON files in <c>Cores/{id}</c></summary>
public static class CoreFiles
{
    public const string CoreJson = "core.json";
    public const string DataJson = "data.json";
    public const string UpdatersJson = "updaters.json";
    public const string InfoText = "info.txt";
    public const string IconBin = "icon.bin";

    /// <exception cref="InvalidDataException">The file isn't valid or has no <c>core</c> object</exception>
    /// <exception cref="FileNotFoundException">The core has no <c>core.json</c></exception>
    public static async Task<(CoreMetadata Metadata, CoreFramework Framework)> ReadCoreJsonAsync(string coreFolder, CancellationToken cancellationToken = default)
    {
        var path = Path.Combine(coreFolder, CoreJson);
        var file = await PocketJson.ReadFileAsync<CoreJsonFile>(path, cancellationToken).ConfigureAwait(false) ?? throw new FileNotFoundException($"{path} doesn't exist.", path);

        if (file.Core?.Metadata is not { } metadata)
        {
            throw new InvalidDataException($"{path} has no 'core.metadata'.");
        }

        return (metadata, file.Core.Framework ?? new CoreFramework());
    }

    /// <returns>The data slots, or none when the core has no <c>data.json</c></returns>
    /// <exception cref="InvalidDataException">The file isn't valid</exception>
    public static async Task<IReadOnlyList<DataSlot>> ReadDataSlotsAsync(string coreFolder, CancellationToken cancellationToken = default)
    {
        var file = await PocketJson.ReadFileAsync<DataJsonFile>(Path.Combine(coreFolder, DataJson), cancellationToken).ConfigureAwait(false);
        return file?.Data?.DataSlots ?? [];
    }

    /// <returns>The updaters, or <see langword="null"/> when the core has none or the file is broken</returns>
    public static async Task<CoreUpdaters?> ReadUpdatersAsync(string coreFolder, CancellationToken cancellationToken = default)
    {
        try
        {
            return await PocketJson.ReadFileAsync<CoreUpdaters>(Path.Combine(coreFolder, UpdatersJson), cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    private sealed record CoreJsonFile(CoreJsonContent? Core);

    private sealed record CoreJsonContent(CoreMetadata? Metadata, CoreFramework? Framework);

    private sealed record DataJsonFile(DataJsonContent? Data);

    private sealed record DataJsonContent(IReadOnlyList<DataSlot>? DataSlots);
}
