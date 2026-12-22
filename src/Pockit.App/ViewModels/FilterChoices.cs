using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Pockit.App.ViewModels;

public static class FilterChoices
{
    public static IEnumerable<string> ByName(IEnumerable<string> names) => names
        .Distinct(StringComparer.CurrentCultureIgnoreCase)
        .Order(StringComparer.CurrentCultureIgnoreCase);

    /// <summary>Replaces the choices of a filter</summary>
    /// <param name="choices">The choices of the dropdown</param>
    /// <param name="all">The first choice, which filters nothing</param>
    /// <param name="values">The other choices in order</param>
    /// <param name="selected">The selection before the refill</param>
    /// <returns><paramref name="selected"/> if it's a choice, else <paramref name="all"/></returns>
    public static string Refill(ObservableCollection<string> choices, string all, IEnumerable<string> values, string? selected)
    {
        choices.Clear();
        choices.Add(all);
        foreach (var value in values)
        {
            choices.Add(value);
        }

        return choices.FirstOrDefault(c => c.Equals(selected, StringComparison.OrdinalIgnoreCase)) ?? all;
    }
}
