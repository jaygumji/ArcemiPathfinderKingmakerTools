using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;
using static Arcemi.Models.GameDataCheckState;

namespace Arcemi.Models
{
    internal static class PathfinderQuestChecks
    {
        internal static IGameDataObject Create(IGameStateQuestBook quests)
        {
            var rows = new List<GameDataCheck>();
            foreach (var quest in quests.Entries.Where(q => q.State == "Started")) {
                var failed = quest.Objectives.Where(o => o.State == "Failed").Select(o => o.Name).ToArray();
                if (failed.Length > 0) {
                    rows.Add(new(quest.Name, "Failed objectives", Warning, string.Join(", ", failed)));
                }
                if (quest.Objectives.Count > 0 && quest.Objectives.All(o => o.State is "Completed" or "Failed")) {
                    rows.Add(new(quest.Name, "No open objectives", Warning, "Check the journal for a hand-in or a later event."));
                }
            }
            return Object("Quest checks", [
                Message("Open quests can have optional failures or wait for a story trigger. Check the named entries under Quests before editing. Changing a status alone cannot replay an event."),
                rows.Count > 0 ? Checklist("Open quests to review", rows) : Message("No open quests matched these checks.")
            ]);
        }
    }
}
