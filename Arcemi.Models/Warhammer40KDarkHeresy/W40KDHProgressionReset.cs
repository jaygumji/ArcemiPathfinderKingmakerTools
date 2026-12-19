using System;
using System.Collections.Generic;
using System.Linq;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    // Build the rollback from the opening save on each edit. Undo never has to
    // reconstruct a deleted record or guess which ranks belonged to the player.
    internal sealed class W40KDHProgressionReset
    {
        public int Level { get; private set; }
        public string Career { get; }
        public bool ChangingCareer { get; }
        public HashSet<string> RemovedFacts { get; } = new();
        private readonly HashSet<(string Path, int? Level, string Selection, string Feature, int Rank)> _removedSelections = new();
        private static (string, int?, string, string, int) Key(W40KDHParsedProgressionSelection s) =>
            (s.PathBlueprint, s.Level, s.SelectionBlueprint, s.FeatureBlueprint, s.Rank);
        public bool Removes(W40KDHParsedProgressionSelection selection) => _removedSelections.Contains(Key(selection));
        private readonly Dictionary<string, string> _newFactIds = new();
        public string StartingFactId(string blueprint) => _newFactIds[blueprint];
        public string[] StartingFeatures { get; } = [];
        public HashSet<string> ChangedParents { get; } = new();

        public W40KDHProgressionReset(W40KDHParsedUnitStats unit, W40KDHCreationCatalogue catalogue,
            W40KDHCareerChoice career, IEnumerable<W40KDHStartingChoice> choices, int? targetLevel = null)
        {
            Level = targetLevel ?? unit.CharacterLevel.GetValueOrDefault();
            Career = career?.Feature;
            ChangingCareer = career != null && career.Feature != career.OriginalFeature;
            var facts = unit.ProgressionSelections.Where(f => f.IsFeatureFact && f.FactId != null).ToArray();
            var selections = unit.ProgressionSelections.Where(s => !s.IsFeatureFact && s.Level.HasValue).ToArray();
            // Rolling a path back does not require the path blueprint itself to be
            // replaceable. Use the recorded path when there is exactly one.
            if (Career == null) {
                var paths = selections.Where(s => s.Level > 0 && s.PathBlueprint != null)
                    .Select(s => s.PathBlueprint).Distinct().ToArray();
                if (paths is [var path]) {
                    Career = path;
                }
            }
            var openingPath = career?.OriginalFeature ?? Career;
            var lost = new HashSet<string>();
            foreach (var choice in choices.Where(c => c.OriginalFeature != c.Feature && c.FactId != null)) {
                ChangedParents.Add(choice.FactId);
                if (!facts.Any(f => f.FeatureBlueprint == choice.OriginalFeature && f.ActiveFactRankOffset.HasValue)) {
                    lost.Add(choice.OriginalFeature);
                }
            }
            if (ChangingCareer) {
                Level = 1;
                lost.Add(career.OriginalFeature);
                ChangedParents.Add(career.FactId);
                StartingFeatures = catalogue.Career(Career)[0].Features;
                foreach (string blueprint in StartingFeatures) {
                    _newFactIds[blueprint] = Guid.NewGuid().ToString("N");
                }
            }
            // Follow both AddFacts ownership and path grants. A nested creation
            // choice may itself be the source of a later ability selection.
            bool changed;
            do {
                changed = false;
                foreach (var fact in facts.Where(f => !RemovedFacts.Contains(f.FactId))) {
                    bool fromParent = fact.Sources.Length > 0 && fact.Sources.All(s =>
                        s.Parent != null && (ChangedParents.Contains(s.Parent) || RemovedFacts.Contains(s.Parent))
                        || ChangingCareer && s.Path == career.OriginalFeature && s.Rank > 0);
                    bool fromLevel = fact.Sources.Length > 0 && fact.Sources.All(s =>
                        openingPath != null && s.Path == openingPath && s.Rank > Level);
                    if (fromParent || fromLevel) {
                        if (fact.Rank > fact.Sources.Length && W40KDHAdvancementCatalog.Find(fact.FeatureBlueprint) != null) {
                            continue;
                        }
                        changed |= Remove(fact);
                    }
                }
                foreach (var selection in selections) {
                    string path = ChangingCareer && selection.PathBlueprint == Career ? career.OriginalFeature : selection.PathBlueprint;
                    var fact = facts.FirstOrDefault(f => f.FeatureBlueprint == selection.FeatureBlueprint
                        && f.Sources.Any(s => s.Path == path && s.Rank == selection.Level));
                    bool dependent = lost.Contains(catalogue.Prerequisite(selection.SelectionBlueprint))
                        || fact != null && lost.Contains(fact.GrantBlueprint)
                            && !facts.Any(other => !RemovedFacts.Contains(other.FactId) && other.ActiveFactRankOffset.HasValue
                                && catalogue.Grants(other.FeatureBlueprint, selection.SelectionBlueprint, selection.FeatureBlueprint));
                    if (dependent && selection.Level > 1 && Career != null && selection.PathBlueprint == Career && selection.Level <= Level) {
                        Level = selection.Level.Value - 1;
                        changed = true;
                    }
                    if (dependent && selection.Level == 0 || Career != null && selection.PathBlueprint == Career && selection.Level > Level) {
                        changed |= _removedSelections.Add(Key(selection));
                        if (fact != null && fact.SingleSource) {
                            changed |= Remove(fact);
                        }
                    }
                }
            } while (changed);

            bool Remove(W40KDHParsedProgressionSelection fact)
            {
                lost.Add(fact.FeatureBlueprint);
                return RemovedFacts.Add(fact.FactId);
            }
        }

        public bool RemoveSource(W40KDHPathSource source) =>
            Career != null && source.Path == Career && source.Rank > (ChangingCareer ? 0 : Level)
            || source.Parent != null && (RemovedFacts.Contains(source.Parent) || ChangedParents.Contains(source.Parent));
    }
}
