using System;
using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;
using static Arcemi.Models.GameDataCheckState;

namespace Arcemi.Models.Kingmaker
{
    internal sealed partial class KingmakerStoryGuide(ListAccessor<KeyValuePairModel<int>> flags,
        KingmakerDialogue history, BlueprintProvider provider, Func<string, bool> inParty, IGameStateQuestBook quests = null,
        Func<string> protagonistGender = null)
    {
        private const string Research = "3600f309e5279fb45b83f45b186b927b";
        private const string Romance = KingmakerStoryIds.NyrissaRomanceCounterValue;
        private const string Briar = "a997311fafaaf6548be896f0a9ef24ec";
        private const string Absorbed = KingmakerStoryIds.NyrissaAbsorbedBriar;
        private const string Accepted = "862a95e0d08925b40a7e3da8020a8888";
        private const string Greeting = "1e9a5f724d5b1c44991b20aa5c46189d";

        private static readonly (string Name, string Id)[] OtherRomances = [
            ("Regongar", KingmakerStoryIds.RegongarRomanceCounterValue),
            ("Octavia", KingmakerStoryIds.OctaviaRomanceCounterValue),
            ("Tristian", KingmakerStoryIds.TristianRomanceCounterValue),
            ("Valerie", KingmakerStoryIds.ValerieRomanceCounterValue)
        ];

        // NyrissaIfAlive_dialog, answers 0009, 0010 and 0012. Each checks two
        // alternative global CueSeen conditions. SelectedAnswers cannot replace them.
        private static readonly string[] Tartuk = ["966f49753c6c2d44582d34c9757dc52b", "6a10106991cd03249a9f3b7797c93c16"];
        private static readonly string[] Armag = ["9c0b744e62fd6854a97216dd87907b6e", "aeb515a0d080af54e8bc5ab88f6a8645"];
        private static readonly string[] Vordakai = ["d675b1f0fbbb52c4ba6a3a7642bd79cd", "0becd3f8dbb554e4f8fe7c36f7373a6d"];

        internal IGameDataObject Create() => Object("Story guides", [
            Tabs(() => {
                var pages = new List<IGameDataObject> { Overview(), BriarConversation(), Curses(), FinalConversation() };
                if (quests != null) {
                    pages.Add(PathfinderQuestChecks.Create(quests));
                }
                return pages;
            })
        ]);

        private int? Flag(string id) => flags.FirstOrDefault(f => Matches(f, id))?.Value;
        private static bool Matches(KeyValuePairModel<int> flag, string id) =>
            string.Equals(flag?.Key, id, StringComparison.OrdinalIgnoreCase);

        private IGameDataObject Overview()
        {
            bool example = Tartuk.Any(history.Seen) || Armag.Any(history.Seen);
            return Object("Secret ending", [
                .. NyrissaGuidance(),
                Checklist("Nyrissa and the curse", [
                    Check("Nyrissa absorbed Briar", Flag(Absorbed).HasValue, "See Returning Briar for the conversation and romance checks."),
                    Check("Nyrissa’s greeting", history.Seen(Greeting), "Her warm greeting opens the answer about freeing her from the curse."),
                    Range("Curse research", Research, 13),
                    Check("Tartuk or Armag", example, "Either example opens the next part of the argument."),
                    Check("Vordakai", Vordakai.Any(history.Seen), "This example unlocks the last argument."),
                    Check("Agreement at the Edge", Flag(Accepted).HasValue, "The final cue sets AcceptedTruEndingAtTheEdge. A flag with value zero still counts.")
                ])
            ]);
        }

        // NyrissaFinal_HATEOT_dialog, Cue_0008. The four negated conditions
        // test a specific counter value, not flag presence or a range.
        private IGameDataObject BriarConversation()
        {
            string[] conflicts = BriarConflicts();
            bool absorbed = Flag(Absorbed).HasValue;
            var data = new List<IGameData> {
                Checklist("Returning Briar", [
                    Check("Briar", absorbed || inParty(Briar), absorbed ? "Already absorbed." : "The offer checks for Briar in the party inventory."),
                    Range("Nyrissa romance", Romance, 80),
                    new GameDataCheck("Other romance counters", conflicts.Length == 0 ? "Clear" : string.Join(", ", conflicts),
                        conflicts.Length == 0 ? Complete : Warning, "This reply is blocked if Regongar, Octavia, Tristian or Valerie has a counter of exactly 100."),
                    Check("Briar absorbed", absorbed, "The successful reply removes Briar and sets NyrissaAbsorbedBriar.")
                ]),
                Checklist("Relevant answers", [
                    Answer("Offer Briar", "c01cd453a94f6d74eac5aa986f4099ac", "Give Briar to Nyrissa."),
                    Answer("Explain why", "dcc3e19e68d31e34d9df6d1612078196", "Tell her you care about her."),
                    Answer("Continue the romance", "d84e0aab326e7674594d846ce40242bf", "Tell Nyrissa she is in your heart.")
                ])
            };
            if (!absorbed && !Flag(Accepted).HasValue) {
                OfferCounter(data, Romance, 80, "Nyrissa romance", "Only the romance counter changes. This does not give you Briar or end another romance.");
            }
            return Object("Returning Briar", data);
        }

        private IGameDataObject Curses()
        {
            var data = new List<IGameData> {
                Checklist("Earlier conversations", [
                    Range("Curse research", Research, 13),
                    Check("Tartuk", Tartuk.Any(history.Seen), "Ask about his return as a kobold. Either version of the conversation counts."),
                    Check("Armag", Armag.Any(history.Seen), "Hear him describe the soul in the sword. This is an alternative to Tartuk."),
                    Check("Vordakai", Vordakai.Any(history.Seen), "Question him about the curse directly or through Maegar.")
                ]),
                Checklist("Answers leading to the relevant replies", [
                    Answer("Tartuk", "f3088a0103ec7e74ebc3d30c31d49af7", "Press Tartuk about his identity and pass the check."),
                    Answer("Tartuk, alternate conversation", "c82d093b9e1a5074494630fa1f9489dd", "Ask how he returned."),
                    Answer("Armag", "8d4ec6fd30d500345b63ecf9e9b0a483", "Ask what he will do if spared."),
                    Answer("Armag, alternate reply", "4f5ce49c3762e7c409d3294d543f3c53", "Challenge his wish to die."),
                    Answer("Vordakai", "0a7136016605afe47a2ba46c2ffb9b7a", "Question Vordakai about opening himself to the curse."),
                    Answer("Vordakai through Maegar", "f821bb76980b95149b03ebeed84f8504", "Ask why Tristian’s curse worked.")
                ]),
                Message("The game checks the reply you heard. Marking your answer as selected cannot substitute for that reply.")
            };
            if (Flag(Accepted).HasValue) {
                data.Add(Message("The agreement is already recorded. Earlier replies are shown for reference."));
                return Object("Curse research", data);
            }
            OfferCounter(data, Research, 13, "Curse research", "Only CurseResearch changes. Kingdom projects and their rewards stay as they are.");
            if (!Tartuk.Any(history.Seen) && !Armag.Any(history.Seen)) {
                OfferCue(data, "Tartuk", Tartuk[0]);
                OfferCue(data, "Armag", Armag[0]);
            }
            if (!Vordakai.Any(history.Seen)) {
                OfferCue(data, "Vordakai", Vordakai[0]);
                OfferCue(data, "Vordakai through Maegar", Vordakai[1]);
            }
            return Object("Curse research", data);
        }

        private IGameDataObject FinalConversation() => Object("Final conversation", [
            Message("Follow the argument after Nyrissa’s warm greeting. Steps 3 and 5 each offer two routes. The last response sets the agreement flag."),
            Checklist("Dialogue history", [
                Answer("1. Offer help", "fdee0610e08b0534aacf646d244267fc", "Promise to find a way to free Nyrissa."),
                Answer("2. Discuss curse research", "c91d7c79a02be894195873a5bdf83b7d", "Explain the power of words in curses."),
                Answer("3. Tartuccio", "63b47dee684bcda4dbcd057021ab343d", "Describe Tartuccio’s transformation."),
                Answer("3. Armag", "984671ff64b55674996a4f8f0ef6a022", "Remind her of Armag."),
                Answer("4. Explain the difference", "22254923064ba154f8d16a2887bb61eb", "Explain why a curse differs from a spell."),
                Answer("5. Recall the wording", "b167a846c43e77646b740f0ab8e6edbb", "Recall the words about unrequited love."),
                Answer("5. Alternate answer", "9a72cd0e9128874488f96a52c5ea4c12", "Say you will fight and find a solution."),
                Answer("6. Make the final argument", "e7a4f64f6a39fcb48a105efffa9831dc", "Mention the last thing you learned about curses."),
                Check("Agreement at the Edge", Flag(Accepted).HasValue, "Selecting an answer in the editor does not trigger Nyrissa’s response.")
            ])
        ]);

        private GameDataCheck Answer(string label, string id, string fallback)
        {
            bool selected = history.Selected(id);
            string text = provider.TryGet(id, out var entry) && entry.DisplayName != entry.Name.Original
                && !entry.DisplayName.StartsWith("Answer", StringComparison.Ordinal) ? entry.DisplayName : fallback;
            return new GameDataCheck(label, selected ? "Selected" : "Not recorded", selected ? Complete : Neutral, text);
        }

        private static GameDataCheck Check(string label, bool present, string detail) =>
            new(label, present ? "Recorded" : "Not recorded", present ? Complete : Pending, detail);

        private GameDataCheck Range(string label, string id, int minimum)
        {
            int? value = Flag(id);
            return new GameDataCheck(label, value?.ToString() ?? "Not recorded",
                value >= minimum && value <= 100 ? Complete : Pending, $"The dialogue checks for {minimum}–100 inclusive.");
        }

        private void OfferCounter(List<IGameData> data, string id, int minimum, string label, string detail)
        {
            int? current = Flag(id);
            if ((current >= minimum && current <= 100) || flags.Count(f => Matches(f, id)) > 1) {
                return;
            }
            bool CanApply() => !Flag(Accepted).HasValue && (id != Romance || !Flag(Absorbed).HasValue)
                && Flag(id) == current && flags.Count(f => Matches(f, id)) <= 1;
            string change = current.HasValue ? $"Change {current} to {minimum}." : $"Add the missing counter at {minimum}.";
            data.Add(Recommendation(label, $"{change} {detail}", action: Action($"Set {label.ToLowerInvariant()} to {minimum}", () => {
                if (!CanApply()) {
                    return;
                }
                var item = flags.FirstOrDefault(f => Matches(f, id));
                if (item == null) {
                    item = flags.Insert(flags.Count);
                    item.Key = id;
                }
                item.Value = minimum;
            }, CanApply)));
        }

        private void OfferCue(List<IGameData> data, string name, string id)
        {
            bool CanApply() => !Flag(Accepted).HasValue && (Vordakai.Contains(id)
                ? !Vordakai.Any(history.Seen)
                : !Tartuk.Any(history.Seen) && !Armag.Any(history.Seen));
            string reply = provider.TryGet(id, out var entry) ? entry.DisplayName : id;
            data.Add(Recommendation(name, $"Adds one reply to ShownCues without replaying the conversation. {reply}",
                action: Action($"Mark {name}’s reply as seen", () => {
                    if (CanApply()) {
                        history.MarkSeen(id);
                    }
                }, CanApply)));
        }
    }
}
