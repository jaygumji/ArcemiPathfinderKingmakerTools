using System;
using System.Collections.Generic;
using System.Linq;

namespace Arcemi.Models
{
    public abstract partial class EtudeIndex
    {
        internal virtual bool Active(string id) =>
            (this as IGameStateEtudes)?.FactsById[id].Any(f => f.IsActive) == true;

        public IEnumerable<string> Review(EtudeRelationships relationships)
        {
            IEnumerable<string> candidates = Ids;
            if (this is IGameStateEtudes json) {
                candidates = candidates.Concat(json.FactsById.Select(g => g.Key)
                    .Where(id => !string.IsNullOrEmpty(id) && !json.EntriesById.Contains(id)));
            }
            return candidates.Where(id => !string.IsNullOrEmpty(id) && Warnings(id, relationships).Any());
        }

        public IEnumerable<string> Warnings(string id, EtudeRelationships relationships)
        {
            string state = State(id);
            if (this is IGameStateEtudes json) {
                var entries = json.EntriesById[id];
                var facts = json.FactsById[id];
                if (entries.Count() > 1 || facts.Count() > 1) {
                    yield return "Multiple records share this ID. Editing is disabled for ambiguous records.";
                    yield break;
                }
                if (!entries.Any() && facts.Any()) {
                    yield return "A runtime fact exists without a saved state entry.";
                }
                if (state == EtudeStates.Started && !facts.Any()) {
                    yield return "This etude is marked Started but has no runtime fact.";
                }
                if (facts.FirstOrDefault() is { } fact) {
                    if (fact.IsActive && fact.IsCompleted) {
                        yield return "The runtime fact is both active and completed.";
                    }
                    if (fact.IsActive && !fact.CompletionInProgress && state is EtudeStates.Completed or EtudeStates.PreCompleted) {
                        yield return "The saved state counts as completed, but the runtime fact is still active.";
                    }
                    if (state == EtudeStates.Started && fact.IsCompleted) {
                        yield return "The runtime fact is completed while the saved state is Started.";
                    }
                }
            }
            if (state != null && !EtudeStates.All.Contains(state)) {
                yield return $"Unrecognized saved state ({state}).";
            }
            if (relationships != null && state == EtudeStates.PreStarted
                && relationships.Links(id).Any(link => link.Relation == "Parent" && State(link.Id) == EtudeStates.Started && !IsCompleting(link.Id))) {
                yield return "This etude is still waiting even though its parent has started.";
            }
            if (relationships == null || state != EtudeStates.Started) {
                yield break;
            }
            foreach (var link in relationships.Links(id)) {
                if (link.Relation == "Parent" && State(link.Id) is null or EtudeStates.Unknown or EtudeStates.PreStarted) {
                    yield return $"Started without a started parent ({Name(link.Id)}).";
                }
                if (link.Relation is "Conflict group" or "Exclusion group" && Active(id) && !IsCompleting(id)) {
                    foreach (string other in relationships.Members(link.Id)) {
                        if (!string.Equals(id, other, StringComparison.OrdinalIgnoreCase) && Active(other) && !IsCompleting(other)) {
                            yield return $"{link.Relation} {Name(link.Id)} also has an active member, {Name(other)}. Check the game’s priority rules.";
                            break;
                        }
                    }
                }
                if (link.Relation == "Parent" && !(IsCompleting(id) && IsCompleting(link.Id))
                    && State(link.Id) is EtudeStates.Completed or EtudeStates.PreCompleted) {
                    yield return $"This etude is marked Started while its parent {Name(link.Id)} counts as completed.";
                }
            }
        }
    }
}
