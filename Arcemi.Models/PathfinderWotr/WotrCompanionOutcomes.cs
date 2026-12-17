using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using static Arcemi.Models.GameDataCheckState;
using static Arcemi.Models.GameDataModels;

namespace Arcemi.Models.PathfinderWotr
{
    public sealed partial class WotrStoryGuide
    {
        private const string TrustScore = "7257f5a4c85c3814fb5fb26fe87f2fd4";
        private const string EmberGood = "143421f69c04df047ab0e537640d9e69";
        private const string EmberLaw = "5efbfae4bcf7aa74792da0423fb02bac";
        private const string EmberEvil = "b388259df998a2a4183b12304eafb4b3";
        private const string Loyalty = "34f0f22738c283240af69dabf825dd21";
        private const string Tribunal = "f263cd63729cea24099c81058aad59b2";
        private const string Murders = "9ce1c1b234ea3154da554aa32904d475";
        private const string Lawfulness = "23333dbe9ce0774439745e2d2de123ac";

        private int Score(string id) => Flag(id)?.Value ?? 0;
        private bool Closed(Story story, int index) => QuestState(story.Quests[index].Id) is "Completed" or "Failed";

        private void OfferScore(List<IGameData> content, Story story, string id, string name, int target,
            string label, Func<WotrStoryGuide, bool> condition)
        {
            bool Allowed(WotrStoryGuide g) => g.UniqueActive(story.Name + "InParty")
                && !g.Closed(story, story.Quests.Length - 1) && !story.Outcomes.Any(o => g.Reached(o.Etude))
                && g._player.UnlockableFlags?.GetAccessor().UnderlyingObject["m_UnlockedFlags"] is JArray
                && g._player.UnlockableFlags.Items.Count(f => f.Key == id) <= 1 && condition(g);
            if (Allowed(this)) {
                content.Add(CounterChange(id, name, target, label, label,
                    "This only changes the counter. Later choices can still affect the outcome.", Allowed));
            }
        }

        private IGameDataRecommendation CounterChange(string id, string name, int target, string title,
            string label, string detail, Func<WotrStoryGuide, bool> condition)
        {
            int? previous = Flag(id)?.Value;
            bool Allowed(WotrStoryGuide guide) => condition(guide) && guide.Flag(id)?.Value == previous;
            WotrStoryGuide Refresh() => new(_player, _etudes);
            return Recommendation(title,
                $"Change {name} from {previous?.ToString() ?? "absent"} to {target}. {detail} Test on a separate copy.",
                GameDataMessageType.Warning, Action(label, () => {
                    var current = Refresh();
                    if (!Allowed(current)) {
                        return;
                    }
                    var counter = current.Flag(id);
                    if (counter == null) {
                        counter = _player.UnlockableFlags.Items.Add();
                        counter.Key = id;
                    }
                    counter.Value = target;
                }, () => Allowed(Refresh())));
        }

        private bool Past(Conversation scene, Story story)
        {
            if (_player.Chapter > scene.LastAct || (scene.DialogId != null && Seen(scene.DialogId))) {
                return true;
            }
            return scene.Scene switch {
                "Daeran" => GoodConversation || Seen("858dea82707e5df4392270f1ced1a71a") || scene.Choices.Any(c => Seen(c.Reply.Id)),
                "Room_distract" or "Third_Disctract" => Closed(story, 0),
                "Shrine_Final" => Closed(story, 0),
                "Demon_Sermon" => Closed(story, 1),
                "Dream_Start" or "Dream_End" => Closed(story, 2) || Redeemed,
                "HeartsDesire" => Closed(story, 1),
                "YozzAndGreybor" => Closed(story, 1),
                "Grimbor" when scene.FirstAct == 5 => Playing("GreyborTraitor") && !Playing("GreyborLoyal"),
                "Nenio" => Reached("NenioFriend"),
                "ktc_ElanCalls" => Playing("ElanWithUs"),
                _ => false
            };
        }

