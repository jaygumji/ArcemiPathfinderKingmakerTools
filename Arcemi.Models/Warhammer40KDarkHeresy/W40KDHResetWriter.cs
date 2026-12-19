using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    // Run after reference splitting and source repair. Every offset below belongs
    // to the same newly parsed party, including any earlier variable-length edits.
    internal sealed class W40KDHResetWriter(byte[] bytes, W40KDHPartyData party)
    {
        private readonly Dictionary<OwlRecordList, OwlListEdit> _facts = new();
        private readonly Dictionary<W40KDHParsedUnitStats, OwlListEdit> _selections = new();
        private readonly Dictionary<W40KDHParsedUnitStats, OwlListEdit> _modifiers = new();
        private readonly List<(int Start, int End)> _removed = new();
        private readonly W40KDHOwlFeatureWriter _writer = new(party.WritableFeatureTypes, bytes);

        public byte[] Apply(Dictionary<string, W40KDHProgressionReset> plans)
        {
            foreach (var (id, plan) in plans) {
                Stage(party.Units.Single(u => u.EntityId == id), plan);
            }
            PromoteSharedBlueprints();
            var parts = new OwlListEdit();
            foreach (var unit in _selections.Keys.Union(_modifiers.Keys)) {
                var list = unit.SelectionsList;
                int growth = 0;
                if (_selections.TryGetValue(unit, out var edit)) {
                    growth = ApplyList(list.List, edit);
                }
                if (_modifiers.TryGetValue(unit, out var mods)) {
                    growth += ApplyList(unit.ModifiersField, mods);
                }
                growth = Resize(parts, list.Container, growth);
                Resize(parts, unit.PartsField, growth);
            }
            byte[] updated = W40KDHOwlFeatureWriter.Apply(bytes, party.Scene, _facts, parts);
            Verify(W40KDHOwlTraversal.ReadParty(updated), plans);
            return updated;

            int ApplyList(OwlFieldRange field, OwlListEdit edit)
            {
                int count = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(field.PayloadOffset + 7));
                WriteCount(field.PayloadOffset + 7, count - edit.Removed);
                parts.Changes.AddRange(edit.Changes);
                return Resize(parts, field, edit.Changes.Sum(c => c.Value.Length - (c.End - c.Start)));
            }
        }

        private void Stage(W40KDHParsedUnitStats unit, W40KDHProgressionReset reset)
        {
            var facts = unit.ProgressionSelections.Where(f => f.IsFeatureFact).ToArray();
            if (reset.ChangingCareer || reset.Level < unit.CharacterLevel) {
                if (unit.LevelOffset is not int level || reset.Level < 1 || reset.Career == null) {
                    throw new InvalidDataException("Unable to isolate the saved character level.");
                }
                var path = facts.Single(f => f.FeatureBlueprint == reset.Career && f.ActiveFactRankOffset.HasValue);
                if (path.Rank != unit.CharacterLevel || path.Record?.Blueprint == null) {
                    throw new InvalidDataException("The saved career rank does not match the character level.");
                }
                WriteCount(level, reset.Level);
                WriteCount(path.ActiveFactRankOffset.Value, reset.Level);
                uint pathId = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(path.Record.Blueprint.PayloadOffset + 1));
                var additions = reset.StartingFeatures.Distinct().Where(id => !facts.Any(f => f.FeatureBlueprint == id
                    && f.ActiveFactRankOffset.HasValue && !reset.RemovedFacts.Contains(f.FactId)))
                    .Select(id => _writer.CreateFeature(unit.EntityId, reset.StartingFactId(id), id,
                        W40KDHOwlFeatureWriter.FeatureBlueprintType, null, 1, pathId, 1)).ToArray();
                _facts.Add(unit.FactList, new() { Additions = additions });
            }
            foreach (var fact in facts) {
                if (reset.RemovedFacts.Contains(fact.FactId)) {
                    Remove(fact.Record);
                }
                else if (fact.Sources.Any(reset.RemoveSource)) {
                    TrimSources(fact, reset);
                }
            }
            var abilities = new HashSet<string>();
            foreach (var status in unit.FactStatuses.Where(s => s.GrantedBy != null
                && (reset.RemovedFacts.Contains(s.GrantedBy) || reset.ChangedParents.Contains(s.GrantedBy)))) {
                Remove(status.Record);
                abilities.Add(status.Blueprint);
            }
            foreach (var modifier in unit.Modifiers.Where(m => abilities.Contains(m.Ability)
                || reset.RemovedFacts.Contains(m.Source) || reset.ChangedParents.Contains(m.Source))) {
                if (unit.SelectionsList == null || unit.ModifiersField.LengthOffset < unit.SelectionsList.Container.PayloadOffset
                    || unit.ModifiersField.End > unit.SelectionsList.Container.End) {
                    throw new InvalidDataException("Unable to isolate an ability modifier.");
                }
                Delete(Modifiers(unit), modifier.Start, modifier.End);
            }
            foreach (var selection in unit.ProgressionSelections.Where(s => !s.IsFeatureFact && reset.Removes(s))) {
                if (unit.SelectionsList == null || selection.SelectionSpan is not { } span
                    || span.Start < unit.SelectionsList.List.PayloadOffset + 11 || span.End > unit.SelectionsList.List.End) {
                    throw new InvalidDataException("Unable to isolate a saved progression selection.");
                }
                Delete(Selections(unit), span.Start, span.End);
            }
        }

        private OwlListEdit Modifiers(W40KDHParsedUnitStats unit)
        {
            if (!_modifiers.TryGetValue(unit, out var edit)) {
                _modifiers.Add(unit, edit = new());
            }
            return edit;
        }

        private void TrimSources(W40KDHParsedProgressionSelection fact, W40KDHProgressionReset reset)
        {
            var field = fact.SourceRange;
            if (field == null || fact.Record == null || fact.ActiveFactRankOffset is not int rank
                || field.LengthOffset < fact.Record.Start || field.End > fact.Record.End || field.Length < 11
                || BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(field.PayloadOffset + 7)) != fact.Sources.Length
                || fact.Sources[0].Start != field.PayloadOffset + 11 || fact.Sources[^1].End != field.End) {
                throw new InvalidDataException("Unable to isolate the ranks of a shared advancement.");
            }
            var removed = fact.Sources.Where(reset.RemoveSource).ToArray();
            int remaining = fact.Sources.Length - removed.Length;
            int value = fact.Rank - removed.Count(s => s.Rank > 0);
            if (value < 1 || removed.Any(s => s.Parent != null)) {
                throw new InvalidDataException("A feature has multiple conflicting sources.");
            }
            WriteCount(rank, value);
            var edit = Facts(fact.Record.List);
            if (remaining == 0) {
                // Preserve manually assigned ranks outside the level-up grid.
                var source = fact.Sources.Single();
                var path = fact.PathField;
                if (path?.Length != 5 || bytes[path.PayloadOffset] != 1 || path.PayloadOffset < source.Start || path.End > source.End) {
                    throw new InvalidDataException("The remaining advancement needs a path reference.");
                }
                uint id = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(path.PayloadOffset + 1));
                edit.Replace(field, _writer.AdvancementSource(id, value));
                _removed.Add((field.PayloadOffset, field.End));
                return;
            }
            WriteCount(field.PayloadOffset + 7, remaining);
            foreach (var source in removed) {
                edit.Changes.Add((source.Start, source.End, []));
                _removed.Add((source.Start, source.End));
            }
            Resize(edit, field, -removed.Sum(s => s.End - s.Start));
        }

        private void Remove(OwlRecord record)
        {
            if (record?.List == null || record.Start < record.List.List.PayloadOffset + 11 || record.End > record.List.List.End) {
                throw new InvalidDataException("Unable to isolate a granted feature or ability.");
            }
            Delete(Facts(record.List), record.Start, record.End);
        }

        private void Delete(OwlListEdit edit, int start, int end)
        {
            edit.Removed++;
            edit.Changes.Add((start, end, []));
            _removed.Add((start, end));
        }

        private void WriteCount(int offset, int count) => BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(offset), count);

        private static int Resize(OwlListEdit edit, OwlFieldRange field, int delta)
        {
            byte[] length = W40KDHOwlWriter.Length(checked(field.Length + delta));
            edit.Changes.Add((field.LengthOffset, field.PayloadOffset, length));
            return delta + length.Length - field.PrefixLength;
        }

        private OwlListEdit Facts(OwlRecordList list)
        {
            if (!_facts.TryGetValue(list, out var edit)) {
                _facts.Add(list, edit = new());
            }
            return edit;
        }

        private OwlListEdit Selections(W40KDHParsedUnitStats unit)
        {
            if (!_selections.TryGetValue(unit, out var edit)) {
                _selections.Add(unit, edit = new());
            }
            return edit;
        }

        // A removed feature or selection can define a blueprint shared with
        // another character. Preserve the ID at its first surviving reference.
        private void PromoteSharedBlueprints()
        {
            if (_removed.Count == 0) {
                return;
            }
            var references = W40KDHOwlWriter.IndexReferences(bytes, party.Scene);
            var records = party.Units.SelectMany(u => u.ProgressionSelections.Select(f => f.Record)
                .Concat(u.FactStatuses.Select(f => f.Record))).Where(r => r?.Blueprint != null).ToArray();
            foreach (var (start, end) in _removed) {
                for (int i = start; i <= end - 7; i++) {
                    if (bytes[i] != 2) {
                        continue;
                    }
                    int type = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(i + 5));
                    if (type <= 13 || type >= party.TypeCount
                        || !references.TryGetValue(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i + 1)), out var offsets)) {
                        continue;
                    }
                    int pos = offsets.FirstOrDefault(o => o > 0 && bytes[o - 1] == 5 && !_removed.Any(r => r.Start <= o && o < r.End));
                    if (pos == 0) {
                        continue;
                    }
                    if (pos <= i || i + 45 > end || bytes.AsSpan(i + 7, 6) is not [0, 36, 12, 0, 1, 32]) {
                        throw new InvalidDataException($"A removed record still has a shared object at {i} referenced from {pos}.");
                    }
                    var definition = bytes.AsSpan(i, 45).ToArray();
                    var record = records.FirstOrDefault(r => r.Blueprint.PayloadOffset == pos && r.Blueprint.Length == 5);
                    if (record != null) {
                        Facts(record.List).Replace(record.Blueprint, definition);
                        continue;
                    }
                    var holder = party.Units.FirstOrDefault(u => u.SelectionsList != null && u.Modifiers.Any(m =>
                        m.Blueprint is { Length: 5 } field && field.PayloadOffset == pos));
                    if (holder != null) {
                        Modifiers(holder).Replace(holder.Modifiers.Single(m => m.Blueprint?.PayloadOffset == pos).Blueprint, definition);
                        continue;
                    }
                    var owner = party.Units.FirstOrDefault(u => u.SelectionsList != null && u.ProgressionSelections.Any(s =>
                        s.SelectionField is { Length: 5 } field && field.PayloadOffset == pos));
                    if (owner == null) {
                        throw new InvalidDataException($"Unable to move a shared blueprint from {i} to {pos}.");
                    }
                    Selections(owner).Replace(owner.ProgressionSelections.Single(s => s.SelectionField?.PayloadOffset == pos).SelectionField, definition);
                }
            }
        }

        private void Verify(W40KDHPartyData reopened, Dictionary<string, W40KDHProgressionReset> plans)
        {
            foreach (var unit in party.Units.Where(u => u.IsMainCharacter || u.IsCompanion)) {
                var other = reopened.Units.Single(u => u.EntityId == unit.EntityId);
                var reset = plans.GetValueOrDefault(unit.EntityId);
                if (other.CharacterLevel != (reset?.Level ?? unit.CharacterLevel) || other.Experience?.Value != unit.Experience?.Value) {
                    throw new InvalidDataException("Character level or XP did not round-trip.");
                }
                var rows = unit.ProgressionSelections.Where(s => !s.IsFeatureFact && reset?.Removes(s) != true);
                if (!rows.Select(Key).SequenceEqual(other.ProgressionSelections.Where(s => !s.IsFeatureFact).Select(Key))) {
                    throw new InvalidDataException("The remaining progression choices did not round-trip.");
                }
                var statuses = unit.FactStatuses.Where(s => s.GrantedBy == null || reset == null
                    || !reset.RemovedFacts.Contains(s.GrantedBy) && !reset.ChangedParents.Contains(s.GrantedBy));
                if (!statuses.Select(s => (s.Id, s.Blueprint)).SequenceEqual(other.FactStatuses.Select(s => (s.Id, s.Blueprint)))
                    || other.Modifiers.Count != unit.Modifiers.Count - (_modifiers.GetValueOrDefault(unit)?.Removed ?? 0)) {
                    throw new InvalidDataException("A saved ability or modifier did not round-trip.");
                }
                var saved = other.ProgressionSelections.Where(s => s.IsFeatureFact).ToLookup(f => f.FactId);
                foreach (var f in unit.ProgressionSelections.Where(f => f.IsFeatureFact && f.FactId != null)) {
                    if (reset?.RemovedFacts.Contains(f.FactId) == true ? saved.Contains(f.FactId)
                        : !saved[f.FactId].Any(s => s.FeatureBlueprint == f.FeatureBlueprint)) {
                        throw new InvalidDataException("A character feature changed unexpectedly during rollback.");
                    }
                }
                if (reset?.Career != null && (reset.ChangingCareer || reset.Level < unit.CharacterLevel)
                    && (!other.ProgressionSelections.Any(s => s.IsFeatureFact
                    && s.FeatureBlueprint == reset.Career && s.Rank == reset.Level && s.ActiveFactRankOffset.HasValue)
                    || reset.StartingFeatures.Any(id => !other.ProgressionSelections.Any(s => s.IsFeatureFact && s.FeatureBlueprint == id
                        && s.ActiveFactRankOffset.HasValue && (s.FactId != reset.StartingFactId(id)
                            || s.PathBlueprint == reset.Career && s.PathRank == 1))))) {
                    throw new InvalidDataException("The starting career features did not round-trip.");
                }
            }
            static (string, int?, string, string, int) Key(W40KDHParsedProgressionSelection s) =>
                (s.PathBlueprint, s.Level, s.SelectionBlueprint, s.FeatureBlueprint, s.Rank);
        }
    }
}
