using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;
using static Arcemi.Models.GameDataMessageType;

namespace Arcemi.Models.PathfinderWotr
{
    public sealed partial class WotrRomanceGuide
    {
        private bool CanReset()
        {
            if (!AtRisk || !Playing("ArueshalaeRomance_Active") || !Playing("ArueshalaeRomance")
                || Playing("ArueshalaeRomance_Finished") || Playing("ArueshalaeRomance_FinishedTrueEnding")) {
                return false;
            }
            var id = _ids[WarningMarker];
            return _states[id].Count() == 1 && _facts[id].Count() == 1;
        }

        private void ResetWarning()
        {
            // Validate again against the current save, including edits made on the raw Etudes tab.
            var current = Refresh();
            if (current.CanReset()) {
                var id = current._ids[WarningMarker];
                _etudes.Remove(current._states[id].Single(), current._facts[id].Single(), fromGuide: true);
            }
        }

        private void Arueshalae(List<IGameData> content, List<string> records)
        {
            records.AddRange(["ArueshalaeRomance", WarningMarker, "ArueshalaeRomance_Wintersun", "ArueshalaeRomance_Arilab",
                "ArueshalaeCapitalInJailPosition_RomanceDialogue", "ArueshalaeRomance_Beggar", "ArueshalaeRomance_Brothel", "ArueshalaeRomance_Dream"]);
            bool jail = State("ArueshalaeCapitalInJailPosition_RomanceDialogue") == EtudeStates.Completed;
            bool finished = Playing("ArueshalaeRomance_Finished") || Playing("ArueshalaeRomance_FinishedTrueEnding");
            content.Add(Checklist("Progress", [
                Step("Wintersun encounter", Reached("ArueshalaeRomance_Wintersun"), 3),
                Step("Areelu’s laboratory encounter", Reached("ArueshalaeRomance_Arilab"), 3),
                Step("Prison conversation", jail, 3),
                Step("Meeting the beggar", Reached("ArueshalaeRomance_Beggar"), 4),
                Step("Brothel encounter", Reached("ArueshalaeRomance_Brothel"), 4),
                Step("Shared dream", DreamStarted, 4),
                Step("Romance conclusion", finished, 5)
            ]));
            if (finished) {
                return;
            }

            CurrentChoices(content, "Arueshalae");
            var tips = new List<IGameData>();
            if (Chapter < 3 && !jail) {
                tips.Add(Recommendation("Chapter 3 · Prison", "Suggesting that she satisfy her desires can record a mistake or end the romance if a mistake is already recorded."));
            }
            if (Chapter < 4 && !DreamStarted) {
                tips.Add(Recommendation("Chapter 4 · Dream invitation", "Refusing to help her enter the dream or telling her to find someone else ends the romance."));
                if (!Seen("90ef4c55cea452047b2f5776773559e1")) {
                    tips.Add(Recommendation("Chapter 4 · Dream conversation", AtRisk
                        ? "Suggesting a kiss in the dream will end this romance because a mistake is already recorded."
                        : "Suggesting a kiss in the dream records a mistake.", Warning));
                }
            }
            if (Chapter < 5) {
                tips.Add(Recommendation("Chapter 5 · Back from the dream", "The conversation after the dream records the romance conclusion. The true ending is tracked separately."));
            }
            AddTips(content, tips);
            if (CanReset()) {
                string origin = Seen("295c26e3633cd9541af225aeb210ea58") ? "The prison conversation recorded a mistake. " : "";
                content.Add(Recommendation("Optional repair", origin + "Remove the ArueshalaeRomance_Fail entry and its fact. This leaves dialogue history intact.",
                    Warning, Action("Clear recorded mistake", ResetWarning, () => Refresh().CanReset())));
            }
        }

