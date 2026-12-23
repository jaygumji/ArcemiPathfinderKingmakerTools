using System;
using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;
using static Arcemi.Models.GameDataCheckState;

namespace Arcemi.Models.Warhammer40KRogueTrader
{
    internal sealed partial class W40KRTStoryGuide
    {
        private bool Completed(string id) => _states[id].Any(e => e.Value == EtudeStates.Completed);

        private static bool Opening(Choice choice) => choice.Effect.StartsWith("Start", StringComparison.Ordinal)
            || choice.Effect is "Flirt" or "Possible start";

        private void AddGuidance(List<IGameData> content, Story story, GameDataCheck[] quests)
        {
            bool romance = story.Route != null;
            bool active = romance && Playing(story.Route.ActiveId);
            bool former = _roster[story.UnitId].Contains(CompanionPartState.ExCompanion);
            string departure = story.Name switch {
                "Cassia" => "3dc1f3c25dd14cc1aa4e491e1c5d86df",
                "Heinrix" => "04a33b4bb13047b6b05c0692811e31d2",
                "Jae" => "c9a72105479f4375a04fca7d77442fa9",
                "Kibellah" => "be666961d213479c84c70e7a892fe436",
                "Marazhai" => "b8f823d5bff64d8ebc68fddf06f6a1a3",
                "Solomorne" => "9319e2f46a7f40fc8e58992663950800",
                "Stella" => "2dae7ef1ccc24d48a0a8f764ebee92bb",
                "Yrliet" => "12abc6230326486e8907320a88307e01",
                _ => null
            };
            bool banished = departure != null && Recorded(departure);
            bool unavailable = story.Name switch {
                "Heinrix" => Recorded("2bbb9cc7974a4d64993832846c742f73"),
                "Marazhai" => Recorded("034d76ac4ee847cf8ed30f6288fc6be4") || Recorded("f754aa4a626b4937a67f1eb60285dbce"),
                "Idira" => Recorded("03d0423abf7849008652841acd352bb8"),
                "Eogunn" => Recorded("f665d6f36f30450595a69eaedea7f0f2") || Recorded("4a81038b4912443baae01d0fe7bc2be4"),
                _ => false
            };
            bool finished = former || banished || unavailable || (romance && (story.Route.Breakups.Any(b => Recorded(b.Id))
                || story.Route.Endings.Any(e => Recorded(e.Id)) || Completed(story.Route.ActiveId)
                || _states[story.Route.ActiveId].Any(e => e.Value == EtudeStates.PreCompleted)));
            List<IGameData> later = [];
            if (banished) {
                content.Add(Recommendation("Banishment recorded", "Review the banishment etude and roster before relying on later scenes.", GameDataMessageType.Warning));
            }
            else if (former) {
                content.Add(Recommendation("Former companion", "The roster records a departure. Check membership and story milestones before relying on later scenes.", GameDataMessageType.Warning));
            }
            else if (!finished) {
                if (romance) {
                    RomanceGuidance(content, later, story, active);
                }
                else if (_chapter == 4 && story.Name == "Pasqal" && !_quests.Contains(story.Quests[^1].Id)
                    && !Recorded("f63fd00d392a4eb6aff0ce431654f72b")) {
                    content.Add(Recommendation("Let the Cycle Be Discontinued", QuestComplete("96841121b9744be18099b1be0b022e29")
                        ? "The Siege is complete. Watch for the system event at the forge world that starts Pasqal’s second quest sequence."
                        : "Finish The Siege. The system event at the forge world then starts Pasqal’s second quest sequence."));
                }
                if (active) {
                    var companion = Companions.Single(c => c.Name == story.Name);
                    foreach (var quest in companion.Quests.Where(q => _quests[q.Id].Any(f => f.State == "Started"))) {
                        AddDeadline(content, quest, Quest(quest).Label, romanceOnly: true);
                    }
                }
                foreach (var quest in story.Quests.Zip(quests)) {
                    if (quest.Second.State == Pending) {
                        AddDeadline(content, quest.First, quest.Second.Label, romanceOnly: false);
                        content.Add(Recommendation(quest.Second.Label, ObjectiveHint(quest.First)));
                        if (quest.First.Key == "Aimed_Sororitas_Q2_quest" && _chapter == 4 && !QuestComplete("96841121b9744be18099b1be0b022e29")
                            && _quests[quest.First.Id].SelectMany(q => q.PersistentObjectives)
                                .Any(o => o.Blueprint == "0428dd56b44c497aa0a87f60775d07a9" && o.State == "Started")) {
                            content.Add(Recommendation("Argenta · Waiting for news", "Finish The Siege so Argenta can approach you at the forge world."));
                        }
                    }
                    else if (quest.Second.State == Failed) {
                        content.Add(Recommendation(quest.Second.Label, "This quest failed. Review its objectives and the recorded choices before relying on later scenes.", GameDataMessageType.Warning));
                    }
                }
            }

            AddScenes(content, story, quests, active, finished, later);
        }

