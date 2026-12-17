using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;
using static Arcemi.Models.GameDataCheckState;

namespace Arcemi.Models.PathfinderWotr
{
    public sealed partial class WotrRomanceGuide
    {
        private sealed record Choice(int Number, GameDataCheckState Effect, string Detail = null, string Label = null);

        private bool Chosen(string scene, params int[] numbers) =>
            numbers.Any(number => Seen(WotrRomanceAnswers.Entries[(scene, number)].Id));

        private void Scene(List<IGameData> sections, string scene, string title, params Choice[] choices)
        {
            var rows = new List<GameDataCheck>();
            var provider = GameDefinition.Pathfinder_WrathOfTheRighteous.Resources.Blueprints as WotrBlueprintProvider;
            foreach (var choice in choices) {
                var answer = WotrRomanceAnswers.Entries[(scene, choice.Number)];
                if (Seen(answer.Id)) {
                    continue;
                }
                var label = choice.Label ?? choice.Effect switch {
                    Complete => "Progress",
                    Failed => "Ends romance",
                    Warning => "Conditional",
                    _ => "Leads to choice"
                };
                string text = provider?.DialogueText(answer.TextKey) ?? $"Summary · {answer.Summary}";
                rows.Add(new GameDataCheck(text, label, choice.Effect, choice.Detail));
            }
            if (rows.Count > 0) {
                sections.Add(Checklist(title, rows));
            }
        }

        private void CurrentChoices(List<IGameData> content, string name, bool message = false)
        {
            var sections = new List<IGameData>();
            foreach (var encounter in Encounters.Where(e => e.Partner == name && e.Chapter == Chapter && !PastEncounter(e))) {
                Scene(sections, encounter.Scene, encounter.Title, encounter.Choices);
            }
            if (name == "Arueshalae") {
                ArueshalaeChoices(sections);
            }
            if (name == "Galfrey") {
                GalfreyChoices(sections, message);
            }
            else if (Chapter == 5 && OtherRomances.Length > 1 && Flag(RomanceCount)?.Value != 1 && State("KTC_Jealousy") != EtudeStates.Completed
                && !Seen("9ce7c9655f7d1e848a25f7eadaa9b48b")) {
                JealousyChoices(sections, name);
            }
            if (sections.Count == 0) {
                sections.Add(Message("No remaining choices are known for this act. This guide covers selected conversations."));
            }
            else {
                sections.Insert(0, Message("Some replies require earlier choices or quest progress. Progress can mean advancing a conversation or the romance itself."));
            }
            content.Add(Object($"Act {Chapter} dialogue choices · Spoilers", sections, isCollapsable: true));
        }

        private void JealousyChoices(List<IGameData> sections, string name)
        {
            var choices = new List<Choice>();
            foreach (var partner in OtherRomances) {
                int number = partner switch {
                    "Ulbrig" => 1, "Sosiel" => 24, "Wenduag" => 25, "Lann" => 26, "Arueshalae" => 27,
                    "Daeran" => 28, "Camellia" => 29, _ => 0
                };
                if (number != 0) {
                    choices.Add(new(number, partner == name ? Complete : Failed, $"Choose {partner} over the other companions."));
                }
            }
            if (Playing("GalfreyRomance_Active")) {
                choices.Add(new(30, Failed));
            }
            choices.Add(new(31, Failed));
            Scene(sections, "Jealousy", "Drezen · If companions ask you to choose", choices.ToArray());
        }

        private Choice Mistake(int number) => Playing(WarningMarker)
            ? new(number, Failed, "A mistake is already recorded.")
            : new(number, Warning, "Records a mistake. Repeating a mistake can end the romance.");

