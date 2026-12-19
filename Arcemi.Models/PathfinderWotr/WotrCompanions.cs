using System;
using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;
using static Arcemi.Models.GameDataCheckState;

namespace Arcemi.Models.PathfinderWotr
{
    public sealed partial class WotrStoryGuide
    {
        public static IGameDataObject CreateCompanions(PlayerModel player, IGameStateEtudes etudes = null)
        {
            etudes ??= new JsonGameStateEtudes(player.EtudesSystem);
            return Object("Companions", [Tabs(() => new WotrStoryGuide(player, etudes).CompanionPages())]);
        }

        private ILookup<string, QuestFactItemModel> _quests;

        private string QuestState(string id)
        {
            _quests ??= (_player.QuestBook?.Facts?.Items?.OfType<QuestFactItemModel>() ?? [])
                .ToLookup(q => q.Blueprint, StringComparer.OrdinalIgnoreCase);
            return _quests[id].FirstOrDefault()?.State;
        }

        private IGameDataChecklist History(Story story)
        {
            var provider = GameDefinition.Pathfinder_WrathOfTheRighteous.Resources.Blueprints as WotrBlueprintProvider;
            return Checklist("Personal quests", story.Quests.Select(q => {
                string state = QuestState(q.Id);
                return new GameDataCheck(provider?.DialogueText(q.TitleKey) ?? q.Title, state ?? "Not recorded", state switch {
                    "Completed" => Complete,
                    "Failed" => Failed,
                    "Started" => Pending,
                    _ => Neutral
                });
            }).ToArray());
        }

        private bool InParty(Story story) => Playing(story.Name + "InParty")
            || (story.Name == "Arueshalae" && Playing("ArueshalaeEvilInParty"));

        private IReadOnlyList<IGameDataObject> CompanionPages()
        {
            var pages = new List<IGameDataObject>();
            var overview = new List<GameDataCheck>();
            foreach (var story in Stories) {
                bool joined = InParty(story);
                if (!joined && story.Name is not ("Lann" or "Wenduag" or "Sosiel")
                    && !story.Quests.Any(q => QuestState(q.Id) != null) && !story.Outcomes.Any(o => Reached(o.Etude))) {
                    continue;
                }

                int complete = story.Quests.Count(q => QuestState(q.Id) == "Completed");
                bool failed = story.Quests.Any(q => QuestState(q.Id) == "Failed");
                bool alternate = story.Name == "Wenduag" && LannFirst || story.Name == "Lann" && Playing("LannDubious");
                string status = alternate ? "Alternate route" : $"{complete} of {story.Quests.Length} completed";
                var outcomes = story.Outcomes.Where(o => Reached(o.Etude)).Select(o => o.Title).ToList();
                if (story.Name == "Arueshalae" && Redeemed) {
                    outcomes.Add("Redemption");
                }
                overview.Add(new(story.Name, outcomes.Count > 0 ? string.Join(" · ", outcomes) : status,
                    failed ? Warning : outcomes.Count > 0 ? Complete : Neutral,
                    failed ? "A personal quest failed." : joined ? "Recruited" : "No active companion record"));
                pages.Add(story.Name switch {
                    "Lann" => Lann(story),
                    "Wenduag" => Wenduag(story),
                    "Sosiel" => Sosiel(story),
                    _ => Journal(story)
                });
                if (story.Name == "Sosiel") {
                    pages.Add(Trever());
                    overview.Add(new("Trever", TreverStatus(), Playing("TreverInParty") ? Complete : Neutral));
                }
            }
            pages.Insert(0, Object("Overview", [
                Message("Counts cover tracked quests. Some are optional or depend on who joined first. A completed quest can lead to different endings."),
                Checklist($"Act {_player.Chapter} · Companion stories", overview)
            ]));
            return pages;
        }

