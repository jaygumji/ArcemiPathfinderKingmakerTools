using System;
using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.EtudeStates;

namespace Arcemi.Models
{
    public sealed record EtudeChange(string Id, string Before, string After, string Parent, string Reason);
    public sealed record EtudePreview(string Selected, bool Reset, IReadOnlyList<EtudeChange> Changes, string Blocker);

    public abstract partial class EtudeIndex
    {
        internal string Campaign { get; set; }

        public EtudePreview PreviewTransition(string selected, bool reset, EtudeRelationships graph)
        {
            EtudePreview Block(string message) => new(selected, reset, [], message);
            if (graph == null || !graph.IsIndexed(selected)) {
                return Block("Installed blueprint information is unavailable for this etude.");
            }
            var json = this as JsonGameStateEtudes;
            var facts = new Dictionary<string, LiveFact>(StringComparer.OrdinalIgnoreCase);
            var keys = new HashSet<string>();
            foreach (var fact in LiveFacts()) {
                if (string.IsNullOrEmpty(fact.Id) || string.IsNullOrEmpty(fact.Key)
                    || !keys.Add(fact.Key) || !facts.TryAdd(fact.Id, fact)) {
                    return Block("Runtime fact references are missing or ambiguous.");
                }
            }

            var changes = new List<EtudeChange>();
            var planned = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string Current(string id) => planned.GetValueOrDefault(id, State(id));
            EtudeLink Parent(string id) => graph.Links(id).FirstOrDefault(l => l.Relation == "Parent");
            bool Ambiguous(string id) => json?.EntriesById[id].Count() > 1 || IsCompleting(id);
            bool Live(string id) => facts.TryGetValue(id, out var fact) && !fact.Completed && !Ambiguous(id)
                && State(id) == Started && (Parent(id) is { } link
                    ? facts.TryGetValue(link.Id, out var owner) && owner.Key == fact.ParentKey
                    : fact.ParentKey == null);

            bool Accessible(string id)
            {
                var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                bool campaignResolved = false;
                while (id != null) {
                    if (!visited.Add(id) || !graph.IsIndexed(id)) {
                        return false;
                    }
                    var campaigns = graph.Campaigns(id);
                    if (!campaignResolved && campaigns.Count > 0) {
                        if (!campaigns.Contains(Campaign, StringComparer.OrdinalIgnoreCase)) {
                            return false;
                        }
                        campaignResolved = true;
                    }
                    id = Parent(id)?.Id;
                }
                return true;
            }

            void Change(string id, string after, string reason)
            {
                changes.Add(new(id, State(id), after, Parent(id)?.Id, reason));
                planned.Add(id, after);
            }

            if (reset) {
                if (State(selected) == null) {
                    return Block("This etude has no saved state to reset.");
                }
                // UnstartEtude removes live children first. Completed descendants keep
                // their outcome, even when their immediate parent has no runtime fact.
                var children = facts.Values.ToLookup(f => f.ParentKey);
                var pending = new Queue<string>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                pending.Enqueue(selected);
                while (pending.TryDequeue(out string id)) {
                    if (!seen.Add(id) || !graph.IsIndexed(id)) {
                        return Block($"Cannot verify the descendant tree at {Name(id)}.");
                    }
                    foreach (var link in graph.Links(id).Where(l => l.Relation == "Children")) {
                        pending.Enqueue(link.Id);
                    }
                    string state = State(id);
                    if (Ambiguous(id) || facts.ContainsKey(id) != (state == Started)
                        || (state == Started && (!Live(id) || children[facts[id].Key].Any(f => Parent(f.Id)?.Id != id)))) {
                        return Block($"Check the runtime fact and parent of {Name(id)} before resetting.");
                    }
                    if (state == Started && id != selected && State(Parent(id)?.Id) != Started) {
                        return Block($"Cannot reset a detached child ({Name(id)}).");
                    }
                    if (id != selected && state is null or PreStarted or PreCompleted or Unknown) {
                        continue;
                    }
                    if (!Accessible(id) || !All.Contains(state) || json?.HoldsGroup(id) == true) {
                        return Block($"Cannot reset {Name(id)}. Check the campaign, group ownership and saved state.");
                    }
                    if (id == selected) {
                        Change(id, null, "Remove selected entry");
                    }
                    else if (state == Started) {
                        Change(id, PreStarted, "Remove live child fact");
                    }
                    else {
                        Change(id, PreCompleted, "Preserve completed outcome");
                    }
                }
                changes.Reverse();
            }
            else {
                if (State(selected) is Started or Completed or PreCompleted) {
                    return Block("Reset this etude before starting it again.");
                }
                var ancestors = new Stack<string>();
                string root = selected;
                if (!Accessible(root)) {
                    return Block("The parent chain is incomplete, cyclic or belongs to a different campaign.");
                }
                while (Parent(root) is { StartsParent: true } link && State(link.Id) is null or Unknown or PreStarted) {
                    ancestors.Push(root);
                    root = link.Id;
                }
                var pending = new Queue<(string Id, string Reason)>();
                pending.Enqueue((root, root == selected ? "Selected" : "Required parent"));
                while (pending.TryDequeue(out var item)) {
                    string id = item.Id;
                    if (planned.ContainsKey(id)) {
                        continue;
                    }
                    string state = State(id);
                    if (!Accessible(id) || Ambiguous(id) || (state == Started ? !Live(id) : facts.ContainsKey(id))) {
                        return Block($"Cannot verify the campaign, state or runtime fact for {Name(id)}.");
                    }
                    if (state is Started or Completed) {
                        continue;
                    }
                    if (state is not (null or Unknown or PreStarted)) {
                        return Block($"{Name(id)} has a pending outcome or unsupported state.");
                    }
                    string parent = Parent(id)?.Id;
                    if (parent != null && Current(parent) is null or Unknown or PreStarted) {
                        if (facts.ContainsKey(parent) || Ambiguous(parent) || item.Reason == "Starts with") {
                            return Block($"Cannot verify the required parent {Name(parent)}.");
                        }
                        if (state != PreStarted) {
                            Change(id, PreStarted, "Wait for parent");
                        }
                    }
                    else {
                        if (parent != null && (Current(parent) != Started || (!planned.ContainsKey(parent) && !Live(parent)))) {
                            return Block($"Parent {Name(parent)} is completed, completing or missing a valid fact.");
                        }
                        Change(id, Started, item.Reason);
                        foreach (var edge in graph.Links(id)) {
                            if (edge.Relation == "Starts with this etude") {
                                pending.Enqueue((edge.Id, "Starts with"));
                            }
                            else if (edge.Relation == "Children" && State(edge.Id) == PreStarted) {
                                pending.Enqueue((edge.Id, "Waiting child"));
                            }
                        }
                    }
                    if (ancestors.TryPeek(out string next) && Parent(next)?.Id == id) {
                        pending.Enqueue((ancestors.Pop(), next == selected ? "Selected" : "Required parent"));
                    }
                }
            }
            if (changes.Count == 0) {
                return Block("This etude is already waiting for its parent.");
            }
            return new(selected, reset, changes, TransitionBlocker(changes, graph));
        }

        internal abstract string TransitionBlocker(IReadOnlyList<EtudeChange> changes, EtudeRelationships graph);
        internal abstract void ApplyChange(EtudeChange change);

        public bool ApplyTransition(EtudePreview preview, EtudeRelationships graph)
        {
            if (preview.Blocker != null) {
                return false;
            }
            var current = PreviewTransition(preview.Selected, preview.Reset, graph);
            if (current.Blocker != null || !current.Changes.SequenceEqual(preview.Changes)) {
                return false;
            }
            ApplyGroup(current.Selected, current.Reset ? "Reset" : "Start", () => {
                foreach (var change in current.Changes) {
                    ApplyChange(change);
                }
            });
            return true;
        }
    }
}
