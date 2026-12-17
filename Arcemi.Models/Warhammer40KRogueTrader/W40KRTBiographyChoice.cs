using System.Collections.Generic;

namespace Arcemi.Models.Warhammer40KRogueTrader
{
    internal sealed record W40KRTBiographyChoice(string Direction, int Points, string Description)
    {
        public static bool IsSource(BlueprintMetadataEntry entry) =>
            entry.TypeFullName == W40KRTBlueprintProvider.Answer.FullName || entry.TypeFullName == W40KRTBlueprintProvider.Cue.FullName;

        public static W40KRTBiographyChoice Resolve(string direction, int points, string key, IReadOnlyDictionary<string, W40KRTLocalizationEntry> locale)
        {
            if (direction is not ("Hope" or "Faith" or "Corruption") || points <= 0 || !key.HasValue()
                || locale?.TryGetValue(key, out var text) != true || string.IsNullOrWhiteSpace(text?.Text)) {
                return null;
            }
            return new W40KRTBiographyChoice(direction, points, text.Text.Trim());
        }
    }

    internal sealed class W40KRTBiographyEntry(IBlueprintMetadataEntry entry, W40KRTBiographyChoice choice, bool ambiguous) : IBlueprintMetadataEntry
    {
        public string Id => entry.Id;
        public BlueprintType Type => entry.Type;
        public string Path => entry.Path;
        public string Direction => choice.Direction;
        public int Points => choice.Points;
        public BlueprintName Name { get; } = new BlueprintName(entry.Type,
            $"{choice.Description} (+{choice.Points})" + (ambiguous ? $" [{entry.Id[..System.Math.Min(8, entry.Id.Length)]}]" : ""), entry.Name.Original);
        public string DisplayName => Name.DisplayName;
    }
}
