using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;
using static Arcemi.Models.GameDataCheckState;
using static Arcemi.Models.Kingmaker.KingmakerStoryIds;

namespace Arcemi.Models.Kingmaker
{
    internal sealed partial class KingmakerStoryGuide
    {
        private string Reply(string id, string hint) => Answer("", id, hint).Detail;

        private void PartnerGuidance(List<IGameData> content, Counter counter, int? score, string wedding)
        {
            if (counter.Value == ValerieRomanceCounterValue) {
                return;
            }
            if (score < 0 || score > 100) {
                content.Add(Recommendation("Review the score", score < 0
                    ? "The romance is locked. Ordinary dialogue gains cannot restart it."
                    : "The score exceeds the epilogue value of 100.", GameDataMessageType.Warning));
                return;
            }
            if (counter.Value == VarnRomanceCounterValue) {
                VarnGuidance(content);
                return;
            }
            if (score == 100) {
                var decision = wedding == null ? null : Flag(wedding);
                string next = wedding == null ? "Check the sisters’ final conversation under Epilogue conditions."
                    : decision.HasValue ? "The wedding decision is recorded."
                    : "The wedding decision is absent. Check the related answer under Epilogue conditions.";
                content.Add(Recommendation("Final score reached", next));
                return;
            }
            string house = counter.Value switch {
                OctaviaRomanceCounterValue => ClearedOctavia,
                RegongarRomanceCounterValue => ClearedRegongar,
                TristianRomanceCounterValue => ClearedTristian,
                _ => ClearedTwins
            };
            bool sisters = counter.Value is KalikkeRomanceCounterValue or KanerahRomanceCounterValue;
            if (!sisters && (Flag(house).HasValue || Flag(Chapter6Finale).HasValue || Flag(Chapter7Finale).HasValue)) {
                content.Add(Recommendation("Review the ending", "The save has progressed beyond the earlier romance scenes. The score is below 100. Check the epilogue conditions and saved decisions before editing."));
                return;
            }
            if (counter.Value is OctaviaRomanceCounterValue or RegongarRomanceCounterValue) {
                OctaviaAndRegongar(content, counter.Value == OctaviaRomanceCounterValue, score);
            }
            else if (counter.Value == TristianRomanceCounterValue) {
                TristianGuidance(content, score);
            }
            else {
                SisterGuidance(content, counter.Value == KalikkeRomanceCounterValue, score);
            }
        }

        private GameDataCheck QuestCheck(string id, string title)
        {
            string state = QuestState(id);
            return new(title, state ?? "Not recorded", state switch {
                "Completed" => Complete, "Failed" => Failed, "Started" => Pending, _ => Neutral
            });
        }

