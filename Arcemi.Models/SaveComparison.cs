using System;
using System.Collections.Generic;
using System.Linq;

namespace Arcemi.Models
{
    public interface IComparableSave
    {
        SaveSnapshot Snapshot { get; }
    }

    public sealed record SaveValue(string Name, string Value);

    public sealed class SaveSnapshot
    {
        private readonly Dictionary<string, IReadOnlyDictionary<string, SaveValue>> _groups = new();

        public void Add(string group, IReadOnlyDictionary<string, SaveValue> values) => _groups.Add(group, values);

        public IGameDataObject CompareTo(SaveSnapshot after)
        {
            var rows = new List<string[]>();
            var skipped = new List<string>();
            foreach (string group in _groups.Keys.Union(after._groups.Keys)) {
                var beforeValues = _groups.GetValueOrDefault(group);
                var afterValues = after._groups.GetValueOrDefault(group);
                if (beforeValues == null || afterValues == null) {
                    skipped.Add(group);
                    continue;
                }

                foreach (string id in beforeValues.Keys.Union(afterValues.Keys).Order(StringComparer.Ordinal)) {
                    var previous = beforeValues.GetValueOrDefault(id);
                    var current = afterValues.GetValueOrDefault(id);
                    if (previous?.Value == current?.Value) {
                        continue;
                    }
                    rows.Add([group, (current ?? previous).Name, previous?.Value ?? "—", current?.Value ?? "—", id]);
                }
            }

            var details = new List<IGameData>();
            if (skipped.Count > 0) {
                details.Add(GameDataModels.Message("Unavailable in one or both saves · " + string.Join(", ", skipped),
                    GameDataMessageType.Warning));
            }
            if (rows.Count == 0) {
                details.Add(GameDataModels.Message("No differences in the compared records."));
            }
            else {
                details.Add(new GameDataTable(["Category", "Record", "Before", "After", "Identifier"], rows) { CompactColumns = [0] });
            }
            return GameDataModels.Object("Changes", details);
        }
    }
}
