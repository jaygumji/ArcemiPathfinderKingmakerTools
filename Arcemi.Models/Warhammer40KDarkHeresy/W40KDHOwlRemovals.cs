using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed record OwlRecord(OwlRecordList List, int Start, int End, string Id, OwlFieldRange Blueprint)
    {
        public bool Contains(int offset) => offset >= Start && offset < End;
    }

    internal sealed class W40KDHOwlRemovals
    {
        private sealed record Plan(OwlRecord[] Records, List<BlueprintMove> Moves);
        private sealed record BlueprintMove(OwlFieldRange Definition, OwlRecord Destination);
        private readonly Dictionary<string, Plan> _plans = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Plan> _equipment = new(StringComparer.Ordinal);
        private readonly HashSet<string> _extraAdvancements = new(StringComparer.Ordinal);
        private readonly HashSet<string> _detached = new(StringComparer.Ordinal);
        private readonly List<Plan> _pending = new();
        private readonly HashSet<string> _removed = new(StringComparer.Ordinal);

        public bool HasRemovals => _pending.Count > 0 || _detached.Count > 0;
        internal bool CanDetach(string id) => _equipment.ContainsKey(id);
        internal void Detach(string id, bool detach)
        {
            if (detach) _detached.Add(id);
            else _detached.Remove(id);
            foreach (var record in _equipment[id].Records) {
                if (detach) _removed.Add(record.Id);
                else _removed.Remove(record.Id);
            }
        }
        public bool CanRemove(string id) => id is not null && !_extraAdvancements.Contains(id) && !_removed.Contains(id) && _plans.ContainsKey(id);
        public bool Removed(string id) => id is not null && _removed.Contains(id);

        internal bool CanTrim(string id) => id != null && _extraAdvancements.Contains(id) && _plans.ContainsKey(id);

        internal void Trim(string id, bool remove)
        {
            if (remove == Removed(id)) {
                return;
            }
            if (remove) {
                Remove(id);
            }
            else {
                _pending.Remove(_plans[id]);
                _removed.Remove(id);
            }
        }

        public void Remove(string id)
        {
            var plan = _plans[id];
            _pending.Add(plan);
            foreach (var record in plan.Records) _removed.Add(record.Id);
        }

        public W40KDHOwlRemovals(W40KDHPartyData party, byte[] bytes, bool writable, Dictionary<uint, List<int>> references)
        {
            if (!writable || party.Scene is null || party.WritableFeatureTypes is null) return;

            var facts = party.Units.SelectMany(unit => unit.ProgressionSelections.Select(fact => fact.Record)
                .Concat(unit.FactStatuses.Select(fact => fact.Record))).Where(record => record?.Blueprint is not null).ToArray();
            var anchors = new HashSet<string>();
            foreach (var unit in party.Units.Where(unit => unit.IsMainCharacter || unit.IsCompanion)) {
                // Keep the first record and any career-owned ranks. Only extra
                // grants with the editor's path source can be removed from Stats.
                var groups = unit.ProgressionSelections.Where(f => f.IsFeatureFact && f.ActiveFactRankOffset.HasValue
                    && W40KDHAdvancementCatalog.Find(f.FeatureBlueprint)?.MaximumRank > 1)
                    .GroupBy(f => f.FeatureBlueprint, StringComparer.OrdinalIgnoreCase);
                foreach (var group in groups) {
                    foreach (var fact in group.Skip(1).Where(f => f.SingleSource && f.PathRank == -1 && f.HasPreviewSource
                        && f.ParentFactId == null && f.PathBlueprint == f.GrantBlueprint && f.FactId.HasValue())) {
                        _extraAdvancements.Add(fact.FactId);
                        TryPlan([fact.Record]);
                    }
                }
                foreach (var fact in unit.ProgressionSelections.Where(fact => fact.IsStandalone && fact != unit.Preset?.Parent)) {
                    if (unit.ProgressionSelections.Any(other => other != fact && other.FeatureBlueprint == fact.FeatureBlueprint)) continue;
                    var children = unit.FactStatuses.Where(status => status.GrantedBy == fact.FactId).Select(status => status.Record);
                    TryPlan(children.Prepend(fact.Record).ToArray());
                }
            }
            if (party.Inventory?.Records is not null) {
                var slots = party.Units.SelectMany(unit => unit.Body.Slots.Select(slot => (unit, slot)))
                    .Where(pair => pair.slot.ItemId is not null).ToLookup(pair => pair.slot.ItemId);
                foreach (var item in party.Inventory.Items.Where(item => item.Template is not null && item.Record is not null)) {
                    var holders = slots[item.Id].ToArray();
                    if (holders.Length == 0) {
                        if (item.Gear?.Wielder is null) TryPlan(new[] { item.Record });
                        continue;
                    }
                    if (holders.Length != 1 || item.Gear is null) continue;
                    var (owner, slot) = holders[0];
                    if (slot.Field is null || owner.FactList is null || item.Gear.Wielder is { } wielder && wielder != owner.EntityId
                        || !item.Gear.CanDetach(bytes, owner, references, party.TypeCount)) continue;
                    var abilities = owner.FactStatuses.Where(status => status.SourceItem == item.Id).Select(status => status.Record).ToArray();
                    if (abilities.Any(record => record is null)) continue;
                    // References outside the slot, the item and its sole-source abilities must survive.
                    if (!ReferencedOutside(item.Id, abilities.Append(item.Record).ToArray(), slot.Field.Reference)) {
                        TryPlan(abilities, item.Id);
                    }
                }
            }
            // The first surviving reference must remain available for the object definition.
            foreach (var key in _plans.Where(pair => pair.Value.Records.Any(record => anchors.Contains(record.Id)))
                .Select(pair => pair.Key).ToArray()) {
                _plans.Remove(key);
            }

            foreach (var key in _equipment.Where(pair => pair.Value.Records.Any(record => anchors.Contains(record.Id)))
                .Select(pair => pair.Key).ToArray()) {
                _equipment.Remove(key);
            }

            bool ReferencedOutside(string id, OwlRecord[] records, OwlFieldRange slot = null)
            {
                var key = Encoding.ASCII.GetBytes(id);
                for (var pos = 0; pos < bytes.Length;) {
                    var match = bytes.AsSpan(pos).IndexOf(key);
                    if (match < 0) break;
                    pos += match;
                    if (!records.Any(part => part.Contains(pos)) && (slot is null || pos < slot.PayloadOffset || pos >= slot.End)) return true;
                    pos += key.Length;
                }
                return false;
            }

            void TryPlan(OwlRecord[] records, string equipmentId = null)
            {
                if (records.Any(record => record is null) || records.Select(record => record.Id).Distinct().Count() != records.Length) return;
                var moves = new List<BlueprintMove>();
                foreach (var record in records) {
                    if (ReferencedOutside(record.Id, records)) return;

                    // An OWL object definition has a kind byte, a 32-bit ID and a type index.
                    for (var i = record.Start; i <= record.End - 7; i++) {
                        if (bytes[i] != 2) continue;
                        var type = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(i + 5));
                        if (type <= 13 || type >= party.TypeCount) continue;
                        var id = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i + 1));
                        if (!references.TryGetValue(id, out var offsets)) continue;
                        var first = offsets.FindIndex(offset => !records.Any(part => part.Contains(offset)));
                        if (first < 0) continue;

                        // The first owner of a shared blueprint writes it inline. Promote the next
                        // fact's reference to that same definition without changing its object ID.
                        if (record.Blueprint?.PayloadOffset != i || record.Blueprint.End > record.End) return;
                        var destination = facts.FirstOrDefault(other => other.Blueprint.PayloadOffset == offsets[first]);
                        if (destination is null || destination.Start <= record.Start || destination.Blueprint.Length != 5
                            || !bytes.AsSpan(record.Start + 5, 2).SequenceEqual(bytes.AsSpan(destination.Start + 5, 2))) return;
                        moves.Add(new BlueprintMove(record.Blueprint, destination));
                    }
                }
                foreach (var move in moves) anchors.Add(move.Destination.Id);
                if (equipmentId is null) _plans.TryAdd(records[0].Id, new Plan(records, moves));
                else _equipment.TryAdd(equipmentId, new Plan(records, moves));
            }
        }

        public void Stage(byte[] bytes, IDictionary<OwlRecordList, OwlListEdit> edits)
        {
            foreach (var plan in _pending.Concat(_detached.Select(id => _equipment[id]))) {
                foreach (var record in plan.Records) {
                    var edit = GetEdit(record.List);
                    edit.Removed++;
                    edit.Changes.Add((record.Start, record.End, Array.Empty<byte>()));
                }
                foreach (var move in plan.Moves) {
                    var field = move.Destination.Blueprint;
                    var value = bytes.AsSpan(move.Definition.PayloadOffset, move.Definition.Length).ToArray();
                    GetEdit(move.Destination.List).Replace(field, value);
                }
            }

            OwlListEdit GetEdit(OwlRecordList list)
            {
                if (!edits.TryGetValue(list, out var edit)) edits.Add(list, edit = new OwlListEdit());
                return edit;
            }
        }

        public void Verify(W40KDHPartyData original, W40KDHPartyData reopened)
        {
            if (!HasRemovals) return;
            if (original.Inventory is not null && (reopened.Inventory is null ||
                !Preserved(original.Inventory.Items, reopened.Inventory.Items, item => item.Id, item => item.Blueprint))) {
                throw new InvalidDataException("OWL inventory removal did not round-trip.");
            }
            foreach (var unit in original.Units.Where(unit => unit.FactList is not null)) {
                var other = reopened.Units.SingleOrDefault(candidate => candidate.EntityId == unit.EntityId);
                // New facts append to the fact list, before the separately stored selections.
                if (other is null || !Preserved(unit.ProgressionSelections.Where(f => f.IsFeatureFact),
                        other.ProgressionSelections.Where(f => f.IsFeatureFact), fact => fact.FactId, fact => fact.FeatureBlueprint)
                    || !unit.ProgressionSelections.Where(f => !f.IsFeatureFact).Select(f => f.FeatureBlueprint)
                        .SequenceEqual(other.ProgressionSelections.Where(f => !f.IsFeatureFact).Select(f => f.FeatureBlueprint))
                    || !Preserved(unit.FactStatuses, other.FactStatuses, fact => fact.Record?.Id, fact => fact.Blueprint)) {
                    throw new InvalidDataException("OWL fact removal did not round-trip.");
                }
            }

            bool Preserved<T>(IEnumerable<T> before, IEnumerable<T> after, Func<T, string> id, Func<T, string> blueprint)
            {
                var retained = before.Where(entry => !Removed(id(entry))).Select(entry => (id(entry), blueprint(entry))).ToArray();
                return !after.Any(entry => Removed(id(entry))) &&
                    retained.SequenceEqual(after.Take(retained.Length).Select(entry => (id(entry), blueprint(entry))));
            }
        }
    }
}
