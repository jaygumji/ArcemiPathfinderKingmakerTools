using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed record W40KDHPlayerData(int? ExperienceRate, int? Chapter, int? MoneyOffset, long? Money,
        string Difficulty, bool? RespecAllowed, bool? OnlyOneSave, int? SkillCheckModifier, W40KDHInventoryData Stash,
        IReadOnlyList<W40KDHQuest> Quests, W40KDHInvestigations Investigations, W40KDHReputation Reputation);

    internal sealed record W40KDHQuest(string Blueprint, string State, IReadOnlyList<W40KDHQuestObjective> Objectives);
    internal sealed record W40KDHQuestObjective(string Blueprint, string State);
    internal readonly record struct W40KDHOwlScalar<T>(T Value, int Offset) where T : struct;
    internal sealed record W40KDHInvestigations(IReadOnlyList<W40KDHInvestigationEntry> Cases,
        IReadOnlyList<W40KDHInvestigationEntry> Clues, IReadOnlyList<W40KDHInvestigationEntry> Conclusions);
    internal sealed record W40KDHInvestigationEntry(string Blueprint, string Status, string Question, int? Correct, bool? Hidden);

    internal sealed record W40KDHItem(string Id, string Blueprint, string Type, int? Count, int? CountOffset, int? Charges, int? ChargesOffset, W40KDHItemTemplate Template = null, OwlRecord Record = null, OwlGearFields Gear = null);
    internal sealed record W40KDHInventoryData(IReadOnlyList<W40KDHItem> Items, bool ForceStackable, OwlRecordList Records);
    internal sealed record W40KDHPartyData(IReadOnlyList<W40KDHParsedUnitStats> Units, W40KDHInventoryData Inventory,
        OwlFieldRange Scene, IReadOnlyDictionary<string, OwlWritableType> WritableFeatureTypes, int TypeCount);

    internal sealed class W40KDHParsedUnitStats
    {
        public W40KDHParsedUnitStats()
        {
            Characteristics = new Dictionary<string, W40KDHParsedCharacteristic>(StringComparer.Ordinal);
            ProgressionSelections = new List<W40KDHParsedProgressionSelection>();
        }

        public int EntityIndex { get; set; }
        public uint? AdvancementPathId { get; set; }
        public Dictionary<int, uint> FactReferences { get; } = new();
        public OwlRecordList FactList { get; set; }
        public string EntityId { get; set; }
        public bool IsMainCharacter { get; set; }
        public string CompanionState { get; set; }
        public string FormerCompanionState { get; set; }
        public bool IsInParty => CompanionState == "InParty";
        public bool IsCompanion => CompanionState is "InParty" or "InPartyDetached" or "Remote";
        public string PortraitBlueprint { get; set; }
        public string UnitBlueprint { get; set; }
        public string CustomName { get; set; }
        public OwlNameField NameField { get; set; }
        public int? CharacterLevel { get; set; }
        public W40KDHOwlScalar<int>? Experience { get; set; }
        public W40KDHOwlScalar<int>? RespecCount { get; set; }
        public W40KDHOwlScalar<bool>? HasExtraRespec { get; set; }
        public float? MissingHpFraction { get; set; }
        public W40KDHGameUnitBodyModel Body { get; set; } = W40KDHGameUnitBodyModel.Empty;
        public Dictionary<string, W40KDHParsedCharacteristic> Characteristics { get; }
        public List<W40KDHParsedProgressionSelection> ProgressionSelections { get; }
        public List<W40KDHFactStatus> FactStatuses { get; } = new();
    }

    internal sealed record W40KDHFactStatus(string Category, string Blueprint, bool IsActive, OwlRecord Record, string GrantedBy, string Id, string SourceItem);

    internal sealed record W40KDHParsedCharacteristic(string Name, int Value);

    internal sealed class W40KDHParsedProgressionSelection
    {
        public string FeatureBlueprint { get; set; }

        public int Rank { get; set; }
        public int? Level { get; set; }
        public bool IsFeatureFact { get; set; }
        public string FactId { get; set; }
        public OwlRecord Record { get; set; }
        public bool IsStandalone { get; set; }
        public bool HasPreviewSource { get; set; }
        public OwlFieldRange MissingSource { get; set; }
        public int? ActiveFactRankOffset { get; set; }
    }

    internal static class W40KDHOwlTraversal
    {
        private const byte ObjectKindNull = 0;
        private const byte ObjectKindRef = 1;
        private const byte ObjectKindObject = 2;
        private const ushort NullableBit = 0x8000;

        private const string PartyInventoryType = "Kingmaker.Code.Gameplay.Entities.PartySharedInventory";
        private const string ItemsCollectionType = "Kingmaker.Items.ItemsCollection";
        private const string ItemTypePrefix = "Kingmaker.Items.ItemEntity";
        private const string QuestBookType = "Kingmaker.AreaLogic.QuestSystem.QuestBook";
        private const string QuestType = "Kingmaker.AreaLogic.QuestSystem.Quest";
        private const string QuestObjectiveType = "Kingmaker.AreaLogic.QuestSystem.QuestObjective";
        private const string ReputationType = "Kingmaker.Gameplay.Entities.ReputationState";
        private const string DetectiveNamespace = "Kingmaker.Framework.DetectiveSystem.";
        private const string DetectiveSystemType = "Kingmaker.Framework.DetectiveSystem.DetectiveSystem";
        private const string PlayerType = "Kingmaker.Player";
        private const string DifficultyControllerType = "Kingmaker.Settings.Difficulty.MinDifficultyController";
        private const string DifficultyPresetType = "Kingmaker.Settings.Difficulty.DifficultyPreset";
        private const string UnitUiSettingsType = "Kingmaker.UI.Models.UnitSettings.PartUnitUISettings";
        private const string SceneEntitiesStateType = "Kingmaker.EntitySystem.SceneEntitiesState";
        private const string UnitEntityType = "Kingmaker.EntitySystem.Entities.UnitEntity";
        private const string EntityPartsManagerType = "Kingmaker.EntitySystem.Entities.Base.EntityPartsManager";
        private const string EntityFactsManagerType = "Kingmaker.EntitySystem.EntityFactsManager";
        private const string BlueprintedFactType = "Kingmaker.UnitLogic.Mechanics.Facts.MechanicEntityFactBlueprinted";
        private const string UnitFactType = "Kingmaker.UnitLogic.UnitFact";
        private const string AbilityFactType = "Kingmaker.UnitLogic.Abilities.Ability";
        private const string BuffFactType = "Kingmaker.UnitLogic.Buffs.Buff";
        private const string FeatureFactType = "Kingmaker.UnitLogic.Feature";
        private const string PartUnitMainCharacterType = "Kingmaker.UnitLogic.Parts.UnitPartMainCharacter";
        private const string PartUnitCompanionType = "Kingmaker.UnitLogic.Parts.UnitPartCompanion";
        private const string RespecInfoType = "Kingmaker.UnitLogic.RespecInfo";
        private const string PartUnitProgressionType = "Kingmaker.UnitLogic.PartUnitProgression";
        private const string FeatureSelectionDataType = "Kingmaker.UnitLogic.FeatureSelectionData";
        private const string PartUnitDescriptionType = "Kingmaker.UnitLogic.Parts.PartUnitDescription";
        private const string PartUnitBodyType = "Kingmaker.Items.PartUnitBody";
        private const string HandsEquipmentSetType = "Kingmaker.Items.HandsEquipmentSet";
        private const string ItemSlotTypePrefix = "Kingmaker.Items.Slots.";
        private const string ItemReferenceType = "Kingmaker.EntitySystem.Entities.Base.EntityRef`1[[Kingmaker.Items.ItemEntity";
        private const string PartHealthType = "Kingmaker.UnitLogic.Parts.PartHealth";
        private const string PartStatsContainerType = "Kingmaker.UnitLogic.Parts.PartStatsContainer";
        private const string PartStatsAttributesType = "Kingmaker.UnitLogic.Parts.PartStatsAttributes";
        private const string PartStatsSkillsType = "Kingmaker.UnitLogic.Parts.PartStatsSkills";
        private const string StatsContainerType = "StatsContainer";
        private const string ModifiableValueType = "ModifiableValue";
        private const string ModifiableValueAttributeStatType = "ModifiableValueAttributeStat";
        private static readonly Dictionary<string, HashSet<string>> RelevantFieldsByType = new(StringComparer.Ordinal) {
            { PlayerType, new HashSet<string>(StringComparer.Ordinal) { "ExperienceRatePercent", "Chapter", "Money", "MinDifficultyController", "SharedStash" } },
            { QuestBookType, new HashSet<string>(StringComparer.Ordinal) { "Facts" } },
            { QuestType, new HashSet<string>(StringComparer.Ordinal) { "m_Blueprint", "m_State", "PersistentObjectives" } },
            { QuestObjectiveType, new HashSet<string>(StringComparer.Ordinal) { "m_Blueprint", "m_State" } },
            { ReputationType, new(StringComparer.Ordinal) { "_reputation" } },
            { W40KDHReputation.DescriptionType, new(StringComparer.Ordinal) { "Respect", "Fear" } },
            { DetectiveNamespace + "CaseState", new(StringComparer.Ordinal) { "Status", "Question", "CorrectConclusionsCount" } },
            { DetectiveNamespace + "ClueState", new(StringComparer.Ordinal) { "Found", "Observed", "Hidden" } },
            { DetectiveNamespace + "ConclusionState", new(StringComparer.Ordinal) { "Made", "Hidden" } },
            { DetectiveSystemType, new HashSet<string>(StringComparer.Ordinal) { "m_Cases", "m_Clues", "m_Conclusions" } },
            { PartyInventoryType, new HashSet<string>(StringComparer.Ordinal) { "m_Collection" } },
            { ItemsCollectionType, new HashSet<string>(StringComparer.Ordinal) { "m_Items", "ForceStackable" } },
            { DifficultyControllerType, new HashSet<string>(StringComparer.Ordinal) { "MinDifficulty" } },
            { DifficultyPresetType, new HashSet<string>(StringComparer.Ordinal) { "GameDifficulty", "RespecAllowed", "OnlyOneSave", "SkillCheckModifier" } },
            { UnitUiSettingsType, new HashSet<string>(StringComparer.Ordinal) { "m_Portrait" } },
            { SceneEntitiesStateType, new HashSet<string>(StringComparer.Ordinal) { "m_EntityData" } },
            { UnitEntityType, new HashSet<string>(StringComparer.Ordinal) { "Facts", "Parts", "m_Blueprint", "CustomName", "m_UniqueId", "UniqueId" } },
            { EntityPartsManagerType, new HashSet<string>(StringComparer.Ordinal) { "Container" } },
            { EntityFactsManagerType, new HashSet<string>(StringComparer.Ordinal) { "m_Facts" } },
            { PartUnitCompanionType, new HashSet<string>(StringComparer.Ordinal) { "State", "ExState" } },
            { PartUnitProgressionType, new HashSet<string>(StringComparer.Ordinal) { "CharacterLevel", "Experience", "m_Selections", "RespecInfo" } },
            { RespecInfoType, new HashSet<string>(StringComparer.Ordinal) { "m_RespecCount", "m_HasExtraRespec" } },
            { PartUnitDescriptionType, new HashSet<string>(StringComparer.Ordinal) { "CustomName", "CustomNameKey", "m_CustomName" } },
            { PartUnitBodyType, new HashSet<string>(W40KDHGameUnitBodyModel.BodySlotFields, StringComparer.Ordinal)
                { "m_HandsEquipmentSets", "m_CurrentHandsEquipmentSetIndex", "QuickSlots" } },
            { HandsEquipmentSetType, new HashSet<string>(StringComparer.Ordinal) { "PrimaryHand", "SecondaryHand" } },
            { ItemReferenceType, new HashSet<string>(StringComparer.Ordinal) { "Id" } },
            { PartHealthType, new HashSet<string>(StringComparer.Ordinal) { "m_MissingHpFraction" } },
            { PartStatsContainerType, new HashSet<string>(StringComparer.Ordinal) { "Container", "m_Container", "m_List" } },
            { PartStatsAttributesType, new HashSet<string>(StringComparer.Ordinal) { "Container", "m_Container", "m_List" } },
            { PartStatsSkillsType, new HashSet<string>(StringComparer.Ordinal) { "Container", "m_Container", "m_List" } },
            { StatsContainerType, new HashSet<string>(StringComparer.Ordinal) { "m_Container", "Container", "AllStats" } },
            { ModifiableValueType, new HashSet<string>(StringComparer.Ordinal) { "m_Type", "Type", "m_BaseValue", "BaseValue", "m_ActualBaseValue", "ActualBaseValue", "m_ModifiedValue", "ModifiedValue", "m_PermanentValue", "PermanentValue", "m_Value", "Value" } },
            { ModifiableValueAttributeStatType, new HashSet<string>(StringComparer.Ordinal) { "m_Type", "Type", "m_BaseValue", "BaseValue", "m_ActualBaseValue", "ActualBaseValue", "m_ModifiedValue", "ModifiedValue", "m_PermanentValue", "PermanentValue", "m_Value", "Value" } },
            { FeatureSelectionDataType, new HashSet<string>(StringComparer.Ordinal) { "Feature", "Rank", "Level" } },
            { BlueprintedFactType, new HashSet<string>(StringComparer.Ordinal) { "m_Blueprint" } },
            { UnitFactType, new HashSet<string>(StringComparer.Ordinal) { "m_Blueprint" } },
            { AbilityFactType, new HashSet<string>(StringComparer.Ordinal) { "m_Blueprint", "IsActive", "UniqueId", "m_Sources" } },
            { "Kingmaker.EntitySystem.EntityFactRef", new HashSet<string>(StringComparer.Ordinal) { "EntityId", "FactId" } },
            { BuffFactType, new HashSet<string>(StringComparer.Ordinal) { "m_Blueprint", "IsActive" } },
            { FeatureFactType, new HashSet<string>(StringComparer.Ordinal) { "UniqueId", "m_Blueprint", "Rank", "IsActive", "m_Sources", "IgnorePrerequisites" } },
            { W40KDHOwlFeatureWriter.SourceType, new HashSet<string>(StringComparer.Ordinal) { "m_Blueprint", "m_PathRank", "m_FeatureRank", "m_FactRef", "m_ComponentId", "m_EntityRef" } },
            { "Kingmaker.EntitySystem.Entities.Base.EntityRef", new HashSet<string>(StringComparer.Ordinal) { "Id" } },
        };
        private static readonly (string Token, string Name)[] CharacteristicNameTokens = new[] {
            ("WeaponSkill", "Weapon Skill"),
            ("WarhammerWeaponSkill", "Weapon Skill"),
            ("BallisticSkill", "Ballistic Skill"),
            ("WarhammerBallisticSkill", "Ballistic Skill"),
            ("Strength", "Strength"),
            ("WarhammerStrength", "Strength"),
            ("Toughness", "Toughness"),
            ("WarhammerToughness", "Toughness"),
            ("Agility", "Agility"),
            ("WarhammerAgility", "Agility"),
            ("Intelligence", "Intelligence"),
            ("WarhammerIntelligence", "Intelligence"),
            ("Perception", "Perception"),
            ("WarhammerPerception", "Perception"),
            ("Willpower", "Willpower"),
            ("WarhammerWillpower", "Willpower"),
            ("Fellowship", "Fellowship"),
            ("WarhammerFellowship", "Fellowship"),
        };
        private static readonly Dictionary<int, string> CharacteristicNameByStatType = new() {
            [1] = "Ballistic Skill",
            [2] = "Weapon Skill",
            [3] = "Strength",
            [4] = "Toughness",
            [5] = "Agility",
            [6] = "Intelligence",
            [7] = "Willpower",
            [8] = "Perception",
            [9] = "Fellowship",
        };

        private const int MaxCachedTypeLibraryBytes = 256 * 1024;
        private static readonly (byte[] Payload, TypeDef[] Types)[] RecentTypeLibraries = new (byte[], TypeDef[])[4];
        private static int _nextTypeLibrary;
        private static readonly SearchValues<byte> HexDigits = SearchValues.Create("0123456789abcdefABCDEF"u8);

        private sealed class TypeDef
        {
            public TypeDef(ushort id, string name, byte flags, List<FieldDef> fields)
            {
                Id = id;
                Name = name;
                IsExternal = (flags & 1) != 0;
                Fields = fields.ToArray();
                PropertyCapacity = 1;
                for (var i = 0; i < Fields.Length; i++) {
                    var field = Fields[i];
                    var read = ShouldReadField(name, field.Name);
                    var rangeKey = (name, field.Name) is (SceneEntitiesStateType, "m_EntityData")
                        or (ReputationType, "_reputation") or (UnitEntityType, "Facts" or "Parts") or (EntityFactsManagerType, "m_Facts")
                        or (EntityPartsManagerType, "Container") or (PartUnitDescriptionType, "CustomName")
                        or (FeatureFactType, "m_Sources" or "m_Blueprint") or (AbilityFactType, "m_Blueprint")
                        or (PartyInventoryType, "m_Collection") or (ItemsCollectionType, "m_Items")
                        || name == PartUnitBodyType || name == HandsEquipmentSetType
                        || name.StartsWith(ItemSlotTypePrefix, StringComparison.Ordinal) && field.Name == "m_ItemRef"
                        || name.StartsWith(ItemTypePrefix, StringComparison.Ordinal) && field.Name is "m_FactsAppliedToWielder" or "m_WielderRef"
                        ? "$range:" + field.Name : null;
                    Fields[i] = field with { Read = read, RangeKey = rangeKey };
                    if (read) PropertyCapacity++;
                    if (rangeKey is not null) PropertyCapacity++;
                }
            }

            public ushort Id { get; }
            public string Name { get; }
            public FieldDef[] Fields { get; }
            public bool IsExternal { get; }
            public int PropertyCapacity { get; }
        }

        private readonly record struct FieldDef(string Name, string TypeName)
        {
            public bool Read { get; init; }
            public string RangeKey { get; init; }
        }

        private sealed class ObjRef
        {
            public ObjRef(uint id, int offset)
            {
                Id = id;
                Offset = offset;
            }
            public int Offset { get; }
            public uint Id { get; }
        }

        private sealed class PrimitiveValue
        {
            public PrimitiveValue(object value, int valueOffset, int length)
            {
                Value = value;
                ValueOffset = valueOffset;
                Length = length;
            }

            public object Value { get; }
            public int ValueOffset { get; }
            public int Length { get; }
        }

        private sealed class StringValue
        {
            public uint? PathId { get; set; }
            public string RuntimeType { get; set; }

            public StringValue(string value, int valueOffset, int length)
            {
                Value = value;
                ValueOffset = valueOffset;
                Length = length;
            }

            public string Value { get; }
            public int ValueOffset { get; }
            public int Length { get; }

            public override string ToString() => Value ?? string.Empty;
        }

        private ref struct SpanReader
        {
            private ReadOnlySpan<byte> _span;
            private int _position;
            private readonly int _baseOffset;
            public int ObjectDepth { get; set; }

            public SpanReader(ReadOnlySpan<byte> span, int baseOffset = 0, int objectDepth = 0)
            {
                _span = span;
                _position = 0;
                _baseOffset = baseOffset;
                ObjectDepth = objectDepth;
            }

            public int Position
            {
                readonly get => _position;
                set
                {
                    if (value < 0 || value > _span.Length) throw new EndOfStreamException();
                    _position = value;
                }
            }

            public readonly int Remaining => _span.Length - _position;
            public readonly int AbsolutePosition => _baseOffset + _position;

            private readonly void Ensure(int count)
            {
                if (count < 0 || count > Remaining) throw new EndOfStreamException();
            }

            public byte ReadByte()
            {
                Ensure(1);
                return _span[_position++];
            }

            public sbyte ReadSByte()
            {
                return unchecked((sbyte)ReadByte());
            }

            public short ReadInt16()
            {
                Ensure(2);
                var value = BinaryPrimitives.ReadInt16LittleEndian(_span.Slice(_position, 2));
                _position += 2;
                return value;
            }

            public readonly ushort PeekUInt16()
            {
                Ensure(2);
                return BinaryPrimitives.ReadUInt16LittleEndian(_span.Slice(_position, 2));
            }

            public ushort ReadUInt16()
            {
                var value = PeekUInt16();
                _position += 2;
                return value;
            }

            public int ReadInt32()
            {
                Ensure(4);
                var value = BinaryPrimitives.ReadInt32LittleEndian(_span.Slice(_position, 4));
                _position += 4;
                return value;
            }

            public uint ReadUInt32()
            {
                Ensure(4);
                var value = BinaryPrimitives.ReadUInt32LittleEndian(_span.Slice(_position, 4));
                _position += 4;
                return value;
            }

            public long ReadInt64()
            {
                Ensure(8);
                var value = BinaryPrimitives.ReadInt64LittleEndian(_span.Slice(_position, 8));
                _position += 8;
                return value;
            }

            public ulong ReadUInt64()
            {
                Ensure(8);
                var value = BinaryPrimitives.ReadUInt64LittleEndian(_span.Slice(_position, 8));
                _position += 8;
                return value;
            }

            public float ReadSingle()
            {
                return BitConverter.Int32BitsToSingle(ReadInt32());
            }

            public double ReadDouble()
            {
                return BitConverter.Int64BitsToDouble(ReadInt64());
            }

            public ReadOnlySpan<byte> ReadSpan(int length, out int absoluteOffset)
            {
                Ensure(length);
                absoluteOffset = AbsolutePosition;
                var result = _span.Slice(_position, length);
                _position += length;
                return result;
            }

            public void SkipRemaining()
            {
                _position = _span.Length;
            }
        }

        public static W40KDHPlayerData ReadPlayer(byte[] bytes)
        {
            var entities = ReadSceneEntities(bytes, out var references, out var types, out var scene, out var library);
            var player = FindSceneEntity(entities, references, PlayerType)
                ?? throw new InvalidDataException("The OWL player entry has no player entity.");
            var money = ResolveRef(GetValue(player, "Money"), references) as PrimitiveValue;
            var difficultyController = ResolveRef(GetValue(player, "MinDifficultyController"), references) as Dictionary<string, object>;
            var difficulty = ResolveRef(GetValue(difficultyController, "MinDifficulty"), references) as Dictionary<string, object>;
            return new W40KDHPlayerData(
                AsInt(GetValue(player, "ExperienceRatePercent"), references),
                AsInt(GetValue(player, "Chapter"), references),
                money?.Value is long ? money.ValueOffset : null,
                money?.Value as long?,
                AsString(GetValue(difficulty, "GameDifficulty"), references),
                AsBool(GetValue(difficulty, "RespecAllowed"), references),
                AsBool(GetValue(difficulty, "OnlyOneSave"), references),
                AsInt(GetValue(difficulty, "SkillCheckModifier"), references),
                ReadInventory(GetValue(player, "SharedStash"), references),
                ReadQuests(FindSceneEntity(entities, references, QuestBookType), references),
                ReadInvestigations(FindSceneEntity(entities, references, DetectiveSystemType), references),
                ReadReputation(bytes, FindSceneEntity(entities, references, ReputationType), types, scene, library));
        }

        private static IReadOnlyList<W40KDHQuest> ReadQuests(Dictionary<string, object> questBook, IReadOnlyDictionary<uint, object> references)
        {
            var facts = ResolveRef(GetValue(questBook, "Facts"), references) as Dictionary<string, object>;
            if (ResolveRef(GetValue(facts, "m_Facts"), references) is not List<object> quests) return null;

            var result = new List<W40KDHQuest>(quests.Count);
            foreach (var item in quests) {
                if (ResolveRef(item, references) is not Dictionary<string, object> quest || !TypeEq(quest, QuestType)) continue;
                var blueprint = ExtractBlueprintGuid(GetValue(quest, "m_Blueprint"), references);
                if (!blueprint.HasValue()) continue;

                var objectives = ResolveRef(GetValue(quest, "PersistentObjectives"), references) as List<object>;
                var entries = new List<W40KDHQuestObjective>();
                if (objectives is not null) {
                    foreach (var objectiveRef in objectives) {
                        if (ResolveRef(objectiveRef, references) is not Dictionary<string, object> objective
                            || !TypeEq(objective, QuestObjectiveType)) continue;
                        var objectiveBlueprint = ExtractBlueprintGuid(GetValue(objective, "m_Blueprint"), references);
                        if (objectiveBlueprint.HasValue()) {
                            entries.Add(new W40KDHQuestObjective(objectiveBlueprint, AsString(GetValue(objective, "m_State"), references)));
                        }
                    }
                }
                result.Add(new W40KDHQuest(blueprint, AsString(GetValue(quest, "m_State"), references), entries));
            }
            return result;
        }

        private static W40KDHInvestigations ReadInvestigations(Dictionary<string, object> state, IReadOnlyDictionary<uint, object> references)
        {
            if (state is null) return null;
            return new W40KDHInvestigations(Read("m_Cases"), Read("m_Clues"), Read("m_Conclusions"));

            IReadOnlyList<W40KDHInvestigationEntry> Read(string field)
            {
                if (ResolveRef(GetValue(state, field), references) is not List<object> entries) return null;
                var result = new List<W40KDHInvestigationEntry>();
                foreach (var pair in entries.OfType<KeyValuePair<object, object>>()) {
                    var value = ResolveRef(pair.Value, references) as Dictionary<string, object>;
                    bool? Flag(string name) => AsBool(GetValue(value, name), references);
                    var status = field switch {
                        "m_Cases" => AsString(GetValue(value, "Status"), references),
                        "m_Clues" => Flag("Found") switch {
                            true => Flag("Observed") == true ? "Observed" : "Found", false => "Not found", _ => null
                        },
                        _ => Flag("Made") switch { true => "Made", false => "Not made", _ => null }
                    };
                    result.Add(new W40KDHInvestigationEntry(ExtractBlueprintGuid(pair.Key, references), status,
                        ExtractBlueprintGuid(GetValue(value, "Question"), references),
                        AsInt(GetValue(value, "CorrectConclusionsCount"), references), Flag("Hidden")));
                }
                return result;
            }
        }

        private static W40KDHReputation ReadReputation(byte[] bytes, Dictionary<string, object> state,
            TypeDef[] types, OwlFieldRange scene, OwlFieldRange library)
        {
            if (GetValue(state, "_reputation") is not List<object> entries ||
                GetValue(state, "$range:_reputation") is not OwlFieldRange field || scene is null ||
                field.LengthOffset < scene.PayloadOffset || field.End > scene.End) return null;

            var payload = bytes.AsSpan(field.PayloadOffset, field.Length);
            if (payload.Length < 11 || payload[0] != ObjectKindObject) return null;
            var id = BinaryPrimitives.ReadUInt16LittleEndian(payload[5..]);
            if (id >= types.Length || types[id]?.Name != W40KDHReputation.DictionaryType) return null;
            var type = Array.Find(types, t => t?.Name == W40KDHReputation.DescriptionType);
            if (type is not null && (type.IsExternal || type.Fields is not [
                { Name: "Respect", TypeName: "System.Int32" }, { Name: "Fear", TypeName: "System.Int32" }])) return null;

            var reputation = new W40KDHReputation(scene, field, library, types.Length, type?.Id);
            foreach (var entry in entries) {
                if (entry is not KeyValuePair<object, object> { Key: string faction, Value: Dictionary<string, object> value }
                    || !TypeEq(value, W40KDHReputation.DescriptionType)
                    || GetValue(value, "Respect") is not PrimitiveValue { Value: int respect } r
                    || GetValue(value, "Fear") is not PrimitiveValue { Value: int fear } f
                    || !reputation.Add(faction, new(respect, r.ValueOffset), new(fear, f.ValueOffset))) return null;
            }
            return reputation;
        }

        private static List<object> ReadSceneEntities(byte[] bytes, out Dictionary<uint, object> references,
            out TypeDef[] types, out OwlFieldRange scene, out OwlFieldRange library)
        {
            ValidateVersion(bytes);
            var reader = new SpanReader(bytes) { Position = 4 };
            references = new Dictionary<uint, object>();
            types = ReadTypeLibrary(ref reader, references, out library);
            if (types.Length == 0) throw new InvalidDataException("The OWL entry has no type library.");

            var root = ReadObject(ref reader, references, types, expectedTypeHint: null);
            if (ResolveRef(root, references) is not Dictionary<string, object> record || !TypeEq(record, SceneEntitiesStateType)) {
                throw new InvalidDataException("The OWL entry has no scene-entities root.");
            }
            if (ResolveRef(GetValue(record, "m_EntityData"), references) is not List<object> entities) {
                throw new InvalidDataException("The OWL entry has no readable entity list.");
            }
            scene = GetValue(record, "$range:m_EntityData") as OwlFieldRange;
            return entities;
        }

        public static W40KDHPartyData ReadParty(byte[] bytes)
        {
            var entities = ReadSceneEntities(bytes, out var references, out var types, out var scene, out _);
            var result = new List<W40KDHParsedUnitStats>();
            for (var entityIndex = 0; entityIndex < entities.Count; entityIndex++) {
                try {
                    var entityValue = entities[entityIndex];
                    var resolved = ResolveRef(entityValue, references);
                    if (resolved is not Dictionary<string, object> entity) continue;
                    if (!TypeEq(entity, UnitEntityType)) continue;

                    var stats = new W40KDHParsedUnitStats {
                        EntityIndex = entityIndex,
                        EntityId = AsString(GetValue(entity, "m_UniqueId"), references)
                            .OrIfEmpty(AsString(GetValue(entity, "UniqueId"), references)),
                        UnitBlueprint = ExtractBlueprintGuid(GetValue(entity, "m_Blueprint"), references),
                        CustomName = AsString(GetValue(entity, "CustomName"), references),
                    };

                    ExtractFacts(stats, entity, references, bytes, scene);

                    var partsValue = ResolveRef(GetValue(entity, "Parts"), references);
                    if (partsValue is Dictionary<string, object> parts && TypeEq(parts, EntityPartsManagerType)) {
                        var containerValue = ResolveRef(GetValue(parts, "Container"), references);
                        if (containerValue is List<object> partList) {
                            foreach (var partRef in partList) {
                                var partValue = ResolveRef(partRef, references);
                                if (partValue is not Dictionary<string, object> part) continue;
                                if (!TryGetType(part, out var partType)) continue;

                                if (partType == PartUnitMainCharacterType) {
                                    stats.IsMainCharacter = true;
                                }
                                else if (partType == PartUnitCompanionType) {
                                    stats.CompanionState = AsString(GetValue(part, "State"), references);
                                    stats.FormerCompanionState = AsString(GetValue(part, "ExState"), references);
                                }
                                else if (partType == PartUnitProgressionType) {
                                    stats.CharacterLevel = AsInt(GetValue(part, "CharacterLevel"), references);
                                    stats.Experience = ReadScalar<int>(part, "Experience");
                                    if (ResolveRef(GetValue(part, "RespecInfo"), references) is Dictionary<string, object> respec
                                        && TypeEq(respec, RespecInfoType)) {
                                        stats.RespecCount = ReadScalar<int>(respec, "m_RespecCount");
                                        stats.HasExtraRespec = ReadScalar<bool>(respec, "m_HasExtraRespec");
                                    }
                                    ExtractProgressionSelections(stats, part, references);
                                }
                                else if (partType == PartUnitDescriptionType) {
                                    if (scene is not null && ReferenceEquals(entityValue, entity) && ReferenceEquals(partRef, part)
                                        && ReferenceEquals(GetValue(entity, "Parts"), parts)
                                        && ReferenceEquals(GetValue(parts, "Container"), partList)
                                        && GetValue(entity, "$range:Parts") is OwlFieldRange partsRange
                                        && GetValue(parts, "$range:Container") is OwlFieldRange containerRange
                                        && GetValue(part, "$range:CustomName") is OwlFieldRange nameRange
                                        && ContainsField(scene, partsRange) && ContainsField(partsRange, containerRange)
                                        && ContainsField(containerRange, nameRange)
                                        && GetValue(part, "$read:CustomNameKey") is true
                                        && !AsString(GetValue(part, "CustomNameKey"), references).HasValue()
                                        && !stats.CustomName.HasValue()) {
                                        var name = AsString(GetValue(part, "CustomName"), references);
                                        if (bytes.AsSpan(nameRange.PayloadOffset, nameRange.Length)
                                            .SequenceEqual(W40KDHOwlWriter.EncodeString(name))) {
                                            stats.NameField = new OwlNameField(nameRange, containerRange, partsRange);
                                        }
                                    }
                                    stats.CustomName = stats.CustomName.OrIfEmpty(AsString(GetValue(part, "CustomName"), references))
                                        .OrIfEmpty(AsString(GetValue(part, "m_CustomName"), references));
                                }
                                else if (partType == UnitUiSettingsType) {
                                    stats.PortraitBlueprint = ExtractBlueprintGuid(GetValue(part, "m_Portrait"), references);
                                }
                                else if (partType == PartUnitBodyType) {
                                    stats.Body = ReadBody(part, references, GetValue(entity, "$range:Parts") as OwlFieldRange,
                                        GetValue(parts, "$range:Container") as OwlFieldRange);
                                }
                                else if (partType == PartHealthType) {
                                    stats.MissingHpFraction = AsFloat(GetValue(part, "m_MissingHpFraction"), references);
                                }
                                else if (partType == PartStatsContainerType
                                         || partType == PartStatsAttributesType
                                         || partType == PartStatsSkillsType) {
                                    ExtractCharacteristics(stats, part, references);
                                }
                            }
                        }
                    }

                    if (stats.IsMainCharacter
                        || stats.IsCompanion
                        || stats.CharacterLevel.HasValue
                        || stats.Experience.HasValue
                        || stats.MissingHpFraction.HasValue) {
                        result.Add(stats);
                    }
                }
                catch {
                    continue;
                }
            }

            var inventory = FindSceneEntity(entities, references, PartyInventoryType);
            var collection = GetValue(inventory, "m_Collection");
            var inventoryData = ReadInventory(collection, references, bytes, scene,
                GetValue(inventory, "$range:m_Collection") as OwlFieldRange);
            return new W40KDHPartyData(result, inventoryData,
                scene, ReadWritableFeatureTypes(types), types.Length);
        }

        private static OwlRecord ReadRecord(object entry, OwlRecordList list, IReadOnlyDictionary<uint, object> references)
        {
            // A reference to a record owned elsewhere cannot be erased as an inline object.
            if (list is null || entry is not Dictionary<string, object> record
                || GetValue(record, "$start") is not int start || GetValue(record, "$end") is not int end
                || start < list.CountOffset + sizeof(int) || end > list.List.End || end <= start) return null;
            var id = AsString(GetValue(record, "UniqueId"), references);
            return Guid.TryParseExact(id, "N", out _)
                ? new OwlRecord(list, start, end, id, GetValue(record, "$range:m_Blueprint") as OwlFieldRange) : null;
        }

        private static bool ContainsField(OwlFieldRange parent, OwlFieldRange field) =>
            field.LengthOffset > parent.PayloadOffset && field.End <= parent.End;

        private static IReadOnlyDictionary<string, OwlWritableType> ReadWritableFeatureTypes(TypeDef[] types)
        {
            var result = new Dictionary<string, OwlWritableType>(StringComparer.Ordinal);
            foreach (var (name, fields) in W40KDHOwlFeatureWriter.Layout) {
                if (!TryAdd(name, fields)) return null;
            }
            TryAdd(W40KDHOwlFeatureWriter.SourceListType, Array.Empty<string>());
            TryAdd(W40KDHOwlFeatureWriter.SourceType, new[] { "m_EntityRef", "m_FactRef", "m_ComponentId", "m_UnitCondition",
                "m_Blueprint", "m_PathFeatureSource", "m_PathRank", "m_FeatureRank" });
            TryAdd(W40KDHOwlFeatureWriter.EntityRefType, new[] { "Id" });
            TryAdd(W40KDHOwlFeatureWriter.AttributeType, new[] { "Guid" });
            TryAdd(W40KDHOwlFeatureWriter.SkillType, new[] { "Guid" });
            TryAdd(W40KDHOwlFeatureWriter.FeatureBlueprintType, new[] { "Guid" });
            foreach (var (name, fields) in W40KDHOwlItemWriter.Layout) TryAdd(name, fields);
            foreach (var type in types) {
                if (type is not null && type.Name.StartsWith("Kingmaker.Blueprints.Items.", StringComparison.Ordinal)
                    && type.IsExternal && type.Fields is [{ Name: "Guid" }]) {
                    TryAdd(type.Name, new[] { "Guid" });
                }
            }
            return result;

            bool TryAdd(string name, string[] fields)
            {
                var matches = types.Where(type => type is not null && type.Name == name && type.Fields.Length == fields.Length
                    && type.Fields.Select(field => field.Name).ToHashSet(StringComparer.Ordinal).SetEquals(fields)).ToArray();
                if (matches.Length != 1) return false;
                var type = matches[0];
                var indices = type.Fields.Select((field, index) => (field.Name, Index: checked((byte)index)))
                    .ToDictionary(field => field.Name, field => field.Index, StringComparer.Ordinal);
                result.Add(name, new OwlWritableType(type.Id, fields.Select(field => indices[field]).ToArray()));
                return true;
            }
        }

        private static Dictionary<string, object> FindSceneEntity(IEnumerable<object> entities,
            IReadOnlyDictionary<uint, object> references, string expectedType)
        {
            return entities.Select(entity => ResolveRef(entity, references)).OfType<Dictionary<string, object>>()
                .SingleOrDefault(entity => TypeEq(entity, expectedType));
        }

        private static W40KDHInventoryData ReadInventory(object inventory, IReadOnlyDictionary<uint, object> references,
            byte[] bytes = null, OwlFieldRange scene = null, OwlFieldRange container = null)
        {
            if (ResolveRef(inventory, references) is not Dictionary<string, object> collection
                || !TypeEq(collection, ItemsCollectionType)
                || ResolveRef(GetValue(collection, "m_Items"), references) is not List<object> items) {
                return null;
            }

            var forceStackable = AsBool(GetValue(collection, "ForceStackable"), references) == true;
            var records = scene is not null && container is not null && ReferenceEquals(inventory, collection)
                && ReferenceEquals(GetValue(collection, "m_Items"), items)
                && GetValue(collection, "$range:m_Items") is OwlFieldRange list && list.Length >= 11
                && ContainsField(scene, container) && ContainsField(container, list)
                && bytes[list.PayloadOffset] == ObjectKindObject
                && BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(list.PayloadOffset + 7, sizeof(int))) == items.Count
                ? new OwlRecordList(container, list, items.Count) : null;
            var emptyEffects = new HashSet<uint>();
            var result = new List<W40KDHItem>(items.Count);
            foreach (var item in items) {
                if (ResolveRef(item, references) is not Dictionary<string, object> record
                    || !TryGetType(record, out var type) || !type.StartsWith(ItemTypePrefix, StringComparison.Ordinal)) {
                    continue;
                }
                var countField = ResolveRef(GetValue(record, "m_Count"), references);
                var countOffset = countField is PrimitiveValue { Value: int } count ? count.ValueOffset : (int?)null;
                var chargesField = ResolveRef(GetValue(record, "Charges"), references);
                var chargesOffset = chargesField is PrimitiveValue { Value: int } charges ? charges.ValueOffset : (int?)null;
                var blueprintObject = ResolveRef(GetValue(record, "m_Blueprint"), references);
                var blueprint = ExtractBlueprintGuid(blueprintObject, references);
                W40KDHItemTemplate template = null;
                if (records is not null && Guid.TryParseExact(blueprint, "N", out _)
                    && blueprintObject is StringValue { RuntimeType: { } blueprintType }
                    && AsBool(GetValue(record, "IsIdentified"), references) == true
                    && AsBool(GetValue(record, "IsNonRemovable"), references) == false
                    && blueprint == ExtractBlueprintGuid(GetValue(record, "m_OriginalBlueprint"), references)
                    && type is W40KDHOwlItemWriter.SimpleItemType or W40KDHOwlItemWriter.UsableItemType
                        or W40KDHOwlItemWriter.ArmorItemType or W40KDHOwlItemWriter.WeaponItemType
                    && (type != W40KDHOwlItemWriter.WeaponItemType || GetValue(record, "$empty:Second") is true
                        && AsBool(GetValue(record, "IsSecondPartOfDoubleWeapon"), references) == false
                        && AsBool(GetValue(record, "_fake"), references) == false)) {
                    template = new W40KDHItemTemplate(blueprint, blueprintType, type, AsInt(chargesField, references) ?? 0,
                        forceStackable || AsInt(countField, references) > 1);
                }
                result.Add(new W40KDHItem(
                    AsString(GetValue(record, "UniqueId"), references),
                    blueprint,
                    type,
                    AsInt(countField, references),
                    countOffset,
                    AsInt(chargesField, references),
                    chargesOffset, template, ReadRecord(item, records, references),
                    OwlGearFields.Read(bytes, GetValue(record, "$range:m_WielderRef") as OwlFieldRange,
                        GetValue(record, "$range:m_FactsAppliedToWielder") as OwlFieldRange,
                        ReadScalar<int>(record, "m_InventorySlotIndex"), emptyEffects)));
            }
            return new W40KDHInventoryData(result, forceStackable, records);
        }

        private static W40KDHGameUnitBodyModel ReadBody(Dictionary<string, object> body, IReadOnlyDictionary<uint, object> references,
            OwlFieldRange parts, OwlFieldRange container)
        {
            var slots = W40KDHGameUnitBodyModel.BodySlotFields.ToDictionary(name => name,
                name => ReadSlot(GetValue(body, name), name, name), StringComparer.Ordinal);
            var hands = ReadList("m_HandsEquipmentSets").Select((value, index) => {
                var set = ResolveRef(value, references) as Dictionary<string, object>;
                return (IGameUnitHandsEquippedEntry)new W40KDHGameUnitHandsEquippedEntry(
                    ReadSlot(GetValue(set, "PrimaryHand"), $"Primary{index}", "m_HandsEquipmentSets", GetValue(set, "$range:PrimaryHand") as OwlFieldRange),
                    ReadSlot(GetValue(set, "SecondaryHand"), $"Secondary{index}", "m_HandsEquipmentSets", GetValue(set, "$range:SecondaryHand") as OwlFieldRange));
            }).ToArray();
            var quickSlots = ReadList("QuickSlots").Select((value, index) => ReadSlot(value, $"Quick{index}", "QuickSlots")).ToArray();
            return new W40KDHGameUnitBodyModel(slots, hands, quickSlots,
                AsInt(GetValue(body, "m_CurrentHandsEquipmentSetIndex"), references));

            IReadOnlyList<object> ReadList(string name) =>
                ResolveRef(GetValue(body, name), references) as IReadOnlyList<object> ?? Array.Empty<object>();

            IGameUnitEquippedEntry ReadSlot(object value, string name, string field, OwlFieldRange hand = null)
            {
                if (ResolveRef(value, references) is not Dictionary<string, object> slot
                    || !TryGetType(slot, out var type) || !type.StartsWith(ItemSlotTypePrefix, StringComparison.Ordinal)) return null;
                var itemRef = ResolveRef(GetValue(slot, "m_ItemRef"), references) as Dictionary<string, object>;
                var id = AsString(GetValue(itemRef, "Id"), references);
                var group = GetValue(body, "$range:" + field) as OwlFieldRange;
                var parents = field == "m_HandsEquipmentSets" ? new[] { hand, group, container, parts } : new[] { group, container, parts };
                var reference = GetValue(slot, "$range:m_ItemRef") as OwlFieldRange;
                var active = ReadScalar<bool>(slot, "m_Active");
                var location = reference is not null && active.HasValue && parents.All(parent => parent is not null)
                    ? new OwlSlotField(reference, parents, active.Value) : null;
                return new W40KDHGameUnitEquippedEntry(id, name, location);
            }
        }

        private static void ExtractProgressionSelections(
            W40KDHParsedUnitStats unitStats,
            Dictionary<string, object> progressionPart,
            IReadOnlyDictionary<uint, object> references)
        {
            var selectionsValue = ResolveRef(GetValue(progressionPart, "m_Selections"), references);
            if (selectionsValue is not List<object> selections) return;

            foreach (var selectionRef in selections) {
                var selectionValue = ResolveRef(selectionRef, references);
                if (selectionValue is not Dictionary<string, object> selectionObj) continue;
                if (!TypeEq(selectionObj, FeatureSelectionDataType)) continue;

                var featureInfo = ExtractBlueprintInfo(GetValue(selectionObj, "Feature"), references);
                var rank = AsInt(GetValue(selectionObj, "Rank"), references);
                if (!rank.HasValue) continue;

                unitStats.ProgressionSelections.Add(new W40KDHParsedProgressionSelection {
                    FeatureBlueprint = featureInfo.Guid ?? string.Empty,
                    Level = AsInt(GetValue(selectionObj, "Level"), references),
                    Rank = rank.Value,
                });
            }
        }

        private static string ReadItemSource(Dictionary<string, object> fact, IReadOnlyDictionary<uint, object> references)
        {
            if (GetValue(fact, "m_Sources") is List<object> { Count: 1 } grants
                && ResolveRef(grants[0], references) is Dictionary<string, object> grant
                && ResolveRef(GetValue(grant, "m_EntityRef"), references) is Dictionary<string, object> entity) {
                return AsString(GetValue(entity, "Id"), references);
            }
            return null;
        }

        private static void ExtractFacts(
            W40KDHParsedUnitStats unitStats,
            Dictionary<string, object> unitEntity,
            IReadOnlyDictionary<uint, object> references, byte[] bytes, OwlFieldRange scene)
        {
            var factsValue = ResolveRef(GetValue(unitEntity, "Facts"), references);
            if (factsValue is not Dictionary<string, object> factsManager) return;
            if (!TypeEq(factsManager, EntityFactsManagerType)) return;

            var factsListValue = ResolveRef(GetValue(factsManager, "m_Facts"), references);
            if (factsListValue is not List<object> factsList) return;
            if (scene is not null && GetValue(unitEntity, "$range:Facts") is OwlFieldRange manager
                && GetValue(factsManager, "$range:m_Facts") is OwlFieldRange list && list.Length >= 11
                && list.LengthOffset >= manager.PayloadOffset && list.End <= manager.End
                && manager.LengthOffset >= scene.PayloadOffset && manager.End <= scene.End
                && bytes[scene.PayloadOffset] == ObjectKindObject && bytes[manager.PayloadOffset] == ObjectKindObject
                && bytes[list.PayloadOffset] == ObjectKindObject
                && BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(list.PayloadOffset + 7, sizeof(int))) == factsList.Count) {
                unitStats.FactList = new OwlRecordList(manager, list, factsList.Count);
            }

            foreach (var factRef in factsList) {
                if (factRef is ObjRef link) unitStats.FactReferences[link.Offset] = link.Id;
                var factValue = ResolveRef(factRef, references);
                if (factValue is not Dictionary<string, object> factObj) continue;
                if (TypeEq(factObj, AbilityFactType) || TypeEq(factObj, BuffFactType)) {
                    var blueprint = ExtractBlueprintGuid(GetValue(factObj, "m_Blueprint"), references);
                    if (blueprint.HasValue() && AsBool(GetValue(factObj, "IsActive"), references) is bool active) {
                        var category = TypeEq(factObj, AbilityFactType) ? "Abilities" : "Buffs";
                        string grantedBy = null;
                        if (category == "Abilities" && GetValue(factObj, "m_Sources") is List<object> { Count: 1 } grants
                            && ResolveRef(grants[0], references) is Dictionary<string, object> grant
                            && AsString(GetValue(grant, "m_ComponentId"), references)?.StartsWith("$AddFacts$", StringComparison.Ordinal) == true
                            && ResolveRef(GetValue(grant, "m_FactRef"), references) is Dictionary<string, object> parent
                            && AsString(GetValue(parent, "EntityId"), references) == unitStats.EntityId) {
                            grantedBy = AsString(GetValue(parent, "FactId"), references);
                        }
                        unitStats.FactStatuses.Add(new W40KDHFactStatus(category, blueprint, active,
                            ReadRecord(factRef, unitStats.FactList, references), grantedBy,
                            AsString(GetValue(factObj, "UniqueId"), references), ReadItemSource(factObj, references)));
                    }
                    continue;
                }
                if (!TypeEq(factObj, FeatureFactType)) continue;

                var featureInfo = ExtractBlueprintInfo(GetValue(factObj, "m_Blueprint"), references);
                var rankField = ResolveRef(GetValue(factObj, "Rank"), references) as PrimitiveValue;
                if (!featureInfo.Guid.HasValue() || rankField?.Value is not int rank || rank < 0) continue;
                var isActive = AsBool(GetValue(factObj, "IsActive"), references) == true;
                var sources = ResolveRef(GetValue(factObj, "m_Sources"), references) as List<object>;
                var source = GetValue(factObj, "$range:m_Sources") as OwlFieldRange;
                var first = sources is { Count: > 0 } ? ResolveRef(sources[0], references) as Dictionary<string, object> : null;
                var pathId = first is not null && TypeEq(first, W40KDHOwlFeatureWriter.SourceType)
                    ? (ResolveRef(GetValue(first, "m_Blueprint"), references) as StringValue)?.PathId : null;
                unitStats.AdvancementPathId ??= (ResolveRef(GetValue(factObj, "m_Blueprint"), references) as StringValue)?.PathId ?? pathId;
                var repair = isActive && W40KDHAdvancementCatalog.Find(featureInfo.Guid) is not null
                    && unitStats.FactList is { } records && source is { Length: 1 } && ContainsField(records.List, source)
                    && bytes[source.PayloadOffset] == ObjectKindNull;

                unitStats.ProgressionSelections.Add(new W40KDHParsedProgressionSelection {
                    FeatureBlueprint = featureInfo.Guid,
                    IsFeatureFact = true,
                    FactId = AsString(GetValue(factObj, "UniqueId"), references),
                    Rank = rank,
                    Record = ReadRecord(factRef, unitStats.FactList, references),
                    IsStandalone = isActive && rank == 1 && source is { Length: 1 } && bytes[source.PayloadOffset] == ObjectKindNull
                        && AsBool(GetValue(factObj, "IgnorePrerequisites"), references) == true
                        && ResolveRef(GetValue(factObj, "m_Blueprint"), references) is StringValue { RuntimeType: W40KDHOwlFeatureWriter.FeatureBlueprintType }
                        && factObj.ContainsKey("$empty:m_ChildrenFacts")
                        && W40KDHAdvancementCatalog.Find(featureInfo.Guid) is null,
                    HasPreviewSource = pathId.HasValue && AsInt(GetValue(first, "m_PathRank"), references).HasValue
                        && AsInt(GetValue(first, "m_FeatureRank"), references).HasValue,
                    MissingSource = repair ? source : null,
                    ActiveFactRankOffset = isActive ? rankField.ValueOffset : null,
                });
            }
        }

        private static W40KDHOwlScalar<T>? ReadScalar<T>(Dictionary<string, object> record, string name) where T : struct
        {
            return GetValue(record, name) is PrimitiveValue field && field.Value is T value
                ? new W40KDHOwlScalar<T>(value, field.ValueOffset) : null;
        }

        private static void ExtractCharacteristics(
            W40KDHParsedUnitStats unitStats,
            Dictionary<string, object> root,
            IReadOnlyDictionary<uint, object> references)
        {
            var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
            var pending = new Stack<object>();
            pending.Push(root);

            while (pending.TryPop(out var candidate)) {
                var node = ResolveRef(candidate, references);
                if (node is null || !visited.Add(node)) continue;

                switch (node) {
                    case Dictionary<string, object> fields:
                        if (TryReadCharacteristic(fields, references, out var characteristic)) {
                            unitStats.Characteristics[characteristic.Name] = characteristic;
                        }
                        foreach (var field in fields) {
                            if (!field.Key.StartsWith("$", StringComparison.Ordinal)) pending.Push(field.Value);
                        }
                        break;
                    case List<object> list:
                        foreach (var item in list) pending.Push(item);
                        break;
                    case KeyValuePair<object, object> pair:
                        pending.Push(pair.Key);
                        pending.Push(pair.Value);
                        break;
                }
            }
        }

        private static bool TryReadCharacteristic(
            Dictionary<string, object> obj,
            IReadOnlyDictionary<uint, object> references,
            out W40KDHParsedCharacteristic characteristic)
        {
            characteristic = null;
            if (!TryGetType(obj, out var typeName)) return false;
            var isModifiableValue = TypeNameEq(typeName, ModifiableValueAttributeStatType)
                || TypeNameEq(typeName, ModifiableValueType)
                || typeName.Contains("ModifiableValue", StringComparison.Ordinal);
            if (!isModifiableValue) return false;

            var statTypeRaw = GetValue(obj, "m_Type")
                ?? GetValue(obj, "Type")
                ?? GetValue(obj, "m_StatType")
                ?? GetValue(obj, "StatType");
            var characteristicName = MapCharacteristicName(statTypeRaw, references);
            if (!characteristicName.HasValue()) return false;

            // Dark Heresy frequently keeps 0 in one field while the meaningful value is in another.
            // Prefer the explicit base value, then pick the first non-zero fallback, then any fallback.
            var baseValue = ReadIntField(obj, "m_BaseValue", references);
            var actualBaseValue = ReadIntField(obj, "m_ActualBaseValue", references);
            var modifiedValue = ReadIntField(obj, "m_ModifiedValue", references);
            var permanentValue = ReadIntField(obj, "m_PermanentValue", references);
            var rawValue = ReadIntField(obj, "m_Value", references);
            var rawValue2 = ReadIntField(obj, "Value", references);
            var baseValue2 = ReadIntField(obj, "BaseValue", references);
            var actualBaseValue2 = ReadIntField(obj, "ActualBaseValue", references);
            var modifiedValue2 = ReadIntField(obj, "ModifiedValue", references);
            var permanentValue2 = ReadIntField(obj, "PermanentValue", references);

            var selected = baseValue
                ?? baseValue2
                ?? FirstNonZero(actualBaseValue, actualBaseValue2, modifiedValue, modifiedValue2, permanentValue, permanentValue2, rawValue, rawValue2)
                ?? actualBaseValue
                ?? actualBaseValue2
                ?? modifiedValue
                ?? modifiedValue2
                ?? permanentValue
                ?? permanentValue2
                ?? rawValue
                ?? rawValue2;
            if (!selected.HasValue) return false;

            characteristic = new W40KDHParsedCharacteristic(characteristicName, selected.Value);
            return true;
        }

        private static int? ReadIntField(Dictionary<string, object> obj, string fieldName, IReadOnlyDictionary<uint, object> references) =>
            AsInt(GetValue(obj, fieldName), references);

        private static int? FirstNonZero(params int?[] candidates) =>
            candidates.FirstOrDefault(candidate => candidate.HasValue && candidate.Value != 0);

        private static string MapCharacteristicName(object statTypeRaw, IReadOnlyDictionary<uint, object> references)
        {
            var statType = AsString(statTypeRaw, references);
            if (statType.HasValue()) {
                foreach (var (token, name) in CharacteristicNameTokens) {
                    if (statType.Contains(token, StringComparison.OrdinalIgnoreCase)) {
                        return name;
                    }
                }
            }

            var statTypeInt = AsInt(statTypeRaw, references);
            return statTypeInt.HasValue && CharacteristicNameByStatType.TryGetValue(statTypeInt.Value, out var mapped)
                ? mapped
                : null;
        }

        private static void ValidateVersion(ReadOnlySpan<byte> bytes)
        {
            if (bytes.Length < 4 || !bytes[..3].SequenceEqual("OWL"u8)) {
                throw new InvalidDataException("The save entry does not have an OWL header.");
            }
            if (bytes[3] != 3) {
                throw new NotSupportedException($"OWL version {bytes[3]} is unsupported. Dark Heresy requires OWL version 3.");
            }
        }

        private static TypeDef[] ReadTypeLibrary(ref SpanReader reader, IDictionary<uint, object> references, out OwlFieldRange library)
        {
            library = null;
            var first = ReadObjectHeader(ref reader);
            if (first.Kind != ObjectKindObject) return Array.Empty<TypeDef>();

            _ = reader.ReadByte();
            var lengthOffset = reader.AbsolutePosition;
            var size = Read7BitEncodedInt(ref reader);
            var payload = reader.ReadSpan(size, out var payloadOffset);
            library = new OwlFieldRange(lengthOffset, payloadOffset, size);
            var types = GetTypeLibrary(payload, payloadOffset);
            if (types.Length > 0) references[first.ObjectId] = new object();
            return types;
        }

        private static TypeDef[] GetTypeLibrary(ReadOnlySpan<byte> payload, int payloadOffset)
        {
            var cacheable = payload.Length <= MaxCachedTypeLibraryBytes;
            if (cacheable) {
                lock (RecentTypeLibraries) {
                    foreach (var (cachedPayload, cachedTypes) in RecentTypeLibraries) {
                        if (cachedPayload is not null && payload.SequenceEqual(cachedPayload)) return cachedTypes;
                    }
                }
            }

            var reader = new SpanReader(payload, payloadOffset);
            var listHeader = ReadObjectHeader(ref reader);
            if (listHeader.Kind != ObjectKindObject) return Array.Empty<TypeDef>();
            var count = reader.ReadInt32();
            if (count <= 0 || count > 50000) return Array.Empty<TypeDef>();

            var types = new TypeDef[count];
            var hasTypes = false;
            for (ushort typeId = 0; typeId < count; typeId++) {
                var type = ReadSerializedTypeInfo(ref reader, typeId);
                types[typeId] = type;
                hasTypes |= type is not null;
            }
            if (!hasTypes) return Array.Empty<TypeDef>();

            // The library describes the schema only. Object references and field offsets
            // still come from each individual payload.
            if (cacheable) {
                lock (RecentTypeLibraries) {
                    RecentTypeLibraries[_nextTypeLibrary] = (payload.ToArray(), types);
                    _nextTypeLibrary = (_nextTypeLibrary + 1) % RecentTypeLibraries.Length;
                }
            }
            return types;
        }

        private static TypeDef ReadSerializedTypeInfo(ref SpanReader reader, ushort typeId)
        {
            var header = ReadObjectHeader(ref reader);
            if (header.Kind != ObjectKindObject) return null;

            string typeName = null;
            string runtimeTypeName = null;
            byte flags = 0;
            var fields = new List<FieldDef>();

            for (var i = 0; i < 2; i++) {
                _ = reader.ReadByte();
                var fieldSize = Read7BitEncodedInt(ref reader);
                var fieldPayload = reader.ReadSpan(fieldSize, out var fieldPayloadOffset);
                var fpReader = new SpanReader(fieldPayload, fieldPayloadOffset);

                if (i == 0) {
                    typeName = ReadStringPayload(ref fpReader);
                }
                else {
                    var typeInfoHeader = ReadObjectHeader(ref fpReader);
                    if (typeInfoHeader.Kind != ObjectKindObject) continue;

                    for (var j = 0; j < 3; j++) {
                        _ = fpReader.ReadByte();
                        var size = Read7BitEncodedInt(ref fpReader);
                        var payload = fpReader.ReadSpan(size, out var payloadOffset);
                        var pReader = new SpanReader(payload, payloadOffset);

                        if (j == 0) {
                            runtimeTypeName = ReadStringPayload(ref pReader);
                        }
                        else if (j == 1) {
                            var fieldsHeader = ReadObjectHeader(ref pReader);
                            if (fieldsHeader.Kind != ObjectKindObject) continue;
                            var fieldCount = pReader.ReadInt32();
                            if (fieldCount > 0) fields.EnsureCapacity(Math.Min(fieldCount, byte.MaxValue + 1));
                            for (var k = 0; k < fieldCount; k++) {
                                var field = ReadFieldInfo(ref pReader);
                                if (field is { } parsedField) fields.Add(parsedField);
                            }
                        }
                        else if (j == 2) {
                            var rawFlags = ReadTypedPrimitivePayload(ref pReader);
                            if (rawFlags is PrimitiveValue primitiveFlags) rawFlags = primitiveFlags.Value;
                            if (rawFlags is byte b) flags = b;
                            else if (rawFlags is int intFlags && intFlags >= byte.MinValue && intFlags <= byte.MaxValue) flags = (byte)intFlags;
                        }
                    }
                }
            }

            var name = ShortTypeName(typeName).OrIfEmpty(ShortTypeName(runtimeTypeName));
            return new TypeDef(typeId, name, flags, fields);
        }

        private static FieldDef? ReadFieldInfo(ref SpanReader reader)
        {
            var header = ReadObjectHeader(ref reader);
            if (header.Kind != ObjectKindObject) return null;

            string fieldName = null;
            string fieldType = null;
            for (var i = 0; i < 2; i++) {
                _ = reader.ReadByte();
                var size = Read7BitEncodedInt(ref reader);
                var payload = reader.ReadSpan(size, out var payloadOffset);
                var pReader = new SpanReader(payload, payloadOffset);
                if (i == 0) fieldName = ReadStringPayload(ref pReader);
                if (i == 1) fieldType = ReadStringPayload(ref pReader);
            }

            return new FieldDef(fieldName ?? string.Empty, ShortTypeName(fieldType));
        }

        private static object ReadObject(
            ref SpanReader reader,
            IDictionary<uint, object> references,
            TypeDef[] types,
            string expectedTypeHint)
        {
            const int MaximumObjectDepth = 128;
            if (reader.ObjectDepth >= MaximumObjectDepth) {
                throw new InvalidDataException("The OWL object nesting limit was exceeded.");
            }

            reader.ObjectDepth++;
            try {
                return ReadObjectPayload(ref reader, references, types, expectedTypeHint);
            }
            finally {
                reader.ObjectDepth--;
            }
        }

        private static object ReadObjectPayload(
            ref SpanReader reader,
            IDictionary<uint, object> references,
            TypeDef[] types,
            string expectedTypeHint)
        {
            var start = reader.AbsolutePosition;
            var header = ReadObjectHeader(ref reader);
            if (header.Kind == ObjectKindNull) return null;
            if (header.Kind == ObjectKindRef) return new ObjRef(header.ObjectId, start);

            if (header.TypeId >= types.Length || types[header.TypeId] is not { } typeDef) {
                return new Dictionary<string, object>(1) { { "$type", "unknown" } };
            }

            if (typeDef.IsExternal) {
                var external = (typeDef.Name.StartsWith("Kingmaker.Blueprints.Items.", StringComparison.Ordinal)
                    || typeDef.Name.StartsWith(DetectiveNamespace + "Blueprint", StringComparison.Ordinal))
                    && typeDef.Fields is [{ Name: "Guid" }] ? TryReadExternalBlueprint(ref reader, typeDef.Name) : null;
                external ??= ReadExternalObject(ref reader, references, types, typeDef.Name, expectedTypeHint);
                if (external is StringValue feature && typeDef.Name == W40KDHOwlFeatureWriter.FeatureBlueprintType) {
                    feature.RuntimeType = typeDef.Name;
                }
                if (external is StringValue path && typeDef.Name is "Kingmaker.UnitLogic.Progression.Paths.BlueprintOriginPath"
                    or "Kingmaker.UnitLogic.Progression.Paths.BlueprintCareerPath") {
                    path.PathId = header.ObjectId;
                }
                references[header.ObjectId] = external;
                return external;
            }

            var obj = new Dictionary<string, object>(typeDef.PropertyCapacity, StringComparer.Ordinal) {
                { "$type", typeDef.Name },
            };
            references[header.ObjectId] = obj;

            var fields = typeDef.Fields;
            for (var i = 0; i < fields.Length && reader.Remaining > 0; i++) {
                var fieldId = reader.ReadByte();
                var lengthOffset = reader.AbsolutePosition;
                var size = Read7BitEncodedInt(ref reader);
                var payload = reader.ReadSpan(size, out var payloadOffset);
                if (fieldId >= fields.Length) continue;
                var fieldDef = fields[fieldId];
                if (fieldDef.RangeKey is not null) {
                    obj[fieldDef.RangeKey] = new OwlFieldRange(lengthOffset, payloadOffset, size);
                }
                if (typeDef.Name == W40KDHOwlItemWriter.WeaponItemType && fieldDef.Name == "Second" && payload is [ObjectKindNull]) {
                    obj["$empty:Second"] = true;
                }
                if (typeDef.Name == FeatureFactType && fieldDef.Name == "m_ChildrenFacts" && payload is [ObjectKindNull]) {
                    obj["$empty:m_ChildrenFacts"] = true;
                }
                if (!fieldDef.Read) continue;

                var payloadReader = new SpanReader(payload, payloadOffset, reader.ObjectDepth);
                try {
                    obj[fieldDef.Name] = ReadFieldPayload(ref payloadReader, references, types, fieldDef.TypeName);
                    if (typeDef.Name == ReputationType && fieldDef.Name == "_reputation" && payloadReader.Remaining != 0) {
                        obj.Remove(fieldDef.Name);
                    }
                    if (typeDef.Name == PartUnitDescriptionType && fieldDef.Name == "CustomNameKey" && payloadReader.Remaining == 0) {
                        obj["$read:CustomNameKey"] = true;
                    }
                }
                catch {
                }
            }

            if (typeDef.Name is FeatureFactType or AbilityFactType || typeDef.Name.StartsWith(ItemTypePrefix, StringComparison.Ordinal)) {
                obj["$start"] = start;
                obj["$end"] = reader.AbsolutePosition;
            }
            return obj;
        }

        private static bool ShouldReadField(string typeName, string fieldName)
        {
            if (string.IsNullOrWhiteSpace(typeName) || string.IsNullOrWhiteSpace(fieldName)) return false;
            if (IsBlueprintGuidField(typeName, fieldName)) return true;
            if (typeName.StartsWith(ItemTypePrefix, StringComparison.Ordinal)) {
                return fieldName is "Facts" or "UniqueId" or "m_Blueprint" or "m_OriginalBlueprint" or "m_Count" or "Charges"
                    or "m_InventorySlotIndex" or "IsIdentified" or "IsNonRemovable" or "IsSecondPartOfDoubleWeapon" or "_fake";
            }
            if (typeName.StartsWith(ItemSlotTypePrefix, StringComparison.Ordinal)) {
                return fieldName is "m_ItemRef" or "m_Active";
            }
            if (!TryGetRelevantFields(typeName, out var relevantFields)) {
                return IsStatsContainerRelatedType(typeName);
            }
            return relevantFields.Contains(fieldName);
        }

        private static bool IsStatsContainerRelatedType(string typeName)
        {
            if (!typeName.HasValue()) return false;
            return typeName.Contains("Kingmaker.EntitySystem.Stats.", StringComparison.Ordinal)
                || typeName.Contains("Kingmaker.UnitLogic.Parts.PartStats", StringComparison.Ordinal)
                || typeName.Contains("StatsContainer", StringComparison.Ordinal)
                || typeName.Contains("ModifiableValue", StringComparison.Ordinal);
        }

        private static bool TryGetRelevantFields(string typeName, out HashSet<string> relevantFields)
        {
            if (RelevantFieldsByType.TryGetValue(typeName, out relevantFields)) return true;

            var shortName = ShortTypeName(typeName);
            if (RelevantFieldsByType.TryGetValue(shortName, out relevantFields)) return true;

            var simpleName = GetSimpleTypeName(shortName);
            if (RelevantFieldsByType.TryGetValue(simpleName, out relevantFields)) return true;

            relevantFields = null;
            return false;
        }

        private static bool IsBlueprintGuidField(string typeName, string fieldName)
        {
            if (string.IsNullOrWhiteSpace(typeName) || string.IsNullOrWhiteSpace(fieldName)) return false;
            var isBlueprintType = typeName.StartsWith(DetectiveNamespace + "Blueprint", StringComparison.Ordinal)
                || typeName.StartsWith("Kingmaker.Blueprints.", StringComparison.Ordinal)
                || typeName.StartsWith("Kingmaker.UnitLogic.Mechanics.Blueprints.", StringComparison.Ordinal)
                || typeName.StartsWith("Blueprint", StringComparison.Ordinal)
                || typeName.EndsWith("Reference", StringComparison.Ordinal)
                || typeName.EndsWith("+Reference", StringComparison.Ordinal);
            if (!isBlueprintType) {
                return false;
            }

            return fieldName == "guid"
                || fieldName == "m_Guid"
                || fieldName == "m_AssetGuid"
                || fieldName == "Guid"
                || fieldName == "AssetGuid"
                || fieldName == "AssetId"
                || fieldName == "deserializedGuid";
        }

        private static object TryReadExternalBlueprint(ref SpanReader reader, string typeName)
        {
            var candidate = reader;
            try {
                if (candidate.ReadByte() != 0) return null;
                var length = Read7BitEncodedInt(ref candidate);
                var payload = candidate.ReadSpan(length, out var offset);
                var field = new SpanReader(payload, offset);
                if (ReadStringFieldPayload(ref field) is not StringValue guid || field.Remaining != 0) return null;
                reader = candidate;
                return new StringValue(guid.Value, guid.ValueOffset, guid.Length) { RuntimeType = typeName };
            }
            catch (Exception error) when (error is InvalidOperationException or InvalidDataException or EndOfStreamException) {
                return null;
            }
        }

        private static object ReadExternalObject(
            ref SpanReader reader,
            IDictionary<uint, object> references,
            TypeDef[] types,
            string typeName,
            string expectedTypeHint)
        {
            var shortTypeName = ShortTypeName(typeName);

            if (IsDictionaryType(shortTypeName)) {
                var count = reader.ReadInt32();
                var (keyType, valueType) = GetDictionaryGenericArgs(shortTypeName);
                ValidateCollectionCount(count, reader.Remaining);
                var dictEntries = new List<object>(Math.Min(count, 256));
                for (var i = 0; i < count; i++) {
                    var arity = reader.ReadByte();
                    if (shortTypeName == W40KDHReputation.DictionaryType && arity != 2) {
                        throw new InvalidDataException("Invalid OWL reputation tuple.");
                    }
                    var key = shortTypeName == W40KDHReputation.DictionaryType
                        ? ReadEnumPayload(ref reader) : ReadFieldPayload(ref reader, references, types, keyType);
                    var value = ReadFieldPayload(ref reader, references, types, valueType);
                    dictEntries.Add(new KeyValuePair<object, object>(key, value));
                }
                return dictEntries;
            }

            if (IsListLikeType(shortTypeName) || shortTypeName == "Array" || shortTypeName == "System.Array" || shortTypeName.EndsWith("[]", StringComparison.Ordinal)) {
                var count = reader.ReadInt32();
                var elementType = GetElementTypeForCollection(shortTypeName, expectedTypeHint);
                ValidateCollectionCount(count, reader.Remaining);
                var list = new List<object>(Math.Min(count, 256));
                for (var i = 0; i < count; i++) {
                    list.Add(ReadFieldPayload(ref reader, references, types, elementType));
                }
                return list;
            }

            return ReadUnknownExternalObject(ref reader);
        }

        private static void ValidateCollectionCount(int count, int remainingBytes)
        {
            if (count < 0 || count > remainingBytes) {
                throw new InvalidDataException("OWL collection count exceeds its available payload.");
            }
        }

        private static object ReadUnknownExternalObject(ref SpanReader reader)
        {
            var start = reader.Position;
            try {
                if (reader.Remaining >= 3 && reader.PeekUInt16() == 12) {
                    var maybeString = ReadStringFieldPayload(ref reader);
                    if (maybeString is StringValue sv && NormalizeGuid(sv.Value).HasValue()) return sv;
                }
            }
            catch {
                reader.Position = start;
            }

            try {
                var payload = reader.ReadSpan(reader.Remaining, out var payloadOffset);
                var guid = FindGuidInBytes(payload, out var relativeOffset, out var length);
                return guid.HasValue()
                    ? new StringValue(guid, payloadOffset + relativeOffset, length)
                    : null;
            }
            catch {
                reader.Position = start;
                reader.SkipRemaining();
                return null;
            }
        }

        private static string FindGuidInBytes(ReadOnlySpan<byte> payload, out int relativeOffset, out int length)
        {
            relativeOffset = -1;
            length = 0;
            if (payload.Length < 32) return null;
            for (var i = 0; i <= payload.Length - 32;) {
                var candidate = payload.Slice(i, 32);
                var invalid = candidate.IndexOfAnyExcept(HexDigits);
                if (invalid < 0) {
                    relativeOffset = i;
                    length = 32;
                    return Encoding.ASCII.GetString(candidate);
                }
                i += invalid + 1;
            }
            for (var i = 0; i <= payload.Length - 36; i++) {
                if (TryReadHyphenGuid(payload.Slice(i, 36), out var guid36)) {
                    relativeOffset = i;
                    length = 36;
                    return guid36;
                }
            }
            return null;
        }

        private static bool TryReadHyphenGuid(ReadOnlySpan<byte> span, out string guid)
        {
            guid = null;
            for (var i = 0; i < span.Length; i++) {
                var b = span[i];
                if (i == 8 || i == 13 || i == 18 || i == 23) {
                    if (b != (byte)'-') return false;
                    continue;
                }
                if (!IsHexAscii(b)) return false;
            }
            guid = Encoding.ASCII.GetString(span);
            return true;
        }

        private static bool IsHexAscii(byte b)
        {
            return (b >= (byte)'0' && b <= (byte)'9')
                || (b >= (byte)'a' && b <= (byte)'f')
                || (b >= (byte)'A' && b <= (byte)'F');
        }

        private static object ReadFieldPayload(
            ref SpanReader reader,
            IDictionary<uint, object> references,
            TypeDef[] types,
            string declaredTypeName)
        {
            var shortType = ShortTypeName(declaredTypeName);

            if (shortType.StartsWith("System.String", StringComparison.Ordinal)) {
                return ReadStringFieldPayload(ref reader);
            }

            if (shortType.StartsWith("System.Nullable`1[[", StringComparison.Ordinal)) {
                var nullableInner = shortType.Substring("System.Nullable`1[[".Length);
                var end = nullableInner.IndexOf("]]", StringComparison.Ordinal);
                if (end >= 0) nullableInner = nullableInner.Substring(0, end);
                return ReadNullablePayload(ref reader, references, types, ShortTypeName(nullableInner));
            }

            if (TryReadPrimitivePayload(ref reader, shortType, out var primitive)) {
                return primitive;
            }

            if (shortType is "Kingmaker.Settings.GameDifficultyOption" or "Kingmaker.AreaLogic.QuestSystem.QuestState"
                    or "Kingmaker.AreaLogic.QuestSystem.QuestObjectiveState" or "Kingmaker.Framework.DetectiveSystem.CaseStatus"
                    or "Kingmaker.UnitLogic.Parts.CompanionState" or "Kingmaker.UnitLogic.Parts.CompanionExState"
                || shortType.Contains("StatType", StringComparison.Ordinal)) {
                return ReadEnumPayload(ref reader);
            }

            return ReadObject(ref reader, references, types, shortType);
        }

        private static object ReadNullablePayload(
            ref SpanReader reader,
            IDictionary<uint, object> references,
            TypeDef[] types,
            string innerType)
        {
            // OWL encodes a present nullable Int32 as presence, type tag, then value.
            if (innerType == "System.Int32") {
                if (reader.ReadByte() == 0) return null;
                if (reader.ReadUInt16() != (4 | NullableBit)) throw new InvalidDataException("Invalid nullable Int32.");
                return reader.ReadInt32();
            }
            if (TryReadPrimitivePayload(ref reader, innerType, out var primitive, expectNullable: true)) {
                return primitive;
            }

            if (reader.Remaining >= 2 && (reader.PeekUInt16() & ~NullableBit) == 13) {
                var pos = reader.Position;
                try {
                    return ReadEnumPayload(ref reader, nullable: true);
                }
                catch {
                    reader.Position = pos;
                }
            }
            return ReadObject(ref reader, references, types, innerType);
        }

        private static bool TryReadPrimitivePayload(ref SpanReader reader, string expectedType, out object value, bool expectNullable = false)
        {
            value = null;
            ushort? expectedTypeId = expectedType switch {
                "System.Byte" => 0,
                "System.SByte" => 1,
                "System.Int16" => 2,
                "System.UInt16" => 3,
                "System.Int32" => 4,
                "System.UInt32" => 5,
                "System.Int64" => 6,
                "System.UInt64" => 7,
                "System.Single" => 8,
                "System.Double" => 9,
                "System.Char" => 10,
                "System.Boolean" => 11,
                _ => null,
            };
            if (!expectedTypeId.HasValue) return false;

            // An object header can start with the same bytes as a primitive tag.
            // Only inspect the tag after the schema identifies a primitive field.
            var typeId = reader.ReadUInt16();
            var expectedTag = expectNullable ? expectedTypeId.Value | NullableBit : expectedTypeId.Value;
            if (typeId != expectedTag) throw new InvalidDataException($"Unexpected OWL primitive tag {typeId} for {expectedType}.");
            if (expectNullable && reader.ReadByte() == 0) return true;
            var valueOffset = reader.AbsolutePosition;
            if (!TryReadPrimitiveByTypeId(ref reader, expectedTypeId.Value, out var primitive, out var primitiveLength)) {
                throw new InvalidDataException($"Unsupported OWL primitive type {expectedType}.");
            }
            value = new PrimitiveValue(primitive, valueOffset, primitiveLength);
            return true;
        }

        private static object ReadTypedPrimitivePayload(ref SpanReader reader)
        {
            var typeId = reader.ReadUInt16();
            return TryReadPrimitiveByTypeId(ref reader, typeId, out var value, out var primitiveLength)
                ? new PrimitiveValue(value, reader.AbsolutePosition - primitiveLength, primitiveLength)
                : null;
        }

        private static bool TryReadPrimitiveByTypeId(ref SpanReader reader, ushort typeId, out object value, out int length)
        {
            value = null;
            length = 0;
            switch (typeId) {
                case 0: value = reader.ReadByte(); length = 1; return true;
                case 1: value = reader.ReadSByte(); length = 1; return true;
                case 2: value = reader.ReadInt16(); length = 2; return true;
                case 3: value = reader.ReadUInt16(); length = 2; return true;
                case 4: value = reader.ReadInt32(); length = 4; return true;
                case 5: value = reader.ReadUInt32(); length = 4; return true;
                case 6: value = reader.ReadInt64(); length = 8; return true;
                case 7: value = reader.ReadUInt64(); length = 8; return true;
                case 8: value = reader.ReadSingle(); length = 4; return true;
                case 9: value = reader.ReadDouble(); length = 8; return true;
                case 10: value = (char)reader.ReadInt16(); length = 2; return true;
                case 11: value = reader.ReadByte() != 0; length = 1; return true;
                default: return false;
            }
        }

        private static string ReadEnumPayload(ref SpanReader reader, bool nullable = false)
        {
            var typeId = reader.ReadUInt16();
            if ((typeId & ~NullableBit) != 13) throw new InvalidOperationException("Expected enum payload.");
            if (nullable || (typeId & NullableBit) != 0) {
                var hasValue = reader.ReadByte();
                if (hasValue == 0) return null;
            }
            // OWL v3 uses a zero encoding marker for an enum written by name.
            if (reader.ReadByte() != 0) throw new InvalidDataException("Unsupported OWL enum encoding.");
            var length = Read7BitEncodedInt(ref reader);
            var payload = reader.ReadSpan(length, out _);
            return Encoding.UTF8.GetString(payload);
        }

        private static string ReadStringPayload(ref SpanReader reader)
        {
            var typeId = reader.ReadUInt16();
            if (typeId != 12) throw new InvalidOperationException("Expected string payload.");
            var hasValue = reader.ReadByte();
            if (hasValue == 0) return null;
            var length = Read7BitEncodedInt(ref reader);
            var payload = reader.ReadSpan(length, out _);
            return Encoding.UTF8.GetString(payload);
        }

        private static object ReadStringFieldPayload(ref SpanReader reader)
        {
            var typeId = reader.ReadUInt16();
            if (typeId != 12) throw new InvalidOperationException("Expected string payload.");
            var hasValue = reader.ReadByte();
            if (hasValue == 0) return null;
            var length = Read7BitEncodedInt(ref reader);
            var payload = reader.ReadSpan(length, out var payloadOffset);
            return new StringValue(Encoding.UTF8.GetString(payload), payloadOffset, length);
        }

        private static (byte Kind, uint ObjectId, ushort TypeId) ReadObjectHeader(ref SpanReader reader)
        {
            var kind = reader.ReadByte();
            return kind switch {
                ObjectKindNull => (kind, 0u, 0),
                ObjectKindRef => (kind, reader.ReadUInt32(), 0),
                ObjectKindObject => (kind, reader.ReadUInt32(), reader.ReadUInt16()),
                _ => throw new InvalidOperationException("Invalid object kind " + kind),
            };
        }

        private static int Read7BitEncodedInt(ref SpanReader reader)
        {
            var value = 0;
            for (var shift = 0; shift <= 28; shift += 7) {
                var next = reader.ReadByte();
                if (shift == 28 && next > 7) break;
                value |= (next & 0x7F) << shift;
                if ((next & 0x80) == 0) return value;
            }
            throw new InvalidDataException("Invalid OWL length.");
        }

        private static bool IsListLikeType(string typeName)
        {
            return typeName.StartsWith("System.Collections.Generic.List`1[[", StringComparison.Ordinal)
                || typeName.StartsWith("System.Collections.Generic.HashSet`1[[", StringComparison.Ordinal)
                || typeName.StartsWith("System.Collections.Generic.Queue`1[[", StringComparison.Ordinal);
        }

        private static bool IsDictionaryType(string typeName)
        {
            return typeName.StartsWith("System.Collections.Generic.Dictionary`2[[", StringComparison.Ordinal);
        }

        private static string GetElementTypeForCollection(string typeName, string expectedTypeHint)
        {
            if (typeName.EndsWith("[]", StringComparison.Ordinal)) {
                return typeName.Substring(0, typeName.Length - 2);
            }

            if (IsListLikeType(typeName)) {
                var content = typeName.Substring(typeName.IndexOf("[[", StringComparison.Ordinal) + 2);
                var end = content.LastIndexOf("]]", StringComparison.Ordinal);
                if (end > 0) return content.Substring(0, end);
            }

            if (expectedTypeHint?.EndsWith("[]", StringComparison.Ordinal) == true) {
                return expectedTypeHint.Substring(0, expectedTypeHint.Length - 2);
            }

            return "System.Object";
        }

        private static (string KeyType, string ValueType) GetDictionaryGenericArgs(string dictionaryTypeName)
        {
            var start = dictionaryTypeName.IndexOf("[[", StringComparison.Ordinal);
            if (start < 0) return ("System.Object", "System.Object");
            var inner = dictionaryTypeName.Substring(start + 2);
            var split = inner.IndexOf("],[", StringComparison.Ordinal);
            if (split < 0) return ("System.Object", "System.Object");
            var key = inner.Substring(0, split);
            var value = inner.Substring(split + 3);
            var end = value.LastIndexOf("]]", StringComparison.Ordinal);
            if (end >= 0) value = value.Substring(0, end);
            return (key, value);
        }

        private static object ResolveRef(object value, IReadOnlyDictionary<uint, object> references)
        {
            while (value is ObjRef objRef) {
                if (!references.TryGetValue(objRef.Id, out var resolved)) return null;
                value = resolved;
            }
            return value;
        }

        private static object GetValue(Dictionary<string, object> obj, string key)
        {
            return obj is not null && obj.TryGetValue(key, out var value) ? value : null;
        }

        private static bool TypeEq(Dictionary<string, object> obj, string shortTypeName)
        {
            return TryGetType(obj, out var typeName) && TypeNameEq(typeName, shortTypeName);
        }

        private static bool TypeNameEq(string left, string right)
        {
            if (string.Equals(left, right, StringComparison.Ordinal)) return true;
            var leftShort = ShortTypeName(left);
            var rightShort = ShortTypeName(right);
            if (string.Equals(leftShort, rightShort, StringComparison.Ordinal)) return true;
            return string.Equals(GetSimpleTypeName(leftShort), GetSimpleTypeName(rightShort), StringComparison.Ordinal);
        }

        private static string GetSimpleTypeName(string typeName)
        {
            if (string.IsNullOrWhiteSpace(typeName)) return string.Empty;
            var lastDot = typeName.LastIndexOf('.');
            return lastDot >= 0 && lastDot + 1 < typeName.Length
                ? typeName.Substring(lastDot + 1)
                : typeName;
        }

        private static bool TryGetType(Dictionary<string, object> obj, out string typeName)
        {
            typeName = null;
            if (!obj.TryGetValue("$type", out var value)) return false;
            if (value is StringValue stringValue) {
                typeName = stringValue.Value;
                return !string.IsNullOrWhiteSpace(typeName);
            }
            typeName = value?.ToString();
            return !string.IsNullOrWhiteSpace(typeName);
        }

        private static int? AsInt(object value, IReadOnlyDictionary<uint, object> references)
        {
            value = ResolveRef(value, references);
            if (value is PrimitiveValue primitive) value = primitive.Value;
            if (value is int i) return i;
            if (value is long l && l <= int.MaxValue && l >= int.MinValue) return (int)l;
            if (value is short s) return s;
            if (value is byte b) return b;
            return null;
        }

        private static float? AsFloat(object value, IReadOnlyDictionary<uint, object> references)
        {
            value = ResolveRef(value, references);
            if (value is PrimitiveValue primitive) value = primitive.Value;
            if (value is float f) return f;
            if (value is double d) return (float)d;
            return null;
        }

        private static bool? AsBool(object value, IReadOnlyDictionary<uint, object> references)
        {
            value = ResolveRef(value, references);
            if (value is PrimitiveValue primitive) value = primitive.Value;
            if (value is bool b) return b;
            return null;
        }

        private static string AsString(object value, IReadOnlyDictionary<uint, object> references)
        {
            value = ResolveRef(value, references);
            if (value is StringValue stringValue) return stringValue.Value;
            if (value is PrimitiveValue primitive) value = primitive.Value;
            return value as string;
        }

        private static string ExtractBlueprintGuid(object value, IReadOnlyDictionary<uint, object> references)
        {
            return ExtractBlueprintInfo(value, references).Guid;
        }

        private static (string Guid, int? Offset, int? Length) ExtractBlueprintInfo(object value, IReadOnlyDictionary<uint, object> references)
        {
            value = ResolveRef(value, references);
            if (value is StringValue rawString) {
                var normalized = NormalizeGuid(rawString.Value);
                return normalized.HasValue()
                    ? (normalized, rawString.ValueOffset, rawString.Length)
                    : (null, null, null);
            }
            if (value is string raw) {
                return (NormalizeGuid(raw), null, null);
            }

            if (value is not Dictionary<string, object> obj) return (null, null, null);
            var direct = NormalizeGuid(
                AsString(GetValue(obj, "m_Guid"), references)
                .OrIfEmpty(AsString(GetValue(obj, "m_AssetGuid"), references))
                .OrIfEmpty(AsString(GetValue(obj, "Guid"), references))
                .OrIfEmpty(AsString(GetValue(obj, "guid"), references))
                .OrIfEmpty(AsString(GetValue(obj, "AssetGuid"), references))
                .OrIfEmpty(AsString(GetValue(obj, "AssetId"), references))
                .OrIfEmpty(AsString(GetValue(obj, "Blueprint"), references))
                .OrIfEmpty(AsString(GetValue(obj, "deserializedGuid"), references)));
            if (direct.HasValue()) {
                var directRaw = ResolveRef(GetValue(obj, "m_Guid"), references)
                    ?? ResolveRef(GetValue(obj, "m_AssetGuid"), references)
                    ?? ResolveRef(GetValue(obj, "Guid"), references)
                    ?? ResolveRef(GetValue(obj, "guid"), references)
                    ?? ResolveRef(GetValue(obj, "AssetGuid"), references)
                    ?? ResolveRef(GetValue(obj, "AssetId"), references)
                    ?? ResolveRef(GetValue(obj, "Blueprint"), references)
                    ?? ResolveRef(GetValue(obj, "deserializedGuid"), references);
                if (directRaw is StringValue sv) return (direct, sv.ValueOffset, sv.Length);
                return (direct, null, null);
            }

            foreach (var kv in obj) {
                var nested = ResolveRef(kv.Value, references);
                if (nested is Dictionary<string, object> nestedObj) {
                    var nestedGuid = ExtractBlueprintInfo(nestedObj, references);
                    if (nestedGuid.Guid.HasValue()) return nestedGuid;
                }
                else if (nested is StringValue nestedStringValue) {
                    var nestedGuid = NormalizeGuid(nestedStringValue.Value);
                    if (nestedGuid.HasValue()) return (nestedGuid, nestedStringValue.ValueOffset, nestedStringValue.Length);
                }
                else if (nested is string nestedString) {
                    var nestedGuid = NormalizeGuid(nestedString);
                    if (nestedGuid.HasValue()) return (nestedGuid, null, null);
                }
            }

            return (null, null, null);
        }

        private static string NormalizeGuid(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            var trimmed = value.Trim();
            if (trimmed.Length == 32 || trimmed.Length == 36) return trimmed;
            return null;
        }

        private static string ShortTypeName(string typeName)
        {
            if (string.IsNullOrWhiteSpace(typeName)) return string.Empty;
            var idx = typeName.IndexOf(", ", StringComparison.Ordinal);
            return idx > 0 ? typeName.Substring(0, idx) : typeName;
        }
    }
}
