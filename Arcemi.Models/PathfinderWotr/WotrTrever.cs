using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using static Arcemi.Models.GameDataModels;
using static Arcemi.Models.GameDataCheckState;

namespace Arcemi.Models.PathfinderWotr
{
    public sealed partial class WotrStoryGuide
    {
        private const string VictimCounter = "597ecdcfecf342c4a8c5d1d5c3fc15d5";
        private const string HeroCounter = "3093cf258c017434bb8783e6e9624745";
        private const string TraitorCounter = "6b6e20f6da196804ea2505d6bf9037e6";
        private const string ArenaQuest = "cb9359098799bfc4b91b58fe427f9136";
        private const string MeetTrever = "2aaf5942687b4754a8a53229ecc0884f";

        // MeetTrever/Answer_0019 checks only this inclusive range. Hero and Traitor are independent.
        private bool DuplicateVictim => _player.UnlockableFlags?.Items?.Count(f => f.Key == VictimCounter) > 1;
        private bool HomeAvailable => !DuplicateVictim && Flag(VictimCounter)?.Value is >= 1 and <= 10;
        private bool TreverLost => Reached("TreverNotInParty_Dead") || Reached("TreverNotInParty_KickedOut");
        private bool VictimRoute => Reached("SosielTreverVictim") || Reached("Q3End_Victim_Trever")
            || Reached("SosielAndTreverFightTogether") || Seen(Home.Id);
        private bool OtherRoute => Reached("Q3End_Hero_Trever") || Reached("Q3End_Betrayer_Trever")
            || Reached("SosielTreverHero") || Reached("SosielBetrayAnswer") || Reached("SosielFightTrevor")
            || Seen(Attack.Id) || Seen(Hero.Id) || Seen(Betray.Id);
        private bool ArenaStarted => !Absent("SosielMeetsTrever") || !Absent("SosielMeetsTrever_CutScene")
            || Seen(MeetTrever) || Seen(Brother.Id) || Seen(Shield.Id) || VictimRoute || OtherRoute;
        private bool BeforeArena => _player.Chapter <= 4 && !ArenaStarted && !TreverLost && !Reached("TreverInParty")
            && QuestState(ArenaQuest) is not ("Completed" or "Failed");

        private string TreverStatus()
        {
            if (Playing("TreverInParty")) {
                return "Recruited";
            }
            if (TreverLost) {
                return "Dead or dismissed";
            }
            if (OtherRoute) {
                return "Different outcome selected";
            }
            if (VictimRoute) {
                return "Rescue route selected";
            }
            if (!BeforeArena) {
                return "Scene started or past";
            }
            if (!Playing("SosielInParty")) {
                return "Requires Sosiel";
            }
            if (DuplicateVictim) {
                return "Conflicting counters";
            }
            return HomeAvailable ? "Recruitment reply unlocked" : "Recruitment reply locked";
        }

        private bool CanFixTrever => BeforeArena && _player.Chapter is 3 or 4 && UniqueActive("SosielInParty")
            && !DuplicateVictim && !HomeAvailable
            && _player.UnlockableFlags?.GetAccessor().UnderlyingObject["m_UnlockedFlags"] is JArray;

        private IGameDataRecommendation TreverFix()
        {
            return CounterChange(VictimCounter, "Sosiel_VictimCounter", Flag(VictimCounter)?.Value > 10 ? 10 : 1,
                "Unlock the recruitment reply", "Unlock reply",
                "This can affect other Sosiel dialogue. You still need to choose the rescue reply and finish the encounter.", g => g.CanFixTrever);
        }

        private IGameDataObject Sosiel(Story story)
        {
            var content = new List<IGameData> {
                History(story), Checklist("His brother’s fate", [
                    new("Trever", TreverStatus(), Playing("TreverInParty") ? Complete : Neutral)
                ])
            };
            if (BeforeArena && _player.Chapter <= 3 && !HomeAvailable) {
                var replies = new List<GameDataCheck>();
                if (!Seen(Endured.Id) && !Seen("5b97c8fcee8fd1941aa1bdb42ed82dd6") && !Seen("f4bbc272d3aba62459edbab81d0347f1")) {
                    replies.Add(Choice(Endured, "Discuss the war", Complete));
                }
                if (!Seen(War.Id) && QuestState("80d43447df7c85c42a6b1c106d5404b1") != "Completed") {
                    replies.Add(Choice(War, "Talk to the fugitives", Complete));
                }
                if (replies.Count > 0) {
                    content.Add(Dialogue("Earlier replies that raise the victim counter", replies.ToArray()));
                }
            }
            content.Add(Message("Open Trever for the arena choices and the recruitment check."));
            content.Add(Records("Sosiel", "SosielInParty", "Q3End_Victim_Trever", "Q3End_Hero_Trever", "Q3End_Betrayer_Trever"));
            return Object("Sosiel", content);
        }

        private IGameDataObject Trever()
        {
            var content = new List<IGameData> {
                Checklist("Act 4 · Battlebliss", [
                    new("Trever", TreverStatus(), Playing("TreverInParty") ? Complete : Neutral),
                    Check("Sosiel recruited", Playing("SosielInParty")),
                    new("Prisoner of the Abyss", QuestState(ArenaQuest) ?? "Not recorded", Neutral),
                    Check("Sosiel sees Trever as a victim of war", HomeAvailable,
                        "The reply requires 1–10 victim points. Hero and Traitor points do not cancel it.")
                ])
            };
            if (BeforeArena && Playing("SosielInParty")) {
                content.Add(Recommendation(HomeAvailable ? "Bring Trever home" : "Check Sosiel’s earlier choices",
                    HomeAvailable ? "Follow Sosiel’s quest to Battlebliss. Choose the reply that offers to take Trever home, then survive the fight together."
                        : "Discuss how the war changed Trever. Check the Sosiel tab for earlier options before arranging the arena meeting."));
                if (CanFixTrever) {
                    content.Add(TreverFix());
                }
                content.Add(Dialogue("Battlebliss · One route to recruitment",
                    Choice(Brother, "Recognize him", Complete), Choice(Shield, "Raise the shield", Complete),
                    Choice(Home, HomeAvailable ? "Recruitment route" : "Locked", HomeAvailable ? Complete : Pending),
                    Choice(Attack, "Fight Trever", Failed), Choice(Betray, "Betrayal ending", Failed),
                    Choice(Hero, "Hero ending", Failed)));
            }
            else if (!BeforeArena && !Playing("TreverInParty")) {
                content.Add(Message(VictimRoute && !TreverLost ? "Finish the joint fight and check the roster afterward."
                    : "To change the outcome, use a save before arranging Sosiel’s meeting at Battlebliss."));
            }
            content.Add(Checklist("Sosiel’s counters", [
                FlagRecord("Sosiel_VictimCounter", VictimCounter), FlagRecord("Sosiel_HeroCounter", HeroCounter),
                FlagRecord("Sosiel_TraitorCounter", TraitorCounter)
            ]));
            content.Add(Records("Trever", "SosielMeetsTrever", "SosielMeetsTrever_CutScene", "SosielAndTreverFightTogether",
                "Q3End_Victim_Trever", "Q3End_Hero_Trever", "Q3End_Betrayer_Trever", "TreverInParty", "TreverNotInParty_Dead"));
            return Object("Trever", content);
        }
    }
}