        private void AddScenes(List<IGameData> content, Story story, GameDataCheck[] quests, bool active, bool finished, List<IGameData> later)
        {
            List<IGameData> history = [];
            List<IGameData> other = [];
            var current = new List<IGameData>();
            foreach (var scene in story.Choices.GroupBy(c => (c.Scene, c.From, c.Through))) {
                var (name, from, through) = scene.Key;
                bool selected = scene.Any(c => _answers.Contains(c.Id));
                bool moreReplies = scene.Key.Scene == "Love until death" && active && _chapter == 4
                    && !Recorded("52a5776232fb42b0ad87230026cb9d13") && scene.Any(c => !_answers.Contains(c.Id));
                bool opening = scene.All(Opening);
                bool hidden = opening && story.Name == "Yrliet" && !CompletedYrlietOpening();
                var target = selected && (!moreReplies || finished) ? history
                    : finished || hidden || _chapter > through || (active && opening) ? other
                    : _chapter < from ? later
                    : story.Route != null && !active && !opening ? other : current;
                string heading = from == through ? $"Chapter {from} · {name}" : name;
                target.Add(Checklist(heading, scene.Select(c => new GameDataCheck(c.Summary, c.Effect,
                    c.Effect is "End" or "Failure" or "Death" or "Blocks true ending" or "Inquisition" ? Warning
                        : _answers.Contains(c.Id) ? Complete : Neutral,
                    _answers.Contains(c.Id) ? "Selected in this save" : null)).ToArray()));
            }
            if (current.Count > 0) {
                content.Add(Message("These replies affect the story if the scene comes up. An unmarked reply may already be past."));
                content.AddRange(current);
            }
            if (quests.Any(q => q.State != Neutral)) {
                content.Add(Checklist("Related quests", quests.Where(q => q.State != Neutral).ToArray()));
            }
            if (quests.Any(q => q.State == Neutral)) {
                other.Add(Checklist("Quests without a record", quests.Where(q => q.State == Neutral).ToArray()));
            }
            AddGuideSpoilers(content, "Recorded choices", history);
            AddGuideSpoilers(content, "Later chapters", later);
            AddGuideSpoilers(content, "Other scenes and quests", other);
        }

        // Chapter03 and Chapter05 play triggers check Started quests. Some also close an active romance.
        private void AddDeadline(List<IGameData> content, Record quest, string label, bool romanceOnly)
        {
            int chapter = quest.Key switch {
                "NavigatorQ1_quest" or "JaeParty_errand" or "AeldariInTrouble_Yrliet_quest" => 3,
                "Kibellah_Q1_quest" => _chapter < 3 ? 3 : 5,
                "Seneschal_Q2_BloodAffairs_quest" or "Interrogator_Q2_DeadMensLast" or "JaeQ2_quest"
                    or "Yrliet_Q2_quest" or "Aimed_Sororitas_Q2_quest" or "DiscontinuedCycle_quest"
                    or "NavigatorQ2_quest" or "Psyker_Q2_TheDoor_quest" or "MarazhaiKindred_errand"
                    or "AngerAndValor_quest" or "Kibellah_Q2" or "ReturnSolomorne_Errand" or "PriceOfLife_quest" => 5,
                _ => 0
            };
            bool affectsRomance = quest.Key is "NavigatorQ1_quest" or "NavigatorQ2_quest" or "Interrogator_Q2_DeadMensLast"
                or "JaeQ2_quest" or "Yrliet_Q2_quest";
            if (_chapter >= chapter || (romanceOnly && !affectsRomance)) {
                return;
            }
            string effect = affectsRomance ? " This also ends an active romance."
                : quest.Key == "Seneschal_Q2_BloodAffairs_quest" ? " This also triggers the Werserian execution." : "";
            content.Add(Recommendation($"Before Chapter {chapter}", $"Finish {label}. Entering Chapter {chapter} with this quest active triggers failure.{effect}", GameDataMessageType.Warning));
        }