        private void ArueshalaeChoices(List<IGameData> sections)
        {
            const string prison = "236c03b731a071d4da064274f04c1260";
            if (Chapter == 3) {
                if (!Seen("123e0c349c93a874e9d6fb057f071bc8") && !Reached("ArueshalaeRomance_Wintersun") && !Chosen("After_Wintersun", 15, 26, 32)) {
                    Scene(sections, "After_Wintersun", "After Wintersun", new(14, Complete),
                        Mistake(Chosen("After_Wintersun", 14) ? 26 : 15), new(32, Complete, "Records the Wintersun milestone."));
                }
                if (!Seen("4d812cb00e7ad794d907273f8db54b1e") && !Reached("ArueshalaeRomance_Arilab")) {
                    Scene(sections, "After_Lab", "After Areelu’s laboratory", new Choice(28, Complete, "Records the laboratory milestone."));
                }
                if (!Seen(prison) && State("ArueshalaeCapitalInJailPosition_RomanceDialogue") != EtudeStates.Completed) {
                    Scene(sections, "Arueshalae_Jailed", "Drezen · In the prison", new(13, Complete), new(14, Failed),
                        new(29, Complete), new(32, Complete), new(54, Failed), Mistake(57), Mistake(61),
                        new(65, Complete), new(66, Complete), new(67, Complete),
                        new(68, Complete, "Opens after all three arguments above."), new(69, Failed));
                }
            }
            if (Chapter == 4) {
                if (!Reached("ArueshalaeRomance_Beggar") && !Seen("f9cedd04bf975dd468299ccea18a0bc3")) {
                    Scene(sections, "Beggar", "Alushinyrra · The beggar", new Choice(28, Complete, "Records the encounter."));
                }
                if (!DreamStarted && !Seen("0d144e992a66a8046831ebc76ceda438")) {
                    Scene(sections, "KTC_Arusha", "Nexus · Dream invitation", new(6, Failed), new(16, Failed),
                        Mistake(24), new(26, Complete, "Starts the shared dream."), new(27, Failed));
                }
                if (State("ArueshalaeRomance_Dream") != EtudeStates.Completed
                    && !Seen("5a9506c7a54853746a149776c554ef8e") && !Chosen("Nightmares", 50)) {
                    Scene(sections, "Nightmares", "Inside the dream", new(5, Complete), new(6, Failed),
                        new(41, Failed), new(50, Complete));
                }
            }
            if (Chapter == 5) {
                if (!Seen("0c936c1816d88004b83fc3d5340361ec") && !Seen("173a2abcfc9a1574695b6759097746fa") && !Chosen("BackToReality", 41)) {
                    Scene(sections, "BackToReality", "Back to reality · Choose a shared future",
                        new(43, Complete), new(44, Complete), new(47, Complete), new(41, Complete, "Available after choosing a shared future."));
                    if (!Chosen("BackToReality", 43, 44, 47, 32)) {
                        Scene(sections, "BackToReality", "If you suggest parting ways", new(29, Failed), new(30, Failed),
                            new(31, Failed), new(32, Complete, "Reassure her to stay together."));
                    }
                }
                if (!Seen("0c936c1816d88004b83fc3d5340361ec")) {
                    Scene(sections, "BackFromDream", "After the dream", new Choice(5, Complete, "Leads to the private scene."));
                }
            }
            if (Chapter >= 3 && Seen(prison) && !Chosen("Arueshalae", 240, 241)) {
                Scene(sections, "Arueshalae", "Companion dialogue · After the prison",
                    new(237, Neutral, "This opens a choice. You can also skip this topic."),
                    new(240, Complete, Label: "Keeps romance"), new(241, Failed));
            }
        }

