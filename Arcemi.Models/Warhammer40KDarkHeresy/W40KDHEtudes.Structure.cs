using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed partial class W40KDHEtudes
    {
        private sealed record Structure(byte[] Source, OwlRecordList Records, IReadOnlyDictionary<string, OwlWritableType> Schema,
            Dictionary<string, (int Start, int End)> Ranges, string Owner);

        private Structure _structure;
        private readonly Dictionary<string, LiveFact?> _factChanges = new();
        private Dictionary<string, LiveFact?> _savedFacts = new();
        private HashSet<uint> _references;

        internal void EnableStructure(byte[] source, OwlRecordList records, IReadOnlyDictionary<string, OwlWritableType> schema,
            Dictionary<string, (int Start, int End)> ranges, string owner)
        {
            bool Matches(OwlFieldRange range, int count) => range.Length >= 11 && source[range.PayloadOffset] == 2
                && BinaryPrimitives.ReadInt32LittleEndian(source.AsSpan(range.PayloadOffset + 7)) == count;
            int position = records.List.PayloadOffset + 11;
            foreach (var (start, end) in ranges.Values) {
                if (position != start || end <= start) {
                    return;
                }
                position = end;
            }
            if (Matches(field, values.Count) && Matches(records.List, records.Count)
                && records.Container.End <= field.LengthOffset && position == records.List.End) {
                _structure = new(source, records, schema, ranges, owner);
            }
        }

        private LiveFact? CurrentFact(string id) => _factChanges.TryGetValue(id, out var changed) ? changed :
            _facts.TryGetValue(id, out var saved) ? saved.Fact : null;

        internal override string TransitionBlocker(IReadOnlyList<EtudeChange> changes, EtudeRelationships graph)
        {
            if (_structure == null) {
                return "Preview only. This OWL layout does not support structural edits.";
            }
            var writer = new W40KDHEtudeWriter(_structure.Schema, []);
            foreach (var change in changes) {
                string id = change.Id;
                if (!Guid.TryParseExact(id, "N", out _) || (values.ContainsKey(id) && !_original.ContainsKey(id))
                    || (change.After == EtudeStates.Started && (change.Parent == null
                        || graph.Links(id).Any(l => l.Relation == "Exclusion group")))
                    || (change.Before == EtudeStates.Started && graph.Links(id).Any(l => l.Relation is "Conflict group" or "Exclusion group"))) {
                    return $"Preview only. Cannot verify the OWL record or group handling for {Name(id)}.";
                }
                if (change.After == null && _original.TryGetValue(id, out var entry)
                    && !Matches(entry.Offset - 50, entry.Offset + entry.State.Length, writer.Entry(id, entry.State), [1])) {
                    return $"Preview only. {Name(id)} has a shared or unsupported dictionary key.";
                }
                if (change.Before == EtudeStates.Started && _facts.TryGetValue(id, out var original)) {
                    var (start, end) = _structure.Ranges[id];
                    // Compare the entire simple fact, allowing only its nine object IDs to differ.
                    // Additional component state, child references, timestamps or paused facts block removal.
                    if (original.Fact.ParentKey == null || _structure.Owner.Length != 16 || end - start != 297
                        || !Matches(start, end, writer.Fact(original.Fact, _structure.Owner, false),
                            [0, 12, 25, 36, 45, 59, 192, 244, 273])) {
                        return $"Preview only. {Name(id)} has runtime data or references that cannot be safely removed.";
                    }
                }
            }
            return null;
        }

        private bool Matches(int start, int end, byte[] expected, int[] headers)
        {
            byte[] bytes = _structure.Source;
            if (start < 0 || end > bytes.Length || end - start != expected.Length) {
                return false;
            }
            if (_references == null) {
                _references = new();
                for (int i = 0; i <= bytes.Length - 5; i++) {
                    if (bytes[i] == 1) {
                        _references.Add(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i + 1)));
                    }
                }
            }
            var actual = bytes.AsSpan(start, expected.Length);
            foreach (int i in headers) {
                if (expected[i] != 2 || actual[i] != 2 || _references.Contains(BinaryPrimitives.ReadUInt32LittleEndian(actual[(i + 1)..]))) {
                    return false;
                }
                actual.Slice(i + 1, 4).CopyTo(expected.AsSpan(i + 1));
            }
            return actual.SequenceEqual(expected);
        }

        internal override void ApplyChange(EtudeChange change)
        {
            string id = change.Id;
            RememberOriginal(id);
            bool hadState = _changes.TryGetValue(id, out string previous);
            bool hadFact = _factChanges.TryGetValue(id, out var previousFact);
            LiveFact? replacement = change.After == EtudeStates.Started
                ? new(id, Guid.NewGuid().ToString("N"), CurrentFact(change.Parent).Value.Key, false) : null;
            WriteState(id, change.After);
            if (replacement.HasValue || _facts.ContainsKey(id)) {
                _factChanges[id] = replacement;
            }
            else {
                _factChanges.Remove(id);
            }
            MembershipChanged(id, change.After != null);
            Record(id, "Change OWL etude", () => {
                if (hadState) {
                    _changes[id] = previous;
                }
                else {
                    _changes.Remove(id);
                }
                if (hadFact) {
                    _factChanges[id] = previousFact;
                }
                else {
                    _factChanges.Remove(id);
                }
                MembershipChanged(id, change.Before != null);
            });
        }

        private int StageStructure(byte[] source, List<(int Start, int End, byte[] Value)> edits, ref int growth)
        {
            if (_structure == null || (_factChanges.Count == 0 && !_changes.Any(p => p.Value == null || !_original.ContainsKey(p.Key)))) {
                return 0;
            }
            var writer = new W40KDHEtudeWriter(_structure.Schema, source, edits.Select(e => e.Value));
            var records = _structure.Records;
            int delta = 0;
            foreach (var (id, value) in _changes) {
                if (value == null) {
                    var entry = _original[id];
                    int start = entry.Offset - 50;
                    edits.Add((start, entry.Offset + entry.State.Length, []));
                    growth -= 50 + entry.State.Length;
                    delta--;
                }
                else if (!_original.ContainsKey(id)) {
                    byte[] data = writer.Entry(id, value);
                    edits.Add((field.End, field.End, data));
                    growth += data.Length;
                    delta++;
                }
            }
            BinaryPrimitives.WriteInt32LittleEndian(source.AsSpan(field.PayloadOffset + 7), values.Count + delta);
            delta = 0;
            int added = 0;
            foreach (var (id, replacement) in _factChanges) {
                if (_structure.Ranges.TryGetValue(id, out var range)) {
                    edits.Add((range.Start, range.End, []));
                    added -= range.End - range.Start;
                    delta--;
                }
                if (replacement.HasValue) {
                    byte[] data = writer.Fact(replacement.Value, _structure.Owner, _queued.Contains(id));
                    edits.Add((records.List.End, records.List.End, data));
                    added += data.Length;
                    delta++;
                }
            }
            BinaryPrimitives.WriteInt32LittleEndian(source.AsSpan(records.CountOffset), records.Count + delta);
            return Resize(records.Container, Resize(records.List, added));

            int Resize(OwlFieldRange range, int size)
            {
                if (size == 0) {
                    return 0;
                }
                byte[] prefix = W40KDHOwlWriter.Length(checked(range.Length + size));
                edits.Add((range.LengthOffset, range.PayloadOffset, prefix));
                return size + prefix.Length - range.PrefixLength;
            }
        }
    }
}
