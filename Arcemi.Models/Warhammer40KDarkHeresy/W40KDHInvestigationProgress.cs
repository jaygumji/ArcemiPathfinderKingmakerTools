using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHInvestigationLayout
    {
        internal const string Question = W40KDHCaseCatalogue.Prefix + "BlueprintCaseQuestion";
        internal const string Answer = W40KDHCaseCatalogue.Prefix + "BlueprintCaseAnswer";
        internal sealed record DecisionSlot(OwlFieldRange Question, OwlFieldRange Answer);
        internal Dictionary<string, DecisionSlot> Decisions { get; } = new();
        internal OwlFieldRange CaseDictionary { get; set; }
        internal ushort? QuestionType { get; set; }
        internal ushort? AnswerType { get; set; }
        public const string Key = W40KDHCaseCatalogue.Prefix + "BlueprintConclusion";
        public const string Value = W40KDHCaseCatalogue.Prefix + "ConclusionState";
        internal sealed record EvidenceSlot(OwlFieldRange Range, string Key, ushort KeyType, string State, ushort StateType);
        internal EvidenceSlot Clues { get; set; }
        internal EvidenceSlot Notes { get; set; }
        internal string Area { get; set; }
        internal uint AreaReference { get; set; }
        internal OwlFieldRange Studies { get; set; }
        internal Dictionary<string, uint> Unlocked { get; } = new();
        public OwlFieldRange Dictionary { get; set; }
        public ushort? KeyType { get; set; }
        public ushort? ValueType { get; set; }
        public Dictionary<string, int> Cases { get; } = new();
        public Dictionary<string, (int Made, int Hidden)> Conclusions { get; } = new();
    }

    internal sealed partial class W40KDHInvestigationProgress
    {
        private readonly W40KDHInvestigations _original;
        private readonly W40KDHCaseCatalogue _catalogue;
        private readonly List<W40KDHInvestigationEntry> _cases;
        private readonly List<W40KDHInvestigationEntry> _conclusions;
        private readonly List<W40KDHInvestigationEntry> _clues;
        private readonly List<W40KDHInvestigationEntry> _notes;
        private readonly HashSet<string> _studies;
        private IEnumerable<W40KDHInvestigationEntry> Evidence => (_clues ?? []).Concat(_notes ?? []);
        private int _revision;
        private int _saved;

        internal W40KDHInvestigationProgress(W40KDHInvestigations saved, W40KDHCaseCatalogue catalogue)
        {
            _original = saved;
            _catalogue = catalogue;
            _cases = saved.Cases.ToList();
            _conclusions = saved.Conclusions.ToList();
            _clues = saved.Clues?.ToList();
            _notes = saved.Addendums?.ToList();
            _studies = saved.Studies?.ToHashSet();
            Current = saved with { Cases = _cases, Conclusions = _conclusions, Clues = _clues, Addendums = _notes, Studies = _studies };
        }

        public W40KDHInvestigations Current { get; }
        public bool HasChanges => _saved != _revision;
        public void AcceptChanges() => _saved = _revision;
        public bool Made(string id) => _conclusions.Any(c => c.Blueprint == id && c.Status == "Made");
        public string Owner(string id) => id == null ? null : _catalogue.Links(id, "BlueprintCase").FirstOrDefault();
        public IEnumerable<string> Conclusions(string owner) => _catalogue.Links(owner, "BlueprintConclusion")
            .Where(id => Owner(id) == owner).Distinct();
        public bool Visible(string id) => Evidence.Concat(_conclusions).Any(e => e.Blueprint == id
            && e.Hidden == false && e.Status is "Found" or "Observed" or "Made");

        // DetectiveSystem.HasAvailableItem requires the parent clue even for an already found note.
        public bool AvailableSource(string id) => Visible(id) && (_catalogue.EvidenceType(id) != "BlueprintClueAddendum"
            || _catalogue.ParentClue(id) is string parent && Visible(parent));

        internal sealed record ConclusionPlan(string Target, bool Make, int Revision,
            IReadOnlyList<string> Competing, IReadOnlyList<string> Dependent, string Blocker = null)
        {
            public bool ChangesOtherConclusions => Competing.Count > 0 || Dependent.Count > 0;
        }

        public ConclusionPlan Preview(string id)
        {
            bool make = !Made(id);
            ConclusionPlan Blocked(string reason) => new(id, make, _revision, [], [], reason);
            string owner = Owner(id);
            if (owner == null || !_cases.Any(c => c.Blueprint == owner && c.Status == "Opened")) {
                return Blocked("This conclusion requires an open case.");
            }
            if (!Current.ConclusionsVerified || !Current.Layout.Cases.ContainsKey(owner)) {
                return Blocked("This case has saved decisions or unsupported fields.");
            }
            var members = Conclusions(owner).ToHashSet();
            bool Verified(string key) => Guid.TryParseExact(key, "N", out _) && members.Contains(key)
                && _catalogue.PossibleConclusions(key) != null;
            if (!Verified(id)) {
                return Blocked("The conclusion links could not be verified.");
            }

            // DetectiveSystem.GetConflictedConclusions considers the first source of every pair.
            var competing = new List<string>();
            var pairs = _catalogue.Pairs(id);
            if (make) {
                foreach (string first in pairs.Select(p => p.First).Distinct()) {
                    var alternatives = _catalogue.PossibleConclusions(first);
                    if (alternatives == null || !alternatives.Contains(id)) {
                        return Blocked("The competing conclusions could not be verified.");
                    }
                    foreach (string other in alternatives.Where(Made)) {
                        if (!competing.Contains(other)) {
                            competing.Add(other);
                        }
                    }
                }
            }

            // RemoveConclusion recursively clears made descendants. Visit shared descendants only once.
            var pending = new Queue<string>(competing);
            if (!make) {
                pending.Enqueue(id);
            }
            var removed = new HashSet<string>();
            var dependent = new List<string>();
            while (pending.TryDequeue(out string key)) {
                if (!removed.Add(key)) {
                    continue;
                }
                if (!Verified(key)) {
                    return Blocked("A linked conclusion belongs to another case or has unverified dependencies.");
                }
                if (key != id && !competing.Contains(key)) {
                    dependent.Add(key);
                }
                foreach (string next in _catalogue.PossibleConclusions(key)) {
                    if (make && next == id) {
                        return Blocked("Removing a competing conclusion would also remove this conclusion.");
                    }
                    if (Made(next)) {
                        pending.Enqueue(next);
                    }
                }
            }
            bool Remains(string key) => !removed.Contains(key) && AvailableSource(key);
            if (make && !pairs.Any(p => Remains(p.First) && Remains(p.Second))) {
                return Blocked("Both sources in at least one pair must remain visible after the change.");
            }
            return new(id, make, _revision, competing, dependent);
        }

        public bool SetMade(string id, bool made)
        {
            var plan = Preview(id);
            return plan.Make == made && !plan.ChangesOtherConclusions && Apply(plan);
        }

        public bool CanApply(ConclusionPlan plan)
        {
            if (plan.Blocker != null || _revision != plan.Revision) {
                return false;
            }
            var current = Preview(plan.Target);
            return current.Blocker == null && current.Make == plan.Make
                && current.Competing.SequenceEqual(plan.Competing) && current.Dependent.SequenceEqual(plan.Dependent);
        }

        public bool Apply(ConclusionPlan plan)
        {
            if (!CanApply(plan)) {
                return false;
            }
            foreach (string other in plan.Dependent.Concat(plan.Competing)) {
                UpdateConclusion(other, false);
            }
            UpdateConclusion(plan.Target, plan.Make);
            foreach (var e in Evidence) {
                e.Evidence?.CheckDependencies(Current, _catalogue, e.Blueprint);
            }
            _revision++;
            return true;
        }

        private void UpdateConclusion(string id, bool made)
        {
            int index = _conclusions.FindIndex(c => c.Blueprint == id);
            if (index < 0) {
                _conclusions.Add(new(id, "Made", null, null, null, false));
            }
            else if (!made && !Current.Layout.Conclusions.ContainsKey(id)) {
                _conclusions.RemoveAt(index);
            }
            else {
                _conclusions[index] = new(id, made ? "Made" : "Not made", null, null, null, !made && _conclusions[index].Hidden == true);
            }
        }

        public string CaseBlocker(string id)
        {
            if (!Current.Layout.Cases.ContainsKey(id) || !_catalogue.Cases.Contains(id)) {
                return "Shared references, legacy results or unsupported case fields prevent this change.";
            }
            if (_cases.Any(c => c.Blueprint == id && c.Status == "Closed")
                && (Current.Clues == null || Current.Addendums == null
                    || Evidence.Any(e => e.Hidden != false && (Owner(e.Blueprint) == null || Owner(e.Blueprint) == id && e.Evidence == null))
                    || _conclusions.Any(c => c.Hidden == true && Owner(c.Blueprint) == null))) {
                return "Hidden case items could not be verified.";
            }
            return null;
        }

        public bool SetClosed(string id, bool closed)
        {
            int index = _cases.FindIndex(c => c.Blueprint == id);
            if (index < 0 || (_cases[index].Status == "Closed") == closed || CaseBlocker(id) != null) {
                return false;
            }
            var old = _cases[index];
            _cases[index] = new(id, closed ? "Closed" : "Opened", null, null, old.Correct, null);
            if (!closed) {
                foreach (var e in Evidence.Where(e => e.Hidden == true && Owner(e.Blueprint) == id)) {
                    e.Evidence.SetHidden(false);
                }
                for (int i = 0; i < _conclusions.Count; i++) {
                    var c = _conclusions[i];
                    if (c.Hidden == true && Owner(c.Blueprint) == id) {
                        _conclusions[i] = new(c.Blueprint, c.Status, null, null, null, false);
                    }
                }
            }
            _revision++;
            return true;
        }

        public int StageEdits(byte[] player, W40KDHPlayerWriter writer)
        {
            if (_revision == 0) {
                return 0;
            }
            var layout = Current.Layout;
            int growth = StageDiscoveries(writer) + StageDecisions(writer);
            foreach (var entry in _cases) {
                if (entry.Blueprint != null && layout.Cases.TryGetValue(entry.Blueprint, out int offset)) {
                    Encoding.ASCII.GetBytes(entry.Status, player.AsSpan(offset, 6));
                }
            }
            var added = new List<string>();
            foreach (var entry in _conclusions) {
                if (layout.Conclusions.TryGetValue(entry.Blueprint, out var slot)) {
                    player[slot.Made] = (byte)(entry.Status == "Made" ? 1 : 0);
                    player[slot.Hidden] = (byte)(entry.Hidden == true ? 1 : 0);
                }
                else {
                    added.Add(entry.Blueprint);
                }
            }
            if (added.Count == 0) {
                return growth;
            }
            writer.Register(W40KDHInvestigationLayout.Key, layout.KeyType, true, ("Guid", "System.String"));
            writer.Register(W40KDHInvestigationLayout.Value, layout.ValueType, false, ("Hidden", "System.Boolean"), ("Made", "System.Boolean"));
            using var stream = new MemoryStream();
            foreach (string id in added) {
                stream.WriteByte(2);
                stream.Write(writer.Objects.Object(W40KDHInvestigationLayout.Key, W40KDHOwlWriter.EncodeString(id)));
                stream.Write(writer.Objects.Object(W40KDHInvestigationLayout.Value,
                    W40KDHOwlObjectWriter.Boolean(false), W40KDHOwlObjectWriter.Boolean(true)));
            }
            return growth + writer.Append(layout.Dictionary, _original.Conclusions.Count, added.Count, stream.ToArray());
        }
    }
}
