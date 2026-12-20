using System;
using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;
using static Arcemi.Models.GameDataCheckState;

namespace Arcemi.Models.Kingmaker
{
    internal sealed class KingmakerProjects(PlayerModel player, BlueprintProvider provider)
    {
        private const string ProjectType = "Kingmaker.Kingdom.Blueprints.BlueprintKingdomProject";
        private const string Research = "3600f309e5279fb45b83f45b186b927b";
        private static readonly (string Id, string Subject)[] Curses = [
            ("a9b2fcf803a9dce418e470d589d09978", "Vordakai"), ("fd97e4ab25ca97840b7cf2887b4b8c29", "Tristian"), ("ab1e7a16409c2cb44852ed980dd4569c", "Bald Hilltop"),
            ("71316db3b1d6d3b4aa007befd2651bbd", "Armag"), ("29a5797f282eeb949a9a00da1e4c6f30", "Briar"), ("d5d0c7c9aabdb2840be3be05c9a1f5a3", "Candlemere"),
            ("3a3c37267f43f5d40b7165be20bde0ad", "The Defaced Sisters"), ("4c54ebf85ef0cf64db0f257f368a9eb9", "The First Crown"), ("a9326d3a118314f4d8a1b56a1c83e1d7", "The Hanvaki family"),
            ("f058e68f6d238de49b7d0a0e74d16f01", "Village on the Marches"), ("ec3d4b06911cdf14497ed0faeea3be46", "Jenna Tannersen"), ("cf34623b34b775c45acc80ced67c91d1", "Davik Nettle"),
            ("b9ee5ea9e2dc1fc4283fab4357b41dd1", "Tartuk"), ("d0b7fd03bb856e443960664af6b9d1b1", "The Scythe Tree"), ("92ffd2ce979a84e4ea8a7ba19eef7c97", "Ivar"),
            ("d038b3dee183052449aa363dad61efdb", "The Everblooming Flower")
        ];

        internal IGameDataObject Create() => Object("Projects", [Tabs(Pages)]);

        private IReadOnlyList<IGameDataObject> Pages()
        {
            var kingdom = player.Kingdom;
            var history = (kingdom.EventHistory ?? []).Where(e => e?.Event != null)
                .ToLookup(e => e.Event, StringComparer.OrdinalIgnoreCase);
            var active = (kingdom.ActiveEvents ?? []).Where(e => e?.EventBlueprint != null && !e.IsFinished)
                .Select(e => e.EventBlueprint).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var tasks = (kingdom.ActiveTasks ?? []).Where(t => t?.Event?.EventBlueprint != null && !t.Event.IsFinished)
                .ToLookup(t => t.Event.EventBlueprint, StringComparer.OrdinalIgnoreCase);

            string Status(string id)
            {
                if (tasks[id].Any(t => t.IsStarted)) {
                    return "In progress";
                }
                if (active.Contains(id)) {
                    return "Offered";
                }
                return history.Contains(id) ? "Completed" : "Not recorded";
            }

            // KingdomProjectIsDone checks EventHistory. Dialogue checks the independent CurseResearch flag.
            int done = Curses.Count(c => history.Contains(c.Id));
            var counters = player.UnlockableFlags?.Items?.Where(f => f?.Key == Research).ToArray() ?? [];
            int? score = counters.Length == 1 ? counters[0].Value : null;
            var research = new List<IGameData> {
                Checklist("Nyrissa’s curse argument", [
                    new("Research projects in kingdom history", $"{done} of {Curses.Length}", Neutral),
                    new("CurseResearch", counters.Length > 1 ? "Duplicate flags" : score?.ToString() ?? "Absent",
                        score is >= 13 and <= 100 ? Complete : Pending,
                        "The dialogue requires 13–100. The counter can differ from project history. See World state → Story guides for the other conditions.")
                ])
            };
            if (counters.Length == 1) {
                research.Add(Integer("Research counter", counters[0], f => f.Value, (f, value) => f.Value = value,
                    minValue: 0, refreshOnChange: true));
                research.Add(Message("Changing this counter leaves project results, rewards and advisor assignments untouched."));
            }
            research.Add(Checklist("Research subjects", Curses.Select(c => {
                string status = Status(c.Id);
                return new GameDataCheck(c.Subject, status, history.Contains(c.Id) ? Complete : active.Contains(c.Id) ? Pending : Neutral,
                    tasks[c.Id].FirstOrDefault(t => t.IsStarted)?.AssignedLeader?.Type?.AsDisplayable());
            }).ToArray()));

            var rows = new List<string[]>();
            foreach (var entry in provider.GetEntries(ProjectType).OrderBy(e => e.DisplayName, StringComparer.OrdinalIgnoreCase)) {
                var task = tasks[entry.Id].FirstOrDefault(t => t.IsStarted);
                var past = history[entry.Id];
                rows.Add([entry.DisplayName, Status(entry.Id), task?.AssignedLeader?.Type?.AsDisplayable() ?? "—",
                    task?.StartedOn.ToString() ?? "—", past.Count().ToString(), entry.Id]);
            }

            return [
                Object("Curse research", research),
                Object("All projects", [new GameDataTable(["Project", "State", "Advisor", "Started", "Completions", "Blueprint"], rows) {
                    CompactColumns = [1, 2, 3, 4, 5],
                    Description = "Offered projects can still require BP or an available advisor. Change the start day of assigned work under Tasks. Repeatable projects may also have prior completions."
                }])
            ];
        }
    }
}
