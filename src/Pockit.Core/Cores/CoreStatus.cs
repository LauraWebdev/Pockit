using Pockit.Core.Storage;

namespace Pockit.Core.Cores;

[Flags]
public enum CoreHints
{
    None = 0,
    UpdateAvailable = 1 << 0,
    Replaced = 1 << 1,
    NeedsNewerFirmware = 1 << 2,
    RequiresLicense = 1 << 3,
    Analogizer = 1 << 4,
    Broken = 1 << 5,
}

/// <summary>An installed core with a status</summary>
/// <param name="Catalog">The library entry, or <see langword="null"/></param>
/// <param name="ReplacedBy">The id of the core that replaces this one</param>
public sealed record InstalledCoreStatus(InstalledCore Core, CatalogCore? Catalog, CoreHints Hints, string? ReplacedBy);

/// <summary>A core that isn't installed</summary>
public sealed record AvailableCoreStatus(CatalogCore Core, CoreHints Hints);

/// <summary>Combines the cores on the card with the openFPGA library</summary>
public static class CoreStatus
{
    public static IReadOnlyList<InstalledCoreStatus> ForInstalled(IReadOnlyList<InstalledCore> installed, IReadOnlyList<CatalogCore> catalog, FirmwareVersion? device)
    {
        var byId = catalog.ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);
        var replacedBy = ReplacedBy(catalog);

        return installed.Select(core =>
        {
            byId.TryGetValue(core.Id, out var entry);
            replacedBy.TryGetValue(core.Id, out var replacement);

            var hints = CoreHints.None;
            if (core.IsBroken)
            {
                hints |= CoreHints.Broken;
            }

            if (entry is not null && IsUpdate(core.Metadata.Version, entry.Latest.Metadata.Version))
            {
                hints |= CoreHints.UpdateAvailable;
            }

            if (replacement is not null)
            {
                hints |= CoreHints.Replaced;
            }

            if (NeedsNewerFirmware(core.Framework.RequiredFirmware, device))
            {
                hints |= CoreHints.NeedsNewerFirmware;
            }

            if (entry?.Latest.RequiresLicense == true)
            {
                hints |= CoreHints.RequiresLicense;
            }

            if (core.Id.EndsWith("_Analogizer", StringComparison.OrdinalIgnoreCase))
            {
                hints |= CoreHints.Analogizer;
            }

            return new InstalledCoreStatus(core, entry, hints, replacement);
        }).ToArray();
    }

    /// <summary>Library cores that aren't installed</summary>
    public static IReadOnlyList<AvailableCoreStatus> ForAvailable(IReadOnlyList<InstalledCore> installed, IReadOnlyList<CatalogCore> catalog,
        IReadOnlySet<string> hidden, FirmwareVersion? device)
    {
        var installedIds = installed.Select(c => c.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return catalog
            .Where(core => !installedIds.Contains(core.Id) && !hidden.Contains(core.Id))
            .Select(core => new AvailableCoreStatus(core, Hints(core.Latest, core, device)))
            .ToArray();
    }

    /// <summary>The hints of one release</summary>
    public static CoreHints Hints(CoreRelease release, CatalogCore core, FirmwareVersion? device)
    {
        var hints = CoreHints.None;
        if (NeedsNewerFirmware(release.Framework.RequiredFirmware, device))
        {
            hints |= CoreHints.NeedsNewerFirmware;
        }

        if (release.RequiresLicense)
        {
            hints |= CoreHints.RequiresLicense;
        }

        if (core.IsAnalogizer)
        {
            hints |= CoreHints.Analogizer;
        }

        return hints;
    }

    /// <summary>The library's version counts as an update when it differs from the installed one</summary>
    public static bool IsUpdate(string? installed, string? latest)
    {
        if (string.IsNullOrWhiteSpace(latest) || string.IsNullOrWhiteSpace(installed))
        {
            return false;
        }

        installed = installed.Trim();
        latest = latest.Trim();
        return !latest.Equals(installed, StringComparison.OrdinalIgnoreCase)
               && !latest.Contains(installed, StringComparison.OrdinalIgnoreCase)
               && !installed.Contains(latest, StringComparison.OrdinalIgnoreCase);
    }

    private static bool NeedsNewerFirmware(FirmwareVersion? required, FirmwareVersion? device)
    {
        return required is { } needed && device is { } current && !current.MeetsRequirement(needed);
    }

    private static Dictionary<string, string> ReplacedBy(IReadOnlyList<CatalogCore> catalog)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var core in catalog)
        {
            foreach (var old in core.Replaces.Where(id => !id.Equals(core.Id, StringComparison.OrdinalIgnoreCase)))
            {
                result.TryAdd(old, core.Id);
            }
        }

        return result;
    }
}
