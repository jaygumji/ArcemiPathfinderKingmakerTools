using System;
using System.Collections.Immutable;
using System.Linq;

namespace Arcemi.Models
{
    public enum SpellLevelHandling { Original, Cap, Proportional, InaccessibleOnly, Custom }

    public sealed record SpellLevelMapping(int SourceMaximum, int TargetMaximum, SpellLevelHandling Handling,
        ImmutableArray<int> CustomLevels = default)
    {
        public static SpellLevelMapping Create(int source, int target, SpellbookMergeOptions options)
        {
            var handling = options.Handling ?? (source > target ? SpellLevelHandling.Proportional : SpellLevelHandling.Original);
            return new(source, target, handling, options.CustomLevels);
        }

        public bool IsValid => SourceMaximum > 0 && TargetMaximum > 0 && Enum.IsDefined(Handling)
            && (Handling != SpellLevelHandling.Custom || (!CustomLevels.IsDefault && CustomLevels.Length == SourceMaximum
                && CustomLevels.All(level => level >= 1 && level <= TargetMaximum)));

        public int Destination(int level)
        {
            if (level < 1 || level > SourceMaximum) {
                return level;
            }
            // Round up to keep the lowest spell at level one. Never stretch a shorter list.
            int scaled = (level * Math.Min(SourceMaximum, TargetMaximum) + SourceMaximum - 1) / SourceMaximum;
            return Handling switch {
                SpellLevelHandling.Cap => Math.Min(level, TargetMaximum),
                SpellLevelHandling.Proportional => scaled,
                SpellLevelHandling.InaccessibleOnly when level > TargetMaximum => scaled,
                SpellLevelHandling.Custom => CustomLevels[level - 1],
                _ => level
            };
        }

        public ImmutableArray<int> CustomDefaults() => Enumerable.Range(1, SourceMaximum)
            .Select(i => Math.Min(TargetMaximum, Destination(i))).ToImmutableArray();
    }
}
