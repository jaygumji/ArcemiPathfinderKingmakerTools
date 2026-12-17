using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.PathfinderWotr.WotrSpellbookData;

namespace Arcemi.Models.PathfinderWotr
{
    internal sealed class WotrSpellbookMerger(WotrGameUnitSpellCasterModel caster) : IGameSpellbookMerger
    {
        private readonly WotrSpellbookData _data = new();
        private CharacterModel Character => caster.Ref.Descriptor;
        private IReadOnlyList<ClassModel> Classes => Character.Progression?.Classes ?? [];
        private static string Book(ClassModel c) => (string)c.GetAccessor().UnderlyingObject["Spellbook"];
        private static bool IsPath(ClassModel c) => c.Level > 0 && c.CharacterClass != null && (Paths.ContainsKey(c.CharacterClass) || c.IsMythic && !c.IsMythicChampion);

        private ClassModel Path(WotrGameUnitSpellBookEntry book)
        {
            var matches = Classes.Where(c => IsPath(c) && Book(c) == book.Ref.Key).ToArray();
            return matches.Length == 1 ? matches[0] : null;
        }

        public string MergedPath(IGameUnitSpellBookEntry book)
        {
            if (book is WotrGameUnitSpellBookEntry { Type: "Mythic" } entry && Path(entry) is { } path) {
                return Paths.GetValueOrDefault(path.CharacterClass) ?? GameDefinition.Pathfinder_WrathOfTheRighteous.Resources.Blueprints.GetNameOrBlueprint(path.CharacterClass);
            }
            return null;
        }

        public int? CasterLevel(IGameUnitSpellBookEntry book) => book.Type == "StandaloneMythic" ? book.Level : book.Level + book.Modifier;

        private bool Unique(WotrGameUnitSpellBookEntry book) => book.Ref.Key != null && book.Ref.Key == book.Ref.Value.Blueprint
            && Character.Spellbooks.Count(b => b.Key == book.Ref.Key) == 1 && Character.Spellbooks.Contains(book.Ref);

        public IReadOnlyList<IGameUnitSpellBookEntry> Targets(IGameUnitSpellBookEntry source)
        {
            if (source is not WotrGameUnitSpellBookEntry { Type: "StandaloneMythic" } entry
                || !caster.SpellBooks.Contains(source) || !Unique(entry) || Path(entry) == null) {
                return [];
            }
            return caster.SpellBooks.OfType<WotrGameUnitSpellBookEntry>()
                .Where(t => t.Type == "Normal" && Unique(t) && t.Ref.Key != entry.Ref.Key && Path(t) == null
                    && t.KnownSpells.Count > 0 && Classes.Any(c => c.Level > 0 && Book(c) == t.Ref.Key))
                .ToArray();
        }

        private sealed record Move(JObject Spell, string Field, int Level);
        private sealed class Plan
        {
            public List<Move> Moves { get; } = new();
            public List<(string Blueprint, int Level)> Additions { get; } = new();
            public JObject Feature { get; set; }
            public ClassModel Path { get; set; }
            public string List { get; set; }
        }

        public SpellbookMergePreview Preview(IGameUnitSpellBookEntry source, IGameUnitSpellBookEntry target, SpellbookMergeOptions options)
            => Prepare(source, target, options, new Plan());

