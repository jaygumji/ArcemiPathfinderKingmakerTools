using System;
using System.Collections.Generic;
using System.Linq;

namespace Arcemi.Models
{
    public interface IGameFlagEditor
    {
        GameDataTable Locked { get; }
        bool CanChange(string id);
        bool IsModified(string id);
        void SetUnlocked(string id, bool unlocked);
        void Restore(string id);
    }

    public sealed record GameDataTable(IReadOnlyList<string> Columns, IReadOnlyList<string[]> Rows) : IGameData
    {
        // Short values and identifiers keep their natural width. Prose takes the remaining space.
        public IReadOnlyList<int> CompactColumns { get; init; } = [];
        public string Description { get; init; }
        public IGameFlagEditor FlagEditor { get; init; }
        public Func<string[], string> FlagId { get; init; }
        public Func<string[], int, IGameDataOptions> OptionsCell { get; init; }
        public Func<string[], bool> IsRecorded { get; init; }
        public Func<string[], int, IGameDataInteger> IntegerCell { get; init; }

        public IEnumerable<string[]> Search(string term)
        {
            term = term?.Trim();
            if (string.IsNullOrEmpty(term)) {
                return Rows;
            }
            return Rows.Where(Matches);

            bool Matches(string[] row)
            {
                foreach (string cell in row) {
                    if (cell?.Contains(term, StringComparison.OrdinalIgnoreCase) == true) {
                        return true;
                    }
                }
                return false;
            }
        }
    }

    public sealed record GameDataDisclosure(string Label, IGameData Content) : IGameData;
}
