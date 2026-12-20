using System.Collections.Generic;
using System.Linq;

namespace Arcemi.Models
{
    // These engine types have the same identity in both Pathfinder games.
    public abstract class PathfinderBlueprintProvider : BlueprintProvider
    {
        protected PathfinderBlueprintProvider(IReadOnlyDictionary<string, BlueprintType> types,
            IReadOnlyDictionary<BlueprintTypeId, BlueprintType> ids) : base(types, ids)
        {
        }

        public static BlueprintType Ability { get; } = new BlueprintType("", "Kingmaker.UnitLogic.Abilities.Blueprints.BlueprintAbility");
        public static BlueprintType AbilityResource { get; } = new BlueprintType("", "Kingmaker.Blueprints.BlueprintAbilityResource");
        public static BlueprintType Answer { get; } = new BlueprintType("", "Kingmaker.DialogSystem.Blueprints.BlueprintAnswer");
        public static BlueprintType ArmorEnchantment { get; } = new BlueprintType("", "Kingmaker.Blueprints.Items.Ecnchantments.BlueprintArmorEnchantment");
        public static BlueprintType BookPage { get; } = new BlueprintType("", "Kingmaker.DialogSystem.Blueprints.BlueprintBookPage");
        public static BlueprintType Buff { get; } = new BlueprintType("", "Kingmaker.UnitLogic.Buffs.Blueprints.BlueprintBuff");
        public static BlueprintType Cue { get; } = new BlueprintType("", "Kingmaker.DialogSystem.Blueprints.BlueprintCue");
        public static BlueprintType Feature { get; } = new BlueprintType("", "Kingmaker.Blueprints.Classes.BlueprintFeature");
        public static BlueprintType FeatureSelection { get; } = new BlueprintType("", "Kingmaker.Blueprints.Classes.Selection.BlueprintFeatureSelection");
        public static BlueprintType Ingredient { get; } = new BlueprintType("Ingredient", BlueprintTypeCategory.Item, "Kingmaker.Craft.BlueprintIngredient");
        public static BlueprintType Item { get; } = new BlueprintType("Other", BlueprintTypeCategory.Item, "Kingmaker.Blueprints.Items.BlueprintItem");
        public static BlueprintType ItemArmor { get; } = new BlueprintType("Armor", BlueprintTypeCategory.Item, "Kingmaker.Blueprints.Items.Armors.BlueprintItemArmor");
        public static BlueprintType ItemEquipmentBelt { get; } = new BlueprintType("Belt", BlueprintTypeCategory.Item, "Kingmaker.Blueprints.Items.Equipment.BlueprintItemEquipmentBelt");
        public static BlueprintType ItemEquipmentFeet { get; } = new BlueprintType("Feet", BlueprintTypeCategory.Item, "Kingmaker.Blueprints.Items.Equipment.BlueprintItemEquipmentFeet");
        public static BlueprintType ItemEquipmentGlasses { get; } = new BlueprintType("Glasses", BlueprintTypeCategory.Item, "Kingmaker.Blueprints.Items.Equipment.BlueprintItemEquipmentGlasses");
        public static BlueprintType ItemEquipmentGloves { get; } = new BlueprintType("Gloves", BlueprintTypeCategory.Item, "Kingmaker.Blueprints.Items.Equipment.BlueprintItemEquipmentGloves");
        public static BlueprintType ItemEquipmentHead { get; } = new BlueprintType("Head", BlueprintTypeCategory.Item, "Kingmaker.Blueprints.Items.Equipment.BlueprintItemEquipmentHead");
        public static BlueprintType ItemEquipmentNeck { get; } = new BlueprintType("Neck", BlueprintTypeCategory.Item, "Kingmaker.Blueprints.Items.Equipment.BlueprintItemEquipmentNeck");
        public static BlueprintType ItemEquipmentRing { get; } = new BlueprintType("Ring", BlueprintTypeCategory.Item, "Kingmaker.Blueprints.Items.Equipment.BlueprintItemEquipmentRing");
        public static BlueprintType ItemEquipmentShirt { get; } = new BlueprintType("Shirt", BlueprintTypeCategory.Item, "Kingmaker.Blueprints.Items.Equipment.BlueprintItemEquipmentShirt");
        public static BlueprintType ItemEquipmentShoulders { get; } = new BlueprintType("Shoulders", BlueprintTypeCategory.Item, "Kingmaker.Blueprints.Items.Equipment.BlueprintItemEquipmentShoulders");
        public static BlueprintType ItemEquipmentUsable { get; } = new BlueprintType("Usable", BlueprintTypeCategory.Item, "Kingmaker.Blueprints.Items.Equipment.BlueprintItemEquipmentUsable");
        public static BlueprintType ItemEquipmentWrist { get; } = new BlueprintType("Wrist", BlueprintTypeCategory.Item, "Kingmaker.Blueprints.Items.Equipment.BlueprintItemEquipmentWrist");
        public static BlueprintType ItemKey { get; } = new BlueprintType("Key", BlueprintTypeCategory.Item, "Kingmaker.Blueprints.Items.BlueprintItemKey");
        public static BlueprintType ItemNote { get; } = new BlueprintType("Note", BlueprintTypeCategory.Item, "Kingmaker.Blueprints.Items.BlueprintItemNote");
        public static BlueprintType ItemShield { get; } = new BlueprintType("Shield", BlueprintTypeCategory.Item, "Kingmaker.Blueprints.Items.Shields.BlueprintItemShield");
        public static BlueprintType ItemThiefTool { get; } = new BlueprintType("Thief Tool", BlueprintTypeCategory.Item, "Kingmaker.Blueprints.Items.BlueprintItemThiefTool");
        public static BlueprintType ItemWeapon { get; } = new BlueprintType("Weapon", BlueprintTypeCategory.Item, "Kingmaker.Blueprints.Items.Weapons.BlueprintItemWeapon");
        public static BlueprintType Portrait { get; } = new BlueprintType("", "Kingmaker.Blueprints.BlueprintPortrait");
        public static BlueprintType RaceVisualPreset { get; } = new BlueprintType("", "Kingmaker.Blueprints.CharGen.BlueprintRaceVisualPreset");
        public static BlueprintType Unit { get; } = new BlueprintType("", "Kingmaker.Blueprints.BlueprintUnit");
        public static BlueprintType UnitAsksList { get; } = new BlueprintType("", "Kingmaker.Visual.Sound.BlueprintUnitAsksList");
        public static BlueprintType UnlockableFlag { get; } = new BlueprintType("", "Kingmaker.Blueprints.BlueprintUnlockableFlag");
        public static BlueprintType WeaponEnchantment { get; } = new BlueprintType("", "Kingmaker.Blueprints.Items.Ecnchantments.BlueprintWeaponEnchantment");

