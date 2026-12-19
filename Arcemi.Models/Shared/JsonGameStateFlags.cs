using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Arcemi.Models
{
    internal sealed class JsonGameStateFlags : IGameFlagEditor
    {
        private readonly ListAccessor<KeyValuePairModel<int>> _items;
        private readonly Dictionary<string, (int Value, int Index)> _original = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, KeyValuePairModel<int>> _current = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _duplicates = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string[]> _rows = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<string[]> _present = [];
        private readonly List<string[]> _absent = [];

        public GameDataTable Locked { get; private set; }

        internal JsonGameStateFlags(ListAccessor<KeyValuePairModel<int>> items)
        {
            _items = items;
            for (int i = 0; i < items.Count; i++) {
                if (items[i]?.Key is string id) {
                    _original.TryAdd(id, (items[i].Value, i));
                }
            }
        }

        // Re-read the accessor on tab entry so edits made by story guides are visible.
        internal GameDataTable Open(BlueprintProvider provider)
        {
            _current.Clear();
            _duplicates.Clear();
            _rows.Clear();
            _present.Clear();
            _absent.Clear();
            foreach (var item in _items) {
                if (item?.Key is not string id) {
                    continue;
                }
                if (!_current.TryAdd(id, item)) {
                    _duplicates.Add(id);
                }
                string[] row = [provider.GetNameOrBlueprint(id), Format(item.Value), id];
                _rows.TryAdd(id, row);
                _present.Add(row);
            }
            var catalogue = provider.GetEntries(BlueprintTypeId.UnlockableFlag);
            foreach (var entry in catalogue) {
                if (entry is not BlueprintMetadataEntry { IsLegacy: true } && !string.IsNullOrWhiteSpace(entry.Id) && !_rows.ContainsKey(entry.Id)) {
                    AddAbsent(entry.Id, entry.DisplayName);
                }
            }
            // Keep removed mod flags restorable even without their blueprint catalogue.
            foreach (string id in _original.Keys) {
                if (!_rows.ContainsKey(id)) {
                    AddAbsent(id, provider.GetNameOrBlueprint(id));
                }
            }
            _present.Sort(Compare);
            _absent.Sort(Compare);
            Locked = new GameDataTable(["Name", "State", "Blueprint"], _absent) {
                CompactColumns = [1, 2],
                FlagId = row => row[2],
                Description = catalogue.Count == 0
                    ? "No flag blueprints loaded. Check the game folder in Settings. Removed flags can still be added again."
                    : "Adding a flag sets it to zero. Related quests and etudes stay unchanged."
            };
            return new GameDataTable(["Name", "Value", "Blueprint"], _present) {
                FlagEditor = this,
                CompactColumns = [1, 2],
                FlagId = row => row[2],
                IntegerCell = Cell,
                Description = "A flag with a value of zero is still in the save. Removing the flag clears its value."
            };
        }

        private void AddAbsent(string id, string name)
        {
            string[] row = [name, "Not in save", id];
            _rows.Add(id, row);
            _absent.Add(row);
        }

        private static string Format(int value) => value.ToString(CultureInfo.InvariantCulture);

        private static int Compare(string[] left, string[] right)
        {
            int order = StringComparer.OrdinalIgnoreCase.Compare(left[0], right[0]);
            return order != 0 ? order : StringComparer.OrdinalIgnoreCase.Compare(left[2], right[2]);
        }

        public bool CanChange(string id) => _rows.ContainsKey(id) && !_duplicates.Contains(id);

        public bool IsModified(string id) => CanChange(id) && (_original.TryGetValue(id, out var original)
            ? !_current.TryGetValue(id, out var item) || item.Value != original.Value
            : _current.ContainsKey(id));

        public void Restore(string id)
        {
            if (IsModified(id)) {
                Set(id, _original.TryGetValue(id, out var original) ? original.Value : null);
            }
        }

        public void SetUnlocked(string id, bool unlocked)
        {
            if (CanChange(id) && _current.ContainsKey(id) != unlocked) {
                Set(id, unlocked ? 0 : null);
            }
        }

        private void Set(string id, int? value)
        {
            var row = _rows[id];
            bool present = _current.TryGetValue(id, out var item);
            if (present != value.HasValue) {
                if (present) {
                    _items.Remove(item);
                    _current.Remove(id);
                }
                else {
                    int index = _items.Count;
                    if (_original.TryGetValue(id, out var original)) {
                        index = _items.TakeWhile(f => f?.Key == null || _original.TryGetValue(f.Key, out var other)
                            && other.Index < original.Index).Count();
                    }
                    item = _items.Insert(index);
                    item.Key = row[2];
                    _current.Add(id, item);
                }
                var destination = present ? _absent : _present;
                (present ? _present : _absent).Remove(row);
                destination.Insert(~destination.BinarySearch(row, Comparer<string[]>.Create(Compare)), row);
            }
            if (value.HasValue) {
                item.Value = value.Value;
            }
            row[1] = value.HasValue ? Format(value.Value) : "Not in save";
        }

        private IGameDataInteger Cell(string[] row, int column)
        {
            string id = row[2];
            if (column != 1 || !CanChange(id) || !_current.TryGetValue(id, out var item)) {
                return null;
            }
            return GameDataModels.Integer(row[0], item, flag => flag.Value, (flag, value) => {
                if (_current.GetValueOrDefault(id) == flag) {
                    Set(id, value);
                }
            }, int.MinValue, int.MaxValue);
        }
    }
}