        private void Galfrey(List<IGameData> content, List<string> records)
        {
            records.AddRange(["GalfreyRomance", "GalfreyInDisarray", "LexiconPart1_TransferredToGalfrey", "GalfreyTrueFeelings", "GalfreyRomance_AfterSex"]);
            bool arrived = Reached("GalfreyInDisarray") || Seen("2951aa75e95d11f4fb96fbdd8f225bdd");
            bool lexicon = Reached("LexiconPart1_TransferredToGalfrey");
            bool received = Seen("c0cf7ea6c8f13434fa36671b3b81a2ab");
            bool message = _player.QuestBook?.Facts?.Items?.OfType<QuestFactItemModel>()
                .Any(q => q.Blueprint == "653585dd0c4da204f9d7ead43feb1d82" && q.IsCompleted) == true;
            bool letter = Seen("01dfb36474f1d624b8a840700577f942") || Seen("1ccf3a9a53c393b41a40e3654ef68c8f");
            bool rejected = Seen("f4acc1a428ffbee42965a6f13fe270ac");
            bool finished = Playing("GalfreyRomance_Finished");
            content.Add(Checklist("Progress", [
                Step("Drezen before the Midnight Fane", arrived, 3),
                Step("Lexicon entrusted to Galfrey (optional)", lexicon, 3),
                Step("Letter received from the Storyteller", received || letter || message, 5),
                Step("Galfrey’s message quest", message, 5),
                Step("Discussed the letter at Iz", letter, 5),
                Step("Private invitation accepted in Drezen", Accepted, 5),
                Step("Romance conclusion at Threshold", finished, 6)
            ]));
            if (finished) {
                return;
            }

            records.Add("GalfreyDrunk");
            GalfreyConflict(content);
            if (State("GalfreyDrunk") == EtudeStates.Started && !Playing("GalfreyDrunk")) {
                return;
            }
            CurrentChoices(content, "Galfrey", message);
            var tips = new List<IGameData>();
            if (Chapter < 3 && !arrived) {
                tips.Add(Recommendation("Chapter 3 · Galfrey’s arrival", "Choosing to attack the Midnight Fane immediately ends the romance.", Warning));
            }
            if (Chapter < 3 && !lexicon && !Seen("878ad1608527aec41b3a87bfe8afdbcd") && !Seen("46e2395ae2df0fb49ae9cebd9a37aa50")) {
                tips.Add(Recommendation("Chapter 3 · Midnight Fane", "When the Lexicon is still in the inventory, a failed bluff about leaving it in the laboratory ends the romance.", Warning));
            }
            if (Chapter < 5 && !Accepted && !rejected) {
                if (!received && !message && !letter) {
                    tips.Add(Recommendation("Chapter 5 · Return to Drezen", "The Storyteller’s conversation about Galfrey can grant her farewell letter and start the message quest."));
                }
                if (!letter) {
                    tips.Add(Recommendation("Chapter 5 · Iz", "Insulting Galfrey as a ruler during the letter conversation ends the romance.", Warning));
                }
                if (!Seen("1ccf3a9a53c393b41a40e3654ef68c8f") && (!message || !Playing("GalfreyTrueFeelings"))) {
                    tips.Add(Recommendation("Chapter 5 · The Storyteller", "The extra reply requires completion of the message quest, the question about the letter at Iz and Galfrey’s true feelings to be revealed."));
                }
            }
            if (Chapter < 5 && !Accepted) {
                string conflicts = string.Join(", ", OtherRomances);
                tips.Add(Recommendation("Chapter 5 · Drezen", conflicts.Length > 0
                    ? $"Galfrey checks other active romances directly. Currently detected — {conflicts}. Changing RomanceCount alone will not unlock this conversation."
                    : rejected ? "An earlier refusal is recorded. A follow-up reply concerns other obligations."
                    : "No competing romance is currently playing.", conflicts.Length > 0 ? Warning : Info));
            }
            if (Chapter < 6 && !Seen("cb9c857f03259f8479d5c30142d06825")) {
                tips.Add(Recommendation("Threshold · Final conversation", "Declaring love and inviting Galfrey to the final battle starts her romance ending."));
            }
            AddTips(content, tips);
        }

        private static void AddTips(List<IGameData> content, List<IGameData> tips)
        {
            if (tips.Count > 0) {
                content.Add(Object("Later acts · Spoilers", tips, isCollapsable: true));
            }
        }
    }
}
