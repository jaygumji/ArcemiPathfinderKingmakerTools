using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHStartingChoice : IGameUnitSelectionProgressionEntry
    {
        private readonly W40KDHParsedProgressionSelection _selection;
        private readonly W40KDHParsedProgressionSelection _fact;
        private readonly string _original;
        private readonly bool _refreshable;
        private IReadOnlyList<BlueprintOption> _currentPool;
        private readonly BlueprintProvider _provider;
        private readonly bool _shared;
        private readonly W40KDHCreationCatalogue _catalogue;
        private readonly W40KDHParsedUnitStats _unit;
        private readonly IReadOnlyList<BlueprintOption> _candidates;
        private W40KDHStartingChoice[] _peers = [];
        private string _saved;
        private readonly Func<string> _dependencyNote;

        internal W40KDHStartingChoice(W40KDHParsedUnitStats unit, W40KDHParsedProgressionSelection selection,
            BlueprintProvider provider, bool writable, W40KDHChoiceReferences references)
        {
            _selection = selection;
            _unit = unit;
            _provider = provider;
            _original = _saved = selection.FeatureBlueprint;
            var current = new BlueprintOption(_original, FeatureName(provider, _original));
            _candidates = [current];
            Name = selection.SelectionBlueprint != null && provider.TryGet(selection.SelectionBlueprint, out var metadata)
                ? Label(metadata.Name.Original) : current.Name;
            if (selection.PresetGrant != null) {
                Name = $"Preset · {selection.PresetGrant.Name}";
            }
            if (provider is W40KDHBlueprintProvider dh && dh.Creation.Prerequisite(selection.SelectionBlueprint) is string parent) {
                _dependencyNote = () => HasActiveFeature(parent)
                    ? null : $"This choice requires {FeatureName(provider, parent)}. The character no longer has that feature.";
            }
            if (!writable || !(unit.IsMainCharacter || unit.IsCompanion) || selection.Rank != 1
                || selection.PresetGrant == null && (selection.Level is null or < 0 || selection.SelectionBlueprint == null)
                || provider is not W40KDHBlueprintProvider blueprints) {
                _note = "This save or selection is read-only.";
                return;
            }

            var facts = unit.ProgressionSelections.Where(s => s.IsFeatureFact).ToArray();
            var matches = facts.Where(s => s.FeatureBlueprint == _original).ToArray();
            _shared = matches.Length == 1 && references?.IsShared(matches[0]) == true;
            if (matches is not [{ Rank: 1, SingleSource: true, ActiveFactRankOffset: not null } fact]
                || references?.CanEdit(fact) != true) {
                _note = "The feature is shared or the editor could not isolate its saved references.";
                return;
            }
            _fact = fact;
            _catalogue = blueprints.Creation;
            var options = AvailableFeatures();
            if (!options.Contains(_original)) {
                _note = "The installed game data could not verify this choice group.";
                return;
            }
            _candidates = Candidates(options);
            _refreshable = selection.PresetGrant == null;
            _currentPool = _candidates;
        }

        private string[] AvailableFeatures() => _selection.PresetGrant?.Options
            ?? _catalogue.Options(_selection.SelectionBlueprint, _selection.PathBlueprint, _unit.ProgressionSelections
                .Where(f => f != _fact && f.IsFeatureFact && f.ActiveFactRankOffset.HasValue).Select(f => f.FeatureBlueprint)).ToArray();

        private IReadOnlyList<BlueprintOption> Candidates(IEnumerable<string> options)
        {
            var candidates = options.Where(id => id == _original || _provider.TryGet(id, out var entry)
                    && entry is BlueprintMetadataEntry metadata
                    && W40KDHBlueprintProvider.GetRuntimeType(metadata) == W40KDHOwlFeatureWriter.FeatureBlueprintType)
                .Select(id => new BlueprintOption(id, FeatureName(_provider, id)));
            return _selection.PresetGrant == null ? candidates.ToArray() : candidates.OrderBy(option => option.Name).ToArray();
        }

        // Keep the current value and undo available even if a changed parent no longer offers them.
        private IReadOnlyList<BlueprintOption> Pool => !_refreshable ? _candidates
            : _currentPool ??= Candidates(AvailableFeatures().Append(Feature).Append(_original).Distinct());

        private static string FeatureName(BlueprintProvider provider, string id)
        {
            string label = provider.GetNameOrBlueprint(id);
            foreach (string suffix in new[] { " Companion  Occupation  Feature", "  Homeworld  Keystone  Feature", "  Occupation  Feature", "  Base  Feature" }) {
                if (label.EndsWith(suffix, StringComparison.Ordinal)) {
                    return label[..^suffix.Length];
                }
            }
            return label.Replace("  ", " ");
        }

        private static string Label(string name) => name switch {
            "ActiveAbility_Selection" => "Active ability",
            "Specialization_Selection" => "Specialization",
            "SoldierSecondKeystoneSelection" => "Soldier keystone",
            "Player_CharGen_OccupationSelection" => "Occupation",
            "Player_CharGen_HomeworldSelection" => "Homeworld",
            "Player_CharGen_DeathWorldType_Selection" => "Death World type",
            "Player_CharGen_Discipline_Selection01" => "Occupation discipline",
            "Player_CharGen_Discipline_Selection02" => "Career discipline",
            "Player_CharGen_AstraMilitarumSquad_Selection" => "Astra Militarum squad",
            "Player_CharGen_NobleHouse_Selection" => "Noble house",
            "Player_CharGen_CriminalRole_Selection" => "Criminal role",
            _ => name.Replace('_', ' ')
        };

        public string Name { get; private set; }
        public string Feature
        {
            get => _selection.FeatureBlueprint;
            set {
                if (IsReadOnly || !Options.Any(option => option.Id == value)) {
                    return;
                }
                var peer = Peer(value);
                if (peer != null) {
                    peer._selection.FeatureBlueprint = peer._fact.FeatureBlueprint = Feature;
                }
                _selection.FeatureBlueprint = _fact.FeatureBlueprint = value;
                InvalidatePools();
            }
        }
        internal void InvalidatePools()
        {
            foreach (var peer in _peers) {
                peer._currentPool = null;
            }
            _currentPool = null;
            Edited?.Invoke();
        }

        public int Level => _selection.Level ?? 0;
        public bool IsCreation => Level == 0 && _selection.PresetGrant == null;
        public string OverviewLabel => Level == 0 ? Name : $"Level {Level} · {Name}";
        public bool ShowInOverview => Removed?.Invoke() != true;
        public bool IsReadOnly => Options.Count < 2;
        public void LinkChoices(W40KDHStartingChoice[] choices)
        {
            _peers = choices;
            var slots = choices.Where(c => c.Level == Level && c._selection.PresetGrant?.Name == _selection.PresetGrant?.Name
                && c._selection.SelectionBlueprint == _selection.SelectionBlueprint).ToArray();
            if (slots.Length > 1) {
                Name += $" {Array.IndexOf(slots, this) + 1}";
            }
        }

        private W40KDHStartingChoice Peer(string id) => _peers.FirstOrDefault(other => other != this && other.Feature == id);

        public IReadOnlyList<BlueprintOption> Options
        {
            get {
                var pool = Pool;
                if (pool.Count <= 1) {
                    return pool;
                }
                var options = new List<BlueprintOption>();
                foreach (var option in pool) {
                    var peer = Peer(option.Id);
                    if (peer != null && peer.Pool.Count > 1 && peer.Pool.Any(o => o.Id == Feature)) {
                        string target = peer.Level == 0 ? peer.Name : $"level {peer.Level} {peer.Name}";
                        options.Add(new(option.Id, $"{option.Name} (swap with {target})"));
                    }
                    else if (option.Id == Feature || peer == null && !_unit.ProgressionSelections.Any(s =>
                        s.FeatureBlueprint == option.Id && (!s.IsFeatureFact || s.ActiveFactRankOffset.HasValue))) {
                        options.Add(option);
                    }
                }
                return options;
            }
        }
        internal string FactId => _fact?.FactId;
        internal bool IsRemovedBy(W40KDHProgressionReset plan) => !_selection.IsFeatureFact && plan.Removes(_selection);
        internal Action Edited { get; set; }
        internal Func<bool> Removed { get; set; }
        private bool HasActiveFeature(string id) => _unit.ProgressionSelections.Any(s =>
            s.IsFeatureFact && s.ActiveFactRankOffset.HasValue && s.FeatureBlueprint == id);

        private readonly string _note;
        public string EditNote => _dependencyNote?.Invoke() ?? _note ?? GrantWarning()
            ?? (IsReadOnly ? "No other verified options are available." : null);

        private W40KDHParsedProgressionSelection Grant() => _unit.ProgressionSelections.FirstOrDefault(s =>
            s.IsFeatureFact && s.ActiveFactRankOffset.HasValue && _catalogue.Grants(s.FeatureBlueprint, _selection.SelectionBlueprint, Feature));

        private string GrantWarning()
        {
            if (_selection.PresetGrant != null || _fact?.GrantField == null || _fact.GrantBlueprint == null
                || !_catalogue.Grants(_fact.GrantBlueprint, _selection.SelectionBlueprint, _original)) {
                return null;
            }
            var grant = Grant();
            if (grant?.Record?.Blueprint == null) {
                return "No active feature supplies this choice. The editor cannot redirect the saved source link.";
            }
            return null;
        }

        // Resolve offsets after shared definitions, equipment or names have resized the party.
        public void RelinkGrant(W40KDHGrantWriter writer, W40KDHParsedUnitStats reopened)
        {
            if (_selection.PresetGrant != null || _fact?.GrantField == null
                || !_catalogue.Grants(_fact.GrantBlueprint, _selection.SelectionBlueprint, _original)
                || GrantWarning() != null) {
                return;
            }
            var grant = Grant();
            var fact = reopened.ProgressionSelections.Single(s => s.FactId == _fact.FactId);
            if (fact.GrantBlueprint == grant.FeatureBlueprint || (Feature == _original && fact.GrantBlueprint == _fact.GrantBlueprint)) {
                return;
            }
            writer.Redirect(reopened, fact, reopened.ProgressionSelections.Single(s => s.FactId == grant.FactId));
        }

        public string OriginalFeature => _original;
        public bool HasChanges => Feature != _saved;
        public void AcceptChanges() => _saved = Feature;

        public void WriteTo(byte[] party)
        {
            if (Feature == _original || _shared) {
                return;
            }
            var target = party.AsSpan(_fact.Record.Blueprint.End - 32, 32);
            if (!target.SequenceEqual(Encoding.ASCII.GetBytes(_original)) || !Guid.TryParseExact(Feature, "N", out _)) {
                throw new InvalidDataException("The saved starting feature differs from the original.");
            }
            Encoding.ASCII.GetBytes(Feature, target);
        }
    }
}