        private string ObjectiveHint(Record quest)
        {
            var provider = GameDefinition.Warhammer40K_RogueTrader.Resources.Blueprints;
            var objectives = _quests[quest.Id].Where(q => q.State == "Started" && q.PersistentObjectives != null)
                .SelectMany(q => q.PersistentObjectives)
                .Where(o => o.IsVisible && o.State == "Started" && !string.IsNullOrEmpty(o.Blueprint))
                .OrderBy(o => o.Order)
                .Select(o => provider.TryGet(o.Blueprint, out var entry) && entry.DisplayName != entry.Name.Original.AsDisplayable()
                    ? entry.DisplayName : null)
                .Where(name => !string.IsNullOrWhiteSpace(name)).Distinct().ToArray();
            return objectives.Length == 0 ? "This quest is active. Check the current objective in the journal." : string.Join(" · ", objectives);
        }

        private bool CompletedYrlietOpening() => Completed("178b9c3cb4fc4d2493e91abfb96a6646")
            && !_answers.Contains("610332f01b204b41bea3d094a30faad7");

        private bool QuestComplete(string id) => _quests[id].Any(q => q.State == "Completed");

        private void YrlietGuidance(List<IGameData> content, List<IGameData> finale)
        {
            // Romance_SecondEvent and Romance_FourthEvent each schedule a warp encounter.
            if (_chapter <= 4 && !Completed("39bdbb88a26c4770846741679c50b9d5")) {
                content.Add(Recommendation("Yrliet · Dream", QuestComplete("1cab98f63fdc47c6949d6a286cf69066")
                    ? "Blades in the Void is complete. Watch for Yrliet’s next encounter during warp travel."
                    : "Complete Blades in the Void to allow Yrliet’s second encounter during warp travel."));
            }
            if (_chapter <= 4 && !Completed("c10965b66c5c470d98b6a0caae7632ce")) {
                bool atGate = _quests["8edd10670b9d48b19b82eed557b1c884"].SelectMany(q => q.PersistentObjectives)
                    .Any(o => o.Blueprint == "97b2985e1f914552ba4815dc354c2edf" && o.State == "Started");
                finale.Add(Recommendation("Chapter 4 · Before the dimensional gate", atGate
                    ? "The objective to follow Calcazar is active. Travel through the warp before crossing the gate so the fourth encounter can trigger."
                    : "The fourth encounter can trigger during warp travel while the objective to follow Calcazar through the dimensional gate is active."));
            }
            finale.Add(Recommendation("Yrliet · One path for both", "The opening exchange checks for 6–100 Accordance. If Yrliet asks about your future, either of the two replies in this scene leads to the true ending."));
        }

