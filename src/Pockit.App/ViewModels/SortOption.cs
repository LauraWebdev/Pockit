using System;
using System.Collections.Generic;

namespace Pockit.App.ViewModels;

public sealed record SortOption<T>(string Name, Func<IEnumerable<T>, IEnumerable<T>> Apply)
{
    public override string ToString() => Name;
}
