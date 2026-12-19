using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHPartyDocument
    {
        internal static readonly SaveEntry<byte[]> PartyEntry = new("party.owl", SaveGameFile.ReadBytes);

        private readonly byte[] _original;
        private readonly Dictionary<W40KDHParsedUnitStats, W40KDHAppearance> _appearances = new();
        private readonly W40KDHAlignment _alignment;
        private readonly Dictionary<W40KDHParsedUnitStats, W40KDHHealthStat> _health = new();
        private readonly W40KDHOwlRemovals _removals;
        private readonly W40KDHChoiceReferences _references;
        private readonly W40KDHEquipment _equipment;
        internal bool IsWritable { get; }
        private readonly Dictionary<W40KDHParsedUnitStats, W40KDHParsedProgressionSelection[]> _repairs = new();
        private readonly IReadOnlyDictionary<W40KDHParsedUnitStats, W40KDHTalentModel> _talents;
        private readonly Dictionary<W40KDHParsedUnitStats, W40KDHUnitName> _names = new();
        private readonly IReadOnlyDictionary<W40KDHParsedUnitStats, W40KDHProgressionModel> _progressions;
        private readonly IReadOnlyDictionary<W40KDHParsedUnitStats, IReadOnlyList<W40KDHAdvancementStat>> _advancements;

        public W40KDHPartyDocument(SaveGameFile archive, HeaderModel header)
        {
            _original = archive.Read(PartyEntry);
            Data = W40KDHOwlTraversal.ReadParty(_original);
            var writable = W40KDHOwlChecksums.CanUpdate(archive, PartyEntry.Name, _original);
            _alignment = Data.Units.SingleOrDefault(u => u.IsMainCharacter)?.Alignment;
            if (writable && GameDefinition.Warhammer40K_DarkHeresy.Resources.Blueprints is W40KDHBlueprintProvider provider) {
                _alignment?.EnableEditing(provider.AlignmentThresholds);
            }
            var blueprints = GameDefinition.Warhammer40K_DarkHeresy.Resources.Blueprints;
            if (blueprints is W40KDHBlueprintProvider dh) {
                foreach (var unit in Data.Units) {
                    dh.Presets.Match(unit);
                }
            }
            IsWritable = writable;
            foreach (var unit in Data.Units) {
                if (unit.MissingHpFraction is float missing && float.IsFinite(missing)) {
                    bool unique = writable && (unit.IsMainCharacter || unit.IsCompanion) && unit.EntityId.HasValue() && unit.HealthOffset.HasValue
                        && Data.Units.Count(u => u.EntityId == unit.EntityId || u.HealthOffset == unit.HealthOffset) == 1;
                    _health.Add(unit, new W40KDHHealthStat(missing, unique ? unit.HealthOffset : null));
                }
            }
            var references = writable && Data.Scene != null ? W40KDHOwlWriter.IndexReferences(_original, Data.Scene) : null;
            if (references != null) {
                _references = new W40KDHChoiceReferences(Data, _original, references);
            }
            var resources = GameDefinition.Warhammer40K_DarkHeresy.Resources;
            foreach (var unit in Data.Units) {
                bool editable = (unit.IsMainCharacter || unit.IsCompanion) && unit.EntityId.HasValue()
                    && Data.Units.Count(u => u.EntityId == unit.EntityId) == 1;
                _appearances.Add(unit, new W40KDHAppearance(unit, resources, header, _original, Data.WritableFeatureTypes,
                    editable ? references : null));
            }
            _removals = new W40KDHOwlRemovals(Data, _original, writable, references);
            Inventory = new W40KDHInventoryModel("Party", Data.Inventory, GameDefinition.Warhammer40K_DarkHeresy.Resources, writable, Data.WritableFeatureTypes, _removals);
            var sharedOffsets = Data.Units.SelectMany(unit => unit.ProgressionSelections)
                .Where(fact => fact.ActiveFactRankOffset.HasValue)
                .GroupBy(fact => fact.ActiveFactRankOffset.Value)
                .Where(group => group.Count() != 1)
                .Select(group => group.Key).ToHashSet();
            var sharedProgressionOffsets = Data.Units
                .SelectMany(unit => new[] { unit.Experience?.Offset, unit.RespecCount?.Offset, unit.HasExtraRespec?.Offset, unit.Preset?.Parent.ActiveFlag?.Offset })
                .Where(offset => offset.HasValue).GroupBy(offset => offset.Value)
                .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();
            _progressions = Data.Units.ToDictionary(unit => unit,
                unit => new W40KDHProgressionModel(unit, blueprints, writable, sharedProgressionOffsets, _references));
            var types = Data.Scene is not null ? Data.WritableFeatureTypes : null;
            if (writable && W40KDHOwlFeatureWriter.SupportsSources(types)) {
                foreach (var unit in Data.Units.Where(unit => (unit.IsMainCharacter || unit.IsCompanion) && unit.AdvancementPathId.HasValue)) {
                    var repairs = unit.ProgressionSelections.Where(fact => fact.MissingSource is not null && fact.FactId.HasValue()).ToArray();
                    if (repairs.Length > 0) _repairs.Add(unit, repairs);
                }
            }
            _advancements = Data.Units.ToDictionary(unit => unit, unit => CreateStats(unit, writable && (unit.IsMainCharacter || unit.IsCompanion), sharedOffsets, types));
            _talents = Data.Units.ToDictionary(unit => unit, unit => new W40KDHTalentModel(unit, blueprints, _advancements[unit], _removals,
                writable && (unit.IsMainCharacter || unit.IsCompanion) && unit.FactList is not null && unit.EntityId.HasValue()
                    && types?.ContainsKey(W40KDHOwlFeatureWriter.FeatureBlueprintType) == true));
            _equipment = new W40KDHEquipment(Data, Inventory, _removals, _original, writable, unit => _talents[unit].RefreshAbilities());
        }

        public W40KDHPartyData Data { get; }
        internal W40KDHRoster Roster { get; set; }
        public W40KDHInventoryModel Inventory { get; }
        public W40KDHHealthStat GetHealth(W40KDHParsedUnitStats unit) => _health.GetValueOrDefault(unit);
        public W40KDHAppearance GetAppearance(W40KDHParsedUnitStats unit) => _appearances[unit];
        public bool CanEdit => _appearances.Values.Any(a => a.Sections.Count > 0) || _health.Values.Any(h => !h.IsReadOnly) || _alignment?.CanEdit == true || Inventory.CanEdit || AllAdvancements.Any(stat => !stat.IsReadOnly)
            || _progressions.Values.Any(progression => progression.CanEdit) || _names.Values.Any(name => name.CanRename)
            || _talents.Values.Any(talents => talents.Feats.IsAddEnabled || talents.Feats.IsRemoveEnabled);

        private IEnumerable<W40KDHAdvancementStat> AllAdvancements => _advancements.Values.SelectMany(stats => stats);

        public W40KDHUnitName MainCharacterName => _names.Values.Single(name => name.IsMainCharacter);

        public W40KDHUnitName GetName(W40KDHParsedUnitStats unit, string headerName)
        {
            if (_names.TryGetValue(unit, out var name)) return name;
            var customName = unit.IsMainCharacter ? unit.CustomName.OrIfEmpty(headerName) : unit.CustomName;
            var canRename = IsWritable && unit.NameField is not null && (unit.IsMainCharacter || unit.IsCompanion)
                && (!unit.IsMainCharacter || unit.CustomName.HasValue()) && unit.EntityId.HasValue()
                && Data.Units.Count(candidate => candidate.EntityId == unit.EntityId) == 1;
            name = new W40KDHUnitName(customName, canRename, unit.IsMainCharacter);
            _names.Add(unit, name);
            return name;
        }

        public W40KDHProgressionModel GetProgression(W40KDHParsedUnitStats unit) => _progressions[unit];

        public IReadOnlyList<W40KDHAdvancementStat> GetAdvancements(W40KDHParsedUnitStats unit) => _advancements[unit];

        public W40KDHTalentModel GetTalents(W40KDHParsedUnitStats unit) => _talents[unit];

        public void StageChanges(Dictionary<string, byte[]> changes)
        {
            if (Roster?.HasChanges != true && !_appearances.Values.Any(a => a.HasChanged) && !_health.Values.Any(h => h.HasChanged) && _alignment?.HasChanges != true && _repairs.Count == 0 && !_equipment.HasChanges && !Inventory.HasChanges && !AllAdvancements.Any(stat => stat.HasChanged)
                && !_progressions.Values.Any(progression => progression.HasChanges) && !_names.Values.Any(name => name.HasChanged)
                && !_talents.Values.Any(talents => talents.HasChanges)) return;

            var bytes = (byte[])_original.Clone();
            _alignment?.WriteTo(bytes);
            foreach (var health in _health.Values) {
                health.WriteTo(bytes);
            }
            Inventory.WriteTo(bytes);
            foreach (var progression in _progressions.Values) progression.WriteTo(bytes);
            foreach (var stat in AllAdvancements.Where(stat => stat.HasWritableOffset)) {
                stat.WriteTo(bytes);
            }

            var pending = _advancements.Select(pair => (Unit: pair.Key, Stats: pair.Value.Where(stat => stat.NeedsInsertion).ToArray()))
                .Where(pair => pair.Stats.Length > 0 || _repairs.ContainsKey(pair.Unit) || _talents[pair.Unit].HasAdditions).ToArray();
            var parsed = Data;
            if (_references?.HasEdits == true || pending.Length > 0 || Inventory.HasAdditions || _removals.HasRemovals || _equipment.HasEdits) {
                var writer = new W40KDHOwlFeatureWriter(Data.WritableFeatureTypes, _original);
                var edits = new Dictionary<OwlRecordList, OwlListEdit>();
                foreach (var (unit, stats) in pending) {
                    var edit = new OwlListEdit {
                        Additions = stats.SelectMany(stat => stat.CreateFacts(writer, unit.EntityId, unit.AdvancementPathId.Value))
                            .Concat(_talents[unit].CreateAdditions(writer)).ToArray()
                    };
                    if (_repairs.TryGetValue(unit, out var repairs)) {
                        foreach (var repair in repairs) writer.Repair(bytes, edit, repair, unit.AdvancementPathId.Value);
                    }
                    edits.Add(unit.FactList, edit);
                }
                if (Inventory.HasAdditions) {
                    edits.Add(Inventory.Records, new OwlListEdit { Additions = Inventory.CreateAdditions(writer) });
                }
                _references?.Stage(bytes, writer, edits);
                _removals.Stage(bytes, edits);
                var slots = _equipment.Stage(bytes, edits);
                bytes = W40KDHOwlFeatureWriter.Apply(bytes, Data.Scene, edits, slots);
                parsed = W40KDHOwlTraversal.ReadParty(bytes);
                _removals.Verify(Data, parsed);
                _equipment.Verify(parsed);
                Inventory.VerifyAdditions(parsed.Inventory);
                foreach (var (unit, stats) in pending) {
                    var reopened = parsed.Units.SingleOrDefault(candidate => candidate.EntityId == unit.EntityId);
                    if (reopened is null || stats.Any(stat => !stat.MatchesGrants(reopened))) {
                        throw new InvalidDataException("The new OWL advancement did not round-trip.");
                    }
                    foreach (var repair in _repairs.GetValueOrDefault(unit, Array.Empty<W40KDHParsedProgressionSelection>())) {
                        if (!reopened.ProgressionSelections.Any(fact => fact.FactId == repair.FactId
                            && fact.FeatureBlueprint == repair.FeatureBlueprint && fact.HasPreviewSource && fact.ActiveFactRankOffset.HasValue)) {
                            throw new InvalidDataException("The repaired OWL advancement source did not round-trip.");
                        }
                    }
                    _talents[unit].VerifyAdditions(reopened);
                }
            }
            var names = _names.Where(pair => pair.Value.CanRename && pair.Key.CustomName != pair.Value.CustomName)
                .Select(pair => (Unit: parsed.Units.Single(unit => unit.EntityId == pair.Key.EntityId), Name: pair.Value))
                .ToArray();
            if (names.Length > 0) {
                if (names.Any(pair => pair.Unit.NameField is null)) throw new InvalidDataException("The OWL name field is missing.");
                bytes = W40KDHOwlNameWriter.Write(bytes, parsed.Scene, names);
                var reopened = W40KDHOwlTraversal.ReadParty(bytes);
                foreach (var (unit, name) in names) {
                    if (!reopened.Units.Any(candidate => candidate.EntityId == unit.EntityId && candidate.CustomName == name.CustomName)) {
                        throw new InvalidDataException("The OWL name did not round-trip.");
                    }
                }
            }
            if (_alignment?.HasChanges == true) {
                _alignment.Verify(W40KDHOwlTraversal.ReadParty(bytes).Units.Single(u => u.IsMainCharacter).Alignment);
            }
            if (_progressions.Values.Any(p => p.HasChoiceEdits)) {
                var reopened = W40KDHOwlTraversal.ReadParty(bytes);
                var grants = new W40KDHGrantWriter(bytes, reopened);
                foreach (var (unit, progression) in _progressions.Where(pair => pair.Value.HasChoiceEdits)) {
                    var current = reopened.Units.Single(u => u.EntityId == unit.EntityId);
                    foreach (var choice in progression.Choices.Where(c => c.ShowInOverview)) {
                        choice.RelinkGrant(grants, current);
                    }
                }
                bytes = grants.Apply();
                var linked = grants.HasChanges ? grants.Verify(W40KDHOwlTraversal.ReadParty(bytes)) : reopened;
                VerifySelections(linked);
                var resets = _progressions.Where(pair => pair.Value.Reset is { } plan
                    && (plan.ChangingCareer || plan.Level < pair.Key.CharacterLevel || plan.ChangedParents.Count > 0)).ToDictionary(pair => pair.Key.EntityId, pair => pair.Value.Reset);
                if (resets.Count > 0) {
                    bytes = new W40KDHResetWriter(bytes, linked).Apply(resets);
                }
            }
            bytes = W40KDHAppearance.Apply(bytes, _appearances);
            bytes = Roster?.Apply(bytes) ?? bytes;
            if (_health.Values.Any(h => h.HasChanged)) {
                var reopened = W40KDHOwlTraversal.ReadParty(bytes);
                foreach (var (unit, health) in _health) {
                    if (reopened.Units.SingleOrDefault(u => u.EntityIndex == unit.EntityIndex && u.EntityId == unit.EntityId)?.MissingHpFraction != health.Missing) {
                        throw new InvalidDataException("Party health did not round-trip.");
                    }
                }
            }
            changes.Add(PartyEntry.Name, bytes);
        }

        private void VerifySelections(W40KDHPartyData reopened)
        {
            foreach (var unit in Data.Units.Where(u => u.IsMainCharacter || u.IsCompanion)) {
                var other = reopened.Units.SingleOrDefault(u => u.EntityId == unit.EntityId);
                static IEnumerable<(string, int?, string, string, int)> Choices(W40KDHParsedUnitStats u) =>
                    u.ProgressionSelections.Where(s => !s.IsFeatureFact)
                        .Select(s => (s.PathBlueprint, s.Level, s.SelectionBlueprint, s.FeatureBlueprint, s.Rank));
                if (other == null || !Choices(unit).SequenceEqual(Choices(other))) {
                    throw new InvalidDataException("A saved progression selection did not round-trip.");
                }
                if (!_progressions[unit].MatchesCareer(other)) {
                    throw new InvalidDataException("A career rank or feature source did not round-trip.");
                }
                var byId = other.ProgressionSelections.Where(f => f.IsFeatureFact && f.FactId != null).ToLookup(f => f.FactId);
                if (unit.Preset is { } preset && !byId[preset.Parent.FactId].Any(f => f.ActiveFlag?.Value == preset.Active)) {
                    throw new InvalidDataException("A companion preset did not round-trip.");
                }
                foreach (var fact in unit.ProgressionSelections.Where(f => f.IsFeatureFact && f.FactId != null && !_removals.Removed(f.FactId))) {
                    if (!byId[fact.FactId].Any(f => f.FeatureBlueprint == fact.FeatureBlueprint)) {
                        throw new InvalidDataException("A saved feature changed unexpectedly during selection editing.");
                    }
                }
            }
        }

        public void AcceptChanges()
        {
            Inventory.AcceptChanges();
            _alignment?.AcceptChanges();
            foreach (var appearance in _appearances.Values) {
                appearance.AcceptChanges();
            }
            foreach (var health in _health.Values) {
                health.AcceptChanges();
            }
            _equipment.AcceptChanges();
            foreach (var name in _names.Values) name.AcceptChanges();
            foreach (var talents in _talents.Values) talents.AcceptChanges();
            foreach (var progression in _progressions.Values) progression.AcceptChanges();
            foreach (var stat in AllAdvancements) stat.AcceptChanges();
        }

        private IReadOnlyList<W40KDHAdvancementStat> CreateStats(
            W40KDHParsedUnitStats unit, bool writable, HashSet<int> sharedOffsets, IReadOnlyDictionary<string, OwlWritableType> types)
        {
            var selections = unit.ProgressionSelections.Where(selection => !selection.IsFeatureFact)
                .Select(selection => selection.FeatureBlueprint).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var candidates = unit.ProgressionSelections
                .Where(fact => fact.ActiveFactRankOffset.HasValue && W40KDHAdvancementCatalog.Find(fact.FeatureBlueprint) is not null)
                .GroupBy(fact => fact.FeatureBlueprint, StringComparer.OrdinalIgnoreCase);

            var stats = new List<W40KDHAdvancementStat>();
            foreach (var group in candidates) {
                var definition = W40KDHAdvancementCatalog.Find(group.Key);
                foreach (var fact in group) {
                    int offset = fact.ActiveFactRankOffset.Value;
                    bool editable = writable && !sharedOffsets.Contains(offset)
                        && (!selections.Contains(group.Key) || fact.PathRank == -1);
                    stats.Add(new W40KDHAdvancementStat(group.Key, definition, fact.Rank, editable ? offset : null,
                        trim: _removals.CanTrim(fact.FactId) ? remove => _removals.Trim(fact.FactId, remove) : null));
                }
            }

            if (writable && W40KDHOwlFeatureWriter.SupportsSources(types) && unit.AdvancementPathId.HasValue && unit.FactList is not null && !string.IsNullOrEmpty(unit.EntityId)) {
                foreach (var (blueprint, definition) in W40KDHAdvancementCatalog.Grants) {
                    if (types.ContainsKey(definition.PointsPerRank == 5
                        ? W40KDHOwlFeatureWriter.AttributeType : W40KDHOwlFeatureWriter.SkillType)
                        && W40KDHAdvancementCatalog.AvailableInGame(blueprint, definition)) {
                        stats.Add(new W40KDHAdvancementStat(blueprint, definition, 0, null, canGrant: true));
                    }
                }
            }
            return stats.OrderBy(stat => stat.Name, StringComparer.Ordinal).ToArray();
        }
    }

    internal sealed class W40KDHAdvancementStat : IGameUnitStatsEntry
    {
        private readonly W40KDHAdvancementDefinition _definition;
        private readonly int? _offset;
        private readonly string _blueprint;
        private readonly List<string> _newFactIds;
        private readonly Action<bool> _trim;
        private readonly int _originalRank;
        private int _savedRank;
        private int _rank;

        public W40KDHAdvancementStat(string blueprint, W40KDHAdvancementDefinition definition, int originalRank, int? offset, bool canGrant = false, Action<bool> trim = null)
        {
            _definition = definition;
            _blueprint = blueprint;
            if (canGrant) {
                _newFactIds = new();
            }
            _trim = trim;
            _originalRank = _savedRank = _rank = originalRank;
            _offset = offset;
        }

        public int Rank => _rank;
        public bool Owns(W40KDHParsedProgressionSelection fact) => _offset.HasValue && _offset == fact.ActiveFactRankOffset;

        public string Blueprint => _blueprint;
        public string StatName => _definition.Name;
        public string Name => _definition.DisplayName;
        public bool CanGrant => _newFactIds != null;
        public bool CanTrim => _trim != null;
        public int OriginalRank => _originalRank;
        public string Info => $"Rank {_rank}";
        public bool HasWritableOffset => _offset.HasValue && !IsReadOnly && _rank > 0;
        public bool NeedsInsertion => CanGrant && _rank > 0;
        public bool IsReadOnly => !CanGrant &&
            (_offset is null || _definition.MaximumRank < 2 || _originalRank < 1 || _originalRank > _definition.MaximumRank);
        public int Step => _definition.PointsPerRank;
        public int? Minimum => CanGrant || CanTrim ? 0 : Step;
        public int? Maximum => CanGrant ? null : Step * _definition.MaximumRank;
        public bool HasChanged => _rank != _savedRank;

        public int Value
        {
            get => checked(_rank * Step);
            set {
                if (!TrySetValue(value)) {
                    throw new ArgumentOutOfRangeException(nameof(value));
                }
            }
        }

        public bool TrySetValue(int value)
        {
            if (IsReadOnly || value < Minimum || value > Maximum || value % Step != 0) return false;
            _rank = value / Step;
            _trim?.Invoke(_rank == 0);
            return true;
        }

        private int GrantCount => _rank == 0 ? 0 : 1 + (_rank - 1) / _definition.MaximumRank;
        private int GrantRank(int index) => Math.Min(_definition.MaximumRank, _rank - index * _definition.MaximumRank);

        public IEnumerable<byte[]> CreateFacts(W40KDHOwlFeatureWriter writer, string owner, uint pathId)
        {
            for (int i = 0; i < GrantCount; i++) {
                if (i == _newFactIds.Count) {
                    _newFactIds.Add(Guid.NewGuid().ToString("N"));
                }
                var record = writer.Create(owner, _newFactIds[i], _blueprint, _definition.ComponentName, GrantRank(i), Step, pathId);
                // Reject totals that cannot fit the OWL byte array before generating the rest.
                if (i == 0 && GrantCount > Array.MaxLength / record.Length) {
                    throw new InvalidDataException($"The {StatName} bonus would exceed the maximum OWL entry size.");
                }
                yield return record;
            }
        }

        public bool MatchesGrants(W40KDHParsedUnitStats unit)
        {
            var grants = unit.ProgressionSelections.Where(f => f.IsFeatureFact && f.FeatureBlueprint == _blueprint
                && f.HasPreviewSource && f.ActiveFactRankOffset.HasValue).ToLookup(f => f.FactId);
            for (int i = 0; i < GrantCount; i++) {
                if (!grants[_newFactIds[i]].Any(f => f.Rank == GrantRank(i))) {
                    return false;
                }
            }
            return true;
        }

        public void WriteTo(byte[] party)
        {
            var field = party.AsSpan(_offset.Value, sizeof(int));
            if (BinaryPrimitives.ReadInt32LittleEndian(field) != _originalRank) {
                throw new InvalidDataException($"The serialized rank for {Name} differs from the value originally read.");
            }
            BinaryPrimitives.WriteInt32LittleEndian(field, _rank);
        }

        public void AcceptChanges() => _savedRank = _rank;
    }
}
