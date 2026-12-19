using System;
using System.Collections.Generic;
using System.Linq;

namespace Arcemi.Models
{
    public sealed record EtudeCompletionChange(string Id, bool ChangeState);
    public sealed record EtudeCompletionPreview(string Selected, IReadOnlyList<EtudeCompletionChange> Changes, string Blocker);

    public abstract partial class EtudeIndex
    {
        internal readonly record struct LiveFact(string Id, string Key, string ParentKey, bool Completed, bool Active = false);
        internal abstract IEnumerable<LiveFact> LiveFacts();
        public abstract bool IsCompleting(string id);
        internal abstract void QueueFact(string id);

        public EtudeCompletionPreview PreviewCompletion(string selected, EtudeRelationships graph)
        {
            EtudeCompletionPreview Block(string reason) => new(selected, [], reason);
            if (graph == null || !graph.IsIndexed(selected)) {
                return Block("Installed blueprint information is unavailable for this etude.");
            }

            // MarkEtudeCompleted climbs the CompletesParent chain before MarkCompleted
            // propagates through live children. Only the upward chain changes dictionary state.
            var chain = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string root = selected;
            while (true) {
                if (!chain.Add(root) || !graph.IsIndexed(root)) {
                    return Block("The parent chain is cyclic or incomplete.");
                }
                var parent = graph.Links(root).FirstOrDefault(l => l.Relation == "Parent");
                if (parent?.CompletesParent != true) {
                    break;
                }
                root = parent.Id;
            }

            var facts = new Dictionary<string, LiveFact>(StringComparer.OrdinalIgnoreCase);
            var keys = new HashSet<string>();
            foreach (var fact in LiveFacts()) {
                if (string.IsNullOrEmpty(fact.Id) || string.IsNullOrEmpty(fact.Key)
                    || !keys.Add(fact.Key) || !facts.TryAdd(fact.Id, fact)) {
                    return Block("Runtime facts contain missing or ambiguous references.");
                }
            }

            var children = facts.Values.ToLookup(f => f.ParentKey);
            var changes = new List<EtudeCompletionChange>();
            var pending = new Queue<string>();
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            pending.Enqueue(root);
            while (pending.TryDequeue(out string id)) {
                if (!visited.Add(id) || !graph.IsIndexed(id) || !facts.TryGetValue(id, out var fact)
                    || fact.Completed || IsCompleting(id) || State(id) != EtudeStates.Started
                    || !Options(id).Contains(EtudeStates.Completed)) {
                    return Block($"Cannot verify a writable, started runtime fact for {Name(id)}.");
                }
                var links = graph.Links(id);
                string parent = links.FirstOrDefault(l => l.Relation == "Parent")?.Id;
                if (parent == null ? fact.ParentKey != null :
                    !facts.TryGetValue(parent, out var owner) || owner.Key != fact.ParentKey
                    || owner.Completed || IsCompleting(parent) || State(parent) != EtudeStates.Started) {
                    return Block($"The parent of {Name(id)} could not be verified.");
                }
                foreach (var child in children[fact.Key]) {
                    pending.Enqueue(child.Id);
                }
                foreach (var link in links.Where(l => l.Relation == "Children")) {
                    if (facts.TryGetValue(link.Id, out var child) ? child.ParentKey != fact.Key :
                        State(link.Id) == EtudeStates.Started) {
                        return Block($"The saved child {Name(link.Id)} does not match the installed relationship.");
                    }
                }
                changes.Add(new(id, chain.Contains(id)));
            }
            return chain.IsSubsetOf(visited) ? new(selected, changes, null) : Block("The parent chain is incomplete.");
        }

        public bool ApplyCompletion(EtudeCompletionPreview preview, EtudeRelationships graph)
        {
            var current = PreviewCompletion(preview.Selected, graph);
            if (current.Blocker != null || !current.Changes.SequenceEqual(preview.Changes)) {
                return false;
            }
            ApplyGroup(preview.Selected, "Queue completion", () => {
                foreach (var change in current.Changes) {
                    if (change.ChangeState) {
                        SetState(change.Id, EtudeStates.Completed);
                    }
                    QueueFact(change.Id);
                }
            });
            return true;
        }

        private void ApplyGroup(string selected, string label, Action apply)
        {
            int depth = _undo.Count;
            try {
                apply();
            }
            catch {
                while (_undo.Count > depth) {
                    Undo();
                }
                throw;
            }
            var restore = new List<Action>();
            while (_undo.Count > depth) {
                restore.Add(_undo.Pop().Restore);
            }
            Record(selected, label, () => {
                foreach (var action in restore) {
                    action();
                }
            });
        }
    }
}
