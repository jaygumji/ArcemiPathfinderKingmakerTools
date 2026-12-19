using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHFlags(IReadOnlyDictionary<string, W40KDHOwlScalar<int>> original,
        W40KDHFlagLayout layout = null) : IGameFlagEditor
    {
        // Null is locked. Zero is a valid unlocked value.
        private readonly Dictionary<string, int?> _changes = new(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, int?> _saved = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _catalog = new(StringComparer.OrdinalIgnoreCase);
        private List<string[]> _rows;
        private readonly List<string[]> _locked = [];

        public bool HasChanges => _changes.Count != _saved.Count
            || _changes.Any(pair => !_saved.TryGetValue(pair.Key, out int? value) || value != pair.Value);

        public GameDataTable Locked { get; private set; }

        internal IGameFlagEditor Attach(List<string[]> rows, BlueprintProvider provider)
        {
            if (layout == null) {
                return null;
            }
            _rows = rows;
            _catalog.Clear();
            _locked.Clear();
            foreach (var entry in provider.GetEntries(BlueprintTypeId.UnlockableFlag).OfType<BlueprintMetadataEntry>()) {
                if (entry.IsLegacy || !Guid.TryParseExact(entry.Guid, "N", out _)) {
                    continue;
                }
                string[] row = [entry.DisplayName ?? entry.Name, "Not in save", entry.Guid];
                if (_catalog.Add(entry.Guid) && Current(entry.Guid) == null) {
                    _locked.Add(row);
                }
            }
            if (_catalog.Count == 0) {
                return null;
            }
            _locked.Sort(Compare);
            Locked = new GameDataTable(["Name", "State", "Blueprint"], _locked) { CompactColumns = [1, 2], FlagId = row => row[2] };
            return this;
        }

        private static int Compare(string[] a, string[] b) => StringComparer.OrdinalIgnoreCase.Compare(a[0], b[0]);
        private int? Initial(string id) => original.TryGetValue(id, out var scalar) ? scalar.Value : null;
        internal int? Current(string id) => _changes.GetValueOrDefault(id, Initial(id));
        public bool CanChange(string id) => _catalog.Contains(id) && layout.CanRemove(id);
        public bool IsModified(string id) => _changes.ContainsKey(id);
        public void Restore(string id) => Set(id, Initial(id));

        public void SetUnlocked(string id, bool unlocked)
        {
            if (!CanChange(id) || Current(id).HasValue == unlocked) {
                return;
            }
            Set(id, unlocked ? 0 : null);
        }

        private void Set(string id, int? value)
        {
            if (Current(id).HasValue != value.HasValue) {
                if (!CanChange(id)) {
                    return;
                }
                var from = value.HasValue ? _locked : _rows;
                var to = value.HasValue ? _rows : _locked;
                var row = from.Single(r => string.Equals(r[2], id, StringComparison.OrdinalIgnoreCase));
                from.Remove(row);
                row[1] = value?.ToString(CultureInfo.InvariantCulture) ?? "Not in save";
                to.Add(row);
                to.Sort(Compare);
            }
            else if (_rows != null && value.HasValue) {
                _rows.Single(r => string.Equals(r[2], id, StringComparison.OrdinalIgnoreCase))[1] = value.Value.ToString(CultureInfo.InvariantCulture);
            }
            if (value == Initial(id)) {
                _changes.Remove(id);
            }
            else {
                _changes[id] = value;
            }
        }

        public IGameDataInteger Cell(string[] row, int column)
        {
            if (column != 1 || Current(row[2]) == null) {
                return null;
            }
            return GameDataModels.Integer(row[0], row, item => Current(item[2]) ?? 0,
                (item, value) => {
                    if (Current(item[2]).HasValue) {
                        Set(item[2], value);
                        item[1] = value.ToString(CultureInfo.InvariantCulture);
                    }
                }, minValue: int.MinValue);
        }

        public void WriteTo(byte[] player)
        {
            foreach (var (id, value) in _changes) {
                if (!original.TryGetValue(id, out var scalar)) {
                    continue;
                }
                var field = player.AsSpan(scalar.Offset, sizeof(int));
                if (BinaryPrimitives.ReadInt32LittleEndian(field) != scalar.Value) {
                    throw new InvalidDataException($"The OWL flag {id} differs from its original value.");
                }
                if (value.HasValue) {
                    BinaryPrimitives.WriteInt32LittleEndian(field, value.Value);
                }
            }
        }

        public int StageEdits(byte[] player, List<(int Start, int End, byte[] Value)> edits) =>
            layout?.Stage(player, edits, original, _changes) ?? 0;

        public void AcceptChanges() => _saved = new(_changes, StringComparer.OrdinalIgnoreCase);
    }
}
