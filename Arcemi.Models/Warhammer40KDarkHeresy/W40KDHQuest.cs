using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHQuest(string blueprint, string state, IReadOnlyList<W40KDHQuestObjective> objectives)
        : W40KDHQuestState(blueprint, state), IGameStateQuestEntry
    {
        public IReadOnlyList<W40KDHQuestObjective> Objectives { get; } = objectives;
        IReadOnlyList<IGameStateQuestObjectiveEntry> IGameStateQuestEntry.Objectives => Objectives;
        public string EditWarning => "Quest and step states are independent. Changing them does not run scripts, grant XP, start follow-up steps or update timers.";
        public bool IsCompleted => State == "Completed";
    }

    internal sealed class W40KDHQuestObjective(string blueprint, string state, bool visible = false)
        : W40KDHQuestState(blueprint, state), IGameStateQuestObjectiveEntry
    {
        public bool Visible { get; } = visible;
    }

    internal abstract class W40KDHQuestState(string blueprint, string state)
    {
        private static readonly DataOption[] Options = [new("None"), new("Started"), new("Completed"), new("Failed")];
        private OwlFieldRange _field;
        private OwlFieldRange[] _parents;
        private W40KDHOwlScalar<bool>? _active;
        private W40KDHOwlScalar<bool>? _attention;
        private string _saved = state ?? "Unknown";
        private string _current = state ?? "Unknown";

        public string Blueprint { get; } = blueprint;
        public string Name { get; internal set; } = blueprint;
        public string OriginalState { get; } = state ?? "Unknown";
        public string State
        {
            get => _current;
            set {
                if (!IsReadOnly && Options.Any(o => o.Id == value)) {
                    _current = value;
                }
            }
        }
        public bool IsReadOnly { get; private set; } = true;
        public IReadOnlyList<DataOption> StateOptions => IsReadOnly ? [] : Options;
        internal bool HasChanges => _saved != State;
        internal void AcceptChanges() => _saved = State;
        internal void EnableEditing() => IsReadOnly = _field == null;

        internal void Bind(byte[] bytes, OwlFieldRange[] parents, OwlFieldRange field,
            OwlFieldRange active = null, OwlFieldRange attention = null)
        {
            if (parents.Length == 0 || !Options.Any(o => o.Id == OriginalState) || !Inside(field)
                || !bytes.AsSpan(field.PayloadOffset, field.Length).SequenceEqual(Encode(OriginalState))) {
                return;
            }
            if (this is W40KDHQuestObjective) {
                _active = Flag(active);
                _attention = Flag(attention);
                if (!_active.HasValue || !_attention.HasValue) {
                    return;
                }
            }
            _parents = parents;
            _field = field;

            bool Inside(OwlFieldRange range) => range != null && range.LengthOffset > parents[^1].PayloadOffset
                && range.End <= parents[^1].End && range.End <= bytes.Length && range.PrefixLength == 1
                && bytes[range.LengthOffset] == range.Length;

            W40KDHOwlScalar<bool>? Flag(OwlFieldRange range) =>
                Inside(range) && bytes.AsSpan(range.PayloadOffset, range.Length) is [11, 0, 0 or 1]
                    ? new(bytes[range.End - 1] == 1, range.End - 1) : null;
        }

        private static byte[] Encode(string value) => [13, 0, 0, (byte)value.Length, .. Encoding.ASCII.GetBytes(value)];

        internal static IEnumerable<W40KDHQuestState> All(IReadOnlyList<W40KDHQuest> quests) =>
            (quests ?? []).SelectMany(q => q.Objectives.Cast<W40KDHQuestState>().Prepend(q));

        internal static int Stage(byte[] bytes, IEnumerable<W40KDHQuestState> records,
            List<(int Start, int End, byte[] Value)> edits)
        {
            // Several objectives may share all three length prefixes. Propagate
            // the net growth once per enclosing field, including prefix growth.
            var growth = new Dictionary<OwlFieldRange, (int Delta, OwlFieldRange Parent)>();
            foreach (var item in records.Where(r => r.State != r.OriginalState)) {
                var field = item._field;
                if (item.IsReadOnly || !bytes.AsSpan(field.PayloadOffset, field.Length).SequenceEqual(Encode(item.OriginalState))) {
                    throw new InvalidDataException("A saved quest state no longer matches the original.");
                }
                byte[] value = Encode(item.State);
                edits.Add((field.LengthOffset, field.End, [(byte)value.Length, .. value]));
                if (item._active is { } active && item._attention is { } attention) {
                    WriteFlag(active, item.State == "Started");
                    WriteFlag(attention, item.State != "None");
                }
                OwlFieldRange parent = null;
                foreach (var range in item._parents) {
                    growth.TryAdd(range, (0, parent));
                    parent = range;
                }
                Add(parent, value.Length - field.Length);
            }

            int total = 0;
            foreach (var field in growth.Keys.OrderByDescending(f => f.PayloadOffset).ToArray()) {
                var (delta, parent) = growth[field];
                if (delta == 0) {
                    continue;
                }
                var prefix = W40KDHOwlWriter.Length(checked(field.Length + delta));
                edits.Add((field.LengthOffset, field.PayloadOffset, prefix));
                delta += prefix.Length - field.PrefixLength;
                if (parent == null) {
                    total += delta;
                }
                else {
                    Add(parent, delta);
                }
            }
            return total;

            void Add(OwlFieldRange field, int delta)
            {
                var current = growth[field];
                growth[field] = (current.Delta + delta, current.Parent);
            }

            void WriteFlag(W40KDHOwlScalar<bool> flag, bool next)
            {
                if (bytes[flag.Offset] != (flag.Value ? 1 : 0)) {
                    throw new InvalidDataException("The saved objective flags changed unexpectedly.");
                }
                bytes[flag.Offset] = (byte)(next ? 1 : 0);
            }
        }

        internal bool Matches(W40KDHQuestState other) =>
            Blueprint == other.Blueprint && State == other.State && GetType() == other.GetType()
            && (State == OriginalState || _active == null || other._active?.Value == (State == "Started")
                && other._attention?.Value == (State != "None"));
    }
}
