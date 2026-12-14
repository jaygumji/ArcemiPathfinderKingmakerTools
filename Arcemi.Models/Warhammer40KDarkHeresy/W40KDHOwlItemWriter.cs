using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using static Arcemi.Models.Warhammer40KDarkHeresy.W40KDHOwlFeatureWriter;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed record W40KDHItemTemplate(string Blueprint, string BlueprintType, string ItemType, int Charges, bool Stackable);

    internal static class W40KDHOwlItemWriter
    {
        internal const string SimpleBlueprintType = "Kingmaker.Blueprints.Items.BlueprintItem";
        internal const string SimpleItemType = "Kingmaker.Items.ItemEntitySimple";
        internal const string UsableItemType = "Kingmaker.Items.ItemEntityUsable";
        internal const string ArmorItemType = "Kingmaker.Items.ItemEntityArmor";
        internal const string WeaponItemType = "Kingmaker.Items.ItemEntityWeapon";
        private const string EquipmentBlueprintPrefix = "Kingmaker.Blueprints.Items.Equipment.BlueprintItemEquipment";

        internal static string GetItemType(string blueprintType) => blueprintType switch {
            "Kingmaker.Blueprints.Items.Weapons.BlueprintItemWeapon" => WeaponItemType,
            "Kingmaker.Blueprints.Items.Armors.BlueprintItemArmor" => ArmorItemType,
            EquipmentBlueprintPrefix + "Usable" => UsableItemType,
            SimpleBlueprintType or "Kingmaker.Blueprints.Items.BlueprintItemKey" or "Kingmaker.Blueprints.Items.BlueprintItemNote"
                or EquipmentBlueprintPrefix + "Simple" or EquipmentBlueprintPrefix + "Belt" or EquipmentBlueprintPrefix + "Feet"
                or EquipmentBlueprintPrefix + "Glasses" or EquipmentBlueprintPrefix + "Gloves" or EquipmentBlueprintPrefix + "Head"
                or EquipmentBlueprintPrefix + "Neck" or EquipmentBlueprintPrefix + "Ring" or EquipmentBlueprintPrefix + "Shirt"
                or EquipmentBlueprintPrefix + "Shoulders" or EquipmentBlueprintPrefix + "Wrist" => SimpleItemType,
            _ => null
        };

        private const string FactType = "Kingmaker.UnitLogic.Mechanics.Facts.MechanicEntityFactBlueprinted";
        private const string FactList = "System.Collections.Generic.List`1[[Kingmaker.EntitySystem.EntityFact";
        private const string ComponentList = "System.Collections.Generic.List`1[[Kingmaker.EntitySystem.EntityFactComponent";
        private const string IdentifyList = "System.Collections.Generic.List`1[[Kingmaker.Items.ItemEntity+IdentifyRollData";
        private const string PartsManager = "Kingmaker.EntitySystem.Entities.Base.EntityPartsManager";
        private const string FactsManager = "Kingmaker.EntitySystem.EntityFactsManager";
        private const string FeaturePart = "Kingmaker.UnitLogic.PartMechanicFeatures";
        private const string Initiative = "Kingmaker.Controllers.TurnBased.Initiative";
        private const string EntityRef = "Kingmaker.EntitySystem.Entities.Base.EntityRef`1[[Kingmaker.EntitySystem.Entities.MechanicEntity";

        private static readonly byte[] Null = { 0 };
        private static readonly byte[] ZeroFloat = { 8, 0, 0, 0, 0, 0 };
        private static readonly byte[] ZeroTicks = { 6, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
        private static readonly byte[] NullEnum = { 13, 128, 0, 0 };
        private static readonly string[] CommonFields = {
            "UniqueId", "m_IsInGame", "m_Position", "m_Orientation", "m_InitialPosition", "m_InitialOrientation",
            "Facts", "Parts", "m_IsRevealed", "m_ViewHandlingOnDisposePolicyOverride", "m_Initiative",
            "m_OriginalBlueprint", "m_Blueprint", "MainFact", "m_Count", "m_InventorySlotIndex",
            "m_FactsAppliedToWielder", "m_SkinningSuccessful", "m_WielderRef", "m_IdentifyRolls", "m_NotLootable",
            "Time", "Charges", "IsIdentified", "SellTime", "OriginArea", "SourceContainer", "VendorBlueprint", "IsNonRemovable"
        };

        internal static IReadOnlyDictionary<string, string[]> Layout { get; } = new Dictionary<string, string[]> {
            [SimpleItemType] = CommonFields,
            [UsableItemType] = CommonFields,
            [ArmorItemType] = CommonFields.Concat(new[] { "PowerLevelOverride", "FactionOverride" }).ToArray(),
            [WeaponItemType] = CommonFields.Concat(new[] { "_fake", "PowerLevelOverride", "FactionOverride", "ForceSecondary",
                "Second", "IsSecondPartOfDoubleWeapon", "CurrentUsedBarrel" }).ToArray(),
            [FactType] = new[] { "m_ComponentsData", "m_Components", "m_Sources", "m_ChildrenFacts", "UniqueId", "m_Blueprint",
                "IsActive", "ChildOf", "m_ParentContext", "m_Context" },
            [FactList] = Array.Empty<string>(),
            [IdentifyList] = Array.Empty<string>(),
            [PartsManager] = new[] { "Container" },
            [FactsManager] = new[] { "m_Facts" },
            [FeaturePart] = Array.Empty<string>(),
            [Initiative] = new[] { "Roll", "Value", "Order", "InterruptingOrder", "WasPreparedForRound", "PreparationInterrupted", "LastTurn" },
            ["System.Array"] = Array.Empty<string>(),
            ["System.TimeSpan"] = new[] { "Ticks" },
        };

        private static readonly string[] Requirements = Layout.Keys.Except(new[] { SimpleItemType, UsableItemType, ArmorItemType, WeaponItemType })
            .Concat(new[] { ComponentList, EntityRef, "UnityEngine.Vector3", "Kingmaker.EntitySystem.EntityFactRef",
                "Kingmaker.UnitLogic.Mechanics.MechanicsContext", "Kingmaker.UnitLogic.Mechanics.MechanicsContext+SourceInfo",
                "Kingmaker.EntitySystem.EntityFactRef`1[[Kingmaker.UnitLogic.Mechanics.Facts.MechanicEntityFact",
                "Kingmaker.Utility.TargetWrapper" }).ToArray();

        internal static bool Supports(IReadOnlyDictionary<string, OwlWritableType> types, W40KDHItemTemplate template) =>
            types is not null && types.ContainsKey(template.ItemType) && types.ContainsKey(template.BlueprintType)
                && Requirements.All(types.ContainsKey);

        internal static byte[] Create(W40KDHOwlFeatureWriter writer, W40KDHItemTemplate template, string id, string factId, int count, int charges)
        {
            var blueprintId = writer.NextId();
            var mainFactId = writer.NextId();
            var blueprint = writer.Object(template.BlueprintType, blueprintId, W40KDHOwlWriter.EncodeString(template.Blueprint));
            var mainFact = writer.Object(FactType, mainFactId, Null, writer.List(ComponentList), Null, Null,
                W40KDHOwlWriter.EncodeString(factId), blueprint, Boolean(true), writer.EmptyFactRef(), Null,
                writer.Context(id, factId, blueprintId));
            var fields = new List<byte[]> {
                W40KDHOwlWriter.EncodeString(id), Boolean(true), writer.Object("UnityEngine.Vector3", ZeroFloat, ZeroFloat, ZeroFloat),
                ZeroFloat, Null, Null, writer.Object(FactsManager, writer.List(FactList, mainFact)),
                writer.Object(PartsManager, writer.List("System.Array", writer.Object(FeaturePart))),
                Boolean(false), NullEnum, writer.Object(Initiative, ZeroFloat, ZeroFloat, Int32(0), Int32(0), Int32(0), Boolean(false), Int32(0)),
                Reference(blueprintId), Reference(blueprintId), Reference(mainFactId), Int32(count), Int32(-1), writer.List("System.Array"),
                Boolean(false), writer.Object(EntityRef, W40KDHOwlWriter.EncodeString(null)), writer.List(IdentifyList), Boolean(false),
                writer.Object("System.TimeSpan", ZeroTicks), Int32(charges), Boolean(true), Null, Null, Null, Null, Boolean(false)
            };
            if (template.ItemType == ArmorItemType) fields.AddRange(new[] { EnumName("Undefined"), EnumName("None") });
            if (template.ItemType == WeaponItemType) fields.AddRange(new[] {
                Boolean(false), EnumName("Undefined"), EnumName("None"), Boolean(false), Null, Boolean(false), Int32(0)
            });
            return writer.Object(template.ItemType, fields.ToArray());
        }

        private static byte[] EnumName(string name) => new byte[] { 13, 0, 0, checked((byte)name.Length) }
            .Concat(Encoding.ASCII.GetBytes(name)).ToArray();
    }
}
