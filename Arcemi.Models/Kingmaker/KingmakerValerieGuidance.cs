using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;
using static Arcemi.Models.GameDataCheckState;
using static Arcemi.Models.Kingmaker.KingmakerStoryIds;

namespace Arcemi.Models.Kingmaker
{
    internal sealed partial class KingmakerStoryGuide
    {
        // Camping encounters 01–06 test inclusive score ranges. Their dialogue actions
        // unlock event flags which the three capital scenes check independently.
        private sealed record Camp(string Name, int From, int To, string FlagId, string AnswerId, string Hint);

        private static readonly Camp[] ValerieCamps = [
            new("A little help", 15, 29, "51542f5a64fd184419305f17401cacac", "22b7d8c196ab1b142b1fa5a44f2ba335", "Offer to help with her buckle."),
            new("Who leads in a dance", 35, 59, "44c74fc6f5f88da4a8f4e6cd92a12d30", "3c5e26b06b0141241a4998f038b1ae6e", "Tell her you’re sorry that happened to her."),
            new("How to get rid of a scar", 45, 59, "b31769783fffaa0448ec90e00f9afea2", "4563cb98c9a855f428583f53f08ea7a2", "Ask her not to risk her life."),
            new("Gift", 70, 99, "35611df75ce83464b965fc6b366ba8b9", "228cd6014bd89e044b5f35a218886618", "Thank her for the great gift."),
            new("I want to be myself", 85, 99, "4937a1d30c5cabc47bc25253d182582f", "4df7eb84b4a383e44a71dd6d24472d32", "Tell Valerie she is amazing.")
        ];

        private sealed record ValerieScene(int Score, string QuestId, string Quest, string Dialog, string Name, string Hint);

        private static readonly ValerieScene[] ValerieScenes = [
            new(29, "148cc90845bafb64a8368ad320fa0b59", "Shelyn’s Chosen", "97f06d9a0c2e76548a1378f4256973d4",
                "Capital tavern · Attraction", "Tell her she will always be beautiful or that you value her for more than beauty. Both replies open the 30–59 range."),
            new(59, "44edece41cc0ca34897f8534fd8e8d62", "Burning Bridges", "6d90829235dbe3d43b88703811d94808",
                "Capital tavern · Let your hair down", "Kiss Valerie to open the 60–99 range. Pulling away to preserve the friendship ends the romance."),
            new(99, "9803b9cde6935db4d82dc40824eb1c73", "Judgment of the Gods", "b5a17447a1d80774390a9f12632ed365",
                "Final conversation", "Kneel to propose or embrace Valerie to stay together without marriage. Both lead to 100.")
        ];

