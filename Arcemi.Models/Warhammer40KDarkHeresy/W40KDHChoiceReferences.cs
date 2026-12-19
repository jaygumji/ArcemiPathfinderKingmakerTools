using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    // One logical feature can have a single OWL blueprint definition shared by several units.
    internal sealed class W40KDHChoiceReferences
    {
        private sealed record Branch(W40KDHParsedProgressionSelection Fact, List<int> References);
        private sealed record Group(string Original, Branch[] Branches)
        {
            public bool Changed => Branches.Any(branch => branch.Fact.FeatureBlueprint != Original);
        }

        private readonly List<Group> _groups = new();
        private readonly HashSet<W40KDHParsedProgressionSelection> _editable = new();
        private readonly HashSet<W40KDHParsedProgressionSelection> _shared = new();
        public bool CanEdit(W40KDHParsedProgressionSelection fact) => _editable.Contains(fact);
        public bool IsShared(W40KDHParsedProgressionSelection fact) => _shared.Contains(fact);
        public bool HasEdits => _groups.Any(g => g.Changed);

        // A preset occupation can also supply the empty-hand weapon. Only associate
        // this reference with a branch when both IDs in its EntityFactRef match.
        private static bool IsWeaponSource(byte[] bytes, int pos, W40KDHParsedUnitStats unit, W40KDHParsedProgressionSelection fact)
        {
            if (fact.PresetGrant?.Name != "Occupation" || pos < 86 || bytes.Length - pos < 67
                || unit.EntityId?.Length != 32 || fact.FactId?.Length != 32) {
                return false;
            }
            var owner = bytes.AsSpan(pos - 86, 86);
            var component = bytes.AsSpan(pos + 5, 62);
            return owner[..5] is [36, 12, 0, 1, 32] && owner[5..37].SequenceEqual(Encoding.ASCII.GetBytes(unit.EntityId))
                && owner[37..43] is [1, 36, 12, 0, 1, 32] && owner[43..75].SequenceEqual(Encoding.ASCII.GetBytes(fact.FactId))
                && owner[75..] is [1, 76, 2, _, _, _, _, _, _, 0, 5]
                && component[..6] is [1, 60, 12, 0, 1, 56] && component[6..26].SequenceEqual("$AddEmptyHandWeapon$"u8)
                && Guid.TryParseExact(Encoding.ASCII.GetString(component[26..]), "D", out _);
        }

        public W40KDHChoiceReferences(W40KDHPartyData party, byte[] bytes, Dictionary<uint, List<int>> references)
        {
            if (party.WritableFeatureTypes == null || !party.WritableFeatureTypes.TryGetValue(
                W40KDHOwlFeatureWriter.FeatureBlueprintType, out var type)) {
                return;
            }
            party.WritableFeatureTypes.TryGetValue(W40KDHCreationCatalogue.CareerType, out var careerType);
            var records = party.Units.SelectMany(unit => unit.ProgressionSelections
                .Where(f => f.IsFeatureFact && f.Record?.Blueprint != null).Select(f => (unit, fact: f)));
            foreach (var group in records.Where(p => p.fact.Record.Blueprint is { Length: 5 or 45, PayloadOffset: >= 0 } slot && slot.End <= bytes.Length)
                .GroupBy(p => BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(p.fact.Record.Blueprint.PayloadOffset + 1)))) {
                string blueprint = group.First().fact.FeatureBlueprint;
                bool career = careerType != null && group.Any(p => p.fact.Record.Blueprint is { Length: 45 } candidate
                    && BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(candidate.PayloadOffset + 5)) == careerType.Id);
                if (!career && !group.Any(p => p.fact.PresetGrant != null || p.unit.ProgressionSelections.Any(s =>
                    !s.IsFeatureFact && s.FeatureBlueprint == blueprint))) {
                    continue;
                }
                var ordered = group.OrderBy(p => p.fact.Record.Start).ToArray();
                var first = ordered[0].fact.Record.Blueprint;
                if (first.Length != 45 || ordered.Select(p => p.unit).Distinct().Count() != ordered.Length) {
                    continue;
                }
                var definition = bytes.AsSpan(first.PayloadOffset, first.Length);
                if (definition[0] != 2 || BinaryPrimitives.ReadUInt16LittleEndian(definition[5..]) != (career ? careerType.Id : type.Id)
                    || definition[7..13] is not [0, 36, 12, 0, 1, 32]
                    || !definition[13..].SequenceEqual(Encoding.ASCII.GetBytes(blueprint))
                    || !references.TryGetValue(BinaryPrimitives.ReadUInt32LittleEndian(definition[1..]), out var offsets)) {
                    continue;
                }
                var remaining = offsets.ToHashSet();
                var branches = new List<Branch>();
                foreach (var (unit, fact) in ordered) {
                    var record = fact.Record;
                    var slot = record.Blueprint;
                    if (record.List == null || record.End > bytes.Length || fact.FeatureBlueprint != blueprint || slot.PayloadOffset < record.Start || slot.End > record.End
                        || (slot != first && (slot.Length != 5 || !remaining.Remove(slot.PayloadOffset)))) {
                        break;
                    }
                    var local = remaining.Where(pos => pos >= slot.End &&
                        (pos + 5 <= record.End || IsWeaponSource(bytes, pos, unit, fact) || unit.ProgressionSelections.Any(s =>
                            !s.IsFeatureFact && (career ? s.PathBlueprint == blueprint && s.PathReference == pos
                                : s.FeatureBlueprint == blueprint && s.FeatureReference == pos)
                            || s.SourceRange is { } source && s.Record is { } grant && source.PayloadOffset >= grant.Start
                                && source.End <= grant.End && source.PayloadOffset <= pos && pos + 5 <= source.End))).ToList();
                    remaining.ExceptWith(local);
                    branches.Add(new(fact, local));
                }
                if (branches.Count != ordered.Length || remaining.Count != 0) {
                    continue;
                }
                if (career || branches.Count > 1) {
                    _groups.Add(new(blueprint, branches.ToArray()));
                }
                if (branches.Count > 1) {
                    _shared.UnionWith(branches.Select(b => b.Fact));
                }
                foreach (var branch in branches) {
                    var rows = ordered.Single(p => p.fact == branch.Fact).unit.ProgressionSelections;
                    if (career) {
                        if (rows.Where(s => !s.IsFeatureFact && s.PathBlueprint == blueprint)
                            .All(s => s.PathReference is int pos && branch.References.Contains(pos))) {
                            _editable.Add(branch.Fact);
                        }
                        continue;
                    }
                    var selections = rows.Where(s => !s.IsFeatureFact && s.FeatureBlueprint == blueprint).ToArray();
                    if (branch.Fact.PresetGrant != null && selections.Length == 0
                        || selections is [{ FeatureReference: int offset }] && offset >= branch.Fact.Record.End && branch.References.Contains(offset)) {
                        _editable.Add(branch.Fact);
                    }
                }
            }
        }

        public void Stage(byte[] bytes, W40KDHOwlFeatureWriter writer, Dictionary<OwlRecordList, OwlListEdit> edits)
        {
            foreach (var group in _groups.Where(g => g.Changed)) {
                var owner = group.Branches[0].Fact;
                var definition = owner.Record.Blueprint;
                var template = bytes.AsSpan(definition.PayloadOffset, definition.Length).ToArray();
                if (!template.AsSpan(13).SequenceEqual(Encoding.ASCII.GetBytes(group.Original))) {
                    throw new InvalidDataException("A shared feature definition changed before writing.");
                }
                // The first fact retains the original object ID. A later fact whose choice differs
                // gets an inline definition before any of its local context or selection references.
                Encoding.ASCII.GetBytes(owner.FeatureBlueprint, bytes.AsSpan(definition.End - 32, 32));
                foreach (var branch in group.Branches.Skip(1)) {
                    if (branch.Fact.FeatureBlueprint == owner.FeatureBlueprint) {
                        continue;
                    }
                    var record = branch.Fact.Record;
                    var value = (byte[])template.Clone();
                    uint id = writer.NextId();
                    BinaryPrimitives.WriteUInt32LittleEndian(value.AsSpan(1), id);
                    Encoding.ASCII.GetBytes(branch.Fact.FeatureBlueprint, value.AsSpan(13));
                    if (!edits.TryGetValue(record.List, out var edit)) {
                        edits.Add(record.List, edit = new OwlListEdit());
                    }
                    edit.Replace(record.Blueprint, value);
                    foreach (int pos in branch.References) {
                        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(pos + 1), id);
                    }
                }
            }
        }
    }
}
