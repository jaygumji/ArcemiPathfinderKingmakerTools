using System.Collections.Generic;

namespace Arcemi.Models
{
    public class BlueprintType
    {
        public BlueprintType(string displayName, string fullName)
            : this(displayName, BlueprintTypeCategory.NotSet, fullName)
        {
        }

        public BlueprintType(string displayName, BlueprintTypeCategory category, string fullName)
        {
            FullName = fullName;
            DisplayName = displayName;
            Category = category;
        }

        public string FullName { get; }
        public string DisplayName { get; }
        public BlueprintTypeCategory Category { get; }

        public static IReadOnlyList<BlueprintType> AllVendorItems => ItemGroups.Vendor;
        private static class ItemGroups
        {
            internal static readonly IReadOnlyList<BlueprintType> Vendor = new[] {
                PathfinderBlueprintProvider.ItemArmor,
                PathfinderBlueprintProvider.ItemEquipmentBelt,
                PathfinderBlueprintProvider.ItemEquipmentFeet,
                PathfinderBlueprintProvider.ItemEquipmentGlasses,
                PathfinderBlueprintProvider.ItemEquipmentGloves,
                PathfinderBlueprintProvider.ItemEquipmentHead,
                PathfinderBlueprintProvider.Ingredient,
                PathfinderBlueprintProvider.ItemEquipmentNeck,
                PathfinderBlueprintProvider.ItemEquipmentRing,
                PathfinderBlueprintProvider.ItemEquipmentShirt,
                PathfinderBlueprintProvider.ItemEquipmentShoulders,
                PathfinderBlueprintProvider.ItemEquipmentUsable,
                PathfinderBlueprintProvider.ItemEquipmentWrist,
                PathfinderBlueprintProvider.ItemShield,
                PathfinderBlueprintProvider.ItemThiefTool,
                PathfinderBlueprintProvider.ItemWeapon,
                PathfinderBlueprintProvider.Item
            };

            internal static ISet<BlueprintType> ItemAccessories { get; } = new HashSet<BlueprintType> {
                PathfinderBlueprintProvider.ItemEquipmentBelt,
                PathfinderBlueprintProvider.ItemEquipmentFeet,
                PathfinderBlueprintProvider.ItemEquipmentGlasses,
                PathfinderBlueprintProvider.ItemEquipmentGloves,
                PathfinderBlueprintProvider.ItemEquipmentHead,
                PathfinderBlueprintProvider.ItemEquipmentNeck,
                PathfinderBlueprintProvider.ItemEquipmentRing,
                PathfinderBlueprintProvider.ItemEquipmentShirt,
                PathfinderBlueprintProvider.ItemEquipmentShoulders,
                PathfinderBlueprintProvider.ItemEquipmentWrist
            };
        }

        public bool IsItemWeapon => Equals(PathfinderBlueprintProvider.ItemWeapon);
        public bool IsItemArmorOrShield => IsItemArmor || IsItemShield;
        public bool IsItemArmor => Equals(PathfinderBlueprintProvider.ItemArmor);
        public bool IsItemShield => Equals(PathfinderBlueprintProvider.ItemShield);
        public bool IsItemAccessory => ItemGroups.ItemAccessories.Contains(this);
        public bool IsItemIngredient => Equals(PathfinderBlueprintProvider.Ingredient);
        public bool IsItemUsable => Equals(PathfinderBlueprintProvider.ItemEquipmentUsable);
        public bool IsItemNotable => Equals(PathfinderBlueprintProvider.ItemNote);

        public static ItemType GetItemType(string typeFullName)
        {
            if (typeFullName == null || !PathfinderBlueprintProvider.CommonTypes.TryGetValue(typeFullName, out var type)) return ItemType.Simple;
            if (ReferenceEquals(type, PathfinderBlueprintProvider.ItemWeapon)) {
                return ItemType.Weapon;
            }
            if (ReferenceEquals(type, PathfinderBlueprintProvider.ItemShield)) {
                return ItemType.Shield;
            }
            if (ReferenceEquals(type, PathfinderBlueprintProvider.ItemArmor)) {
                return ItemType.Armor;
            }
            if (ReferenceEquals(type, PathfinderBlueprintProvider.ItemEquipmentUsable)) {
                return ItemType.Usable;
            }
            return ItemType.Simple;
        }

        public static bool IsStackableAtVendor(string typeFullName)
        {
            if (string.IsNullOrEmpty(typeFullName)) return false;
            return typeFullName != null && PathfinderBlueprintProvider.CommonTypes.TryGetValue(typeFullName, out var type) && IsStackable(type);
        }

        public static bool IsStackable(BlueprintType type)
        {
            return type.Equals(PathfinderBlueprintProvider.ItemEquipmentUsable)
                || type.Equals(PathfinderBlueprintProvider.Ingredient)
                || type.Equals(PathfinderBlueprintProvider.Item)
                || type.Equals(PathfinderBlueprintProvider.ItemThiefTool);
        }

        public override int GetHashCode()
        {
            return FullName?.GetHashCode() ?? 0;
        }

        public override bool Equals(object obj)
        {
            return obj is BlueprintType other && string.Equals(FullName, other.FullName, System.StringComparison.Ordinal);
        }
    }
}
