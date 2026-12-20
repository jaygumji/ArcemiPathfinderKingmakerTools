using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;
using static Arcemi.Models.Kingmaker.KingmakerStoryIds;

namespace Arcemi.Models.Kingmaker
{
    internal sealed partial class KingmakerStoryGuide
    {
        private sealed record NyrissaChoice(string Scene, string Dialog, string AnswerId, string Hint, bool IsDream = false);

        // These are opportunities, not a mandatory sequence. An unrecorded dialog
        // alone cannot establish that the player can still reach it.
        private static readonly NyrissaChoice[] NyrissaChoices = [
            new("First meeting", "50a049129a3b2e4489d681e5625027d9", "3691a30be6eeec94ab11307805e8f7a8", "Compliment the beautiful start to your adventure."),
            new("The Stag Lord", "611ae74df8434dd41b0563c7a34850c0", "076463d4194231346a672abeeb51c7e0", "Promise to deal with the Stag Lord."),
            new("Reward", "d67f6ef0b4aadc44d92c88245b1c0199", "6dc829c7889a45245a27e8e2f4321adc", "Tell her seeing her is reward enough."),
            new("Ambush", "58f068d7d91f8c14e91f73630edd8c47", "cb1801b3ab756df428038311f8b8cb7e", "Ask whether anything she said was true."),
            new("After the ambush", "f1bca7611d8b14648bf514025c82f2dd", "e4994097ea72bb945917e4adda2a05df", "Ask her to tell you the truth."),
            new("Dream · The curse", "859d8cd4b7825ec4ca7495fa2dd0008e", "81598b4327285c344a6c8ab9995298d3", "Tell her it breaks your heart to see what the curse did to her.", IsDream: true),
            new("Dream · Despair", "5cead2d57ac6cb84398db04805d76548", "578c2b6dd06d1ca4c81c00424b251723", "Urge her to resist evil and despair.", IsDream: true),
            new("Dream · The cup", "27bc94982175a3b4cab8d35def0390a6", "0a9986437a700a3458a82aed76fc4967", "Tell her you know her story.", IsDream: true),
            new("Personal conversation", "80d07901fa914ea4db6bf105d1c34714", "4549d5af5ceb256459172e65ce9d13b3", "Tell her you are sorry and care about her.")
        ];

        private string[] BriarConflicts() => OtherRomances.Where(x => Flag(x.Id) == 100).Select(x => x.Name).ToArray();