        private SpellbookMergePreview Prepare(IGameUnitSpellBookEntry source, IGameUnitSpellBookEntry target,
            SpellbookMergeOptions options, Plan plan)
        {
            SpellLevelMapping mapping = null;
            SpellbookMergePreview Block(string reason) => new(source, target, options, SpellbookCompatibility.Experimental,
                0, 0, 0, null, null, 0, 0, 0, null, reason, mapping);
            if (!Targets(source).Contains(target)) {
                return Block("These spellbooks are no longer available for merging.");
            }

            var from = (WotrGameUnitSpellBookEntry)source;
            var to = (WotrGameUnitSpellBookEntry)target;
            var path = plan.Path = Path(from);
            // MythicExperience includes ranks still waiting for a level-up.
            int rank = Classes.Where(c => c.IsMythicChampion || IsPath(c)).Sum(c => c.Level);
            if (rank is < 1 or > 10 || target.Level < 0 || target.Level > 40) {
                return Block("Check the saved class levels before merging.");
            }
            var list = plan.List = Id(_data.Load(from.Ref.Key)?["m_MythicSpellList"]) ?? from.SpecialLists?.FirstOrDefault();
            if (string.IsNullOrEmpty(list) || to.SpecialLists == null) {
                return Block("Missing spell list data. Check the game folder and the saved spellbooks.");
            }
            var selection = _data.Selection(path.CharacterClass, list);
            if (selection != null) {
                var facts = caster.Ref.Facts?.Items.Where(f => f.Blueprint == selection).ToArray() ?? [];
                if (facts.Length != 1) {
                    return Block("The mythic spellbook selection feature is missing or ambiguous.");
                }
                plan.Feature = facts[0].GetAccessor().UnderlyingObject;
                if (plan.Feature["Param"] is JObject parameter && parameter["Blueprint"] is JToken chosen
                    && (string)chosen != from.Ref.Key) {
                    return Block("The mythic selection already points to a different spellbook.");
                }
            }
            int current = CasterLevel(target).Value;
            int combined = target.Level + rank;
            int? max = _data.Maximum(to.Ref.Key, combined);
            var levels = _data.Load(list)?["SpellsByLevel"] as JArray;
            var mythic = new Dictionary<string, int>();
            if (levels != null) {
                foreach (var group in levels.OfType<JObject>()) {
                    if (group["SpellLevel"]?.Type == JTokenType.Integer && group["m_Spells"] is JArray spells) {
                        foreach (var id in spells.Values<string>().Where(id => id != null)) {
                            mythic.TryAdd(Id(id), (int)group["SpellLevel"]);
                        }
                    }
                }
            }

            int sourceMax = mythic.Values.DefaultIfEmpty(0).Max();
            int targetMax = _data.EventualMaximum(to.Ref.Key);
            if (sourceMax > 0 && targetMax > 0) {
                mapping = SpellLevelMapping.Create(sourceMax, targetMax, options);
                if (!mapping.IsValid || targetMax >= target.KnownSpells.Count) {
                    return Block("The selected levels do not fit the target spellbook.");
                }
            }
            else if (options.Handling is not (null or SpellLevelHandling.Original)) {
                return Block("Scaling needs spell lists and progression tables. Check the game folder.");
            }
            bool remap = mapping != null && mapping.Handling != SpellLevelHandling.Original;
            var known = new HashSet<(string, int)>();
            var existing = new HashSet<string>();
            for (int level = 0; level < to.Ref.Value.KnownSpells.Count; level++) {
                foreach (var spell in to.Ref.Value.KnownSpells[level]) {
                    known.Add((spell.Blueprint, level));
                    if (!remap || level <= targetMax) {
                        existing.Add(spell.Blueprint);
                    }
                }
            }
            int learned = 0, custom = 0, added = 0;
            var raw = from.Ref.Value.GetAccessor().UnderlyingObject;
            var transferred = new HashSet<string>();
            foreach (string field in new[] { "m_KnownSpells", "m_CustomSpells", "m_SpecialSpells" }) {
                if (raw[field] is not JArray rows || (field == "m_CustomSpells" && !options.TransferCustom)) {
                    continue;
                }
                for (int i = 0; i < rows.Count; i++) {
                    if (rows[i] is not JArray row) {
                        return Block("The source spellbook contains an unreadable spell level.");
                    }
                    for (int j = 0; j < row.Count; j++) {
                        if (row[j] is not JObject spell) {
                            return Block("The source spellbook contains an unreadable spell.");
                        }
                        int level = i;
                        if (field == "m_KnownSpells") {
                            string id = from.Ref.Value.KnownSpells[i][j].Blueprint;
                            if (string.IsNullOrEmpty(id)) {
                                return Block("A learned spell has no blueprint.");
                            }
                            bool special = mythic.TryGetValue(id, out int natural);
                            bool isMythic = special || (bool?)spell["IsFromMythicSpellList"] == true;
                            if (!isMythic && !options.TransferLearned) {
                                continue;
                            }
                            if (special && (!options.PreserveLevels || i == natural || (remap && i > targetMax))) {
                                level = mapping?.Destination(natural) ?? natural;
                            }
                            if (level < 0 || level >= target.KnownSpells.Count) {
                                return Block("The target has no slot for this spell level.");
                            }
                            if ((isMythic && options.PreserveLevels && existing.Contains(id)) || !known.Add((id, level))) {
                                continue;
                            }
                            transferred.Add(id);
                            if (isMythic) {
                                added++;
                            }
                            else {
                                learned++;
                            }
                        }
                        else if (field == "m_CustomSpells") {
                            custom++;
                        }
                        plan.Moves.Add(new(spell, field, level));
                    }
                }
            }
            // The game can grant original levels on later rank-ups, but it does not retain
            // an editor mapping. Store remapped spells now, even for slots unlocked later.
            foreach (var (id, natural) in mythic) {
                int level = mapping?.Destination(natural) ?? natural;
                if (level > 0 && (level <= max || remap) && level < target.KnownSpells.Count && !known.Contains((id, level))
                    && !(options.PreserveLevels && (existing.Contains(id) || transferred.Contains(id)))) {
                    plan.Additions.Add((id, level));
                }
            }

            if (plan.Moves.Any(move => to.Ref.Value.GetAccessor().UnderlyingObject[move.Field] is JArray levels
                && levels.Count > move.Level && levels[move.Level] is not JArray)) {
                return Block("The target spellbook contains an unreadable spell level.");
            }
            if (WouldBreakReferences(raw, plan.Moves)) {
                return Block("A shortcut or another saved reference needs a spell that would be discarded. Enable spell transfers or clear the shortcut first.");
            }
            string warning = max == null || mythic.Count == 0
                ? "Incomplete game blueprint data. Only saved spells will transfer. Check the game folder for a full preview."
                : remap ? "Scaling is experimental. Mapped spells are saved now, but higher slots still require progression. The game may also grant copies at their original levels."
                : null;
            return new(source, target, options, _data.Compatibility(path.CharacterClass, selection, to.Ref.Key),
                current, combined, rank, _data.Maximum(to.Ref.Key, current), max, added + plan.Additions.Count, learned, custom, warning, null, mapping);
        }