        private IGameDataObject Journal(Story story)
        {
            var content = new List<IGameData>();
            bool redeemed = story.Name == "Arueshalae" && Redeemed;
            string finalQuest = QuestState(story.Quests[^1].Id);
            bool open = InParty(story) && _player.Chapter <= 5 && !redeemed && finalQuest != "Failed"
                && (finalQuest != "Completed" || (story.Name == "Greybor" && Playing("GreyborLoyal")))
                && !story.Outcomes.Any(o => o.Etude != "NenioFriend" && Reached(o.Etude));
            ExplainOutcome(content, story, open);
            if (open) {
                RemainingChoices(content, story);
            }
            content.Add(History(story));
            if (story.Outcomes.Length > 0) {
                var recorded = story.Outcomes.Where(o => Reached(o.Etude)).ToList();
                if (redeemed) {
                    recorded.Add(new Outcome(null, "Redemption"));
                }
                content.Add(Object("Story outcomes · Spoilers", [
                    recorded.Count == 0 ? Message("No tracked outcome has been recorded yet.")
                        : Checklist("Recorded milestones", recorded.Select(o => new GameDataCheck(o.Title, "Recorded", Complete)).ToArray()),
                    Message("These markers describe individual decisions. The final slides can also depend on later events.")
                ], isCollapsable: true));
                content.Add(Records(story.Name, story.Outcomes.Select(o => o.Etude).ToArray()));
            }
            return Object(story.Name, content);
        }

        private void Woljif(List<IGameData> content, bool open)
        {
            const string demon = "a578c3c54f334dd408a12125c23516c0";
            const string human = "8436804f1b1e6014f9c45e6075d7aaef";
            content.Add(Checklist("Woljif’s inclinations", [
                FlagRecord("Woljif_HumanEnding", human), FlagRecord("Woljif_DemonEnding", demon)
            ]));
            if (!open || _player.Chapter > 4 || Seen(HumanFriends.Id) || Seen(DemonPower.Id)) {
                return;
            }
            // Q3WoljifDouble adds one point before testing the counters. Ties favor the demon.
            long humanScore = Flag(human)?.Value ?? 0;
            long demonScore = Flag(demon)?.Value ?? 0;
            bool friends = humanScore + 1 > demonScore;
            bool power = demonScore + 1 >= humanScore;
            content.Add(Dialogue("Dark Moon Rising · Based on current points",
                Choice(HumanFriends, friends ? "Good human outcome" : "Unfavorable", friends ? Complete : Warning),
                Choice(DemonPower, power ? "Good demon outcome" : "Unfavorable", power ? Complete : Warning)));
        }

        private bool LannFirst => Reached("Lann_Chosen");
        private bool WenduLost => Reached("WenduagKilled") || Reached("WenduagNotInParty_Dead") || Reached("WenduagNotInParty_KickedOut");
        private bool LannLost => Reached("LannKilled") || Reached("LannNotInParty_Dead");
        private bool WenduDecisionPast => Seen("4ca935baf58573945bc94ef4865ec7eb") || Seen(Invite.Id) || Seen(Worthy.Id)
            || _player.Chapter > 5;
        private bool WenduFinal => Seen("0c71cf7a5c8df1b4ebc2779af9aa58e7") || Seen("fbcb5d5935b6dcb4aa35a0fce382555b")
            || _player.Chapter > 5;