        private IReadOnlyList<IGameData> ValerieGuidance(int? score, int? upper)
        {
            if (score < 0) {
                return [Recommendation("Romance ended", "The counter is locked. Ordinary dialogue gains cannot restart this romance.", GameDataMessageType.Warning)];
            }
            if (score == 100) {
                bool wedding = Flag(ValerieRomanceWeddingPlanned).HasValue;
                bool embrace = Flag(ValerieRomanceNoWeddingPlanned).HasValue;
                string result = wedding == embrace ? "Check the wedding decision under Epilogue conditions. The save does not identify a single outcome."
                    : wedding ? "The proposal is recorded." : "The decision to stay together without a wedding is recorded.";
                return [Recommendation("Final score reached", result + (Flag(ClearedValerie).HasValue ? "" : " Her House clearance is still unrecorded."))];
            }
            if (score > 100) {
                return [Recommendation("Review the score", "The saved score exceeds the final romance value of 100.", GameDataMessageType.Warning)];
            }

            // PcMale uses UnitEntityData.Gender, which reads Descriptor.CustomGender
            // before falling back to the blueprint. The doll can differ.
            if (protagonistGender?.Invoke() == "Female") {
                return [Recommendation("Valerie’s romance scenes", "The saved protagonist is female. Valerie’s camp and capital scenes require a male protagonist. Changing only the score cannot trigger them.", GameDataMessageType.Warning)];
            }

            var scene = ValerieScenes.First(s => !score.HasValue || score <= s.Score);
            var current = new List<IGameData>();
            var later = new List<IGameData>();
            var progress = new List<GameDataCheck> { new("Target score", scene.Score.ToString(), score == scene.Score ? Complete : Pending) };
            bool first = scene == ValerieScenes[0];
            bool blocked = first && Completed(ValerieScenes[2].QuestId);
            string state = quests?.Entries.FirstOrDefault(q => q.Blueprint == scene.QuestId)?.State;
            if (blocked || state == "Failed" || history.ConversationSeen(scene.Dialog)) {
                string reason = blocked ? "Judgment of the Gods has already closed the first tavern scene."
                    : state == "Failed" ? $"{scene.Quest} failed. The scene requires it to be complete."
                    : "This conversation is already in the history. Changing the score alone cannot replay it.";
                return [Recommendation("Review the romance route", reason, GameDataMessageType.Warning)];
            }

            if ((!score.HasValue || score < 15) && !history.ConversationSeen("df616f666c252fb46bd8511827c698bb")) {
                current.Add(Recommendation("Oleg’s Trading Post", "If Valerie asks about your plans, tell her you hope she will be beside you."));
            }
            bool missingCamp = false;
            foreach (var camp in ValerieCamps) {
                if (camp.To < scene.Score) {
                    continue;
                }
                if (Flag(camp.FlagId).HasValue) {
                    if (camp.To == scene.Score) {
                        progress.Add(new(camp.Name, "Recorded", Complete));
                    }
                    continue;
                }
                bool inRange = score >= camp.From && score <= camp.To;
                if (camp.To == scene.Score) {
                    missingCamp = true;
                    progress.Add(new(camp.Name, inRange ? "In range" : "Upcoming", Pending, $"Camp · {camp.From}–{camp.To}"));
                }
                var answer = Answer(camp.Name, camp.AnswerId, camp.Hint);
                (inRange ? current : later).Add(Recommendation($"Camp · {camp.Name} · {camp.From}–{camp.To}", answer.Detail));
            }
            bool conflict = scene.Score == 59 && (Flag(OctaviaRomanceCounterValue) is >= 1 and <= 100
                || Flag(RegongarRomanceCounterValue) is >= 1 and <= 100);
            if (conflict) {
                current.Add(Recommendation("Competing romance", "Octavia or Regongar blocks the tavern scene. At 59, if the other score is 30–59, camp with Valerie. Telling her there is room only for her can end the other romance.", GameDataMessageType.Warning));
            }
            bool ready = score == scene.Score && !missingCamp && !conflict && state == "Completed";
            string next = ready ? scene.Hint : score == scene.Score ? "Check the remaining requirements below."
                : $"Build Valerie’s score to {scene.Score}.";
            if (missingCamp) {
                next += " Rest with Valerie in the party during the listed score ranges. Camp scenes require a male protagonist and may take several rests.";
            }
            if (state != "Completed") {
                next += $" Complete {scene.Quest}." + (first ? " See the tavern scene before finishing Judgment of the Gods." : "");
            }
            if (upper < scene.Score && score != scene.Score) {
                next += $" The saved upper limit of {upper} prevents ordinary increases to {scene.Score}.";
            }
            current.Insert(0, Recommendation($"What to do next · {scene.Name}", next));
            progress.Add(new(scene.Quest, state ?? "Not recorded", state == "Completed" ? Complete : Pending));
            current.Add(Checklist("Current requirements", progress));
            foreach (var future in ValerieScenes.Where(s => s.Score > scene.Score || (s == scene && !ready))) {
                later.Add(Recommendation($"{future.Score} · {future.Name}", $"Requires {future.Quest}. {future.Hint}"));
            }
            AddGuideSpoilers(current, "Later choices", later);
            return current;
        }
    }
}
