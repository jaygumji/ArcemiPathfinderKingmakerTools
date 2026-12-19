using System.Collections.Generic;
using System.Linq;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal static class W40KDHSaveSnapshot
    {
        public static SaveSnapshot Create(W40KDHPlayerData player, W40KDHPartyData party, IGameResourcesProvider resources)
        {
            var snapshot = new SaveSnapshot();
            string Name(string id) => resources.Blueprints.GetNameOrBlueprint(id);

            void Add(string group, IEnumerable<(string Id, string Value)> entries)
            {
                snapshot.Add(group, entries?.Where(x => x.Id.HasValue() && x.Value != null)
                    .GroupBy(x => x.Id).ToDictionary(g => g.Key,
                        g => new SaveValue(Name(g.Key), string.Join(", ", g.Select(x => x.Value).Order()))));
            }

            foreach (var group in player.Story) {
                Add(group.Name, group.Values?.Select(pair => (pair.Key, pair.Value)));
            }
            Add("Campaign", [("Chapter", player.Chapter?.ToString()), ("Money", player.Money?.ToString()),
                ("Experience rate (%)", player.ExperienceRate?.ToString())]);
            Add("Quests", player.Quests?.Select(q => (q.Blueprint, q.State)));
            Add("Objectives", player.Quests?.SelectMany(q => q.Objectives).Select(o => (o.Blueprint, o.State)));
            Add("Reputation", player.Reputation?.GetStandings().Select(x =>
                (x.Name, $"Respect {x.Respect} · Fear {x.Fear}")));
            Add("Cases", player.Investigations?.Cases?.Select(c => (c.Blueprint,
                string.Join(" · ", new[] { c.Status, c.Question, c.Answer,
                    c.Correct.HasValue ? $"{c.Correct} correct" : null }.Where(x => x.HasValue())))));
            Add("Clues", player.Investigations?.Clues?.Select(c => (c.Blueprint, c.Status)));
            Add("Clue notes", player.Investigations?.Addendums?.Where(c => c.Hidden == false && c.Status == "Found")
                .Select(c => (c.Blueprint, c.Status)));
            if (player.Investigations is { Studies: { } studied, UnlockedStudies: { } unlocked } investigations) {
                var cases = (resources.Blueprints as W40KDHBlueprintProvider)?.Cases;
                var visible = investigations.Clues?.Where(c => c.Hidden == false && c.Status is "Found" or "Observed")
                    .Select(c => c.Blueprint).ToHashSet();
                if (cases != null && visible != null) {
                    var records = new Dictionary<string, SaveValue>();
                    foreach (string id in studied.Union(unlocked)) {
                        string clue = cases.Links(id, "BlueprintClue").FirstOrDefault();
                        if (clue != null && visible.Contains(clue)) {
                            records[id] = new SaveValue(Name(clue) + " · " + Name(id), investigations.StudyStatus(id));
                        }
                    }
                    snapshot.Add("Clue analysis", records);
                }
            }
            Add("Conclusions", player.Investigations?.Conclusions?.Select(c => (c.Blueprint, c.Status)));
            var alignment = party.Units.FirstOrDefault(u => u.IsMainCharacter)?.Alignment;
            Add("Alignment", alignment?.Ranks?.Select(pair => (pair.Key, pair.Value.ToString())));
            Add("Alignment marks", alignment?.Marks?.Select(pair => (pair.Key, pair.Value.ToString())));
            Add("Experience", party.Units.Select(u => (u.UnitBlueprint, u.Experience?.Value.ToString())));
            Add("Companions", party.Units.Select(u => (u.UnitBlueprint, u.CompanionState)));
            Inventory("Inventory", party.Inventory);
            Inventory("Stash", player.Stash);
            return snapshot;

            void Inventory(string group, W40KDHInventoryData inventory)
            {
                Add(group, inventory?.Items.GroupBy(i => i.Blueprint)
                    .Select(g => (g.Key, g.Sum(i => (long)(i.Count ?? 1)).ToString())));
            }
        }
    }
}