        private void RemainingChoices(List<IGameData> content, Story story)
        {
            var current = new List<IGameData>();
            var future = new List<IGameData>();
            foreach (var scene in Conversations.Where(s => s.Companion == story.Name && !Past(s, story))) {
                var rows = new List<GameDataCheck>();
                foreach (var answer in scene.Choices) {
                    if (Seen(answer.Reply.Id) || (scene.Scene == "FinneanLab" && answer.Number == 33 && !Playing("PlayerIsLich"))) {
                        continue;
                    }
                    var (label, state) = (scene.Scene, answer.Number) switch {
                        ("DaeranVsInquisitor", 18) => TribunalReply(),
                        ("AfterHorgus", 22) => CanStopCamellia ? ("She yields", Complete) : ("Combat risk", Failed),
                        ("FoxMyself", 21) when Playing("NenioFriend") => ("Friendship", Complete),
                        ("SeelahInDoubt", 23) when Score(Lawfulness) is >= 3 and <= 4 => ("Lawful", Complete),
                        _ => (answer.Label, answer.State)
                    };
                    rows.Add(Choice(answer.Reply, label, state));
                }
                if (rows.Count > 0) {
                    bool later = _player.Chapter < scene.FirstAct;
                    string title = later ? $"Act {scene.FirstAct} · {scene.Title}" : scene.Title;
                    (later ? future : current).Add(Checklist(title, rows));
                }
            }
            if (current.Count + future.Count > 0) {
                content.Add(Message("Some replies require earlier choices or checks. Effects use your current save and can change before the conversation."));
            }
            if (current.Count > 0) {
                content.Add(Object($"Act {_player.Chapter} dialogue choices · Spoilers", current, isCollapsable: true));
            }
            if (future.Count > 0) {
                content.Add(Object("Later acts · Spoilers", future, isCollapsable: true));
            }
        }

        private void ExplainOutcome(List<IGameData> content, Story story, bool open)
        {
            switch (story.Name) {
                case "Daeran":
                    Daeran(content, story, open);
                    break;
                case "Ember":
                    Ember(content, story, open);
                    break;
                case "Greybor":
                    Greybor(content, story, open);
                    break;
                case "Regill":
                    Regill(content, open);
                    break;
                case "Arueshalae":
                    content.Add(Checklist("The dream", [
                        new("Arueshalae’s path", Redeemed ? "Redemption recorded" : Reached("ArueshalaeIsEvil") ? "Corruption recorded" : "Unresolved",
                            Redeemed ? Complete : Reached("ArueshalaeIsEvil") ? Failed : Pending)
                    ]));
                    if (open && !Redeemed) {
                        content.Add(Message(Closed(story, 2) ? "Continue What Do You Dream Of? in Act 5."
                            : "In Dreams in Ruin, ask what comes next. Discuss the nightmare, the table and the possibility of a real dream. Telling her to burn everything leads to corruption."));
                    }
                    break;
                case "Camellia":
                    content.Add(Checklist("Sparing the servants", [
                        FlagRecord("Camellia_MurderCounter", Murders),
                        Check("Can forbid the killings without combat", CanStopCamellia,
                            "The confrontation accepts an active romance or a murder counter from 5 through 100.")
                    ]));
                    if (open) {
                        content.Add(Message("Check again after Horgus. Killing him in the confrontation can add three points. The two identical replies at the brothel depend on which victim was chosen."));
                    }
                    break;
                case "Seelah":
                    Seelah(content, open);
                    break;
                case "Finnean":
                    if (open) {
                        content.Add(Message("To keep Finnean with you, pass the Diplomacy check before reminding him he is a Pathfinder. Breaking the skull releases his soul and leaves a weapon."));
                    }
                    break;
                case "Nenio":
                    content.Add(Checklist("Enigma", [
                        Check("Friendship experiment", Playing("NenioFriend"), "Unlocks the reply about your experiments."),
                        Check("Nenio returned after the confrontation", Seen("c214b2d290676f344a9227a2711393a6"))
                    ]));
                    if (open) {
                        content.Add(Message("Ask Nenio to leave with you first. You can also appeal to her work with Diplomacy or discuss her nature with Knowledge (Arcana)."));
                    }
                    break;
                case "Ulbrig":
                    if (open) {
                        content.Add(Message("For a compromise in Gundrun, ask Ulbrig for his suggestion before recommending it to Kerenai. Supporting Sigvorn or Ysenna leads to a different resolution."));
                    }
                    break;
                case "Woljif":
                    Woljif(content, open);
                    break;
            }
        }