        // Spell shortcuts and custom spells can point into the disappearing book. Moving the original
        // tokens preserves their IDs, including nested metamagic objects.
        private static bool WouldBreakReferences(JObject source, List<Move> moves)
        {
            var removed = source.DescendantsAndSelf().OfType<JObject>().ToHashSet();
            foreach (var move in moves) {
                removed.ExceptWith(move.Spell.DescendantsAndSelf().OfType<JObject>());
            }
            var ids = removed.Select(o => (string)o["$id"]).Where(id => id != null).ToHashSet();
            return source.Root is JContainer root && root.Descendants().OfType<JObject>()
                .Any(o => o["$ref"] is JToken id && ids.Contains((string)id) && !removed.Contains(o));
        }

        public string Merge(SpellbookMergePreview preview)
        {
            var plan = new Plan();
            var current = Prepare(preview.Source, preview.Target, preview.Options, plan);
            if (current.Blocker != null || current != preview) {
                return current.Blocker ?? "Spellbook data changed. Reopen the preview before merging.";
            }
            var source = ((WotrGameUnitSpellBookEntry)preview.Source).Ref;
            var target = ((WotrGameUnitSpellBookEntry)preview.Target).Ref.Value;
            var data = target.GetAccessor().UnderlyingObject;
            foreach (var move in plan.Moves) {
                if (data[move.Field] is not JArray levels) {
                    levels = new JArray();
                    data[move.Field] = levels;
                }
                while (levels.Count < target.KnownSpells.Count || levels.Count <= move.Level) {
                    levels.Add(new JArray());
                }
                move.Spell.Remove();
                ((JArray)levels[move.Level]).Add(move.Spell);
            }
            ((IModelContainer)target.KnownSpells).Refresh();
            ((IModelContainer)target.CustomSpells)?.Refresh();
            ((IModelContainer)target.SpecialSpells)?.Refresh();
            foreach (var (id, level) in plan.Additions) {
                var spell = target.KnownSpells.Add(level);
                spell.Blueprint = id;
                spell.UniqueId = Guid.NewGuid().ToString();
                spell.GetAccessor().UnderlyingObject["IsFromMythicSpellList"] = true;
            }
            if (!target.SpecialLists.Contains(plan.List)) {
                target.SpecialLists.Add(plan.List);
            }
            plan.Path.GetAccessor().UnderlyingObject["Spellbook"] = target.Blueprint;
            if (plan.Feature != null) {
                plan.Feature["Param"] = new JObject { ["Blueprint"] = target.Blueprint };
            }
            target.Type = "Mythic";
            target.MythicLevelInternal = preview.MythicLevel;
            Character.Spellbooks.Remove(source);
            caster.RefreshBooks();
            return null;
        }
    }
}
