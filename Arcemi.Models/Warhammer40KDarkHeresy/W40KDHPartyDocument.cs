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
        private readonly W40KDHOwlRemovals _removals;
        private readonly W40KDHEquipment _equipment;
        private readonly bool _canEditNames;
        private readonly Dictionary<W40KDHParsedUnitStats, W40KDHParsedProgressionSelection[]> _repairs = new();
        private readonly IReadOnlyDictionary<W40KDHParsedUnitStats, W40KDHTalentModel> _talents;
        private readonly Dictionary<W40KDHParsedUnitStats, W40KDHUnitName> _names = new();
        private readonly IReadOnlyDictionary<W40KDHParsedUnitStats, W40KDHProgressionModel> _progressions;
        private readonly IReadOnlyDictionary<W40KDHParsedUnitStats, IReadOnlyList<W40KDHAdvancementStat>> _advancements;

        public W40KDHPartyDocument(SaveGameFile archive)
        {
            _original = archive.Read(PartyEntry);
            Data = W40KDHOwlTraversal.ReadParty(_original);
            var writable = W40KDHOwlChecksums.CanUpdate(archive, PartyEntry.Name, _original);
            _canEditNames = writable;
            _removals = new W40KDHOwlRemovals(Data, _original, writable);
            Inventory = new W40KDHInventoryModel("Party", Data.Inventory, GameDefinition.Warhammer40K_DarkHeresy.Resources, writable, Data.WritableFeatureTypes, _removals);
            var sharedOffsets = Data.Units.SelectMany(unit => unit.ProgressionSelections)
                .Where(fact => fact.ActiveFactRankOffset.HasValue)
                .GroupBy(fact => fact.ActiveFactRankOffset.Value)
                .Where(group => group.Count() != 1)
                .Select(group => group.Key).ToHashSet();
            var sharedProgressionOffsets = Data.Units
                .SelectMany(unit => new[] { unit.Experience?.Offset, unit.RespecCount?.Offset, unit.HasExtraRespec?.Offset })
                .Where(offset => offset.HasValue).GroupBy(offset => offset.Value)
                .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();
            var blueprints = GameDefinition.Warhammer40K_DarkHeresy.Resources.Blueprints;
            _progressions = Data.Units.ToDictionary(unit => unit,
                unit => new W40KDHProgressionModel(unit, blueprints, writable, sharedProgressionOffsets));
            var types = Data.Scene is not null ? Data.WritableFeatureTypes : null;
            if (writable && W40KDHOwlFeatureWriter.SupportsSources(types)) {
                foreach (var unit in Data.Units.Where(unit => (unit.IsMainCharacter || unit.IsCompanion) && unit.AdvancementPathId.HasValue)) {
                    var repairs = unit.ProgressionSelections.Where(fact => fact.MissingSource is not null && fact.FactId.HasValue()).ToArray();
                    if (repairs.Length > 0) _repairs.Add(unit, repairs);
                }
            }
            _advancements = Data.Units.ToDictionary(unit => unit, unit => CreateStats(unit, writable, sharedOffsets, types));
            _talents = Data.Units.ToDictionary(unit => unit, unit => new W40KDHTalentModel(unit, blueprints, _advancements[unit], _removals,
                writable && (unit.IsMainCharacter || unit.IsCompanion) && unit.FactList is not null && unit.EntityId.HasValue()
                    && types?.ContainsKey(W40KDHOwlFeatureWriter.FeatureBlueprintType) == true));
            _equipment = new W40KDHEquipment(Data, Inventory, _removals, _original, writable, unit => _talents[unit].RefreshAbilities());
        }

        public W40KDHPartyData Data { get; }
        public W40KDHInventoryModel Inventory { get; }
        public bool CanEdit => Inventory.CanEdit || AllAdvancements.Any(stat => !stat.IsReadOnly)
            || _progressions.Values.Any(progression => progression.CanEdit) || _names.Values.Any(name => name.CanRename)
            || _talents.Values.Any(talents => talents.Feats.IsAddEnabled || talents.Feats.IsRemoveEnabled);

        private IEnumerable<W40KDHAdvancementStat> AllAdvancements => _advancements.Values.SelectMany(stats => stats);

        public W40KDHUnitName MainCharacterName => _names.Values.Single(name => name.IsMainCharacter);

        public W40KDHUnitName GetName(W40KDHParsedUnitStats unit, string headerName)
        {
            if (_names.TryGetValue(unit, out var name)) return name;
            var customName = unit.IsMainCharacter ? unit.CustomName.OrIfEmpty(headerName) : unit.CustomName;
            var canRename = _canEditNames && unit.NameField is not null && (unit.IsMainCharacter || unit.IsCompanion)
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
            if (_repairs.Count == 0 && !_equipment.HasChanges && !Inventory.HasChanges && !AllAdvancements.Any(stat => stat.HasChanged)
                && !_progressions.Values.Any(progression => progression.HasChanges) && !_names.Values.Any(name => name.HasChanged)
                && !_talents.Values.Any(talents => talents.HasChanges)) return;

            var bytes = (byte[])_original.Clone();
            Inventory.WriteTo(bytes);
            foreach (var progression in _progressions.Values) progression.WriteTo(bytes);
            foreach (var stat in AllAdvancements.Where(stat => stat.HasWritableOffset)) {
                stat.WriteTo(bytes);
            }

            var pending = _advancements.Select(pair => (Unit: pair.Key, Stats: pair.Value.Where(stat => stat.NeedsInsertion).ToArray()))
                .Where(pair => pair.Stats.Length > 0 || _repairs.ContainsKey(pair.Unit) || _talents[pair.Unit].HasAdditions).ToArray();
            var parsed = Data;
            if (pending.Length > 0 || Inventory.HasAdditions || _removals.HasRemovals || _equipment.HasEdits) {
                var writer = new W40KDHOwlFeatureWriter(Data.WritableFeatureTypes, _original);
                var edits = new Dictionary<OwlRecordList, OwlListEdit>();
                foreach (var (unit, stats) in pending) {
                    var edit = new OwlListEdit {
                        Additions = stats.Select(stat => stat.CreateFact(writer, unit.EntityId, unit.AdvancementPathId.Value))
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
                _removals.Stage(bytes, edits);
                var slots = _equipment.Stage(bytes, edits);
                bytes = W40KDHOwlFeatureWriter.Apply(bytes, Data.Scene, edits, slots);
                parsed = W40KDHOwlTraversal.ReadParty(bytes);
                _removals.Verify(Data, parsed);
                _equipment.Verify(parsed);
                Inventory.VerifyAdditions(parsed.Inventory);
                foreach (var (unit, stats) in pending) {
                    var reopened = parsed.Units.SingleOrDefault(candidate => candidate.EntityId == unit.EntityId);
                    if (reopened is null || stats.Any(stat => !reopened.ProgressionSelections.Any(stat.MatchesGrant))) {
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
            changes.Add(PartyEntry.Name, bytes);
        }

        public void AcceptChanges()
        {
            Inventory.AcceptChanges();
            _equipment.AcceptChanges();
            foreach (var name in _names.Values) name.AcceptChanges();
            foreach (var talents in _talents.Values) talents.AcceptChanges();
            foreach (var progression in _progressions.Values) progression.AcceptChanges();
            foreach (var stat in AllAdvancements) stat.AcceptChanges();
        }

        private static IReadOnlyList<W40KDHAdvancementStat> CreateStats(
            W40KDHParsedUnitStats unit, bool writable, HashSet<int> sharedOffsets, IReadOnlyDictionary<string, OwlWritableType> types)
        {
            var selections = unit.ProgressionSelections.Where(selection => !selection.IsFeatureFact)
                .Select(selection => selection.FeatureBlueprint).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var candidates = unit.ProgressionSelections
                .Where(fact => fact.ActiveFactRankOffset.HasValue && W40KDHAdvancementCatalog.Find(fact.FeatureBlueprint) is not null)
                .GroupBy(fact => fact.FeatureBlueprint, StringComparer.OrdinalIgnoreCase);

            var stats = candidates.SelectMany(group => group.Select(fact => {
                var offset = fact.ActiveFactRankOffset.Value;
                var editable = writable && group.Count() == 1 && !sharedOffsets.Contains(offset) && !selections.Contains(group.Key);
                return new W40KDHAdvancementStat(group.Key, W40KDHAdvancementCatalog.Find(group.Key), fact.Rank, editable ? offset : null);
            })).ToList();

            var occupied = unit.ProgressionSelections.Select(fact => W40KDHAdvancementCatalog.Find(fact.FeatureBlueprint)?.Name)
                .ToHashSet(StringComparer.Ordinal);
            if (writable && W40KDHOwlFeatureWriter.SupportsSources(types) && unit.AdvancementPathId.HasValue && unit.FactList is not null && !string.IsNullOrEmpty(unit.EntityId)) {
                foreach (var (blueprint, definition) in W40KDHAdvancementCatalog.Grants) {
                    if (!occupied.Contains(definition.Name) && types.ContainsKey(definition.PointsPerRank == 5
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
        private readonly string _newFactId;
        private readonly int _originalRank;
        private int _savedRank;
        private int _rank;

        public W40KDHAdvancementStat(string blueprint, W40KDHAdvancementDefinition definition, int originalRank, int? offset, bool canGrant = false)
        {
            _definition = definition;
            _blueprint = blueprint;
            if (canGrant) _newFactId = Guid.NewGuid().ToString("N");
            _originalRank = _savedRank = _rank = originalRank;
            _offset = offset;
        }

        public int Rank => _rank;
        public bool Owns(W40KDHParsedProgressionSelection fact) => _offset.HasValue && _offset == fact.ActiveFactRankOffset;

        public string Name => _definition.Name;
        public string Info => $"Rank {_rank}";
        public bool HasWritableOffset => _offset.HasValue && !IsReadOnly;
        public bool NeedsInsertion => _newFactId is not null && _rank > 0;
        public bool IsReadOnly => _newFactId is null &&
            (_offset is null || _definition.MaximumRank < 2 || _originalRank < 1 || _originalRank > _definition.MaximumRank);
        public int Step => _definition.PointsPerRank;
        public int? Minimum => _newFactId is null ? Step : 0;
        public int? Maximum => Step * _definition.MaximumRank;
        public bool HasChanged => _rank != _savedRank;

        public int Value
        {
            get => checked(_rank * Step);
            set {
                if (!TrySetValue(value)) {
                    throw new ArgumentOutOfRangeException(nameof(value), $"Enter a multiple of {Step} from {Minimum} through {Maximum}.");
                }
            }
        }

        public bool TrySetValue(int value)
        {
            if (IsReadOnly || value < Minimum || value > Maximum || value % Step != 0) return false;
            _rank = value / Step;
            return true;
        }

        public byte[] CreateFact(W40KDHOwlFeatureWriter writer, string owner, uint pathId) =>
            writer.Create(owner, _newFactId, _blueprint, _definition.ComponentName, _rank, Step, pathId);

        public bool MatchesGrant(W40KDHParsedProgressionSelection fact) =>
            fact.IsFeatureFact && fact.FactId == _newFactId && fact.HasPreviewSource && fact.ActiveFactRankOffset.HasValue && fact.Rank == _rank
            && string.Equals(fact.FeatureBlueprint, _blueprint, StringComparison.OrdinalIgnoreCase);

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
