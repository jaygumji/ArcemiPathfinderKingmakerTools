using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHFeatureEntry : IGameUnitFeatEntry
    {
        private readonly W40KDHParsedProgressionSelection _fact;
        private readonly W40KDHAdvancementStat _advancement;
        private readonly W40KDHAdvancementStat[] _related;

        public W40KDHFeatureEntry(W40KDHParsedProgressionSelection fact, BlueprintProvider provider, W40KDHAdvancementStat advancement, W40KDHAdvancementStat[] related = null)
        {
            _fact = fact;
            _advancement = advancement;
            _related = related ?? [];
            _provider = provider;
        }

        private readonly BlueprintProvider _provider;
        public string DisplayName => W40KDHAdvancementCatalog.Find(Blueprint) is { MaximumRank: 1 } bonus
            ? bonus.DisplayName : _provider.GetNameOrBlueprint(Blueprint);
        internal string FactId => _fact.FactId;
        public string Blueprint => _fact.FeatureBlueprint;
        public string Tooltip => Blueprint;
        public string Category => string.Empty;
        public bool IsRanked => true;
        public bool CanEditRank => _advancement?.IsReadOnly == false && _advancement.Rank > 0
            && !_related.Any(other => other != _advancement && other.Rank > 0);
        public int? MaximumRank => _advancement?.Maximum / _advancement?.Step;
        public bool CanExport => false;
        public int Rank
        {
            get => _advancement?.Rank ?? _fact.Rank;
            set {
                if (!CanEditRank) throw new NotSupportedException();
                _advancement.Value = checked(value * _advancement.Step);
            }
        }
        public int SourceLevel => 0;
        public string Export() => throw new NotSupportedException();
    }

    internal sealed record W40KDHAbilityEntry(string DisplayName, string Blueprint, bool IsActive) : IGameUnitAbilityEntry
    {
        bool IGameUnitAbilityEntry.IsActive { get => IsActive; set => throw new NotSupportedException(); }
        public bool IsReadOnly => true;
    }

    internal sealed record W40KDHBuffEntry(string DisplayName, string Blueprint, bool IsActive, W40KDHBuffState State) : IGameUnitBuffEntry
    {
        bool IGameUnitBuffEntry.IsActive { get => IsActive; set => throw new NotSupportedException(); }
        public bool IsReadOnly => true;
        public TimeParts Duration => null;
        public string Details => string.Join(" · ", new[] {
            State.Rank is int rank ? $"Rank {rank}" : null,
            State.Suppressed == true ? "Suppressed" : null
        }.Where(text => text != null));

        public string DurationText
        {
            get {
                if (State.Expired == true) {
                    return "Expired";
                }
                if (State.Duration == 0) {
                    return "Permanent";
                }
                if (State.Duration is > 0 && State.Round is >= 0) {
                    int remaining = Math.Max(0, State.Duration.Value - State.Round.Value);
                    return remaining == 1 ? "1 round remaining" : $"{remaining} rounds remaining";
                }
                return null;
            }
        }
    }

    internal sealed class W40KDHProgressionModel : IGameUnitProgressionModel
    {
        private readonly W40KDHParsedUnitStats _unit;
        private readonly bool _canEditRespecCount;
        private readonly bool _canEditExtraRespec;
        private int _experience;
        private int _respecCount;
        private bool _hasExtraRespec;
        private (int Experience, int RespecCount, bool HasExtraRespec) _saved;

        public W40KDHProgressionModel(W40KDHParsedUnitStats unit, BlueprintProvider blueprints,
            bool writable, HashSet<int> sharedOffsets, W40KDHChoiceReferences references)
        {
            _unit = unit;
            _catalogue = (blueprints as W40KDHBlueprintProvider)?.Creation;
            writable &= unit.IsMainCharacter || unit.IsCompanion;
            _experience = unit.Experience?.Value ?? 0;
            _respecCount = unit.RespecCount?.Value ?? 0;
            _hasExtraRespec = unit.HasExtraRespec?.Value == true;
            IsExperienceReadOnly = !IsSupported || !CanEditField(unit.Experience);
            _canEditRespecCount = CanEditField(unit.RespecCount);
            _canEditExtraRespec = CanEditField(unit.HasExtraRespec);
            var selections = unit.ProgressionSelections.Where(selection => (!selection.IsFeatureFact || selection.PresetGrant != null) && selection.FeatureBlueprint.HasValue())
                .Select(selection => (selection.Level.HasValue || selection.PresetGrant != null) && (unit.IsMainCharacter || unit.IsCompanion)
                    ? (IGameUnitSelectionProgressionEntry)new W40KDHStartingChoice(unit, selection, blueprints, writable, references)
                    : new Selection(
                    blueprints.GetNameOrBlueprint(selection.FeatureBlueprint), selection.FeatureBlueprint, selection.Level ?? 0))
                .ToArray();

            _choices = selections.OfType<W40KDHStartingChoice>().ToArray();
            if (writable) {
                _career = W40KDHCareerChoice.Create(unit, blueprints, references, () => {
                    _reset = null;
                    _choices.FirstOrDefault()?.InvalidatePools();
                });
                if (_career != null) {
                    _career.DisplayLevel = () => CurrentLevel;
                    selections = [_career, .. selections];
                }
            }
            Selections = new GameModelCollection<IGameUnitSelectionProgressionEntry>(
                selections, GameModelCollectionWriter<IGameUnitSelectionProgressionEntry>.ReadOnly);
            foreach (var choice in _choices) {
                choice.LinkChoices(_choices);
                choice.Edited = () => _reset = null;
                choice.Removed = () => Reset is { } plan && (plan.RemovedFacts.Contains(choice.FactId) || choice.IsRemovedBy(plan));
            }
            AcceptChanges();
            var respec = new List<IGameData>();
            if (unit.RespecCount.HasValue) {
                respec.Add(GameDataModels.Integer("Respec count", this, value => value._respecCount,
                    _canEditRespecCount ? (value, count) => { if (count >= 0) value._respecCount = count; } : null, minValue: 0));
            }
            if (unit.HasExtraRespec.HasValue) {
                respec.Add(GameDataModels.Boolean("Extra free respec", this, value => value._hasExtraRespec,
                    _canEditExtraRespec ? (value, enabled) => value._hasExtraRespec = enabled : null));
            }
            RespecData = respec.Count > 0
                ? GameDataModels.Object(new[] { GameDataModels.Object("Respecs", respec, isCollapsable: true) }) : null;
            var rows = unit.ProgressionSelections.Where(selection => !selection.IsFeatureFact && selection.FeatureBlueprint.HasValue()
                && (!selection.Level.HasValue || !(unit.IsMainCharacter || unit.IsCompanion)))
                .Select(selection => GameDataModels.Integer(
                    blueprints.GetNameOrBlueprint(selection.FeatureBlueprint), selection, value => value.Rank)).ToArray();
            var content = new List<IGameData>(rows);
            if (unit.Preset is { } preset) {
                _canEditPreset = CanEditField(preset.Parent.ActiveFlag);
                string career = blueprints.GetNameOrBlueprint(preset.Layout.Career).Replace("  ", " ");
                content.Add(GameDataModels.Message($"Preset career · {career} · {preset.Layout.Ranks} ranks. "
                    + "The active flag affects the entire preset. Changing it does not rerun career setup or rebuild abilities and may affect respecs.",
                    GameDataMessageType.Warning));
                content.Add(GameDataModels.Boolean("Preset active", preset, p => p.Active,
                    _canEditPreset ? (p, value) => p.Active = value : null));
            }
            _resetData = content.Count > 0 ? GameDataModels.Object(content.ToArray()) : null;
            if (unit.IsMainCharacter || unit.IsCompanion) {
                content.AddRange(CareerDetails(unit, blueprints));
            }
            _data = content.Count > 0 ? GameDataModels.Object(content) : null;

            bool CanEditField<T>(W40KDHOwlScalar<T>? field) where T : struct =>
                writable && field is { } saved && !sharedOffsets.Contains(saved.Offset);
        }

        private IEnumerable<IGameData> CareerDetails(W40KDHParsedUnitStats unit, BlueprintProvider provider)
        {
            var facts = unit.ProgressionSelections.Where(f => f.IsFeatureFact && f.ActiveFactRankOffset.HasValue).ToArray();
            foreach (var path in facts) {
                if (!provider.TryGet(path.FeatureBlueprint, out var entry) || entry is not BlueprintMetadataEntry metadata
                    || W40KDHBlueprintProvider.GetRuntimeType(metadata) != W40KDHCreationCatalogue.CareerType) {
                    continue;
                }
                var rows = new List<IGameData>();
                var selections = unit.ProgressionSelections.Where(s => !s.IsFeatureFact && s.PathBlueprint == path.FeatureBlueprint).ToArray();
                foreach (var fact in facts.Where(f => f.SingleSource && f.PathBlueprint == path.FeatureBlueprint && f.PathRank > 0)
                    .OrderBy(f => f.PathRank)) {
                    bool selected = selections.Any(s => s.Level == fact.PathRank && s.FeatureBlueprint == fact.FeatureBlueprint);
                    string kind = selected ? "selection" : "grant";
                    rows.Add(GameDataModels.Text($"Rank {fact.PathRank} · {kind}", fact,
                        f => provider.GetNameOrBlueprint(f.FeatureBlueprint).Replace("  ", " "), size: GameDataSize.Row));
                }
                string title = _career == null ? provider.GetNameOrBlueprint(path.FeatureBlueprint).Replace("  ", " ") : "Saved career records";
                if (rows.Count > 0) {
                    yield return GameDataModels.Object($"{title} · rank {path.Rank}", rows, isCollapsable: true);
                }
            }
        }

        public bool IsSupported => _unit.Experience.HasValue && _unit.CharacterLevel.HasValue;
        public int Experience
        {
            get => _experience;
            set {
                if (!IsExperienceReadOnly && value >= MinimumExperience) _experience = value;
            }
        }

        public int? MinimumExperience => IsExperienceReadOnly ? null : Math.Max(0, _unit.Experience.Value.Value);
        private readonly W40KDHStartingChoice[] _choices;
        private readonly W40KDHCareerChoice _career;
        private readonly W40KDHCreationCatalogue _catalogue;
        private W40KDHProgressionReset _reset;
        internal W40KDHProgressionReset Reset => _catalogue == null || !HasChoiceEdits ? null
            : _reset ??= new W40KDHProgressionReset(_unit, _catalogue, _career, _choices, _requestedLevel);
        internal IEnumerable<W40KDHStartingChoice> Choices => _choices;
        private readonly bool _canEditPreset;
        private bool? _savedPreset;
        internal bool MatchesCareer(W40KDHParsedUnitStats reopened) => _career?.Matches(reopened) != false;
        internal bool HasChoiceEdits => _requestedLevel.HasValue || _career?.Feature != _career?.OriginalFeature || _unit.Preset?.Changed == true || _choices.Any(c => c.Feature != c.OriginalFeature);
        public string StartingChoiceWarning => (Reset is { } reset && (reset.ChangingCareer || reset.Level < _unit.CharacterLevel)
            ? $"Saving resets this character to level {reset.Level} and removes later career choices. XP is kept."
            : "Changing a starting choice removes dependent grants and rolls back affected levels. XP is kept.")
            + (_unit.Preset == null ? "" : " Companion presets can restore features on load. Resetting below the preset level is experimental.");
        internal bool CanEdit => _career != null || _canEditPreset || _choices.Any(c => !c.IsReadOnly) || !IsExperienceReadOnly || _canEditRespecCount || _canEditExtraRespec;
        internal bool HasChanges => _requestedLevel != _savedLevel || _career?.HasChanges == true || _unit.Preset?.Active != _savedPreset || _choices.Any(c => c.HasChanges) || (_experience, _respecCount, _hasExtraRespec) != _saved;

        internal void AcceptChanges()
        {
            foreach (var choice in _choices) {
                choice.AcceptChanges();
            }
            _career?.AcceptChanges();
            _savedLevel = _requestedLevel;
            _savedPreset = _unit.Preset?.Active;
            _saved = (_experience, _respecCount, _hasExtraRespec);
        }

        internal void WriteTo(byte[] bytes)
        {
            foreach (var choice in _choices) {
                choice.WriteTo(bytes);
            }
            if (_unit.Preset is { Changed: true } preset) {
                var flag = preset.Parent.ActiveFlag.Value;
                if (!_canEditPreset || bytes[flag.Offset] != (flag.Value ? 1 : 0)) {
                    throw new InvalidDataException("The saved companion preset flag could not be verified.");
                }
                bytes[flag.Offset] = (byte)(preset.Active ? 1 : 0);
            }
            WriteInt(bytes, _unit.Experience, _experience);
            WriteInt(bytes, _unit.RespecCount, _respecCount);
            if (_unit.HasExtraRespec is { } extra && _hasExtraRespec != extra.Value) {
                if ((bytes[extra.Offset] != 0) != extra.Value) {
                    throw new InvalidDataException("The OWL extra respec field differs from the saved value.");
                }
                bytes[extra.Offset] = _hasExtraRespec ? (byte)1 : (byte)0;
            }
        }

        private static void WriteInt(byte[] bytes, W40KDHOwlScalar<int>? stored, int value)
        {
            if (stored is not { } field || value == field.Value) return;
            var payload = bytes.AsSpan(field.Offset, sizeof(int));
            if (BinaryPrimitives.ReadInt32LittleEndian(payload) != field.Value) {
                throw new InvalidDataException("An OWL progression field differs from the saved value.");
            }
            BinaryPrimitives.WriteInt32LittleEndian(payload, value);
        }
        private int? _requestedLevel;
        private int? _savedLevel;

        public int CurrentLevel
        {
            get => Reset?.Level ?? _unit.CharacterLevel.GetValueOrDefault();
            set {
                if (IsLevelReadOnly || value < 1 || value > _unit.CharacterLevel) {
                    return;
                }
                _requestedLevel = value == _unit.CharacterLevel ? null : value;
                _reset = null;
                _choices.FirstOrDefault()?.InvalidatePools();
            }
        }

        public bool IsLevelReadOnly => _career == null || _career.Feature != _career.OriginalFeature
            || _unit.CharacterLevel is not > 1 || !_unit.LevelOffset.HasValue || _unit.FactList == null || _unit.SelectionsList == null;
        public bool IsExperienceReadOnly { get; }
        public bool IsSelectionsRepairable => false;
        public IGameModelCollection<IGameUnitSelectionProgressionEntry> Selections { get; }
        public IReadOnlyList<IGameUnitUltimateProgressionEntry> Ultimates { get; } = Array.Empty<IGameUnitUltimateProgressionEntry>();
        public IReadOnlyList<IGameUnitClassProgressionEntry> Classes { get; } = Array.Empty<IGameUnitClassProgressionEntry>();
        private readonly IGameDataObject _data;
        private readonly IGameDataObject _resetData;
        public IGameDataObject Data => Reset is { } reset && (reset.ChangingCareer || reset.Level < _unit.CharacterLevel)
            ? _resetData : _data;
        internal IGameDataObject RespecData { get; }
        public void RepairSelections() => throw new NotSupportedException();

        private sealed record Selection(string Name, string Feature, int Level) : IGameUnitSelectionProgressionEntry
        {
            string IGameUnitSelectionProgressionEntry.Feature { get => Feature; set => throw new NotSupportedException(); }
            public bool IsCreation => false;
            public bool IsReadOnly => true;
            public IReadOnlyList<BlueprintOption> Options => Array.Empty<BlueprintOption>();
        }
    }
}