        private bool Redeemed => Seen("8705301a2f15c6a46b68eb799e79e3b7") || Seen("9ece6d71cb905a84abc7e565442fe7b9");
        private bool CanStopCamellia => Playing("CamelliaRomance_Start") || Score(Murders) is >= 5 and <= 100;

        // Daeran_GoodDialogChoice can be Started but inactive until its parent quest starts.
        private bool GoodConversation => Playing("Daeran_GoodDialogChoice") ||
            (State("Daeran_GoodDialogChoice") == EtudeStates.Started && !Playing("Daeran_Q3")
             && _facts[_ids["Daeran_GoodDialogChoice"]].Any(f => !f.IsCompleted && !f.CompletionInProgress));
        private bool ExcludedPath => Playing("PlayerIsLocust") || Playing("PlayerIsDemon") || Playing("PlayerIsLich") || Playing("PlayerIsDevil");

        private (string, GameDataCheckState) TribunalReply()
        {
            if (Score(TrustScore) < 16) {
                return ("Daeran turns on Liotr", Failed);
            }
            if (Score(TrustScore) < 25 || !GoodConversation || ExcludedPath) {
                return ("Lobotomy risk", Failed);
            }
            return Playing("Daeran_GoodDialogChoice") ? ("Favorable verdict", Complete) : ("Pending Act 5 check", Warning);
        }

        private void Daeran(List<IGameData> content, Story story, bool open)
        {
            content.Add(Checklist("Liotr’s tribunal", [
                new("Trust", $"{Score(TrustScore)} / 25", Score(TrustScore) >= 25 ? Complete : Pending),
                Check("Support after Heaven’s Edge", GoodConversation, GoodConversation && !Playing("Daeran_GoodDialogChoice")
                    ? "Recorded. The marker must become active during One Final Breath." : null),
                Check("Current path permits a favorable verdict", !ExcludedPath, "Demon, Lich, Devil and Swarm block this outcome.")
            ]));
            if (!open) {
                return;
            }
            var (result, state) = TribunalReply();
            content.Add(Recommendation($"Handing Daeran over · {result}",
                "Below 16 trust, Daeran attacks Liotr. At 16 or more, the favorable tribunal route still requires 25 trust, the supportive conversation and an eligible path. Attacking Liotr yourself starts a separate ending.",
                state == Failed ? GameDataMessageType.Warning : GameDataMessageType.Info));
            OfferScore(content, story, TrustScore, "DaeranTrust_Counter", 25, "Raise trust to 25",
                g => g._player.Chapter is 3 or 4 && g.GoodConversation && !g.ExcludedPath && g.Score(TrustScore) < 25);
        }

        private void Ember(List<IGameData> content, Story story, bool open)
        {
            int good = Score(EmberGood), law = Score(EmberLaw), evil = Score(EmberEvil);
            string outcome = good >= law && good >= evil ? "Good" : law >= evil ? "Lawful" : "Evil";
            content.Add(Checklist("Influence on Ember", [
                FlagRecord("EmberEnding_Good", EmberGood), FlagRecord("EmberEnding_Law", EmberLaw), FlagRecord("EmberEnding_Evil", EmberEvil)
            ]));
            if (!open) {
                return;
            }
            content.Add(Recommendation($"Current lead · {outcome}",
                "When The Blessed is completed, Good wins ties. Lawful must beat Good and at least match Evil. Evil must exceed both other scores. An absent counter counts as zero."));
            OfferScore(content, story, EmberGood, "EmberEnding_Good", Math.Max(law, evil), "Bring Good into the lead",
                g => g._player.Chapter == 4 && g.QuestState(story.Quests[1].Id) == "Completed" && g.QuestState(story.Quests[^1].Id) == null
                    && g._player.UnlockableFlags.Items.Count(f => f.Key == EmberLaw) <= 1
                    && g._player.UnlockableFlags.Items.Count(f => f.Key == EmberEvil) <= 1
                    && g.Score(EmberGood) < Math.Max(law, evil) && g.Score(EmberLaw) == law && g.Score(EmberEvil) == evil);
        }

