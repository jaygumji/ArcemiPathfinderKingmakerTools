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

        public W40KDHFeatureEntry(W40KDHParsedProgressionSelection fact, string displayName, W40KDHAdvancementStat advancement)
        {
            _fact = fact;
            _advancement = advancement;
            DisplayName = displayName;
        }

        public string DisplayName { get; }
        internal string FactId => _fact.FactId;
        public string Blueprint => _fact.FeatureBlueprint;
        public string Tooltip => Blueprint;
        public string Category => string.Empty;
        public bool IsRanked => true;
        public bool CanEditRank => _advancement?.IsReadOnly == false;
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

    internal sealed record W40KDHBuffEntry(string DisplayName, string Blueprint, bool IsActive) : IGameUnitBuffEntry
    {
        bool IGameUnitBuffEntry.IsActive { get => IsActive; set => throw new NotSupportedException(); }
        public bool IsReadOnly => true;
        public TimeParts Duration => null;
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
            bool writable, HashSet<int> sharedOffsets)
        {
            _unit = unit;
            writable &= unit.IsMainCharacter || unit.IsCompanion;
            _experience = unit.Experience?.Value ?? 0;
            _respecCount = unit.RespecCount?.Value ?? 0;
            _hasExtraRespec = unit.HasExtraRespec?.Value == true;
            IsExperienceReadOnly = !IsSupported || !CanEditField(unit.Experience);
            _canEditRespecCount = CanEditField(unit.RespecCount);
            _canEditExtraRespec = CanEditField(unit.HasExtraRespec);
            AcceptChanges();
            var selections = unit.ProgressionSelections.Where(selection => !selection.IsFeatureFact && selection.FeatureBlueprint.HasValue())
                .Select(selection => (IGameUnitSelectionProgressionEntry)new Selection(
                    blueprints.GetNameOrBlueprint(selection.FeatureBlueprint), selection.FeatureBlueprint, selection.Level ?? 0))
                .ToArray();

            Selections = new GameModelCollection<IGameUnitSelectionProgressionEntry>(
                selections, GameModelCollectionWriter<IGameUnitSelectionProgressionEntry>.ReadOnly);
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
            var rows = unit.ProgressionSelections.Where(selection => !selection.IsFeatureFact && selection.FeatureBlueprint.HasValue())
                .Select(selection => GameDataModels.Integer(
                    blueprints.GetNameOrBlueprint(selection.FeatureBlueprint), selection, value => value.Rank)).ToArray();
            Data = rows.Length > 0 ? GameDataModels.Object(rows) : null;

            bool CanEditField<T>(W40KDHOwlScalar<T>? field) where T : struct =>
                writable && field is { } saved && !sharedOffsets.Contains(saved.Offset);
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
        internal bool CanEdit => !IsExperienceReadOnly || _canEditRespecCount || _canEditExtraRespec;
        internal bool HasChanges => (_experience, _respecCount, _hasExtraRespec) != _saved;

        internal void AcceptChanges() => _saved = (_experience, _respecCount, _hasExtraRespec);

        internal void WriteTo(byte[] bytes)
        {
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
        public int CurrentLevel { get => _unit.CharacterLevel.GetValueOrDefault(); set => throw new NotSupportedException(); }
        public bool IsLevelReadOnly => true;
        public bool IsExperienceReadOnly { get; }
        public bool IsSelectionsRepairable => false;
        public IGameModelCollection<IGameUnitSelectionProgressionEntry> Selections { get; }
        public IReadOnlyList<IGameUnitUltimateProgressionEntry> Ultimates { get; } = Array.Empty<IGameUnitUltimateProgressionEntry>();
        public IReadOnlyList<IGameUnitClassProgressionEntry> Classes { get; } = Array.Empty<IGameUnitClassProgressionEntry>();
        public IGameDataObject Data { get; }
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
