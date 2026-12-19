using System;
using System.Collections.Generic;

namespace Arcemi.Models
{
    public sealed record GameDataBrowserEntry(string Name, string Group, string Status, string SearchText,
        Func<string, IGameData> Details)
    {
        public bool Matches(string term) => string.IsNullOrWhiteSpace(term)
            || Name.Contains(term, StringComparison.OrdinalIgnoreCase)
            || SearchText?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;
    }

    public sealed record GameDataBrowserFilter(string Label, Func<GameDataBrowserEntry, bool> Include,
        bool InitiallyEnabled = false);

    public sealed record GameDataBrowser(Func<IReadOnlyList<GameDataBrowserEntry>> Entries,
        IReadOnlyList<GameDataBrowserFilter> Filters) : IGameData;
}
