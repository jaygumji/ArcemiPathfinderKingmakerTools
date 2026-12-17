using System.Collections.Generic;
using System.Collections.Immutable;

namespace Arcemi.Models
{
    public enum SpellbookCompatibility { Native, Tested, Experimental }

    public sealed record SpellbookMergeOptions(bool TransferLearned = true, bool TransferCustom = true, bool PreserveLevels = true,
        SpellLevelHandling? Handling = null, ImmutableArray<int> CustomLevels = default);

    public sealed record SpellbookMergePreview(
        IGameUnitSpellBookEntry Source, IGameUnitSpellBookEntry Target, SpellbookMergeOptions Options,
        SpellbookCompatibility Compatibility, int CurrentCasterLevel, int CasterLevel, int MythicLevel,
        int? CurrentMaxSpellLevel, int? MaxSpellLevel, int MythicSpells, int LearnedSpells, int CustomSpells,
        string Warning, string Blocker, SpellLevelMapping Levels = null);

    public interface IGameSpellbookMerger
    {
        IReadOnlyList<IGameUnitSpellBookEntry> Targets(IGameUnitSpellBookEntry source);
        SpellbookMergePreview Preview(IGameUnitSpellBookEntry source, IGameUnitSpellBookEntry target, SpellbookMergeOptions options);
        // Revalidate the preview at confirmation. Return a message instead of applying stale changes.
        string Merge(SpellbookMergePreview preview);
        string MergedPath(IGameUnitSpellBookEntry book);
        int? CasterLevel(IGameUnitSpellBookEntry book);
    }
}
