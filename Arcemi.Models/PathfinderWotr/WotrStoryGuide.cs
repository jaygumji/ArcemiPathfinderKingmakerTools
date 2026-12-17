using System;
using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;
using static Arcemi.Models.GameDataCheckState;

namespace Arcemi.Models.PathfinderWotr
{
    public sealed partial class WotrStoryGuide : WotrGuideState
    {
        private WotrStoryGuide(PlayerModel player, IGameStateEtudes etudes) : base(player, etudes) { }

        public static IGameDataObject Create(PlayerModel player, IGameStateEtudes etudes, IGameStateQuestBook quests,
            Func<IReadOnlyList<ClassModel>> classes) =>
            Object("Story guides", [Tabs(() => {
                var guide = new WotrStoryGuide(player, etudes ?? new JsonGameStateEtudes(player.EtudesSystem));
                return [guide.Ascension(classes()), QuestChecks(quests), guide.Decisions(classes)];
            })]);

        // ThresholdIndoor_SecondFloor/ConditionsHolders/AnyMythic10Level uses class levels.
        private static readonly Dictionary<string, int> RequiredLevels = new(StringComparer.OrdinalIgnoreCase) {
            ["15a85e67b7d69554cab9ed5830d0268e"] = 8, // Aeon
            ["a5a9fe8f663d701488bd1db8ea40484e"] = 8, // Angel
            ["9a3b2c63afa79744cbca46bea0da9a16"] = 8, // Azata
            ["8e19495ea576a8641964102d177e34b7"] = 8, // Demon
            ["5d501618a28bdc24c80007a5c937dcb7"] = 8, // Lich
            ["8df873a8c6e48294abdb78c45834aa0a"] = 8, // Trickster
            ["daf1235b6217787499c14e4e32142523"] = 3, // Gold Dragon
            ["5295b8e13c2303f4c88bdb3d7760a757"] = 3, // Swarm
            ["211f49705f478b3468db6daa802452a2"] = 2  // Devil
        };

        private GameDataCheck Milestone(string title, string name) =>
            new(title, Reached(name) ? "Recorded" : "Not recorded", Reached(name) ? Complete : Pending, name);

        private IGameDataObject Ascension(IReadOnlyList<ClassModel> classes)
        {
            bool mythic = classes.Any(c => c.CharacterClass != null && RequiredLevels.TryGetValue(c.CharacterClass, out int level) && c.Level >= level);
            GameDataCheck Argument(string label, bool present) => new(label, present ? "Recorded" : "Not recorded", present ? Complete : Pending);
            // AreeluBurnTheWitch, answers 0043–0045, 0054 and 0056–0058. Cue 0069 checks the actual counter.
            GameDataCheck[] arguments = [
                Argument("Take the crossbow in the prologue", Playing("AreeluCrossbowTaken")),
                Argument("Answer the false Yaniel", Playing("TE_FakeYaniel")),
                Argument("Ask questions before accepting power in Nocticula’s palace", Playing("TE_AudienceAreelu")),
                Argument("Visit Areelu’s cell on returning to the laboratory", Seen("246a775cece781740be00eed028086cf")),
                Argument("Choose the correct sequence in the laboratory", Playing("TE_ALR_CorrectSequence")),
                Argument("Use the summoning circle and defeat the monsters", Playing("TE_ALR_HardMode")),
                Argument("Reach the final mythic class level", mythic)
            ];
            int? points = Flag("9c2c5700ed967f545926f14410e05885")?.Value;
            return Object("Secret ending", [
                Message("These checks cover selected milestones. The ending also depends on timing, items, path and final choices."),
                Checklist($"Possible arguments · {arguments.Count(a => a.State == Complete)} of 7 recorded", arguments),
                Checklist("Final conversation", [
                    new("Persuasion points", points?.ToString() ?? "Not recorded", points is >= 5 and <= 100 ? Complete : Pending,
                        "Use the arguments in conversation with Areelu. Her check requires at least five points.")
                ]),
                Checklist("Research and story milestones", [
                    Milestone("Lexicon of Paradox", "TE_LexiconTrue"), Milestone("Sword of Valor", "TE_BannerProject"),
                    Milestone("Fresh Nahyndrian crystal", "TE_FreshCrystallProject"), Milestone("Pulura’s research", "TE_PuluraProject"),
                    Milestone("Areelu’s secret", "TE_AreeSecretProject"), Milestone("Deskari at Threshold", "TE_DeskariKilledInThreshold"),
                    Milestone("Final sequence", "TE_Final")
                ])
            ]);
        }

        private static IGameDataObject QuestChecks(IGameStateQuestBook quests)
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