        private void OctaviaAndRegongar(List<IGameData> content, bool octavia, int? score)
        {
            int? other = Flag(octavia ? RegongarRomanceCounterValue : OctaviaRomanceCounterValue);
            bool both = other is >= 1 and <= 100;
            var later = new List<IGameData>();
            var checks = new List<GameDataCheck>();
            string partner = octavia ? "Regongar" : "Octavia";
            string name = octavia ? "Octavia" : "Regongar";
            if (score < 60 && history.ConversationSeen("295b3a90a54cca54db384a1b87278172")) {
                content.Add(Recommendation("Review the relationship decision", "The conversation after Cruel Justice has started. The score is below 60. Check the selected answers before editing."));
                return;
            }
            if (score is null or < 30) {
                string solo = octavia ? Reply("b4c3d80e70d3cf049928a062753e6d6d", "Ask to spend the night alone with Octavia.")
                    : Reply("b6daaff935a6f5c48863df0b429b7f86", "Leave with Regongar.");
                content.Add(Recommendation("What to do next · First invitation",
                    $"The capital event checks for a score of exactly 29 and both companions. For {name} alone, choose {solo} To pursue both, agree that three is more fun."));
            }
            if (score is null or < 60) {
                checks.Add(QuestCheck(CruelJustice, "Cruel Justice"));
                // Either partner can satisfy the event check with their own two cues and 59.
                bool alternate = other == 59 && history.Seen(octavia ? "a963bb7b447ddce49848a9d599aa0daa" : "8d26f0723b9c8d946a94f36b93e1f978")
                    && history.Seen(octavia ? "bb27fe36b2bf64041be87dc30ea3d6a9" : "fce91f38670bb744a83a6e21f8b5e88f");
                if (score >= 30) {
                    content.Add(Recommendation("What to do next · Cruel Justice", alternate
                        ? $"{partner} already meets the score and camp checks. Both companions and completion of Cruel Justice are also required."
                        : $"Finish Cruel Justice and reach exactly 59 with {name}. Rest with {name} for both listed camp scenes. Either partner can qualify with their own score and both of their scenes."));
                }
                if (octavia) {
                    Camp("Leaving", "8d26f0723b9c8d946a94f36b93e1f978", 40, "Hear Octavia out when she approaches you about leaving.");
                    Camp("Running away", "fce91f38670bb744a83a6e21f8b5e88f", 55, Reply("3c0eb7c1b21b9bd498df36b620b1d081", "Agree to run away with her."));
                }
                else {
                    Camp("Regongar’s wounds", "a963bb7b447ddce49848a9d599aa0daa", 40, Reply("6973748c5bfcb76428efc1bc7472d64c", "Tell Regongar you’re worried about him."));
                    Camp("Regongar is drunk", "bb27fe36b2bf64041be87dc30ea3d6a9", 55, Reply("2238fe962e3c1ea4d807e50c6024f029", "Tell him to stop fooling around because you need him."));
                }
                if (!history.ConversationSeen("295b3a90a54cca54db384a1b87278172")) {
                    bool quarrel = history.Seen("e10620940c1c6ca48ad72a9d4aa4dcf6");
                    checks.Add(Check("Shared route · Quarrel", quarrel, "Camp with both companions when either score reaches 45."));
                    string joint = "For the shared route, hear their quarrel at camp first. One score must be 59 and the other at least 45. "
                        + Reply("ae22d61b2cfd47a4bbeec84f1fb67421", "Stop them before they say something they will regret.") + " "
                        + Reply("8b6f2df6a9f68534a8871de5a923f116", "Tell them you love them both.");
                    (score >= 45 || other >= 45 ? content : later).Add(Recommendation("Keeping both romances", joint));
                }
            }
            else if (both) {
                checks.Add(QuestCheck(Highborn, "Highborn at Heart"));
                checks.Add(QuestCheck(NoMansSlave, "No Man’s Slave"));
                checks.Add(new(partner, Display(other), other is >= 80 and <= 99 ? Complete : Pending));
                content.Add(Recommendation("What to do next · Shared ending", other == 100
                    ? $"{partner} is already at 100. The shared scene checks for one score at 99 and the other at 80–99. Review the saved scores."
                    : "Complete both personal quests. Rest with both companions at 70 and again at 80. The shared scene needs one score at 99 and the other at 80–99."));
                Camp("Their past", "718b44781a7f6cd4680846ef1a7875b5", 70, "Hear them discuss their past together.", true);
                Camp("Together", "67a6f11fecaeeda4b89f58b08f584ba9", 80, Reply("a04e26f1e7e1a7f47a5d37f0ceee83ed", "Say that being together now is what matters."), true);
            }
            else {
                checks.Add(octavia ? QuestCheck(Highborn, "Highborn at Heart") : QuestCheck(NoMansSlave, "No Man’s Slave"));
                content.Add(Recommendation("What to do next · Solo ending",
                    $"Complete {name}’s personal quest and hear both camp conversations. The solo scene checks for exactly 99 with {name} and no score of 1–100 with {partner}."));
                if (octavia) {
                    Camp("Octavia’s apology", "67423523fb0f6eb469e6d96876ad964c", 70, Reply("5e261832e1b34664ab85ca58f7528218", "Hold Octavia and thank her for saying it."));
                    Camp("Octavia’s doubts", "772b8c5672129a443ac9391a4c9073f2", 80, Reply("154c313d4ce98294b94a673aeccc8484", "Promise never to leave her."));
                }
                else {
                    Camp("Freedom", "b795ac8796faf5e4695c702f855166e5", 70, Reply("a0d783373b69edb499626fc0c8e85220", "Hug Regongar without a word."));
                    Camp("Will you need me?", "e1b17e4748a976a4ea6c079a042ce930", 80, Reply("190a7eba836c3804da9e792187c4ab07", "Tell him you love him and will never leave him."));
                }
            }
            content.Add(Checklist("Current requirements", checks));
            AddGuideSpoilers(content, "Later choices", later);

            void Camp(string title, string cue, int minimum, string hint, bool joint = false)
            {
                bool seen = history.Seen(cue);
                bool inRange = score >= minimum && (!joint || other >= minimum);
                checks.Add(new(title, seen ? "Recorded" : inRange ? "In range" : "Upcoming", seen ? Complete : Pending,
                    joint ? $"Both scores at least {minimum}" : $"Camp with {name} at {minimum} or higher"));
                if (!seen) {
                    (inRange ? content : later).Add(Recommendation("Camp · " + title, hint));
                }
            }
        }