        private void BothCompanions(List<IGameData> content)
        {
            if (Playing("WenduagInParty") && Playing("LannInParty")) {
                content.Add(Message("Both companions are recruited. Late recruitment does not replay the other companion’s earlier quests."));
                return;
            }
            if (WenduLost || LannLost) {
                content.Add(Message("A companion is dead or has left. Check an earlier save to pursue both recruitment paths."));
                return;
            }
            if (LannFirst) {
                if (WenduDecisionPast) {
                    content.Add(Message("The opportunity to invite Wenduag has passed."));
                }
                else if (Playing("WenduagRedeemed")) {
                    content.Add(Recommendation("Wenduag can return", "Wenduag’s invitation follows Lann’s conversation after Savamelekh. Keeping both companions requires Lann’s survival."));
                    content.Add(Dialogue("Act 5 · Invite Wenduag", Choice(Invite, "Recruit", Complete), Choice(Worthy, "Recruit", Complete)));
                }
                else if (_player.Chapter <= 3 && !Seen("6d17f0dee27a7a9449d0ee9a641f8266")) {
                    content.Add(Dialogue("Act 3 · Spare Wenduag", Choice(Talk, "Open discussion", Neutral),
                        Choice(Unworthy, "Pass Diplomacy", Pending), Choice(SendAway, "Enables a later invitation", Complete),
                        Choice(AcceptEarly, "Betrayal route", Warning)));
                }
                else {
                    content.Add(Message("The Act 5 invitation requires WenduagRedeemed. Check a save before defeating her in Back to the Roots."));
                }
            }
            else if (Playing("WenduagInParty") && !WenduFinal) {
                if (Playing("LannDubious")) {
                    content.Add(Dialogue("Act 5 · Invite Lann if he appears", Choice(Plans, "Ask about his plans", Neutral),
                        Choice(InviteLann, "Offer a place", Complete)));
                }
                else if (_player.Chapter <= 3 && !Seen("02bcdadfc76532d44adc40d915043abe")) {
                    content.Add(Dialogue("Act 3 · After the duel", Choice(Kin, "Lann leaves alive", Complete)));
                }
                else {
                    content.Add(Message("Lann’s return after the duel is not confirmed. Check the LannDubious record."));
                }
            }
        }

        private IGameDataObject Wenduag(Story story)
        {
            var content = new List<IGameData> {
                Checklist("Recruitment", [
                    Check("Wenduag in the roster", Playing("WenduagInParty")),
                    Check(LannFirst ? "Wenduag spared for a later invitation" : "Lann spared after the duel",
                        Playing(LannFirst ? "WenduagRedeemed" : "LannDubious"))
                ])
            };
            BothCompanions(content);
            if (!LannFirst && (InParty(story) || story.Quests.Any(q => QuestState(q.Id) != null))) {
                content.Add(History(story));
                bool respect = Playing("WenduagRespect1") && Playing("WenduagRespect2") && Playing("WenduagRespect3");
                content.Add(Checklist("Loyalty at Savamelekh", [
                    Check("Respect earned during training", Playing("WenduagRespect1")),
                    Check("Entrusted Dyra’s book to Wenduag", Playing("WenduagRespect2")),
                    Check("Discussed the benefits of turning on your enemy", Playing("WenduagRespect3")),
                    Check("Active romance", Playing("WenduagRomance_Active"))
                ]));
                if (!WenduFinal && !WenduLost) {
                    var choices = new List<GameDataCheck>();
                    if (_player.Chapter <= 3 && !Playing("WenduagRespect1")) {
                        choices.Add(Choice(Kneel, "Training", Complete));
                    }
                    if (_player.Chapter <= 3 && !Playing("WenduagRespect2")) {
                        choices.Add(Choice(Book, "Dyra’s book", Complete));
                        choices.Add(Choice(GuardBook, "Alternate reply", Complete));
                    }
                    if (_player.Chapter <= 4 && !Playing("WenduagRespect3")) {
                        choices.Add(Choice(BetrayEnemy, "Loyalty", Complete));
                    }
                    if (choices.Count > 0) {
                        content.Add(Dialogue("Earning Wenduag’s respect", choices.ToArray()));
                    }
                    content.Add(Recommendation(respect || Playing("WenduagRomance_Active") ? "Loyalty condition met" : "Loyalty uncertain",
                        "An active romance or all three respect markers can secure loyalty. A Demon commander has a separate fury reply in the confrontation."));
                }
            }
            if (Playing("WenduagTraitor")) {
                content.Add(Message("The betrayal route is active. Recruiting her in Act 3 differs from sparing her for Act 5.", GameDataMessageType.Warning));
            }
            content.Add(Records("Wenduag", "WenduagInParty", "WenduagRedeemed", "WenduagTraitor", "WenduagKilled",
                "WenduagRespect1", "WenduagRespect2", "WenduagRespect3", "WenduagRomance_Active", "LannDubious"));
            return Object("Wenduag", content);
        }

