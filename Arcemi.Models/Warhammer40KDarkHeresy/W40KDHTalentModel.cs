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
        private int _savedCount;

        public W40KDHTalentModel(W40KDHParsedUnitStats unit, BlueprintProvider blueprints,
            IReadOnlyList<W40KDHAdvancementStat> advancements, bool canAdd)
        {
            _unit = unit;
            _available = canAdd && blueprints is W40KDHBlueprintProvider provider
                ? provider.AddableFeats : Array.Empty<IBlueprintMetadataEntry>();
            var entries = unit.ProgressionSelections.Where(fact => fact.IsFeatureFact)
                .Select(fact => (IGameUnitFeatEntry)new W40KDHFeatureEntry(fact, blueprints.GetNameOrBlueprint(fact.FeatureBlueprint),
                    advancements.FirstOrDefault(stat => stat.Owns(fact))));
            var writer = _available.Count > 0
                ? new W40KDHAdditionWriter<IGameUnitFeatEntry>(GetAvailable, Add)
                : GameModelCollectionWriter<IGameUnitFeatEntry>.ReadOnly;
            Feats = new GameModelCollection<IGameUnitFeatEntry>(entries, writer);
        }

        public IGameModelCollection<IGameUnitFeatEntry> Feats { get; }
        public bool HasChanges => _added.Count != _savedCount;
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

        public void AcceptChanges() => _savedCount = _added.Count;

        private IReadOnlyList<IBlueprintMetadataEntry> GetAvailable(IEnumerable<IGameUnitFeatEntry> current)
        {
            var existing = current.Select(fact => fact.Blueprint)
                .Concat(_unit.ProgressionSelections.Select(selection => selection.FeatureBlueprint)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return _available.Where(entry => !existing.Contains(entry.Id)).ToArray();
        }

        private IGameUnitFeatEntry Add(string blueprint)
        {
            var entry = GetAvailable(Feats).FirstOrDefault(candidate => candidate.Id.Equals(blueprint, StringComparison.OrdinalIgnoreCase));
            if (entry is null) throw new ArgumentException("This feat cannot be added to this character.", nameof(blueprint));
            var id = Guid.NewGuid().ToString("N");
            _added.Add((id, entry.Id));
            return new W40KDHFeatureEntry(new W40KDHParsedProgressionSelection {
                FactId = id, FeatureBlueprint = entry.Id, IsFeatureFact = true, Rank = 1
            }, entry.DisplayName, null);
        }
    }
}