        private void RomanceGuidance(List<IGameData> content, List<IGameData> later, Story story, bool active)
        {
            if (!active) {
                if (story.Choices.Any(c => Opening(c) && _answers.Contains(c.Id) && c.Effect != "Flirt")) {
                    content.Add(Recommendation("Check the romance start", "An opening reply is recorded, but the romance is not playing. Check the route etude and its conditions.", GameDataMessageType.Warning));
                }
                else if (story.Choices.Where(Opening).All(c => _chapter > c.Through)) {
                    content.Add(Recommendation("Review earlier conversations", "The usual opening scenes are earlier in the story. Check the replies below and the romance route before changing later choices."));
                }
                else if (story.Name == "Yrliet" && _chapter == 2) {
                    bool blocked = _answers.Contains("610332f01b204b41bea3d094a30faad7");
                    content.Add(Recommendation("Yrliet · Personal conversation", blocked
                        ? "You already asked what she sees that you do not. This hides the tracked opening reply."
                        : Completed("178b9c3cb4fc4d2493e91abfb96a6646")
                            ? "The first encounter is complete. Revisit your earlier conversation with Yrliet."
                            : "The opening reply requires the encounter about humans and animals to finish first."));
                }
                return;
            }

            if (_chapter == 4 && !Completed(JealousyScene) && Romances.Count(s => Playing(s.Route.ActiveId)) >= 2) {
                content.Add(Recommendation("Chapter 4 · Jealousy", $"If asked to choose a partner, choose {story.Name} to keep this route. Other romances can end.", GameDataMessageType.Warning));
            }

            if (story.Name == "Yrliet" && _chapter == 2 && !Completed("7b69666ddfa647e4b759d6c0d968d1ee")) {
                content.Add(Recommendation("Before Chapter 3", "Travel through the warp with Yrliet in the retinue and finish the bridge encounter about Aeldari beauty. Entering Chapter 3 without completing it ends the romance.", GameDataMessageType.Warning));
            }
            var finale = _chapter < 4 ? later : content;
            switch (story.Name) {
                case "Marazhai" when _chapter == 4 && !Recorded("bea703d42c9045f08b3b92bb9b422e10"):
                    content.Add(Recommendation("Marazhai · Branding", QuestComplete("96841121b9744be18099b1be0b022e29")
                        ? "Watch for the branding event during warp travel once the jealousy event is over."
                        : "Finish The Siege. The forge world system event starts the warp travel timer for branding. The jealousy event must no longer be playing."));
                    break;
                case "Solomorne" when !Recorded("f358b527e3dd4544a8c65f37e53a970b"):
                    finale.Add(Recommendation("Solomorne · Vigil Castle", "Keep the romance active through his report. Leaving the final stage of Vigil Castle triggers his romance scene."));
                    break;
                case "Cassia":
                    if (!Recorded("789d82c500374ced81c83bc27646404a")) {
                        finale.Add(Recommendation("Cassia · Your future together", "Complete The Price of Power. The conversation also requires either The Siege or the jealousy conversation to be complete."));
                    }
                    // CassiaFirsNight_dialogue.FinishActions checks four playing etudes.
                    GameDataCheck Check(string id, string label, string hint) => Playing(id)
                        ? new(label, "Playing", Complete) : new(label, "Not playing", Pending, hint);
                    finale.Add(Checklist("Special ending · First night", [
                        Check("3320f9579a164761bb7ee6fb2a2b9d76", "Courtly love route", "The route checks for 5–999 Courtly love points."),
                        Check("52a5776232fb42b0ad87230026cb9d13", "Love until death", "Choose four compliments in the conversation about how you see Cassia. The check is 4–99 Melting."),
                        Check("630be961e98442739f6927d0ab1bfbc4", "Special path", "Review the Harlequin conversation during The Price of Power."),
                        Check("94b3ee0ff7a14b0fb151ae43a50e5a7c", "Freedom", "Freedom must match or exceed both Hatred and Not me when Cassia’s direction is decided.")
                    ]));
                    break;
                case "Jae":
                    // JaeRomance_Jacuzzi_dialogue runs JaeRomansEndings at the end of the scene.
                    int sincerity = _flags[story.Counters.Single(c => c.Key == "SincerityCounter").Id].FirstOrDefault();
                    finale.Add(Recommendation("Jae · True love", sincerity is >= 3 and <= 99
                        ? "Sincerity meets the 3–99 check for true love at the end of the bath scene."
                        : "The bath scene checks for 3–99 Sincerity. Outside that range it gives the standard ending. Review the returned gifts and Footfall conversations."));
                    break;
                case "Heinrix" when _chapter <= 2:
                    content.Add(Recommendation("Heinrix · Taking your hand", "With 4–100 Closeness, asking for a secret or recalling how his life changed can lead to Heinrix taking your hand."));
                    break;
                case "Heinrix" when _chapter == 4 && !Completed("ffb9113983be444fa56cdece01fb5814"):
                    bool ready = QuestComplete("c8325a7b250b4445aa2171c1215fe88e") || QuestComplete("015123cd5dea45788c5e8d368d016997");
                    content.Add(Recommendation("Heinrix · Warp travel", ready
                        ? "The quest requirement is met. Watch for the conversation during warp travel."
                        : "Complete The Great Judgement or Hunting Grounds to allow the next conversation during warp travel."));
                    break;
                case "Kibellah" when !Recorded("8929cde3e57f4993af7d310759766c5d"):
                    var target = _chapter < 5 ? later : content;
                    target.Add(Recommendation("Chapter 5 · Final labyrinth", QuestComplete("329353a98b6d4815ae3097b3f462ace4")
                        ? "Death Has Whispered Your Name is complete. Watch for the final labyrinth after warp travel."
                        : "The final labyrinth requires Death Has Whispered Your Name to be complete and the romance to be active."));
                    if (_chapter < 5 && !Recorded("7f70cf08b798404e8e43f5982e3d8139")) {
                        content.Add(Recommendation("Kibellah · Rendezvous", "With 3–999 Synchronicity you can ask about her transformation or say that she seems to be hiding her real self."));
                    }
                    break;
                case "Yrliet":
                    YrlietGuidance(content, finale);
                    break;
                case "Stella" when Recorded("13b04c8a0577444c97377fa0264a90e4"):
                    content.Add(Recommendation("True romance blocked", "Review the conversation about Aegis and the night visit. The block is recorded separately from a failed romance.", GameDataMessageType.Warning));
                    break;
            }
        }
    }
}