        private bool LannPast => _player.Chapter > 5 || LannLost
            || Seen("ebc70e4192f156b4693ec42b11561955") || Seen("6b8b9a44bb43ce0488a8cab404013103")
            || Seen("74dd0faf955f7c14a8e2423142cae858");
        private bool LannReady => Playing("LannRomance_Active") || (Playing(Mother) && Playing(Tribe));
        private bool LannChose => Seen("3df3c4796f901da4f8acfaea8a187eb3") || Seen(Trust.Id) || Seen(Refuse.Id) || Flag(Trusted) != null;
        private bool CanHelpLann => _player.Chapter is 4 or 5 && !LannPast && !LannReady && Playing("LannInParty")
            && !Reached("LannQ3_SavamelekhLair") && !LannChose;

        private IGameDataObject Lann(Story story)
        {
            var content = new List<IGameData> {
                Checklist("Lann’s story", [
                    Check("Chosen in the prologue", LannFirst),
                    Check("Lann in the roster", Playing("LannInParty")),
                    Check("Chief of the mongrels", Reached("LannTheNewChief"))
                ])
            };
            BothCompanions(content);
            if (!LannFirst && (Playing("WenduagInParty") || Playing("LannDubious"))) {
                content.Add(Records("Lann", "LannInParty", "LannDubious", "LannKilled"));
                return Object("Lann", content);
            }
            content.Add(History(story));
            content.Add(Checklist("Act 5 · Lann and Savamelekh", [
                Check("Lann feels responsible for the mongrels", Playing(Tribe)),
                Check("Lann reconciled with his mother", Playing(Mother)),
                Check("Active romance with Lann", Playing("LannRomance_Active"), "An alternative to meeting both requirements above."),
                Check("Solo plan survival condition", LannReady),
                Check("Trusted Lann to go alone", Flag(Trusted) != null)
            ]));
            if (LannPast) {
                content.Add(Message(LannLost || Seen("6b8b9a44bb43ce0488a8cab404013103")
                    ? "Lann’s death or dying scene is recorded. Use a save before the confrontation."
                    : "The confrontation has passed. These checks describe the current save."));
            }
            else if (!Playing("LannInParty")) {
                content.Add(Message("Lann is not recorded as a current companion."));
            }
            else if (LannChose) {
                content.Add(Message("The decision about Lann’s plan has already been made. Use a save before his request to change it."));
            }
            else {
                content.Add(Dialogue("Lann’s request", Choice(Trust, LannReady ? "Requirements met" : "Risk of death", LannReady ? Complete : Failed),
                    Choice(Refuse, "Decline the solo plan", Neutral)));
                content.Add(Recommendation(LannReady ? "Lann meets the solo plan check" : "Lann’s solo plan is risky",
                    LannReady ? "Lann meets the conditions for surviving his solo plan." : "Lann may die if he goes alone. Becoming chief alone is insufficient.",
                    LannReady ? GameDataMessageType.Info : GameDataMessageType.Warning));
                Offer(content, "LannStates", Tribe, "Record Lann’s commitment to the tribe",
                    "Set LannLovesMongrels without replaying the leadership scenes.", g => g.CanHelpLann);
                Offer(content, "LannStates", Mother, "Record reconciliation with Lann’s mother",
                    "Set LannLovesMama without replaying the reunion.", g => g.CanHelpLann);
            }
            content.Add(Object("Advanced · Lann’s flag", [Checklist("Saved flag", [FlagRecord("LannTrusted", Trusted)])], isCollapsable: true));
            content.Add(Records("Lann", "LannInParty", Tribe, Mother, "LannRomance_Active", "LannQ3_SavamelekhLair", "LannNotInParty_Dead"));
            return Object("Lann", content);
        }
    }
}