        private void TristianGuidance(List<IGameData> content, int? score)
        {
            const string varnhold = "d17bf30b5c2e33544be4524d3b43c4ff";
            const string season = "1779cbf59fb93f64cbaf02495ba6b8ec";
            var later = new List<IGameData>();
            if ((score is null or 0) && !history.ConversationSeen("7b7809b4052dd224c9dc14fe8578a92e") && !Completed(season)) {
                content.Add(Recommendation("What to do next · At camp", "Before completing Season of Bloom, rest with Tristian. A female protagonist can say "
                    + Reply("a69076d447fd07742b1eb7b3e672396d", "I wouldn’t mind if we were closer.") + " Then clarify " + Reply("cab9754af877fad4d9cbfd945b3e59ef", "That’s not what I meant.")));
            }
            else if (score is null or < 59) {
                content.Add(Recommendation("What to do next · Tristian", "Build the romance to 59 and complete Kingdom of the Cleansed. For the later reconciliation, find Tristian before completing Hour of Rage."));
            }
            else if (score == 60 && !history.Seen("96b5d1579a7443e448050c8d064fb31d")) {
                content.Add(Recommendation("What to do next · The Varnhold Vanishing", QuestState(varnhold) is null or "None"
                    ? "The next relationship scene checks for exactly 60 and the start of The Varnhold Vanishing."
                    : "The score and quest conditions match. Keep Tristian available for the conversation."));
            }
            else if (score is 59 or 60) {
                bool late = Completed("043b8aa0f3f7b6747900e4be2905e48d") || history.ConversationSeen("be3c02e3a317f0241a1a08e182ca58bf");
                bool rival = Flag(OctaviaRomanceCounterValue) is >= 30 and <= 100 || Flag(RegongarRomanceCounterValue) is >= 30 and <= 100;
                if (late) {
                    content.Add(Recommendation("Review the reconciliation", "Hour of Rage is complete or Tristian’s final angel conversation has started. The score is still below the 65 required at the coronation. Changing the score cannot replay a past coronation.", GameDataMessageType.Warning));
                }
                else {
                    content.Add(Recommendation("What to do next · Reconciliation", "Complete Kingdom of the Cleansed and reach Tristian before finishing Hour of Rage. The reply after the Oculus shatters can set the score to 65 and end the Octavia and Regongar romances."));
                    if (score == 59 && rival) {
                        content.Add(Recommendation("Competing romance", "At 59, a score of 30–100 with Octavia or Regongar blocks this route. If asked to choose, this answer commits to Tristian and ends both other romances. " + Reply("e47933f73f3d8e0428b8396baa493935", "Tell him he is the only one for you."), GameDataMessageType.Warning));
                    }
                    if (score == 60 && Flag("bdada4a87d0347248bb6b298b42fe9bf").HasValue && !history.ConversationSeen("6d73aeaf85e3fb141b95c9095e0fc609")) {
                        content.Add(Recommendation("After the betrayal", Reply("a77c260106fec4e48b80a1ec96d558a9", "Tell Tristian you do not believe he is doing this willingly.")));
                    }
                }
            }
            else if (score == 65 && !history.ConversationSeen("7382e81c64c536e42b045ad4aa183f52")) {
                content.Add(Completed("06d2bd987e75fe540a2ee2a6857830d2")
                    ? Recommendation("Coronation completed", "The second chance scene checks for an ongoing coronation. Check its history before editing.", GameDataMessageType.Warning)
                    : Recommendation("What to do next · Coronation", "Keep Tristian available during the coronation. When he asks for another chance, choose " + Reply("c67cef858fe5c78489c548b6e86266a4", "Tell him you still want to be with him.")));
            }
            else if (history.Seen("349c2454cb66e8f4cbd5a3fcbe3702d4")) {
                content.Add(Recommendation("Tristian’s gift", "The gift scene has already started. Check the final personal decision under Companions for his choice between Golarion and Sarenrae."));
            }
            else {
                content.Add(Recommendation("What to do next · Tristian’s gift", "Complete Saving Grace and reach 85–100. When he offers the gift, thank him. Refusing it ends the romance."));
                content.Add(Checklist("Gift requirements", [QuestCheck(SavingGrace, "Saving Grace"),
                    new("Romance score", Display(score), score >= 85 ? Complete : Pending)]));
            }
            if (score >= 59) {
                return;
            }
            Camp(20, "c6fc2cd1693dfb9478e56856ec9f5203", "What’s going on?", "3d6c7b75e9bf66941aa3446fe4ae2666", "Tell him you like him just as he is.", "f0f1959f7c6ced54cb0f587f38ba69a6", "Troll Trouble");
            Camp(35, "d0d8f221983861a4d996bb0e9ea67a12", "Curious mortals", "3bb0d06bb8929524c9c379066cb4e776", "Tell him you listen to your heart.");
            Camp(50, "be0f791eebf15c449975d2f275def524", "Bad writing", "4325890bcf1d1504bb127943c290bc7b", "Touch Tristian’s cheek.", season, "Season of Bloom");
            AddGuideSpoilers(content, "Later choices", later);

            void Camp(int minimum, string dialog, string title, string answer, string hint, string quest = null, string questTitle = null)
            {
                if (history.ConversationSeen(dialog) || history.Selected(answer)) {
                    return;
                }
                bool waiting = quest != null && QuestState(quest) is null or "None";
                string gate = waiting ? $"After starting {questTitle}, " : "";
                (score >= minimum && !waiting ? content : later).Add(Recommendation($"Camp · {title} · {minimum}–100", gate + Reply(answer, hint)));
            }
        }

