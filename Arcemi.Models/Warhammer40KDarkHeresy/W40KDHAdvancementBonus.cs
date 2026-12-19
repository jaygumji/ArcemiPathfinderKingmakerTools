using System;
using System.Collections.Generic;
using System.Linq;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    // One Stats row per target. The Feats view still works with individual ranks.
    internal sealed class W40KDHAdvancementBonus : IGameUnitStatsEntry
    {
        private readonly W40KDHAdvancementStat[] _records;
        private readonly W40KDHAdvancementStat[] _editable;

        public W40KDHAdvancementBonus(IEnumerable<W40KDHAdvancementStat> records)
        {
            _records = records.ToArray();
            // UnitHelper.CopyFacts takes the highest rank per blueprint in the preview.
            // FeatureCollection.SetRank updates the first match on commit. Fill it first.
            _editable = _records.Where(r => !r.IsReadOnly)
                .OrderBy(r => r.CanGrant).ToArray();
            Minimum = _records.Sum(r => r.IsReadOnly ? r.Value : r.Minimum.Value);
            Maximum = _editable.Any(r => r.CanGrant) ? null
                : _records.Sum(r => r.IsReadOnly ? r.Value : r.Maximum.Value);
        }

        public string Name => _records[0].StatName;
        public int Step => _records[0].Step;
        public int? Minimum { get; }
        public int? Maximum { get; }
        public bool IsReadOnly => _editable.Length == 0;
        public string Info => (Value / Step).ToString();

        public int Value
        {
            get => _records.Sum(r => r.Value);
            set {
                if (!TrySetValue(value)) {
                    throw new ArgumentOutOfRangeException(nameof(value));
                }
            }
        }

        public bool TrySetValue(int value)
        {
            if (IsReadOnly || value < Minimum || value > Maximum || value % Step != 0) {
                return false;
            }
            if (value == Value) {
                return true;
            }

            // Rebuilding from the opening ranks makes undo exact, even if the
            // original records were not filled in order.
            int remaining = value - Minimum.Value;
            bool restore = value == _records.Sum(r => r.OriginalRank * r.Step);
            foreach (var record in _editable) {
                int minimum = record.Minimum.Value;
                int extra = Math.Min(remaining, (record.Maximum ?? int.MaxValue) - minimum);
                record.Value = restore ? record.OriginalRank * Step : minimum + extra;
                remaining -= extra;
            }
            return true;
        }
    }
}
