using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;
using static Arcemi.Models.GameDataCheckState;
using static Arcemi.Models.Kingmaker.KingmakerStoryIds;

namespace Arcemi.Models.Kingmaker
{
    internal sealed partial class KingmakerStoryGuide
    {
        private sealed record Counter(string Name, string Value, string Lower, string Upper);

        private static readonly Counter[] Counters = [
            new("Octavia", OctaviaRomanceCounterValue, OctaviaRomanceLowerCutOff, OctaviaRomanceUpperCutOff),
            new("Regongar", RegongarRomanceCounterValue, RegongarRomanceLowerCutOff, RegongarRomanceUpperCutOff),
            new("Tristian", TristianRomanceCounterValue, TristianRomanceLowerCutOff, TristianRomanceUpperCutOff),
            new("Valerie", ValerieRomanceCounterValue, ValerieRomanceLowerCutOff, ValerieRomanceUpperCutOff),
            new("Kalikke", KalikkeRomanceCounterValue, KalikkeRomanceLowerCutOff, KalikkeRomanceUpperCutOff),
            new("Kanerah", KanerahRomanceCounterValue, KanerahRomanceLowerCutOff, KanerahRomanceUpperCutOff),
            new("Nyrissa", NyrissaRomanceCounterValue, NyrissaRomanceLowerCutOff, NyrissaRomanceUpperCutOff),
            new("Maegar Varn", VarnRomanceCounterValue, VarnRomanceLowerCutOff, VarnRomanceUpperCutOff)
        ];

        internal IGameDataObject Romances() => Object("Romances", [
            Tabs(() => GuidePages("Romances", "A negative score ends a romance. The lower and upper limits constrain future decreases and increases. Wedding decisions and companion quests are separate records.",
                Counters.Select(RomanceEntry)))
        ]);