        protected static readonly IReadOnlyDictionary<BlueprintTypeId, BlueprintType> CommonIds =
            new Dictionary<BlueprintTypeId, BlueprintType> {
                [BlueprintTypeId.UnitAsksList] = UnitAsksList,
                [BlueprintTypeId.Portrait] = Portrait,
                [BlueprintTypeId.Ability] = Ability,
                [BlueprintTypeId.Item] = Item,
                [BlueprintTypeId.ItemEquipmentHead] = ItemEquipmentHead,
                [BlueprintTypeId.ItemEquipmentNeck] = ItemEquipmentNeck,
                [BlueprintTypeId.ItemEquipmentGlasses] = ItemEquipmentGlasses,
                [BlueprintTypeId.ItemArmor] = ItemArmor,
                [BlueprintTypeId.ItemEquipmentShoulders] = ItemEquipmentShoulders,
                [BlueprintTypeId.ItemEquipmentShirt] = ItemEquipmentShirt,
                [BlueprintTypeId.ItemEquipmentRing] = ItemEquipmentRing,
                [BlueprintTypeId.ItemEquipmentBelt] = ItemEquipmentBelt,
                [BlueprintTypeId.ItemEquipmentGloves] = ItemEquipmentGloves,
                [BlueprintTypeId.ItemEquipmentWrist] = ItemEquipmentWrist,
                [BlueprintTypeId.ItemEquipmentFeet] = ItemEquipmentFeet,
                [BlueprintTypeId.ItemWeapon] = ItemWeapon,
                [BlueprintTypeId.ItemShield] = ItemShield,
                [BlueprintTypeId.ItemEquipmentUsable] = ItemEquipmentUsable,
                [BlueprintTypeId.Feature] = Feature,
                [BlueprintTypeId.UnlockableFlag] = UnlockableFlag,
                [BlueprintTypeId.RaceVisualPreset] = RaceVisualPreset,
                [BlueprintTypeId.Unit] = Unit,
                [BlueprintTypeId.AbilityResource] = AbilityResource,
            };

        internal static readonly IReadOnlyDictionary<string, BlueprintType> CommonTypes =
            CommonIds.Values.Concat(new[] {
                Answer, ArmorEnchantment, BookPage, Buff, Cue, FeatureSelection, Ingredient,
                ItemKey, ItemNote, ItemThiefTool, WeaponEnchantment
            }).ToDictionary(type => type.FullName);
    }
}