        private void SisterGuidance(List<IGameData> content, bool kalikke, int? score)
        {
            if (history.ConversationSeen("b599c21730527d34985bb03515e7e474")) {
                content.Add(Recommendation("Review the reunion", "The sisters’ final conversation is recorded without the final score. Review the answers and Equilibrium outcome before editing.", GameDataMessageType.Warning));
                return;
            }
            bool both = Flag(KalikkeRomanceCounterValue) == 80 && Flag(KanerahRomanceCounterValue) == 80;
            string ending = both ? Reply("445f6ae4182b5d241a5cdfa24ff14466", "Invite both sisters to become your wives and consorts.")
                : kalikke ? Reply("2cf56076a5a684e4b9614c894c5af7da", "Ask Kalikke to be your consort.")
                : history.Seen("5d80f584b3b014e418a9f2aa9a513c8c") ? Reply("4b3515307bb51ec42822f0dc8a64cf7a", "Propose marriage to Kanerah.")
                : history.Seen("54cd8ceee4222024ba9c895b125a460f") ? Reply("7b6fe4fc6aaf6e844b35f32413c541b4", "Offer Kanerah the role of consort.")
                : "Review Kanerah’s turning point before the reunion.";
            if (score == 80) {
                content.Add(Recommendation("What to do next · Reunion", "If the option appears during the reunion, choose " + ending));
                content.Add(Checklist("Personal quest", [QuestCheck(Equilibrium, "Equilibrium")]));
                return;
            }
            if (kalikke) {
                if (history.Seen("656eb458a09e08849b3f60a2ac21182b")) {
                    content.Add(Recommendation("Review the camp conversation", "Kalikke’s conversation has started. Check the recorded answer before adjusting her score."));
                }
                else if (score is null or < 20) {
                    content.Add(Recommendation("What to do next · Kalikke", "Reach at least 20 for her protective dialogue options. Each of these replies can add 10 within the current limits."));
                    if (!history.ConversationSeen("c30057f7d0214734ca44aa26b818e966") && !history.Selected("3afffe10cebe7fe4098ca0ada6cca2e1")) {
                        content.Add(Recommendation("Sorrowflow", Reply("3afffe10cebe7fe4098ca0ada6cca2e1", "Tell her you would be happy to have a hug.")));
                    }
                    if (!history.ConversationSeen("561aff12d1b0ef64c9769ff69c39a006") && !history.Selected("776c888a6a65b1c42adfdba80b70ab09")) {
                        content.Add(Recommendation("When the sisters switch", Reply("776c888a6a65b1c42adfdba80b70ab09", "Tell Kalikke you wouldn’t mind her falling on you.")));
                    }
                }
                else {
                    content.Add(Recommendation("What to do next · At camp", "Rest with either sister in the party. When Kalikke approaches, choose " + Reply("9f3d5039fc60b554d8d3050ced1a31ab", "Tell her she is precious to you.")));
                }
                content.Add(Checklist("Camp encounter", [Gate("Sweet Teeth outcome", Flag("cba133b301cbfd146860455e0068177c") == 0,
                    "The encounter requires the saved outcome to be zero. A missing record does not count.")]));
            }
            else if (!history.Seen("c79a588f2a4cdaa4aa6632f24d09009a")) {
                content.Add(Recommendation("What to do next · Kanerah", "If she asks to keep the relationship private, agree. Refusing locks the romance. " + Reply("4e6146973ade9934c82b34d33ace656c", "Agree to keep it a secret.")));
            }
            else if (!history.Seen("e004243349e5a9c4886082faab2de247")) {
                bool coronation = quests?.Entries.Any(q => q.Objectives.Any(o => o.Blueprint == "90a59c41db23c0946904d21c8dd901c8" && o.State == "Completed")) == true;
                content.Add(Recommendation("What to do next · Turning point", "Reach 60 and attend the coronation. The answer you give Kanerah changes the proposal available later."));
                content.Add(Checklist("Turning point", [
                    Gate("Attend the Coronation!", coronation, "The objective must be complete."),
                    Answer("Marriage route", "d521cd0a3900ad24b9e7beb12c77addb", "Say you really like her."),
                    Answer("Consort route", "3b3073d30529bea45a1423618b14fef1", "Tell her time will tell.")
                ]));
            }
            else {
                content.Add(Recommendation("Review the turning point", "The conversation has started. Check the reply and the saved score before the reunion."));
            }
            AddGuideSpoilers(content, "Later choices", [Recommendation("Reunion", "At 80 with both sisters, look for the shared proposal. Individual answers depend on earlier conversations.")]);
        }

