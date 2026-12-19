using System;
using System.Collections.Generic;
using System.Linq;

namespace Arcemi.Models
{
    public abstract partial class EtudeIndex
    {
        internal virtual object FactIdentity(string id) => (this as IGameStateEtudes)?.FactsById[id].FirstOrDefault();
        private readonly record struct Snapshot(string State, object Fact, bool Active, bool Completed, bool Completing);
        private readonly Dictionary<string, Snapshot> _original = new(StringComparer.OrdinalIgnoreCase);
        private readonly Stack<(string Id, string Label, Action Restore)> _undo = new();

        private Snapshot Read(string id)
        {
            var fact = (this as IGameStateEtudes)?.FactsById[id].FirstOrDefault();
            return new(State(id), FactIdentity(id), fact?.IsActive == true, fact?.IsCompleted == true, IsCompleting(id));
        }

        protected void RememberOriginal(string id, bool fromGuide = false)
        {
            if (!_original.ContainsKey(id)) {
                _original.Add(id, Read(id));
            }
            // Guide repairs can also change flags and other records outside this history.
            if (fromGuide) {
                _undo.Clear();
                GuideEdited = true;
            }
        }

        protected void Record(string id, string label, Action restore) => _undo.Push((id, label, restore));

        public bool GuideEdited { get; private set; }
        public string UndoLabel => _undo.TryPeek(out var edit) ? $"{edit.Label} · {Name(edit.Id)}" : null;
        public string Undo()
        {
            if (!_undo.TryPeek(out var edit)) {
                return null;
            }
            edit.Restore();
            _undo.Pop();
            return edit.Id;
        }

        public bool IsModified(string id) => _original.TryGetValue(id, out var before) && before != Read(id);
        public IEnumerable<string> ModifiedIds => _original.Keys.Where(IsModified);

        public IEnumerable<string> Changes(string id)
        {
            if (!_original.TryGetValue(id, out var before)) {
                yield break;
            }
            var now = Read(id);
            if (before.State != now.State) {
                yield return $"State: {before.State ?? "Absent"} → {now.State ?? "Absent"}";
            }
            if (!Equals(before.Fact, now.Fact)) {
                yield return now.Fact == null ? "Fact removed" : before.Fact == null ? "Fact added" : "Fact replaced";
            }
            if (now.Fact != null) {
                if (before.Active != now.Active) {
                    yield return now.Active ? "Active enabled" : "Active disabled";
                }
                if (before.Completed != now.Completed) {
                    yield return now.Completed ? "Completed enabled" : "Completed disabled";
                }
            }
            if (before.Completing != now.Completing) {
                yield return now.Completing ? "Completion in progress enabled" : "Completion in progress disabled";
            }
        }
    }
}
