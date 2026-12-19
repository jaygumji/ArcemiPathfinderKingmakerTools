using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHTalentModel
    {
        private readonly W40KDHParsedUnitStats _unit;
        private readonly IReadOnlyList<IBlueprintMetadataEntry> _available;
        private readonly List<(string Id, string Blueprint)> _added = new();
        private readonly W40KDHOwlRemovals _removals;
        private bool _changed;
        private readonly BlueprintProvider _blueprints;

        public W40KDHTalentModel(W40KDHParsedUnitStats unit, BlueprintProvider blueprints,
            IReadOnlyList<W40KDHAdvancementStat> advancements, W40KDHOwlRemovals removals, bool canAdd)
        {
            _unit = unit;
            _blueprints = blueprints;
            _removals = removals;
            Abilities = ReadAbilities();
            _available = canAdd && blueprints is W40KDHBlueprintProvider provider
                ? provider.AddableFeats : Array.Empty<IBlueprintMetadataEntry>();
            var byBlueprint = advancements.ToLookup(stat => stat.Blueprint, StringComparer.OrdinalIgnoreCase);
            var entries = unit.ProgressionSelections.Where(fact => fact.IsFeatureFact)
                .Select(fact => (IGameUnitFeatEntry)new W40KDHFeatureEntry(fact, blueprints,
                    byBlueprint[fact.FeatureBlueprint].FirstOrDefault(stat => stat.Owns(fact)), byBlueprint[fact.FeatureBlueprint].ToArray()));
            var writer = _available.Count > 0 || unit.ProgressionSelections.Any(fact => _removals.CanRemove(fact.FactId))
                ? new W40KDHAdditionWriter<IGameUnitFeatEntry>(GetAvailable, Add, _available.Count > 0, CanRemove, Remove)
                : GameModelCollectionWriter<IGameUnitFeatEntry>.ReadOnly;
            Feats = new GameModelCollection<IGameUnitFeatEntry>(entries, writer);
        }

        public IGameModelCollection<IGameUnitFeatEntry> Feats { get; }
        public IGameModelCollection<IGameUnitAbilityEntry> Abilities { get; private set; }
        public bool HasChanges => _changed;
        public bool HasAdditions => _added.Count > 0;

        public byte[][] CreateAdditions(W40KDHOwlFeatureWriter writer) => _added.Select(addition =>
            writer.CreateFeature(_unit.EntityId, addition.Id, addition.Blueprint, W40KDHOwlFeatureWriter.FeatureBlueprintType, null, 1)).ToArray();

        public void VerifyAdditions(W40KDHParsedUnitStats reopened)
        {
            foreach (var (id, blueprint) in _added) {
                if (reopened is null || !reopened.ProgressionSelections.Any(fact => fact.FactId == id
                    && fact.FeatureBlueprint == blueprint && fact.Rank == 1 && fact.ActiveFactRankOffset.HasValue)) {
                    throw new InvalidDataException("The new OWL talent did not round-trip.");
                }
            }
        }

        public void AcceptChanges() => _changed = false;

        internal void RefreshAbilities() => Abilities = ReadAbilities();

        private IGameModelCollection<IGameUnitAbilityEntry> ReadAbilities() =>
            new GameModelCollection<IGameUnitAbilityEntry>(_unit.FactStatuses
                .Where(fact => fact.Category == "Abilities" && !_removals.Removed(fact.Record?.Id))
                .Select(fact => (IGameUnitAbilityEntry)new W40KDHAbilityEntry(
                    _blueprints.GetNameOrBlueprint(fact.Blueprint), fact.Blueprint, fact.IsActive)),
                GameModelCollectionWriter<IGameUnitAbilityEntry>.ReadOnly);

        private bool CanRemove(IGameUnitFeatEntry entry) => entry is W40KDHFeatureEntry feat
            && (_added.Any(item => item.Id == feat.FactId) || _removals.CanRemove(feat.FactId));

        private void Remove(IGameUnitFeatEntry entry)
        {
            var id = ((W40KDHFeatureEntry)entry).FactId;
            if (_added.RemoveAll(item => item.Id == id) == 0) {
                _removals.Remove(id);
                Abilities = ReadAbilities();
            }
            _changed = true;
        }

        private IReadOnlyList<IBlueprintMetadataEntry> GetAvailable(IEnumerable<IGameUnitFeatEntry> current)
        {
            var existing = current.Select(fact => fact.Blueprint)
                .Concat(_unit.ProgressionSelections.Where(selection => !selection.IsFeatureFact).Select(selection => selection.FeatureBlueprint)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return _available.Where(entry => !existing.Contains(entry.Id)).ToArray();
        }

        private IGameUnitFeatEntry Add(string blueprint)
        {
            var entry = GetAvailable(Feats).FirstOrDefault(candidate => candidate.Id.Equals(blueprint, StringComparison.OrdinalIgnoreCase));
            if (entry is null) throw new ArgumentException("This feat cannot be added to this character.", nameof(blueprint));
            var id = Guid.NewGuid().ToString("N");
            _added.Add((id, entry.Id));
            _changed = true;
            return new W40KDHFeatureEntry(new W40KDHParsedProgressionSelection {
                FactId = id, FeatureBlueprint = entry.Id, IsFeatureFact = true, Rank = 1
            }, _blueprints, null);
        }
    }
}
