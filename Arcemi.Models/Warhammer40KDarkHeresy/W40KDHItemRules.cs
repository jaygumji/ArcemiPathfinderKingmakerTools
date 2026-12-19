using System;
using System.Buffers.Binary;
using System.Text;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed record W40KDHItemRules(bool Stackable, int Charges)
    {
        // The variable-length component block precedes the common BlueprintItem fields.
        // Match the localized name, description, icon and three optional texts before
        // reading m_NotStackable. Validate the rest of the block even on simple items.
        public static W40KDHItemRules Read(ReadOnlySpan<byte> data, string type, W40KDHBlueprintProvider provider)
        {
            bool equipment = type.Contains(".Equipment.", StringComparison.Ordinal)
                || W40KDHOwlItemWriter.GetItemType(type) is W40KDHOwlItemWriter.WeaponItemType or W40KDHOwlItemWriter.ArmorItemType;
            for (int start = 26; start < data.Length - 33; start++) {
                int i = start;
                if (!SkipText(data, ref i) || !SkipText(data, ref i) || i + 4 >= data.Length) {
                    continue;
                }
                i += 4;
                if (!SkipText(data, ref i) || !SkipText(data, ref i) || !SkipText(data, ref i)
                    || i + 25 >= data.Length || data[i] > 1 || (uint)Int(data, i + 5) > 32
                    || (uint)Int(data, i + 9) > 6 || (uint)Int(data, i + 13) > 255 || data[i + 17] > 1) {
                    continue;
                }
                bool stackable = data[i] == 0;
                i += 22;
                if (!SkipSound(data, ref i) || !SkipSound(data, ref i) || i >= data.Length || data[i++] > 1) {
                    continue;
                }
                if (!equipment) {
                    if (type != W40KDHOwlItemWriter.SimpleBlueprintType || i < data.Length && i + 34 + data[i] == data.Length) {
                        return new(stackable, 0);
                    }
                    continue;
                }
                // BlueprintItemEquipment stores SpendCharges and Charges even on gear
                // without an ability. ItemEntity.OnInitialize requires both conditions.
                if (i + 17 > data.Length || data[i] > 1 || (uint)Int(data, i + 1) > 255
                    || data[i + 5] > 1 || data[i + 6] > 1 || data[i + 7] > 1 || data[i + 8] is not (0 or 32)) {
                    continue;
                }
                int ramp = i + 9 + data[i + 8];
                if (ramp + 8 > data.Length || Int(data, ramp) != 0 || Int(data, ramp + 4) is < -1 or > 255) {
                    continue;
                }
                bool spends = data[i] == 1 && (GrantsAbility(data[..start], provider)
                    || type == "Kingmaker.Blueprints.Items.Weapons.BlueprintItemWeapon" && HasWeaponAbility(data[(ramp + 8)..], provider));
                return new(stackable, spends ? Int(data, i + 1) : 0);
            }
            return null;
        }

        private static int Int(ReadOnlySpan<byte> data, int index) => BinaryPrimitives.ReadInt32LittleEndian(data[index..]);

        private static bool SkipText(ReadOnlySpan<byte> data, ref int index)
        {
            if (index >= data.Length) return false;
            int length = data[index++];
            if (length == 0) return true;
            if (length != 36 || index + length > data.Length || !System.Buffers.Text.Utf8Parser.TryParse(data.Slice(index, length), out Guid _, out _, 'D')) return false;
            index += length;
            return true;
        }

        private static bool SkipSound(ReadOnlySpan<byte> data, ref int index)
        {
            if (index >= data.Length) return false;
            int length = data[index++];
            if (length > 100 || index + length > data.Length) return false;
            foreach (byte value in data.Slice(index, length)) {
                if (!char.IsAsciiLetterOrDigit((char)value) && value != '_' && value != ' ') return false;
            }
            index += length;
            return true;
        }

        private static bool GrantsAbility(ReadOnlySpan<byte> data, W40KDHBlueprintProvider provider)
        {
            ReadOnlySpan<byte> marker = "$AddFactToEquipmentWielder$"u8;
            int offset;
            while ((offset = data.IndexOf(marker)) >= 0) {
                data = data[(offset + marker.Length)..];
                // Component name GUID, component flags, then the fact reference.
                if (data.Length >= 75 && IsAbility(data[42..], provider)) return true;
            }
            return false;
        }

        private static bool HasWeaponAbility(ReadOnlySpan<byte> data, W40KDHBlueprintProvider provider)
        {
            // BlueprintItemEquipmentHand has four fixed fields and five sound names.
            // Only the five weapon slots count. An attack of opportunity is separate.
            int i = 16;
            for (int sound = 0; sound < 5; sound++) {
                if (!SkipSound(data, ref i)) {
                    return false;
                }
            }
            i += 8; // ProgressionType and PowerLevel
            if (!SkipModifiers(data, ref i)) {
                return false;
            }
            for (int slot = 0; slot < 5 && i + 37 <= data.Length; slot++) {
                int type = Int(data, i);
                i += 4;
                if (type is -1 or 1 or 2 or 3 && IsAbility(data[i..], provider)) {
                    return true;
                }
                if (!SkipReference(data, ref i) || !SkipReference(data, ref i)) {
                    return false;
                }
                i += 12; // Animation, RPM and modifier override
                if (!SkipModifiers(data, ref i)) {
                    return false;
                }
                i += 4; // AP
            }
            return false;
        }

        private static bool SkipModifiers(ReadOnlySpan<byte> data, ref int index)
        {
            if (index + 4 > data.Length) {
                return false;
            }
            int count = Int(data, index);
            index += 4;
            if ((uint)count > data.Length - index) {
                return false;
            }
            for (int n = 0; n < count; n++) {
                if (!SkipReference(data, ref index)) {
                    return false;
                }
            }
            return true;
        }

        private static bool SkipReference(ReadOnlySpan<byte> data, ref int index)
        {
            if (index >= data.Length || data[index] is not (0 or 32)) {
                return false;
            }
            index += 1 + data[index];
            return index <= data.Length;
        }

        private static bool IsAbility(ReadOnlySpan<byte> data, W40KDHBlueprintProvider provider) =>
            data[0] == 32 && provider.TryGet(Encoding.ASCII.GetString(data.Slice(1, 32)), out var entry)
            && entry is BlueprintMetadataEntry metadata && W40KDHBlueprintProvider.GetRuntimeType(metadata) is
                "Kingmaker.UnitLogic.Abilities.Blueprints.BlueprintAbility" or "Kingmaker.UnitLogic.ActivatableAbilities.BlueprintActivatableAbility";
    }
}
