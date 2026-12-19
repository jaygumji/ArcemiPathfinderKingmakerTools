using System;
using System.Collections.Generic;
using System.Linq;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHCareerChoice : IGameUnitSelectionProgressionEntry
    {
        private readonly W40KDHParsedProgressionSelection _path;
        private readonly W40KDHParsedProgressionSelection[] _rows;
        private readonly Action _refresh;
        private string _saved;

        internal static W40KDHCareerChoice Create(W40KDHParsedUnitStats unit, BlueprintProvider provider,
            W40KDHChoiceReferences references, Action refresh)
        {
            if (references == null || provider is not W40KDHBlueprintProvider dh) {
                return null;
            }
            var paths = unit.ProgressionSelections.Where(f => f.IsFeatureFact && f.ActiveFactRankOffset.HasValue
                && dh.TryGet(f.FeatureBlueprint, out var entry) && entry is BlueprintMetadataEntry metadata
                && W40KDHBlueprintProvider.GetRuntimeType(metadata) == W40KDHCreationCatalogue.CareerType).ToArray();
            if (paths is not [var path] || !path.FactId.HasValue() || path.Rank < 1 || path.Rank != unit.CharacterLevel
                || !references.CanEdit(path) || dh.Creation.Career(path.FeatureBlueprint) is not { } ranks || ranks.Length < path.Rank) {
                return null;
            }
            var ids = dh.Creation.PlayerCareers.Prepend(path.FeatureBlueprint);
            if (unit.Preset != null) {
                ids = ids.Append(unit.Preset.Layout.Career);
            }
            var options = ids.Distinct().Where(id => dh.Creation.Career(id)?.Length >= path.Rank)
                .Select(id => new BlueprintOption(id, dh.GetNameOrBlueprint(id).Replace("  ", " "))).ToArray();
            return options.Length < 2 ? null : new(unit, path, options, refresh);
        }

        private W40KDHCareerChoice(W40KDHParsedUnitStats unit, W40KDHParsedProgressionSelection path,
            BlueprintOption[] options, Action refresh)
        {
            _path = path;
            _refresh = refresh;
            OriginalFeature = _saved = path.FeatureBlueprint;
            Options = options;
            _rows = unit.ProgressionSelections.Where(s => s.PathBlueprint == OriginalFeature).ToArray();
        }

        public string Name => "Career";
        internal Func<int> DisplayLevel { get; set; }
        public string OverviewLabel => $"Career · rank {DisplayLevel?.Invoke() ?? Level}";
        public int Level => _path.Rank;
        public bool IsCreation => false;
        public bool ShowInOverview => true;
        public bool IsReadOnly => false;
        public string OriginalFeature { get; }
        public IReadOnlyList<BlueprintOption> Options { get; }
        public string EditNote => "Changing career resets this character to level 1 and keeps XP.";
        public string Feature
        {
            get => _path.FeatureBlueprint;
            set {
                if (value == Feature || !Options.Any(option => option.Id == value)) {
                    return;
                }
                _path.FeatureBlueprint = value;
                foreach (var row in _rows) {
                    row.PathBlueprint = value;
                }
                _refresh();
            }
        }

        internal bool Matches(W40KDHParsedUnitStats reopened)
        {
            var facts = reopened.ProgressionSelections.Where(f => f.IsFeatureFact && f.FactId != null).ToLookup(f => f.FactId);
            return reopened.CharacterLevel == Level && facts[_path.FactId].Any(f => f.FeatureBlueprint == Feature && f.Rank == Level && f.ActiveFactRankOffset.HasValue)
                && _rows.Where(s => s.IsFeatureFact && s.FactId != null).All(s =>
                    facts[s.FactId].Any(f => f.PathBlueprint == Feature && f.PathRank == s.PathRank
                        && (s.GrantBlueprint != OriginalFeature || f.GrantBlueprint == Feature)));
        }

        internal bool HasChanges => Feature != _saved;
        internal void AcceptChanges() => _saved = Feature;

        internal string FactId => _path.FactId;
    }
}
