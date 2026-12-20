using System;
using System.Collections.Generic;
using System.Linq;

namespace Pockit.App.ViewModels;

/// <summary>How the lists name platforms</summary>
public static class PlatformLabel
{
    public const string Unknown = "Unknown platform";

    /// <summary>The name, else the id, else <see cref="Unknown"/></summary>
    public static string Of(string? name, string? id = null) => !string.IsNullOrWhiteSpace(name) ? name : !string.IsNullOrWhiteSpace(id) ? id : Unknown;

    /// <summary>Sorts <see cref="Unknown"/> after all other platforms</summary>
    public static int Rank(string label) => label == Unknown ? 1 : 0;

    public static IEnumerable<string> Order(IEnumerable<string> labels) => labels
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(Rank)
        .ThenBy(l => l, StringComparer.CurrentCultureIgnoreCase);
}
