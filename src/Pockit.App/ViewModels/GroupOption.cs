using System;
using System.Collections.Generic;
using System.Linq;

namespace Pockit.App.ViewModels;

public sealed record GroupOption<T>(string Name, Func<T, string>? TitleOf, Func<string, int>? RankOf = null)
{
    public static GroupOption<T> None { get; } = new("None", null);

    public bool IsNone => TitleOf is null;

    public override string ToString() => Name;

    public IEnumerable<(string Title, List<T> Rows)> Apply(IEnumerable<T> sorted)
    {
        if (TitleOf is null)
        {
            var all = sorted.ToList();
            return all.Count > 0 ? [(string.Empty, all)] : [];
        }

        return sorted.GroupBy(TitleOf, StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(g => RankOf?.Invoke(g.Key) ?? 0)
            .ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => (g.Key, g.ToList()));
    }

    public static Func<string, int> Last(string title) => t => t == title ? 1 : 0;
}
