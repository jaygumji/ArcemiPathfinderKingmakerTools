using System;

namespace Arcemi.Models.Warhammer40KRogueTrader
{
    public sealed record W40KRTLocalizationCacheInfo(string Path, long? SizeBytes, DateTime? UpdatedUtc,
        int? LocalizedNameCount, bool LoadedFromCache, TimeSpan LoadDuration, string Warning);
}
