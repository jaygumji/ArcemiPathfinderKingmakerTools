using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHInventoryModel : IGameInventoryModel, IGameItemSection
    {
        private readonly InventoryItem[] _items;
        private readonly GameModelCollectionWriter<IGameItemEntry> _writer;
        private readonly HashSet<string> _equipped = new(StringComparer.Ordinal);
        private readonly List<(InventoryItem Item, W40KDHItemTemplate Template, string FactId)> _added = new();
        private readonly Dictionary<string, W40KDHItemTemplate> _templates = new(StringComparer.OrdinalIgnoreCase);
        private bool _collectionChanged;
        private readonly W40KDHOwlRemovals _removals;
        private readonly IGameResourcesProvider _resources;
        internal OwlRecordList Records { get; }
        private readonly Dictionary<string, IGameItemEntry> _itemsById;

        public W40KDHInventoryModel(string name, W40KDHInventoryData data, IGameResourcesProvider resources, bool writable,
            IReadOnlyDictionary<string, OwlWritableType> types = null, W40KDHOwlRemovals removals = null)
        {
            _resources = resources;
            _removals = removals;
            Name = name;
            Records = writable ? data?.Records : null;
            IsSupported = data is not null;
            Sections = IsSupported ? new IGameItemSection[] { this } : Array.Empty<IGameItemSection>();
            _items = data is null ? Array.Empty<InventoryItem>() : CreateItems(data, resources, writable);
            _itemsById = _items.Where(item => item.UniqueId.HasValue()).GroupBy(item => item.UniqueId, StringComparer.Ordinal)
                .Where(group => group.Count() == 1)
                .ToDictionary(group => group.Key, group => (IGameItemEntry)group.Single(), StringComparer.Ordinal);
            var writer = GameModelCollectionWriter<IGameItemEntry>.ReadOnly;
            if (Records is not null) {
                var provider = resources.Blueprints as W40KDHBlueprintProvider;
                foreach (var template in data.Items.Select(item => item.Template).OfType<W40KDHItemTemplate>()
                    .Where(template => W40KDHOwlItemWriter.Supports(types, template))
                    .GroupBy(template => template.Blueprint, StringComparer.OrdinalIgnoreCase)
                    .Select(group => group.MaxBy(template => template.Charges) with {
                        Stackable = group.Any(template => template.Stackable)
                    })) {
                    var rules = provider?.ItemRules(template.Blueprint);
                    _templates.TryAdd(template.Blueprint, rules == null ? template : template with {
                        Stackable = data.ForceStackable || rules.Stackable,
                        Charges = rules.Charges
                    });
                }
                var addable = provider?.AddableItems ?? Array.Empty<BlueprintMetadataEntry>();
                foreach (var metadata in addable) {
                    var blueprintType = W40KDHBlueprintProvider.GetRuntimeType(metadata);
                    var itemType = W40KDHOwlItemWriter.GetItemType(blueprintType);
                    var rules = provider.ItemRules(metadata.Guid);
                    var template = new W40KDHItemTemplate(metadata.Guid, blueprintType, itemType, rules?.Charges ?? 0,
                        data.ForceStackable || rules?.Stackable == true);
                    if (W40KDHOwlItemWriter.Supports(types, template)) _templates.TryAdd(metadata.Guid, template);
                }
                if (_templates.Count > 0 || _items.Any(CanRemove)) {
                    writer = new W40KDHAdditionWriter<IGameItemEntry>(_ => _catalog, Add, _templates.Count > 0, CanRemove, Remove);
                }
            }
            _catalog = _templates.Values.Select(template => {
                var label = template.ItemType switch {
                    W40KDHOwlItemWriter.SimpleItemType => "General",
                    W40KDHOwlItemWriter.UsableItemType => "Usable",
                    W40KDHOwlItemWriter.ArmorItemType => "Armor",
                    W40KDHOwlItemWriter.WeaponItemType => "Weapon",
                    _ => throw new NotSupportedException()
                };
                var type = new BlueprintType(label, template.ItemType);
                return W40KDHAdditionWriter<IGameItemEntry>.Metadata(template.Blueprint, resources.Blueprints.GetNameOrBlueprint(template.Blueprint), type);
            }).ToArray();
            AddableTypes = _catalog.Select(entry => entry.Type).Distinct().OrderBy(type => type.DisplayName).ToArray();
            _writer = writer;
            Refresh();
        }

        internal void Refresh(IEnumerable<string> equipped = null)
        {
            _equipped.Clear();
            if (equipped is not null) _equipped.UnionWith(equipped);
            var bag = _items.Concat(_added.Select(add => add.Item))
                .Where(item => !_equipped.Contains(item.UniqueId) && _removals?.Removed(item.UniqueId) != true);
            Items = IsSupported ? new GameModelCollection<IGameItemEntry>(bag, _writer) : GameModelCollection<IGameItemEntry>.Empty;
        }

        public string Name { get; }
        public bool IsSupported { get; }
        public IReadOnlyList<IGameItemSection> Sections { get; }
        public IGameModelCollection<IGameItemEntry> Items { get; private set; }
        private readonly IBlueprintMetadataEntry[] _catalog;
        public IReadOnlyList<BlueprintType> AddableTypes { get; }
        internal bool CanEdit => Items.IsAddEnabled || Items.IsRemoveEnabled || _items.Any(item => item.CanEditQuantity || item.CanEditCharges);
        internal bool HasChanges => _items.Any(item => item.HasChanges) || _collectionChanged
            || _added.Any(addition => addition.Item.HasChanges);
        internal bool HasAdditions => _added.Count > 0;

        public IGameItemEntry FindEquipped(object itemRef) => itemRef is string id && _equipped.Contains(id) ? FindInstance(id) : null;

        internal IGameItemEntry FindInstance(string id) => _removals?.Removed(id) != true
            ? _itemsById.GetValueOrDefault(id) : null;

        internal W40KDHItemTemplate Template(IGameItemEntry item) =>
            item is InventoryItem entry ? entry.Template : null;

        private bool CanRemove(IGameItemEntry item) => !_equipped.Contains(item.UniqueId)
            && (_added.Any(entry => entry.Item == item) || _removals?.CanRemove(item.UniqueId) == true);

        private void Remove(IGameItemEntry item)
        {
            if (_added.RemoveAll(entry => entry.Item == item) == 0) _removals.Remove(item.UniqueId);
            else _itemsById.Remove(item.UniqueId);
            _collectionChanged = true;
        }

        public bool CanAddBlueprint(string blueprint) => blueprint is not null && _templates.ContainsKey(blueprint);
        public IEnumerable<IBlueprintMetadataEntry> GetAddableItems(string typeFullName) =>
            string.IsNullOrEmpty(typeFullName) ? _catalog : _catalog.Where(entry => entry.Type.FullName == typeFullName);

        private IGameItemEntry Add(string blueprint)
        {
            if (!CanAddBlueprint(blueprint)) throw new ArgumentException("This item cannot be added to this Dark Heresy save.", nameof(blueprint));
            var template = _templates[blueprint];
            var item = new InventoryItem(new W40KDHItem(Guid.NewGuid().ToString("N"), template.Blueprint, template.ItemType,
                1, null, template.Charges, null, template), _items.Length + _added.Count, _resources, template.Stackable, template.Charges > 0,
                template.Stackable, template.Charges > 0);
            _collectionChanged = true;
            _itemsById.Add(item.UniqueId, item);
            _added.Add((item, template, Guid.NewGuid().ToString("N")));
            return item;
        }

        internal byte[][] CreateAdditions(W40KDHOwlFeatureWriter writer) => _added.Select(addition =>
            W40KDHOwlItemWriter.Create(writer, addition.Template, addition.Item.UniqueId, addition.FactId,
                addition.Item.Count, addition.Item.Charges)).ToArray();

        internal void VerifyAdditions(W40KDHInventoryData data)
        {
            foreach (var (item, _, _) in _added) {
                if (data?.Items.SingleOrDefault(candidate => candidate.Id == item.UniqueId) is not { } reopened
                    || reopened.Blueprint != item.Blueprint || reopened.Type != item.ItemType
                    || reopened.Count != item.Count || reopened.Charges != item.Charges) {
                    throw new InvalidDataException("The new OWL item did not round-trip.");
                }
            }
        }

        internal void WriteTo(byte[] entry)
        {
            foreach (var item in _items) item.WriteTo(entry);
        }

        internal void AcceptChanges()
        {
            foreach (var item in _items) item.AcceptChanges();
            foreach (var addition in _added) addition.Item.AcceptChanges();
            _collectionChanged = false;
        }

        private static InventoryItem[] CreateItems(W40KDHInventoryData data, IGameResourcesProvider resources, bool writable)
        {
            // A saved stack establishes stackability in this collection, whose rules can override the blueprint.
            var stackedBlueprints = data.Items.Where(item => item.Count > 1 && item.Blueprint.HasValue())
                .Select(item => item.Blueprint).ToHashSet(StringComparer.OrdinalIgnoreCase);
            // OWL stores a Charges field even for items that never spend charges.
            var chargedBlueprints = data.Items.Where(item => item.Charges > 0 && item.Blueprint.HasValue())
                .Select(item => item.Blueprint).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var sharedOffsets = data.Items.SelectMany(item => new[] { item.CountOffset, item.ChargesOffset })
                .Where(offset => offset.HasValue).GroupBy(offset => offset.Value)
                .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();

            return data.Items.Select((item, index) => {
                var rules = (resources.Blueprints as W40KDHBlueprintProvider)?.ItemRules(item.Blueprint);
                var stackable = data.ForceStackable || (rules?.Stackable ?? stackedBlueprints.Contains(item.Blueprint));
                var chargeable = item.Charges.HasValue && (rules != null ? rules.Charges > 0
                    : item.Charges > 0 || chargedBlueprints.Contains(item.Blueprint));
                var canEditQuantity = writable && stackable && item.Count > 0
                    && item.CountOffset is int countOffset && !sharedOffsets.Contains(countOffset);
                var canEditCharges = writable && chargeable && item.Count > 0 && item.Charges >= 0
                    && item.ChargesOffset is int chargesOffset && !sharedOffsets.Contains(chargesOffset);
                return new InventoryItem(item, index, resources, stackable, chargeable, canEditQuantity, canEditCharges);
            }).ToArray();
        }

        private sealed class InventoryItem : IGameItemEntry
        {
            private readonly W40KDHItem _item;
            private int _count;
            private int _savedCount;
            private int _charges;
            private int _savedCharges;

            public InventoryItem(W40KDHItem item, int index, IGameResourcesProvider resources, bool stackable, bool chargeable,
                bool canEditQuantity, bool canEditCharges)
            {
                _item = item;
                Index = index;
                const string itemEntityPrefix = "ItemEntity";
                var typeName = item.Type[(item.Type.LastIndexOf('.') + 1)..];
                if (typeName.IStart(itemEntityPrefix)) {
                    typeName = typeName[itemEntityPrefix.Length..];
                }
                Type = typeName.AsDisplayable().OrIfEmpty("Item");
                Name = Blueprint.HasValue() ? resources.Blueprints.GetNameOrBlueprint(Blueprint) : Type;
                IsStackable = stackable && item.Count.HasValue;
                CanEditQuantity = canEditQuantity;
                IsChargable = chargeable;
                CanEditCharges = canEditCharges;
                _savedCount = _count = item.Count.GetValueOrDefault();
                _savedCharges = _charges = item.Charges.GetValueOrDefault();
            }

            public string Name { get; }
            public string Blueprint => _item.Blueprint;
            public string UniqueId => _item.Id;
            public string Type { get; }
            internal string ItemType => _item.Type;
            internal W40KDHItemTemplate Template => _item.Template;
            public string Description => string.Empty;
            public int Index { get; }
            public bool IsChargable { get; }
            public bool CanEditCharges { get; }
            public int? MinimumCharges => 1;
            public int Charges
            {
                get => _charges;
                set {
                    if (!CanEditCharges) throw new NotSupportedException();
                    if (value < MinimumCharges) throw new ArgumentOutOfRangeException(nameof(value));
                    _charges = value;
                }
            }
            public bool IsStackable { get; }
            public bool CanEditQuantity { get; }
            public int? MinimumCount => 1;
            public int Count
            {
                get => _count;
                set {
                    if (!CanEditQuantity) throw new NotSupportedException();
                    if (value < MinimumCount) throw new ArgumentOutOfRangeException(nameof(value));
                    _count = value;
                }
            }
            public bool CanEdit => false;
            public string IconUrl => null;
            public bool IsLocked { get => true; set => throw new NotSupportedException(); }
            public bool HasChanges => _count != _savedCount || _charges != _savedCharges;

            public void WriteTo(byte[] entry)
            {
                if (CanEditQuantity && _count != _item.Count) {
                    WriteField(entry, _item.CountOffset.Value, _item.Count.Value, _count, "stack size");
                }
                if (CanEditCharges && _charges != _item.Charges) {
                    WriteField(entry, _item.ChargesOffset.Value, _item.Charges.Value, _charges, "charges");
                }
            }

            private void WriteField(byte[] entry, int offset, int original, int value, string fieldName)
            {
                var field = entry.AsSpan(offset, sizeof(int));
                if (BinaryPrimitives.ReadInt32LittleEndian(field) != original) {
                    throw new InvalidDataException($"The OWL {fieldName} for {Name} differs from the value originally read.");
                }
                BinaryPrimitives.WriteInt32LittleEndian(field, value);
            }

            public void AcceptChanges()
            {
                _savedCount = _count;
                _savedCharges = _charges;
            }
        }
    }
}