        private void GalfreyChoices(List<IGameData> sections, bool message)
        {
            if (Chapter == 3) {
                if (!Reached("GalfreyInDisarray") && !Seen("06aada1320343504bb802205371cc2fe") && !Chosen("GalfreyArrives", 70, 71)) {
                    Scene(sections, "GalfreyArrives", "Galfrey’s arrival", new(70, Complete), new(71, Failed));
                }
                if (!Reached("LexiconPart1_TransferredToGalfrey") && !Seen("878ad1608527aec41b3a87bfe8afdbcd") && !Chosen("FaneFinal", 78, 80)) {
                    Scene(sections, "FaneFinal", "Midnight Fane · Only if carrying the Lexicon",
                        new(78, Complete, "Hands over the Lexicon without a check."),
                        new(80, Warning, "Failing the bluff ends the romance. The identical line without the item has no check."));
                }
            }
            if (Chapter == 5 && !Seen("aa17f87965c8ae64c952a09244f0e97d") && !Seen("fd8ecb5fa2b447f4092a76a8bf257b3c") && !Reached("GalfreyRomance_AfterSex")) {
                if (Accepted || Playing("GalfreyDrunk")) {
                    Drinks(sections);
                    return;
                }
                if (Seen("f4acc1a428ffbee42965a6f13fe270ac")) {
                    if (!OtherRomances.Any(other => other != "Ulbrig")) {
                        Scene(sections, "Galfrey", "Drezen · After a refusal", new Choice(63, Complete));
                    }
                    else {
                        sections.Add(Message("Galfrey has already declined. Another active romance blocks the follow-up invitation.", GameDataMessageType.Warning));
                    }
                    return;
                }
                bool feelings = message && Playing("GalfreyTrueFeelings");
                bool invitationAvailable = Chosen("Galfrey", 57) || Seen("cae1ed71e2def6847a0c93826d88fb9c");
                bool discussed = invitationAvailable || Chosen("Galfrey", 40, 47) || Seen("7a160960668f2ef4180cb56edb8388e9")
                    || Seen("4839345527e11ec4d954820d3399a29e");
                if (!discussed && !message && !Playing("GalfreyTrueFeelings") && !Seen("5c6483b4911e4be4287d2f02260046fc")) {
                    Scene(sections, "StoryTeller_MainDialogue", "Storyteller · With Galfrey’s letter",
                        new Choice(881, Complete, "Requires the letter and its active quest objective."));
                }
                if (!discussed && !Seen("5c6483b4911e4be4287d2f02260046fc") && !Seen("5116ab16bd1542d46ae92a34a93ee0dd")) {
                    Scene(sections, "GalfreyAfter", "Iz · After the battle", new(23, Failed),
                        new(62, Complete, "Requires the message quest."),
                        new(65, Complete, "Requires the Storyteller’s revelation and the preceding letter conversation."));
                }
                if (!discussed) {
                    bool eligible = new[] { "PlayerIsAngel", "PlayerIsAeon", "PlayerIsLegend", "PlayerIsDragon" }.Any(Playing);
                    bool other = new[] { "PlayerIsDemon", "PlayerIsLich", "PlayerIsLocust", "PlayerIsAzata", "PlayerIsTrickster", "PlayerIsDevil" }.Any(Playing);
                    Scene(sections, "Galfrey", "Drezen · Friendship", new(37, Failed),
                        new(40, eligible ? Complete : other ? Failed : Warning, "Requires Angel, Aeon, Legend or Gold Dragon. Otherwise she ends the romance."));
                    if (!eligible && other) {
                        return;
                    }
                }
                if (!invitationAvailable) {
                    Scene(sections, "Galfrey", "Drezen · Feelings", new(47, Complete), new(48, Failed),
                        new(57, Complete, feelings ? "You have the Storyteller’s revelation." : "Requires the completed message quest and the Storyteller’s revelation."));
                }
                bool blocked = OtherRomances.Length > 0;
                Scene(sections, "Galfrey", "Drezen · Invitation", new Choice(61, blocked ? Warning : Complete,
                    blocked ? "She will decline while another romance is active. This does not end her romance." : "Leads to a private evening."));
                if (!blocked) {
                    Drinks(sections);
                }
            }
            if (Chapter == 6 && !Seen("d607326faceca024a933e2be6ecf2228") && !Chosen("GalfreyThreshold", 28, 29)) {
                Scene(sections, "GalfreyThreshold", "Threshold · Final conversation", new(28, Complete), new(29, Failed));
            }
        }

        private void Drinks(List<IGameData> sections)
        {
            bool cold = Seen("ea28c33bcdcac714c96027a7fb40f168") && Seen("04085aba83f82434b8384a5a421a99d6")
                && Seen("a21eca80947707d4fa36fcd3a6cea527") && Seen("0151e88f5d0bad546bd5689ee7423d57");
            Scene(sections, "GalfreyDrink", "If Galfrey accepts · A private evening",
                new(18, Complete, "A warm first impression avoids one of the conditions for rejection."), new(21, Failed),
                new(19, Warning, "Cold reply about your first meeting."),
                new(58, Warning, "Cold reply about being apart."),
                new(63, Warning, "Cold reply about her decision."),
                new(69, Warning, "Cold reply about the onlookers."),
                new(29, cold ? Failed : Warning, "Can end the romance after four cold replies."),
                new(30, cold ? Failed : Warning, "The same four cold replies can also cause a breakup here."),
                new(44, Complete));
        }
    }
}