        private GuidePage RomanceEntry(Counter counter)
        {
            int? score = Flag(counter.Value);
            int? lower = Flag(counter.Lower);
            int? upper = Flag(counter.Upper);
            string status = score switch {
                null => "No score recorded",
                < 0 => "Ended",
                _ => $"Score {score}"
            };
            var current = new List<GameDataCheck> {
                new("Score", Display(score), score < 0 ? Warning : Neutral,
                    $"Lower limit {Display(lower)} · Upper limit {Display(upper)}")
            };
            if (score < lower || score > upper || lower > upper) {
                current.Add(new GameDataCheck("Counter limits", "Review", Warning,
                    "The saved limits and score disagree. Later increases or decreases can move the score back to a limit."));
            }
            var guidance = new List<IGameData> { Checklist("Current romance", current) };
            var checks = new List<GameDataCheck>();
            if (counter.Value == NyrissaRomanceCounterValue) {
                checks.Add(Gate("Briar conversation", score is >= 80 and <= 100,
                    "The counter must be 80–100. See Story guides for Briar and competing romances."));
                checks.Add(Check("Briar absorbed", Flag(NyrissaAbsorbedBriar).HasValue, "This reply opens the path to the curse discussion."));
                checks.Add(Gate("Life together", Flag(Chapter7Finale) == 1,
                    "The epilogue checks Chapter7_Finale for 1. Agreeing to fight the curse alone does not set this outcome."));
                guidance.AddRange(NyrissaGuidance());
                return Entry(counter.Name, status, checks, guidance: guidance);
            }

            checks.Add(Gate("Romance score", score == 100, "The epilogue tests for exactly 100."));
            string wedding = null;
            switch (counter.Value) {
                case OctaviaRomanceCounterValue:
                case RegongarRomanceCounterValue:
                    bool octavia = counter.Value == OctaviaRomanceCounterValue;
                    bool together = Flag(octavia ? RegongarRomanceCounterValue : OctaviaRomanceCounterValue) == 100;
                    checks.Add(House(octavia ? ClearedOctavia : ClearedRegongar));
                    if (together) {
                        checks.Add(Gate("Shared ending", score == 100 && Flag(ClearedOctavia).HasValue && Flag(ClearedRegongar).HasValue,
                            "The other partner is at 100. Both must clear the House for the joint page. Neither solo page can appear with both scores at 100."));
                        Wedding(OctaviaRegongarRomanceWeddingPlanned, "7da1e3298eb0cf94db65df5678cf12c0", "Discuss postponing the wedding with both partners.");
                    }
                    else if (octavia) {
                        Wedding(OctaviaRomanceWeddingPlanned, "ccecfa55707cbe24b8f90ddd960db20c", "Discuss postponing the wedding with Octavia.");
                    }
                    else {
                        Wedding(RegongarRomanceWeddingPlanned, "6a2267eb1096de54289a263fbfc00944", "Propose marriage to Regongar.");
                    }
                    break;
                case TristianRomanceCounterValue:
                    checks.Add(House(ClearedTristian));
                    checks.Add(Gate("Life together on Golarion", Flag(TristianStoryEnd) == 2,
                        "Choice 2 keeps Tristian mortal. Choice 1 gives the couple a year before his return to Sarenrae. Change this under Companions."));
                    Wedding(TristianRomanceWeddingPlanned, "b7f9a0577e9d6cb4aa8fd004b529ad9a", "Propose marriage to Tristian.");
                    checks.Add(Gate("Wedding passage", Flag(TristianStoryEnd) != 1 && !history.Seen("1f20880cbc3c3034da5d97478d369135"),
                        "The wedding passage also requires the farewell cue to remain unseen. The angel route shows it first."));
                    break;
                case ValerieRomanceCounterValue:
                    guidance.AddRange(ValerieGuidance(score, upper));
                    checks.Add(House(ClearedValerie));
                    Wedding(ValerieRomanceWeddingPlanned, "b05987520af0e954cbd840036cc2f79d", "Kneel and propose to Valerie.");
                    checks.Add(Answer("No wedding", "b23628f3f7e941f45a0750a3ad972b58", "Hug Valerie and pledge to stay together."));
                    if (Flag(ValerieRomanceNoWeddingPlanned).HasValue) {
                        checks.Add(new GameDataCheck("No wedding planned", "Recorded", Warning,
                            "Valerie’s alternate decision is present. Both decision flags suppress her ordinary verdict pages."));
                    }
                    break;
                case KalikkeRomanceCounterValue:
                case KanerahRomanceCounterValue:
                    bool kalikke = counter.Value == KalikkeRomanceCounterValue;
                    if (Flag(kalikke ? KanerahRomanceCounterValue : KalikkeRomanceCounterValue) == 100) {
                        checks.Add(Gate("Shared ending", score == 100, "Both sisters must have a score of 100."));
                        checks.Add(Answer("Joint wedding", "445f6ae4182b5d241a5cdfa24ff14466", "Offer both sisters marriage."));
                    }
                    else if (kalikke) {
                        checks.Add(Answer("Wedding", "2cf56076a5a684e4b9614c894c5af7da", "Ask Kalikke to be your consort."));
                    }
                    else {
                        checks.Add(Check("First conversation", history.Seen("5d80f584b3b014e418a9f2aa9a513c8c"), "Kanerah leaves to go for a walk. This reply enables the wedding version."));
                        checks.Add(Answer("Wedding", "4b3515307bb51ec42822f0dc8a64cf7a", "Ask Kanerah to marry you."));
                        checks.Add(Check("Alternate conversation", history.Seen("54cd8ceee4222024ba9c895b125a460f"), "Kanerah suggests a less formal setting. This reply enables the consort version."));
                        checks.Add(Answer("Consort", "7b6fe4fc6aaf6e844b35f32413c541b4", "Offer Kanerah the role of consort."));
                    }
                    break;
                case VarnRomanceCounterValue:
                    checks.Add(Gate("Varnhold story", Completed("bdb0dc2ba6964134f9f79663333231ad") && !Flag(VordakaiSaved).HasValue && !Flag(Chapter6Finale).HasValue,
                        "Heroes’ Fate must be complete, with neither VordakaiSaved nor Chapter6_Finale recorded."));
                    checks.Add(Gate("Reunion", Flag(DLC2Ending) is 1 or 2,
                        $"DLC2_Ending is {Display(Flag(DLC2Ending))}. Values 1 and 2 allow the wedding. Value 3 leads to mourning his beloved."));
                    break;
            }

            PartnerGuidance(guidance, counter, score, wedding);
            return Entry(counter.Name, status, checks, () => {
                var details = new List<IGameData>();
                if (counter.Value != VarnRomanceCounterValue) {
                    string impact = counter.Value is KalikkeRomanceCounterValue or KanerahRomanceCounterValue
                        ? "This can switch the sisters’ shared ending."
                        : "This can block Nyrissa’s Briar scene.";
                    OfferEdit(details, "Set the final romance score",
                        $"Sets the score and both limits to 100. {impact} Wedding choices and House clearance stay unchanged.",
                        (counter.Value, 100), (counter.Lower, 100), (counter.Upper, 100));
                }
                if (wedding == ValerieRomanceWeddingPlanned) {
                    OfferEdit(details, "Plan the wedding", "Record Valerie’s proposal outcome.",
                        (wedding, 1), (ValerieRomanceNoWeddingPlanned, null));
                    OfferEdit(details, "Stay together without a wedding", "Record the embrace instead of the proposal.",
                        (wedding, null), (ValerieRomanceNoWeddingPlanned, 1));
                }
                else if (wedding != null) {
                    bool planned = Flag(wedding).HasValue;
                    OfferEdit(details, planned ? "Remove wedding decision" : "Plan the wedding",
                        "Only the wedding flag changes. The romance and dialogue records stay unchanged.",
                        (wedding, planned ? null : 0));
                }
                if (score.HasValue) {
                    OfferEdit(details, "End this romance", "Sets all three values to −1. Earlier choices and wedding records stay in the save.",
                        (counter.Value, -1), (counter.Lower, -1), (counter.Upper, -1));
                }
                return details;
            }, guidance);

            void Wedding(string flag, string answer, string hint)
            {
                wedding = flag;
                checks.Add(Check("Wedding decision", Flag(flag).HasValue, "The wedding passage checks for the flag even if its value is zero."));
                checks.Add(Answer("Related answer", answer, hint));
            }
        }
    }
}