        private void VarnGuidance(List<IGameData> content)
        {
            int? ending = Flag(DLC2Ending);
            if (ending.HasValue || Completed("bdb0dc2ba6964134f9f79663333231ad")) {
                content.Add(Recommendation("Varnhold reunion", ending switch {
                    1 or 2 => "The imported outcome permits a wedding. Check Heroes’ Fate, Vordakai and the finale below.",
                    3 => "This outcome leads to mourning. Changing the score alone cannot change the imported ending.",
                    _ => "Check the imported Varnhold outcome under Epilogue conditions."
                }));
                return;
            }
            if (QuestState("da5e1a3a844089d469753f503a66d52c") == null && !Flag(VarnRomanceCounterValue).HasValue) {
                content.Add(Recommendation("Varnhold’s Lot", "The romance begins in the DLC. No imported ending or romance score is recorded here. Check the DLC save for the earlier conversations."));
                return;
            }
            if (history.ConversationSeen("e726e9f2bd6799d469f30d3e33a0c655") || history.Seen("19a0aa762f431e2438f8c33b1016a708")) {
                content.Add(Recommendation("Portal farewell", history.Seen("19a0aa762f431e2438f8c33b1016a708") ? "The kiss is recorded. The reunion also depends on the imported ending."
                    : "The farewell conversation is recorded. Review the history before changing the score."));
                return;
            }
            content.Add(Recommendation("Varnhold’s Lot · Portal farewell", Flag("a5be5b0b1c542f24a86dc9d5f07eb94d").HasValue
                ? "The alternate romance flag is present. It opens the kiss without the 90-point check."
                : "Reach 90–100 before Maegar leaves through the portal. The farewell kiss sets the score to 100."));
            if (QuestState("fb25b5ea3b85d674abaf1a0d5a68701e") == null && !history.ConversationSeen("9d27d2489a96ea642a615d462cd1327f") && !history.Selected("1f7f16038153be144986dbaaaeb16fa6")) {
                content.Add(Recommendation("Quartermaster", Reply("1f7f16038153be144986dbaaaeb16fa6", "Mention sharing a tent.")));
            }
            if (!history.ConversationSeen("ed255913446f3a9449c59d290c69cde5") && !history.Selected("c13cdf1e4f1c64d49a9f9d8d080ff834")) {
                AddGuideSpoilers(content, "Later choices", [Recommendation("Injured dragon", Reply("c13cdf1e4f1c64d49a9f9d8d080ff834", "Ask about the future Lady Varn."))]);
            }
        }
    }
}