        private void Greybor(List<IGameData> content, Story story, bool open)
        {
            bool loyal = Playing("GreyborLoyal");
            bool traitor = Playing("GreyborTraitor");
            int score = Score(Loyalty);
            string forecast = score switch {
                >= 1 and <= 18 => "Loyalty expected",
                >= -16 and <= 0 => "Betrayal risk",
                _ => "Outside known range"
            };
            content.Add(Checklist("The Price of Loyalty", [
                FlagRecord("GrimborCounter", Loyalty),
                new("Act 5 allegiance", loyal ? "Loyal" : traitor ? "Betrayal" : _player.Chapter < 5 ? forecast : "Unconfirmed",
                    loyal ? Complete : traitor ? Warning : Neutral),
                Check("Member of the guild", Playing("GreyborInTheGuild"))
            ]));
            if (open) {
                content.Add(Message("Act 5 checks for 1–18 loyalty points when it starts. To suggest a family reunion later, ask about his family first, then his daughter when discussing his future."));
                OfferScore(content, story, Loyalty, "GrimborCounter", 1, "Raise loyalty to 1",
                    g => g._player.Chapter == 4 && g.Score(Loyalty) is >= -16 and <= 0 && g.Absent("GreyborLoyal") && g.Absent("GreyborTraitor"));
            }
        }

        private void Regill(List<IGameData> content, bool open)
        {
            var flag = Flag(Tribunal);
            bool path = Playing("PlayerIsAzata") || Playing("PlayerIsTrickster") || Playing("PlayerIsDemon") || Playing("PlayerIsDragon");
            GameDataCheck Point(string label, bool applies, int delta = 1) =>
                new(label, applies ? delta.ToString("+0;-0") : "—", applies ? delta > 0 ? Warning : Complete : Neutral);
            content.Add(Checklist("The Final Verdict · Known modifiers", [
                Point("Azata, Trickster, Demon or Gold Dragon", path),
                Point("Regill disapproved of the earlier test", Playing("Q2_RegillDispleased")),
                Point("Nocticula’s offer", Playing("NocticulaOffer")),
                Point("Baphomet’s offer", Playing("BaphometOffer")),
                Point("Yaker speaks as ambassador", Playing("YakerToAmbassador"), -1),
                FlagRecord("TribunalFlag", Tribunal)
            ]));
            if (open || flag != null) {
                content.Add(Message("The tribunal turns hostile at 3–10 points. A result of 2 avoids combat, while 1 or less can earn extra support. Passing the Diplomacy or Knowledge (Arcana) check avoids a point. Hellknight or Signifer status can subtract one."));
            }
        }

        private void Seelah(List<IGameData> content, bool open)
        {
            content.Add(Checklist("The Weight of My Sword · Best ending", [
                Check("Jannah free or among the Condemned", Playing("JannaFree") || Playing("JannaInCondemned")),
                Check("Earlier inspiration for Elan", Playing("ElanInspiredGood") || Playing("ElanInspiredLawful")),
                Check("Elan is not in despair", !Playing("ElanDesperate")),
                FlagRecord("Seelah_Lawfulness", Lawfulness)
            ]));
            if (open) {
                content.Add(Message("If Elan is in despair, the chance to rally him requires earlier inspiration and a Diplomacy check. The separate lawful response checks for 3–4 lawfulness points."));
            }
        }
    }
}
