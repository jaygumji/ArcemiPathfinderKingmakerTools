using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed partial class W40KDHEtudes(OwlFieldRange field, IReadOnlyDictionary<string, string> values) : EtudeIndex
    {
        private static readonly string[] States = [EtudeStates.Started, EtudeStates.Completed];
        private readonly Dictionary<string, (string State, int Offset)> _original = new();
        private readonly Dictionary<string, string> _changes = new();
        private Dictionary<string, string> _saved = new();

        private IReadOnlyDictionary<string, (LiveFact Fact, int Offset, bool Pending)> _facts =
            new Dictionary<string, (LiveFact, int, bool)>();
        private readonly HashSet<string> _queued = new();
        private HashSet<string> _savedQueued = new();

        internal void RegisterFacts(IReadOnlyDictionary<string, (LiveFact Fact, int Offset, bool Pending)> facts) => _facts = facts;
        internal override object FactIdentity(string id) => CurrentFact(id)?.Key;
        internal override bool Active(string id) => CurrentFact(id)?.Active == true;
        internal override IEnumerable<LiveFact> LiveFacts() =>
            _facts.Values.Where(f => !_factChanges.ContainsKey(f.Fact.Id)).Select(f => f.Fact)
                .Concat(_factChanges.Values.Where(f => f.HasValue).Select(f => f.Value));
        public override bool IsCompleting(string id) => _queued.Contains(id) || _facts.GetValueOrDefault(id).Pending;

        internal override void QueueFact(string id)
        {
            RememberOriginal(id);
            _queued.Add(id);
            Record(id, "Queue fact", () => _queued.Remove(id));
        }

        public bool CanEdit => _original.Count > 0;
        public bool HasChanges => _factChanges.Count != _savedFacts.Count
            || _factChanges.Any(p => !_savedFacts.TryGetValue(p.Key, out var saved) || saved != p.Value)
            || !_savedQueued.SetEquals(_queued) || _changes.Count != _saved.Count
            || _changes.Any(pair => !_saved.TryGetValue(pair.Key, out var value) || value != pair.Value);

        public void Register(string id, string state, int offset)
        {
            if (state is "Started" or "Completed" or "PreStarted" or "PreCompleted" && offset >= field.PayloadOffset + 4 && offset <= field.End - state.Length) {
                _original.Add(id, (state, offset));
            }
        }

        public override IEnumerable<string> Ids => values.Keys.Concat(_changes.Keys).Distinct().Where(id => State(id) != null);
        public override string State(string id) => _changes.GetValueOrDefault(id, values.GetValueOrDefault(id));
        public override IReadOnlyList<string> Options(string id) => State(id) is "Started" or "Completed" && (_original.ContainsKey(id) || _changes.ContainsKey(id)) ? States : [];

        protected override void WriteState(string id, string value)
        {
            if (value == values.GetValueOrDefault(id)) {
                _changes.Remove(id);
            }
            else {
                _changes[id] = value;
            }
        }

        public void AcceptChanges()
        {
            _savedFacts = new(_factChanges);
            _saved = new(_changes);
            _savedQueued = new(_queued);
        }

        public int StageEdits(byte[] source, List<(int Start, int End, byte[] Value)> edits)
        {
            foreach (string id in _queued) {
                if (_factChanges.ContainsKey(id)) {
                    continue;
                }
                int offset = _facts[id].Offset;
                if (source[offset] != 0) {
                    throw new InvalidDataException($"The OWL completion flag for {id} differs from its original value.");
                }
                source[offset] = 1;
            }
            int growth = 0;
            foreach (var (id, state) in _changes) {
                if (state == null || !_original.ContainsKey(id)) {
                    continue;
                }
                var (previous, offset) = _original[id];
                if (!source.AsSpan(offset - 4, 3).SequenceEqual(new byte[] { 13, 0, 0 })
                    || source[offset - 1] != previous.Length
                    || !source.AsSpan(offset, previous.Length).SequenceEqual(Encoding.UTF8.GetBytes(previous))) {
                    throw new InvalidDataException($"The OWL etude {id} differs from its original state.");
                }
                // Both supported names are ASCII with a single-byte length.
                byte[] replacement = new byte[1 + state.Length];
                replacement[0] = (byte)state.Length;
                Encoding.UTF8.GetBytes(state, replacement.AsSpan(1));
                edits.Add((offset - 1, offset + previous.Length, replacement));
                growth = checked(growth + state.Length - previous.Length);
            }
            int factGrowth = StageStructure(source, edits, ref growth);
            if (growth == 0) {
                return factGrowth;
            }
            byte[] prefix = W40KDHOwlWriter.Length(checked(field.Length + growth));
            edits.Add((field.LengthOffset, field.PayloadOffset, prefix));
            return factGrowth + growth + prefix.Length - field.PrefixLength;
        }
    }
}
