using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Arcemi.Models
{
    internal sealed class JsonGameStateEtudes(
        EtudesSystemModel model,
        string factType,
        Action<IReferences, JObject> prepareFact) : EtudeIndex, IGameStateEtudes
    {
        public JsonGameStateEtudes(EtudesSystemModel model)
            : this(model, EtudeFactItemModel.TypeRef, EtudeFactItemModel.Prepare)
        {
        }

        private ILookup<string, KeyValuePairModel<string>> _entries;
        private ILookup<string, EtudeFactItemModel> _facts;
        public ILookup<string, KeyValuePairModel<string>> EntriesById =>
            _entries ??= Entries.ToLookup(e => e.Key, StringComparer.OrdinalIgnoreCase);
        public ILookup<string, EtudeFactItemModel> FactsById =>
            _facts ??= Facts.ToLookup(f => f.Blueprint, StringComparer.OrdinalIgnoreCase);

        public override IEnumerable<string> Ids => EntriesById.Select(g => g.Key);
        public override string State(string id) => EntriesById[id].FirstOrDefault()?.Value;
        public override IReadOnlyList<string> Options(string id) =>
            EntriesById[id].Count() == 1 && FactsById[id].Count() <= 1 ? EtudeStates.All : [];

        protected override void WriteState(string id, string value) => EntriesById[id].Single().Value = value;

        public override bool IsCompleting(string id) => FactsById[id].FirstOrDefault()?.CompletionInProgress == true;
        internal override void QueueFact(string id) => SetFact(id, nameof(EtudeFactItemModel.CompletionInProgress), true);

        internal override IEnumerable<LiveFact> LiveFacts()
        {
            bool wotr = factType == EtudeFactItemModel.TypeRef;
            foreach (var fact in Facts) {
                var data = fact.GetAccessor().UnderlyingObject;
                string parent = null;
                if (wotr && data["SourceFact"] is { Type: not JTokenType.Null } source) {
                    parent = (source as JObject)?.Value<string>("$ref") ?? "";
                }
                if (!wotr && data["m_Sources"] is { Type: not JTokenType.Null } sources) {
                    if (sources is JArray { Count: 1 } list && list[0] is JObject item
                        && item["m_FactRef"] is JObject reference && (string)reference["EntityId"] == "etudes_system") {
                        parent = reference.Value<string>("FactId") ?? "";
                    }
                    else if (sources is not JArray { Count: 0 }) {
                        yield return default;
                        yield break;
                    }
                }
                yield return new(fact.Blueprint, wotr ? fact.Id : fact.UniqueId, parent, fact.IsCompleted, fact.IsActive);
            }
        }

        public void SetFact(string id, string property, bool value, bool fromGuide = false)
        {
            var fact = FactsById[id].Single();
            var data = fact.GetAccessor().UnderlyingObject;
            var previous = data[property];
            if (property is not (nameof(fact.IsActive) or nameof(fact.IsCompleted) or nameof(fact.CompletionInProgress))) {
                throw new ArgumentOutOfRangeException(nameof(property));
            }
            if ((bool?)previous == value) {
                return;
            }
            RememberOriginal(id, fromGuide);
            fact.GetAccessor().Value(value, property);
            if (!fromGuide) {
                Record(id, "Change fact", () => {
                    if (previous == null) {
                        data.Property(property)?.Remove();
                    }
                    else {
                        data[property] = previous;
                    }
                });
            }
        }

        public IEnumerable<KeyValuePairModel<string>> Entries => model.EtudesData;
        public IEnumerable<EtudeFactItemModel> Facts => FactItems.OfType<EtudeFactItemModel>();

        private ListAccessor<FactItemModel> FactItems => model.Facts.GetAccessor().List("m_Facts",
            accessor => accessor.TypeValue() == factType ? new EtudeFactItemModel(accessor) : FactItemModel.Factory(accessor),
            createIfNull: true);

        public KeyValuePairModel<string> AddEntry(string blueprint, bool fromGuide = false)
        {
            RememberOriginal(blueprint, fromGuide);
            var entry = model.EtudesData.Add();
            entry.Key = blueprint;
            entry.Value = EtudeStates.Started;
            _entries = null;
            MembershipChanged(blueprint, true);
            if (!fromGuide) {
                Record(blueprint, "Add etude", () => {
                    model.EtudesData.Remove(entry);
                    _entries = null;
                    MembershipChanged(blueprint, EntriesById.Contains(blueprint));
                });
            }
            return entry;
        }

        public EtudeFactItemModel AddFact(string blueprint, EtudeFactItemModel source = null, bool fromGuide = false)
        {
            RememberOriginal(blueprint, fromGuide);
            var fact = (EtudeFactItemModel)FactItems.Add((refs, obj) => {
                prepareFact(refs, obj);
                if (source != null) {
                    if (factType == EtudeFactItemModel.TypeRef) {
                        obj["SourceFact"] = refs.CreateReference(obj, source.Id);
                    }
                    else {
                        var origin = refs.Create();
                        origin["m_FactRef"] = new JObject { ["EntityId"] = "etudes_system", ["FactId"] = source.UniqueId };
                        obj["m_Sources"] = new JArray(origin);
                    }
                }
            });
            fact.Blueprint = blueprint;
            _facts = null;
            if (!fromGuide) {
                Record(blueprint, "Add fact", () => {
                    FactItems.Remove(fact);
                    _facts = null;
                });
            }
            return fact;
        }

        internal override string TransitionBlocker(IReadOnlyList<EtudeChange> changes, EtudeRelationships graph) => null;

        internal override void ApplyChange(EtudeChange change)
        {
            string id = change.Id;
            if (change.After == null) {
                Remove(EntriesById[id].Single(), FactsById[id].SingleOrDefault());
                return;
            }
            if (change.Before == null) {
                AddEntry(id);
            }
            if (change.Before == EtudeStates.Started) {
                RemoveFact(id);
            }
            SetState(id, change.After);
            if (change.After == EtudeStates.Started) {
                AddFact(id, change.Parent == null ? null : FactsById[change.Parent].Single());
            }
        }

        internal bool HoldsGroup(string id) =>
            model.GetAccessor().UnderlyingObject["m_HeldConflictingGroups"] is JArray groups
            && groups.OfType<JObject>().Any(g => (string)g["Value"] == id);

        internal void RemoveFact(string id)
        {
            RememberOriginal(id);
            var restore = FactItems.RemoveWithUndo(FactsById[id].Single());
            _facts = null;
            Record(id, "Remove fact", () => {
                restore();
                _facts = null;
            });
        }

        public void Remove(KeyValuePairModel<string> entry, EtudeFactItemModel fact, bool fromGuide = false)
        {
            string id = entry.Key;
            RememberOriginal(id, fromGuide);
            if (fromGuide) {
                model.EtudesData.Remove(entry);
                if (fact != null) {
                    FactItems.Remove(fact);
                }
            }
            else {
                var restoreFact = fact == null ? null : FactItems.RemoveWithUndo(fact);
                var restoreEntry = model.EtudesData.RemoveWithUndo(entry);
                Record(id, "Remove etude", () => {
                    restoreEntry();
                    restoreFact?.Invoke();
                    _entries = null;
                    _facts = null;
                    MembershipChanged(id, true);
                });
            }
            _entries = null;
            _facts = null;
            MembershipChanged(id, EntriesById.Contains(id));
        }
    }
}
