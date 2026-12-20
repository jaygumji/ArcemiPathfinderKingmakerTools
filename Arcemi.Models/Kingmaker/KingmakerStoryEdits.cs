using System;
using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;
using static Arcemi.Models.GameDataCheckState;

namespace Arcemi.Models.Kingmaker
{
    internal sealed partial class KingmakerStoryGuide
    {
        private bool Completed(string id) =>
            quests?.Entries.Any(q => q.Blueprint == id && q.IsCompleted) == true;

        private static string Display(int? value) => value?.ToString() ?? "Absent";

        private GameDataCheck Gate(string label, bool met, string detail) =>
            new(label, met ? "Met" : "Unmet", met ? Complete : Pending, detail);

        private GameDataCheck House(string id) => Gate("House at the Edge of Time", Flag(id).HasValue,
            "The epilogue checks this companion’s clearance flag. Changing the earlier choice does not resolve the encounter.");

        private void OfferEdit(List<IGameData> data, string label, string detail, params (string Id, int? Value)[] edits)
        {
            var before = edits.Select(e => Flag(e.Id)).ToArray();
            bool CanApply()
            {
                for (int i = 0; i < edits.Length; i++) {
                    if (Flag(edits[i].Id) != before[i] || flags.Count(f => Matches(f, edits[i].Id)) > 1) {
                        return false;
                    }
                }
                return true;
            }

            var changes = edits.Where((e, i) => before[i] != e.Value).ToArray();
            if (changes.Length == 0) {
                return;
            }
            if (!CanApply()) {
                data.Add(Message("Duplicate flags prevent this change. Check the original records in Flags.", GameDataMessageType.Warning));
                return;
            }

            string preview = string.Join(" · ", changes.Select(e =>
                $"{(provider.TryGet(e.Id, out var entry) ? entry.Name.Original : e.Id)} {Display(Flag(e.Id))} → {Display(e.Value)}"));
            data.Add(Recommendation(label, $"{detail} {preview}", action: Action("Apply change", () => {
                if (!CanApply()) {
                    return;
                }
                foreach (var (id, value) in changes) {
                    var item = flags.FirstOrDefault(f => Matches(f, id));
                    if (!value.HasValue) {
                        flags.Remove(item);
                        continue;
                    }
                    if (item == null) {
                        item = flags.Insert(flags.Count);
                        item.Key = id;
                    }
                    item.Value = value.Value;
                }
            }, CanApply)));
        }
    }
}
