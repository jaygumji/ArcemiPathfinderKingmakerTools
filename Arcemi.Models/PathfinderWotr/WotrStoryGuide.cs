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
            Func<IReadOnlyList<ClassModel>> classes, Func<IEnumerable<ItemModel>> inventory = null) =>
            Object("Story guides", [Tabs(() => {
                var guide = new WotrStoryGuide(player, etudes ?? new JsonGameStateEtudes(player.EtudesSystem));
                return [guide.Ascension(classes(), inventory?.Invoke()), PathfinderQuestChecks.Create(quests), guide.Decisions(classes)];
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

        private const string Persuasion = "9c2c5700ed967f545926f14410e05885";
        private const string Suture = "PlayerKnowsThatAreeluCaresAboutStitch";
        private const string Priestess = "TrueEnding_GreatPriestessSummon";
        private const string Cell = "246a775cece781740be00eed028086cf";
        private const string Palace = "f07dc7568a829ba4bac9f07d05e86a65";
        private const string Proposal = "37c79b113b1ad5d47bb4c7e1733ddecf";

        private static readonly (string Etude, string Result)[] Ascensions = [
            ("TE_AscendAll", "You, Areelu and your companions"),
            ("TE_AscendCompanions", "You and your companions"),
            ("TE_AscendAreelu", "You and Areelu"),
            ("TE_AscendAlone", "You alone")
        ];

        private IGameDataObject Ascension(IReadOnlyList<ClassModel> classes, IEnumerable<ItemModel> inventory)
        {
            int act = _player.Chapter;
            var supplies = new AscensionInventory(inventory);
            bool mythic = classes.Any(c => c.CharacterClass != null && RequiredLevels.TryGetValue(c.CharacterClass, out int level) && c.Level >= level);
            // AreeluBurnTheWitch: each of the seven ShowOnce answers adds one point.
            // Selecting an answer in the editor alone does not run IncrementFlagValue.
            var evidence = new (string Title, int Act, bool Ready, string Answer)[] {
                ("Take the crossbow in the prologue", 0, Playing("AreeluCrossbowTaken"), "bfd50492ceac7bd4e9053c3f8626b0d3"),
                ("Answer the false Yaniel", 2, Playing("TE_FakeYaniel"), "3e958b94e14fb1e4497e20747f7525ba"),
                ("Question Areelu in Nocticula’s palace", 4, Playing("TE_AudienceAreelu"), "b79387a0a6afc204d8023a3be90a1262"),
                ("Visit Areelu’s cell on returning to the laboratory", 5, Seen(Cell), "4b5b04a50cb56ce44bc860798de075ec"),
                ("Find the gloves using the laboratory sequence", 5, Playing("TE_ALR_CorrectSequence"), "477849e00cecd6245b1a4762bc0d1ba5"),
                ("Trigger the harder summoning encounter", 5, Playing("TE_ALR_HardMode"), "57d6e0490c433fb4fb9cca6c070543f5"),
                ("Reach the final mythic class level", 6, mythic, "70feca2bda2039f4fa472f0f4d09edde")
            };
            int? points = Flag(Persuasion)?.Value;
            int ready = evidence.Count(e => e.Ready && !Seen(e.Answer));
            int future = evidence.Count(e => !e.Ready && !Seen(e.Answer) && act <= e.Act);
            bool persuaded = Seen("ec2ae0db3ba72a545b56a4fac08ecd06") || Seen(Proposal);
            bool final = Reached("TE_Final") || Seen("e3fcab126b91a414b821f7390d23b40d");
            var outcomes = Ascensions.Where(a => Reached(a.Etude)).Select(a => a.Result).ToArray();
            var content = new List<IGameData>();
            var later = new List<IGameData>();
            if (outcomes.Length > 0) {
                content.Add(Recommendation(outcomes.Length == 1 ? "Ascension recorded" : "Multiple ascension outcomes recorded",
                    string.Join(" · ", outcomes)));
            }
            else if (final) {
                content.Add(Recommendation("Final choice", "Choose who will ascend. The answers depend on how many crystals you have now."));
            }
            else if (!persuaded && Playing("PlayerIsLegend")) {
                content.Add(Recommendation("Legend · Review the route", "The Legend path redirects the failed experiment reply before you can present the seven arguments.", GameDataMessageType.Warning));
            }
            else {
                if (!persuaded) {
                    long need = Math.Max(0L, 5L - (points ?? 0));
                    bool shortfall = ready + future < need || points > 100;
                    string summary = points > 100 ? "The persuasion counter exceeds the dialogue maximum of 100."
                        : need == 0 ? "The counter meets Areelu’s five-point check. Her dialogue and the research checks still matter."
                        : $"{ready} of 7 arguments ready. You need {need} more {(need == 1 ? "point" : "points")}."
                            + (shortfall ? " The remaining opportunities listed here cannot cover the gap. Review earlier choices."
                                : " Each argument you present earns one point.");
                    content.Add(Recommendation(act == 0 ? "Prologue · Areelu’s arguments" : $"Act {act} · Areelu’s arguments",
                        summary, shortfall ? GameDataMessageType.Warning : GameDataMessageType.Info));
                }
                AscensionSteps(content, later, act, persuaded, supplies);
            }

            var arguments = evidence.Select(e => Seen(e.Answer) ? new GameDataCheck(e.Title, "Presented", Complete)
                : e.Ready ? new GameDataCheck(e.Title, "Ready", Complete)
                : act > e.Act ? new GameDataCheck(e.Title, "Not recorded", Missed)
                : new GameDataCheck(e.Title, act < e.Act ? $"Act {e.Act}" : "Not recorded", Pending)).ToArray();
            var records = new List<IGameData> {
                Checklist($"Possible arguments · {arguments.Count(a => a.State == Complete)} of 7 recorded", arguments),
                Checklist("Final conversation", [
                    new("Persuasion points", points?.ToString() ?? "Not recorded", points is >= 5 and <= 100 ? Complete : Pending,
                        "The dialogue checks the saved counter for 5–100. Marking answers as selected does not add points.")
                ]),
                AscensionRequirements()
            };
            if (act < 5 && !final && outcomes.Length == 0 && !persuaded && act > 0) {
                content.Add(Checklist("Earlier arguments", arguments.Where((_, i) => evidence[i].Act < act).ToArray()));
            }
            if (act >= 5 && !final && outcomes.Length == 0) {
                content.AddRange(records);
            }
            else {
                AddGuideSpoilers(content, "Arguments and requirements", records);
            }
            if (outcomes.Length == 0) {
                var target = act >= 5 || final ? content : later;
                target.Add(AscensionSupplies(supplies));
            }
            AddGuideSpoilers(content, "Later acts", later);
            return Object("Secret ending", content);
        }

        private static readonly (string Title, string Etude, string Hint)[] Research = [
            ("Lexicon of Paradox", "TE_LexiconTrue", "Decipher the Lexicon. Owning both halves alone is insufficient."),
            ("Studying the Sword of Valor", "TE_BannerProject", "Complete the crusade research on the banner."),
            ("Studying the Unusual Crystal", "TE_FreshCrystallProject", "Research a fresh Nahyndrian crystal."),
            ("Areelu Vorlesh’s Drafts", "TE_AreeSecretProject", "Research the notes from the hidden laboratory."),
            ("Records of Pulura’s Stargazers", "TE_PuluraProject", "Use this research to explain the date at Threshold."),
        ];

        private IGameDataChecklist AscensionRequirements()
        {
            GameDataCheck Check(string name, bool met, string hint) =>
                new(name, met ? "Met" : "Not recorded", met ? Complete : Pending, hint);
            return Checklist("Research and story milestones", [
                Check("Areelu and the Suture", Playing(Suture), "This opens the conversation about her motives. It earns no persuasion point by itself."),
                .. Research.Select(project => Check(project.Title, Playing(project.Etude), project.Hint)),
                Check("Hepzamirah’s secret", Playing(Priestess), "Learn how an archpriest can summon a demon lord."),
                Check("Echo of Deskari", Playing("EchoDeskariDead"), "The argument about succeeding the Echo requires his death."),
                Check("Deskari defeated", Playing("DeskariKilledInIz") || Playing("TE_DeskariKilledInThreshold"),
                    "Either Iz or Threshold satisfies this check.")
            ]);
        }
    }
}
