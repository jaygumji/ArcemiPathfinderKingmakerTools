using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed record OwlSlotField(OwlFieldRange Reference, OwlFieldRange[] Parents, W40KDHOwlScalar<bool> Active)
    {
        public bool Valid(byte[] bytes, string id, OwlFieldRange scene)
        {
            if (Reference.Length < 9 || bytes[Reference.PayloadOffset] != 2 || Active.Offset <= Reference.End
                || Active.Offset >= Parents[0].End) return false;
            var inner = Reference;
            foreach (var outer in Parents.Append(scene)) {
                if (inner.LengthOffset <= outer.PayloadOffset || inner.End > outer.End) return false;
                inner = outer;
            }
            return bytes.AsSpan(Reference.PayloadOffset + 9, Reference.Length - 9).SequenceEqual(W40KDHOwlWriter.EncodeString(id));
        }

        public static byte[] WithId(byte[] bytes, OwlFieldRange field, string id)
        {
            var value = W40KDHOwlWriter.EncodeString(id);
            var result = new byte[9 + value.Length];
            bytes.AsSpan(field.PayloadOffset, 8).CopyTo(result);
            result[8] = checked((byte)value.Length);
            value.CopyTo(result, 9);
            return result;
        }
    }

    internal sealed record OwlGearFields(OwlFieldRange Owner, string Wielder, OwlFieldRange Effects, int Count, int IndexOffset)
    {
        public List<int> Links { get; } = new();

        public static OwlGearFields Read(byte[] bytes, OwlFieldRange owner, OwlFieldRange effects, W40KDHOwlScalar<int>? index,
            HashSet<uint> emptyEffects)
        {
            if (bytes is null || owner is null || owner.Length is not (12 or 45) || bytes[owner.PayloadOffset] != 2
                || effects is null || index is null) return null;
            var id = owner.Length == 12 ? null : Encoding.ASCII.GetString(bytes, owner.PayloadOffset + 13, 32);
            if (!bytes.AsSpan(owner.PayloadOffset + 9, owner.Length - 9).SequenceEqual(W40KDHOwlWriter.EncodeString(id))) return null;
            // The game can reuse one empty array across several items.
            var payload = bytes.AsSpan(effects.PayloadOffset, effects.Length);
            var count = -1;
            if (payload is [0] || payload.Length == 5 && payload[0] == 1
                && emptyEffects.Contains(BinaryPrimitives.ReadUInt32LittleEndian(payload[1..]))) {
                count = 0;
            }
            else if (payload.Length >= 11 && payload[0] == 2) {
                count = BinaryPrimitives.ReadInt32LittleEndian(payload[7..]);
                if (payload.Length == 11 && count == 0) emptyEffects.Add(BinaryPrimitives.ReadUInt32LittleEndian(payload[1..]));
            }
            return new OwlGearFields(owner, id, effects, count, index.Value.Offset);
        }

        public bool CanDetach(byte[] bytes, W40KDHParsedUnitStats unit, Dictionary<uint, List<int>> references, int typeCount)
        {
            if (Count < 0) return false;
            if (Count == 0) return Effects.Length is 1 or 5 or 11;
            // Equipped effects live inside the item. The wearer's fact list contains references to them.
            // Never drop a definition used elsewhere, including inside fields the editor does not decode.
            for (var i = Effects.PayloadOffset + 11; i <= Effects.End - 7; i++) {
                if (bytes[i] != 2) continue;
                var type = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(i + 5));
                if (type <= 13 || type >= typeCount) continue;
                var id = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i + 1));
                if (!references.TryGetValue(id, out var offsets)) continue;
                foreach (var offset in offsets) {
                    if (offset >= Effects.PayloadOffset && offset < Effects.End) continue;
                    if (!unit.FactReferences.TryGetValue(offset, out var target) || target != id) {
                        // Consecutive numeric fields (e.g. Vector3) can resemble a reference to ID 2054.
                        if (offset >= 8 && offset + 16 <= bytes.Length && bytes[offset - 8] == 0
                            && bytes[offset - 7] == 6 && bytes[offset - 6] == 8 && bytes[offset - 5] == 0
                            && bytes[offset + 1] == 6 && bytes[offset + 2] == 8 && bytes[offset + 3] == 0
                            && bytes[offset + 8] == 2 && bytes[offset + 9] == 6 && bytes[offset + 11] == 0) continue;
                        return false;
                    }
                    Links.Add(offset);
                }
            }
            return Links.Count == Count && Links.Distinct().Count() == Count;
        }
    }

    internal sealed class W40KDHEquipment
    {
        private readonly W40KDHInventoryModel _inventory;
        private readonly W40KDHOwlRemovals _removals;
        private readonly Action<W40KDHParsedUnitStats> _refresh;
        private readonly Dictionary<string, W40KDHItem> _items;
        private readonly List<SlotEditor> _editors = new();
        private readonly HashSet<string> _reserved = new(StringComparer.Ordinal);

        public W40KDHEquipment(W40KDHPartyData party, W40KDHInventoryModel inventory, W40KDHOwlRemovals removals,
            byte[] bytes, bool writable, Action<W40KDHParsedUnitStats> refresh)
        {
            _inventory = inventory;
            _removals = removals;
            _refresh = refresh;
            _items = (party.Inventory?.Items ?? Array.Empty<W40KDHItem>()).Where(item => item.Id.HasValue())
                .GroupBy(item => item.Id).Where(group => group.Count() == 1).ToDictionary(group => group.Key, group => group.Single());
            foreach (var item in _items.Values.Where(item => item.Gear?.Wielder is not null)) _reserved.Add(item.Id);
            var slots = party.Units.SelectMany(unit => unit.Body.Slots.Select(slot => (unit, slot))).ToArray();
            var counts = slots.Where(pair => pair.slot.ItemId is not null).GroupBy(pair => pair.slot.ItemId)
                .ToDictionary(group => group.Key, group => group.Count());
            foreach (var (unit, slot) in slots) {
                var id = slot.ItemId;
                if (!writable || party.Inventory?.Records is null || party.Scene is null || party.WritableFeatureTypes is null
                    || !(unit.IsMainCharacter || unit.IsCompanion) || unit.FactList is null || !unit.EntityId.HasValue()
                    || slot.Field?.Valid(bytes, id, party.Scene) != true
                    || id is not null && (counts[id] != 1 || !_removals.CanDetach(id))) {
                    if (id is not null) _reserved.Add(id);
                    continue;
                }
                if (id is not null) _reserved.Remove(id);
                var editor = new SlotEditor(this, unit, slot);
                slot.Editor = editor;
                _editors.Add(editor);
            }
            RefreshInventory();
        }

        private void RefreshInventory() => _inventory.Refresh(_reserved.Concat(_editors.Select(editor => editor.Slot.ItemId).OfType<string>()));
        public bool HasChanges { get; private set; }
        public bool HasEdits => _editors.Any(editor => editor.Changed);
        public void AcceptChanges() => HasChanges = false;

        private sealed class SlotEditor(W40KDHEquipment equipment, W40KDHParsedUnitStats unit, W40KDHGameUnitEquippedEntry slot)
            : IGameEquipmentEditor
        {
            public W40KDHParsedUnitStats Unit => unit;
            public W40KDHGameUnitEquippedEntry Slot => slot;
            public bool Changed => slot.ItemId != slot.OriginalId;
            public IEnumerable<IGameItemEntry> AvailableItems => equipment._inventory.Items.Where(item => equipment.Matches(slot, item));

            public bool TryEquip(IGameItemEntry item)
            {
                if (item is null || !AvailableItems.Contains(item)) return false;
                Set(item.UniqueId);
                return true;
            }

            public bool TryUnequip()
            {
                if (slot.ItemId is null) return false;
                Set(null);
                return true;
            }

            private void Set(string id)
            {
                slot.ItemId = id;
                if (slot.OriginalId is not null) equipment._removals.Detach(slot.OriginalId, Changed);
                equipment.HasChanges = true;
                equipment.RefreshInventory();
                equipment._refresh(unit);
            }
        }

        private bool Matches(W40KDHGameUnitEquippedEntry slot, IGameItemEntry item)
        {
            if (item.Count != 1 || _inventory.Template(item) is not { } template) return false;
            if (item != _inventory.FindInstance(item.UniqueId)) return false;
            if (_items.TryGetValue(item.UniqueId, out var original)
                && (original.Record is null || original.Gear is null || original.Gear.Count != 0 && !_removals.CanDetach(item.UniqueId))) return false;
            var name = slot.Slot;
            if (name.StartsWith("Quick", StringComparison.Ordinal)) return template.ItemType == W40KDHOwlItemWriter.UsableItemType;
            if (name.StartsWith("Primary", StringComparison.Ordinal) || name.StartsWith("Secondary", StringComparison.Ordinal))
                return template.ItemType == W40KDHOwlItemWriter.WeaponItemType;
            if (name == "Armor") return template.ItemType == W40KDHOwlItemWriter.ArmorItemType;
            if (name is "Ring1" or "Ring2") name = "Ring";
            return template.BlueprintType == "Kingmaker.Blueprints.Items.Equipment.BlueprintItemEquipment" + name;
        }

        public OwlListEdit Stage(byte[] bytes, Dictionary<OwlRecordList, OwlListEdit> edits)
        {
            var slots = new OwlListEdit();
            var growth = new Dictionary<OwlFieldRange, int>();
            foreach (var editor in _editors.Where(editor => editor.Changed)) {
                var slot = editor.Slot;
                var field = slot.Field;
                var reference = OwlSlotField.WithId(bytes, field.Reference, slot.ItemId);
                slots.Replace(field.Reference, reference);
                // ItemSlot.PostLoad calls UpdateActive. A false-to-true transition lets the game
                // assign the wielder and create equipment effects from the current blueprints.
                if (slot.ItemId is not null) bytes[field.Active.Offset] = 0;
                foreach (var parent in field.Parents) {
                    growth[parent] = growth.GetValueOrDefault(parent) + reference.Length - field.Reference.Length;
                }
                if (slot.OriginalId is { } oldId) {
                    var item = _items[oldId];
                    var gear = item.Gear;
                    var inventory = Edit(item.Record.List);
                    inventory.Replace(gear.Owner, OwlSlotField.WithId(bytes, gear.Owner, null));
                    if (gear.Count > 0) {
                        var empty = bytes.AsSpan(gear.Effects.PayloadOffset, 11).ToArray();
                        empty.AsSpan(7).Clear();
                        inventory.Replace(gear.Effects, empty);
                    }
                    foreach (var link in gear.Links) {
                        var facts = Edit(editor.Unit.FactList);
                        facts.Removed++;
                        facts.Changes.Add((link, link + 5, Array.Empty<byte>()));
                    }
                }
                if (slot.ItemId is { } id && _items.TryGetValue(id, out var equipped)) {
                    BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(equipped.Gear.IndexOffset), -1);
                }
            }
            foreach (var field in growth.Keys.OrderBy(field => field.Length).ToArray()) {
                var prefix = W40KDHOwlWriter.Length(checked(field.Length + growth[field]));
                slots.Changes.Add((field.LengthOffset, field.PayloadOffset, prefix));
                var delta = prefix.Length - field.PrefixLength;
                if (delta == 0) continue;
                foreach (var parent in growth.Keys.Where(parent => parent.PayloadOffset < field.LengthOffset && parent.End >= field.End).ToArray()) {
                    growth[parent] += delta;
                }
            }
            return slots;

            OwlListEdit Edit(OwlRecordList list)
            {
                if (!edits.TryGetValue(list, out var edit)) edits.Add(list, edit = new OwlListEdit());
                return edit;
            }
        }

        public void Verify(W40KDHPartyData reopened)
        {
            foreach (var edit in _editors.Where(editor => editor.Changed)) {
                var unit = reopened.Units.Single(candidate => candidate.EntityId == edit.Unit.EntityId);
                var slot = unit.Body.Slots.Single(candidate => candidate.Slot == edit.Slot.Slot);
                if (slot.ItemId != edit.Slot.ItemId || slot.ItemId is not null && (slot.Field.Active.Value
                    || !reopened.Inventory.Items.Any(item => item.Id == slot.ItemId && item.Gear is { Wielder: null, Count: 0 }))) {
                    throw new InvalidDataException("The equipment assignment did not round-trip.");
                }
                if (edit.Slot.OriginalId is { } oldId && !reopened.Inventory.Items.Any(item => item.Id == oldId
                    && item.Gear is { Wielder: null, Count: 0 })) {
                    throw new InvalidDataException("The unequipped item retained a saved owner or equipment effects.");
                }
            }
        }
    }
}