        private IReadOnlyList<IGameData> NyrissaGuidance()
        {
            const string house = "9de531a985e54a54a8b3e3b540bc903d";
            const string discussion = "236084a51e7d4494e8b563cf4b28756a";
            if (Flag(Chapter7Finale) is int ending) {
                return [Recommendation("Finale recorded", ending == 1 ? "The epilogue condition for life together is met."
                    : "This finale does not select the life together passage. Changing earlier conversations cannot replay the finale.")];
            }
            if (history.Selected("9a52d52277f00de4d9e1370cfabb4c37")) {
                return [Recommendation("Final battle", "The answer asking Nyrissa to follow the plan is recorded. The finale outcome is still unrecorded.")];
            }
            if (Flag(Accepted).HasValue) {
                return [Recommendation("What to do next · Final battle", "Nyrissa agreed to challenge the curse. When the option appears, tell her it is time to follow your plan. Agreeing to fight alone does not set the life together outcome.")];
            }
            if (history.ConversationSeen(discussion)) {
                return [Recommendation("Review the curse discussion", "The conversation is recorded without the agreement. Check Final conversation under Story guides. Earlier counters alone cannot replay this scene.", GameDataMessageType.Warning)];
            }

            var current = new List<IGameData>();
            var later = new List<IGameData>();
            bool greeting = history.Seen(Greeting);
            bool absorbed = Flag(Absorbed).HasValue || greeting;
            if (!absorbed) {
                if (history.ConversationSeen(house)) {
                    return [Recommendation("Review Returning Briar", "The House conversation is recorded without Briar being absorbed. Check the conversation and romance conditions before changing earlier records.", GameDataMessageType.Warning)];
                }
                int? score = Flag(Romance);
                if (score < 0 || score > 100) {
                    return [Recommendation("Review Nyrissa’s score", score < 0 ? "The romance is locked. Ordinary score increases cannot reopen it."
                        : "The score exceeds the 80–100 range for returning Briar.", GameDataMessageType.Warning)];
                }
                string[] rivals = BriarConflicts();
                if (rivals.Length > 0) {
                    current.Add(Recommendation("Competing romance", $"At exactly 100, {string.Join(", ", rivals)} blocks Nyrissa’s reply to the offer of Briar.", GameDataMessageType.Warning));
                }
                if (score is null or < 80) {
                    string limit = Flag(NyrissaRomanceUpperCutOff) is int cap ? $" The saved upper limit is {cap}." : "";
                    current.Add(Recommendation("What to do next · Nyrissa’s trust", $"Reach 80 before offering Briar.{limit} Look for these choices if the conversations are still ahead."));
                    var tips = new List<IGameData>();
                    // Dream encounters can occur in different orders.
                    bool Recorded(NyrissaChoice c) => history.ConversationSeen(c.Dialog) || history.Selected(c.AnswerId);
                    int last = System.Array.FindLastIndex(NyrissaChoices, Recorded);
                    foreach (var choice in NyrissaChoices.Where((c, i) => i > last ||
                        (last < NyrissaChoices.Length - 1 && c.IsDream && !Recorded(c)))) {
                        if (choice.Dialog == "f1bca7611d8b14648bf514025c82f2dd" && !history.Seen("f463293e544825f458010c449b69f2b6")) {
                            tips.Add(Recommendation(choice.Scene, "Ask why she is here and whether she will try to kill you again. Her reply sets the upper limit to 80."));
                        }
                        tips.Add(Recommendation(choice.Scene, Answer(choice.Scene, choice.AnswerId, choice.Hint).Detail));
                    }
                    if (tips.Count > 0) {
                        current.Add(tips[0]);
                        later.AddRange(tips.Skip(1));
                    }
                }
                else if (rivals.Length == 0) {
                    current.Add(Recommendation("What to do next · Returning Briar", inParty(Briar)
                        ? "At the House at the Edge of Time, give Nyrissa Briar, explain that you care about her and tell her she is in your heart."
                        : "Bring Briar in the party inventory to the House at the Edge of Time. The romance score meets the requirement."));
                }
            }

            int? research = Flag(Research);
            if (research is null or < 13 or > 100) {
                current.Add(Recommendation("Curse research", research > 100 ? "The counter exceeds the dialogue maximum of 100."
                    : $"Research counter · {Display(research)}. Reach 13 before the curse discussion. See Kingdom → Projects for the individual research subjects."));
            }
            var arguments = absorbed || research >= 13 ? current : later;
            if (!Tartuk.Any(history.Seen) && !Armag.Any(history.Seen)) {
                arguments.Add(Recommendation("Tartuk or Armag", "Ask Tartuk how he returned or ask Armag what he will do if spared. Either reply works. See Curse research under Story guides if you have passed both encounters."));
            }
            if (!Vordakai.Any(history.Seen)) {
                arguments.Add(Recommendation("Vordakai", "Ask how he opened himself to the curse or ask Maegar why Tristian’s curse worked. The game checks the reply you heard."));
            }
            if (absorbed && current.Count == 0) {
                current.Add(Recommendation("What to do next · The curse", greeting
                    ? "Offer to free Nyrissa, explain the power of words and use your examples. Follow Final conversation under Story guides for the remaining answers."
                    : "Briar was absorbed. Look for Nyrissa’s warm greeting before offering to free her from the curse."));
            }
            AddGuideSpoilers(current, "Other conversations", later);
            return current;
        }
    }
}
