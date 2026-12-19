using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHGrantWriter(byte[] bytes, W40KDHPartyData party)
    {
        private readonly Dictionary<OwlRecordList, OwlListEdit> _edits = new();
        private readonly List<(string Unit, string Fact, string Blueprint)> _expected = new();
        private W40KDHOwlFeatureWriter _writer;
        private Dictionary<uint, List<int>> _references;
        public bool HasChanges => _expected.Count > 0;

        public void Redirect(W40KDHParsedUnitStats unit, W40KDHParsedProgressionSelection fact,
            W40KDHParsedProgressionSelection grant)
        {
            var field = fact.GrantField;
            var source = fact.SourceRange;
            var slot = grant.Record?.Blueprint;
            if (field == null || source == null || slot == null || fact.Record?.List == null || !fact.SingleSource
                || source.LengthOffset < fact.Record.Start || source.End > fact.Record.End
                || field.LengthOffset <= source.PayloadOffset || field.End > source.End
                || field.PrefixLength != 1 || bytes[field.LengthOffset] != field.Length
                || (field.Length, bytes[field.PayloadOffset]) is not ((5, 1) or (45, 2))
                || (slot.Length, bytes[slot.PayloadOffset]) is not ((5, 1) or (45, 2))) {
                throw new InvalidDataException("The selected feature source could not be verified.");
            }

            var target = bytes.AsSpan(field.PayloadOffset, field.Length);
            if (field.Length == 5 && slot.End <= field.PayloadOffset) {
                bytes.AsSpan(slot.PayloadOffset + 1, 4).CopyTo(target[1..]);
            }
            else {
                if (!party.WritableFeatureTypes.TryGetValue(W40KDHOwlFeatureWriter.FeatureBlueprintType, out var type)
                    || type.FieldIds is not [0] || !Guid.TryParseExact(grant.FeatureBlueprint, "N", out _)) {
                    throw new InvalidDataException("The granting blueprint layout is unsupported.");
                }
                if (field.Length == 45) {
                    // Only rewrite a private inline source. Other references may depend on its ID.
                    _references ??= W40KDHOwlWriter.IndexReferences(bytes, party.Scene);
                    if (_references.ContainsKey(BinaryPrimitives.ReadUInt32LittleEndian(target[1..]))
                        || BinaryPrimitives.ReadUInt16LittleEndian(target[5..]) != type.Id
                        || target[7..13] is not [0, 36, 12, 0, 1, 32]
                        || !target[13..].SequenceEqual(Encoding.ASCII.GetBytes(fact.GrantBlueprint))) {
                        throw new InvalidDataException("The inline feature source could not be isolated.");
                    }
                    Encoding.ASCII.GetBytes(grant.FeatureBlueprint, target[13..]);
                }
                else {
                    // OWL references must resolve backwards. Embed an independent blueprint
                    // in the source field when the granting fact occurs later in the list.
                    _writer ??= new W40KDHOwlFeatureWriter(party.WritableFeatureTypes, bytes);
                    byte[] value = _writer.Object(W40KDHOwlFeatureWriter.FeatureBlueprintType,
                        W40KDHOwlWriter.EncodeString(grant.FeatureBlueprint));
                    if (!_edits.TryGetValue(fact.Record.List, out var edit)) {
                        _edits.Add(fact.Record.List, edit = new());
                    }
                    edit.Replace(field, value);
                    edit.Changes.Add((source.LengthOffset, source.PayloadOffset,
                        W40KDHOwlWriter.Length(source.Length + value.Length - field.Length)));
                }
            }
            _expected.Add((unit.EntityId, fact.FactId, grant.FeatureBlueprint));
        }

        public byte[] Apply() => _edits.Count == 0 ? bytes : W40KDHOwlFeatureWriter.Apply(bytes, party.Scene, _edits, new());

        public W40KDHPartyData Verify(W40KDHPartyData reopened)
        {
            foreach (var (unit, fact, blueprint) in _expected) {
                var current = reopened.Units.Single(u => u.EntityId == unit);
                if (current.ProgressionSelections.Single(f => f.FactId == fact).GrantBlueprint != blueprint) {
                    throw new InvalidDataException("The changed feature source did not round-trip.");
                }
            }
            return reopened;
        }
    }
}
