using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;
using static Arcemi.Models.GameDataCheckState;

namespace Arcemi.Models.PathfinderWotr
{
    public sealed partial class WotrStoryGuide
    {
        private static readonly Reply Crossbow = new("3fc86f468f590934a90416222d1d70be", "ea3bdc9c-20d6-4851-bc14-a80234083f05", "Ask for a weapon to fight the demons.");
        private static readonly Reply Peace = new("8290a5228f71de247b0d7ce520ab37cf", "75e29842-2e0d-4e35-b967-0531ebb76505", "Offer peace to the red warriors.");
        private static readonly Reply Followed = new("f6c5054ceccd00046b23f1ead6af0a83", "c778a80c-6dcb-4793-acb7-fdf7b090f729", "Tell Areelu she followed you.");

        private static readonly Reply[] BookReplies = [
            new("972365ac89d44923be5db93417705aab", "b2434ec9-9a41-4db1-948c-48697269aff2", "Take the book despite the warnings."),
            new("650ff76918b74c5fbb5d3644988922f2", "21e65a6f-532a-42fa-85f8-eb92c95443ef", "Claim the book as rightfully yours.")
        ];
        private static readonly Reply[] YanielReplies = [
            new("f333264f03ab13d4997980af6ccbb58e", "d59a1420-e030-40b4-9d83-385b0e6e116a", "Say it is wise to study the enemy."),
            new("9ec39085f6cdaf84dbb79c60900d4d8a", "5aecbc80-ac60-4ab2-911a-9e7bd8c92425", "Say you would use any knowledge to your advantage."),
        ];
        private static readonly Reply[] SutureReplies = [
            new("c7b8708123299064d8d32c05b48b851e", "7ccddf33-664d-4b5d-a118-f0833e76fdec", "Ask why she brought the Suture."),
            new("bf1c153f13d34a847a7a02fcce029afa", "a5ccb1f4-315b-4dae-a8c4-6393291a1db1", "Point out her reaction to your mention of the Suture."),
        ];
        // Audience_Areelu/Cue_0117 tests all six selected answers.
        private static readonly Reply[] PalaceQuestions = [
            new("439da14dd2f7274428bc741f771319cc", "fe256e57-2ee6-4d4c-80ff-a81b7621845d", "Ask about Nahyndrian crystals."),
            new("4a01c76ccd7ab2b4aa9527cbaa59511b", "99b34953-0350-484f-87ac-97f819056181", "Ask how she used crystals to grant power."),
            new("ba81b560599b59146b327d78818dfb76", "ca8de876-4e43-44e2-8833-51e284dead0d", "Ask who she really serves."),
            new("4526ab5c588bab64799cb29b4e56af90", "e66b823f-12fb-4fdb-b7a5-85e6538786dd", "Compare your power with the demons’ power."),
            new("7ed78e7702b68fa429f0969948757ab8", "690b8c7a-a4d4-4307-8d70-41da6ea6bded", "Ask why she staged the events in her laboratory."),
            new("2dd10e71644e5f5438efa87cc5e6dd5a", "4c1c8327-63e9-4f09-821d-d91918c78170", "Ask about the wound in your soul."),
        ];
        private static readonly Reply Hepzamirah = new("aa67a4d2f78d0464d851b8865fabb2b0", "60effac1-ba0d-4052-bbeb-76516702f485", "Tell Hepzamirah she should not have trusted her father.");
        private static readonly Reply[] ThresholdReplies = [
            new("f6b3e9e5e21578343a2427ac7d729dad", "0d980e37-55f8-4230-92e6-216399750cbe", "Ask whether she was wrong about her failed experiment."),
            new("6fd0f7324e5058443a9299afb233c70d", "72825304-98fa-4fa5-b805-21ba569007a0", "Say you want to follow the truth."),
            new("d366a067ecf3ff848971ac638b8c1c86", "7323ae41-4006-478f-b347-7d1c6f0bee61", "Point out that she cares about the Suture."),
        ];
        private static IEnumerable<string> AscensionDialogueKeys =>
            BookReplies.Concat(YanielReplies).Concat(SutureReplies).Concat(PalaceQuestions).Concat(ThresholdReplies)
                .Concat([Crossbow, Peace, Followed, Hepzamirah]).Select(r => r.Key);

        private GameDataCheck AscensionChoice(Reply reply, string effect) =>
            Choice(reply, effect, Seen(reply.Id) ? Complete : Pending);

        private void AscensionSteps(List<IGameData> current, List<IGameData> later, int act, bool persuaded, AscensionInventory inventory)
        {
            void Step(int chapter, string title, string hint, params Reply[] replies)
            {
                if (chapter < act || persuaded) {
                    return;
                }
                var target = chapter == act ? current : later;
                string prefix = chapter == 0 ? "Prologue" : $"Act {chapter}";
                target.Add(Recommendation($"{prefix} · {title}", hint));
                if (replies.Length > 0) {
                    string heading = replies == PalaceQuestions
                        ? $"Palace questions · {replies.Count(r => Seen(r.Id))} of {replies.Length} selected"
                        : "Dialogue choices";
                    target.Add(Checklist(heading, replies.Select(r => AscensionChoice(r, "Choice")).ToArray()));
                }
            }

            if (!Playing("AreeluCrossbowTaken") && !Seen(Crossbow.Id)) {
                Step(0, "Kenabres", "Ask for the crossbow when the Suture approaches. This gives you one argument for Areelu.", Crossbow);
            }
            if (!Seen("b24b879dad653a74d8105f377f2ab1a1") && !Reached("NKnife_Broken")) {
                Step(1, "Gray Garrison", "If you want to keep the Purple Stone Knife, offer peace at the Wardstone. The knife can stand in for one fresh crystal later.", Peace);
            }
            if (!Playing("TE_FakeYaniel") && !YanielReplies.Any(r => Seen(r.Id))) {
                Step(2, "Drezen · Secret passage", "When the false Yaniel asks about demonic knowledge, either reply below earns the same argument.", YanielReplies);
            }
            if (act <= 3) {
                if (!inventory.FirstHalf && !Seen("5287d65cbd5d459409d862baee014bbf") && !Reached("LexiconPart1_TransferredToGalfrey")) {
                    Step(3, "Areelu’s laboratory", "Take the first half of the Lexicon of Paradox. Either reply works. Keep the Suture alive so you can learn what he means to Areelu.", BookReplies);
                }
                if (!Playing("TE_BannerProject")) {
                    Step(3, "Crusade research", "Complete Studying the Sword of Valor when it appears in the crusade projects.");
                }
            }
            if (!persuaded && !Playing("TE_LexiconTrue") && act >= 3 && act <= 5 && !inventory.FirstHalf
                && Reached("LexiconPart1_TransferredToGalfrey") && !Seen("47f540abb81b9ce409cb773cb13ac11b")) {
                current.Add(Recommendation("Lexicon · Galfrey", "The first half went to Galfrey. Look for her at Iz in Act 5 and recover the book before deciphering it."));
            }
            if (act <= 4 && !persuaded) {
                if (!Playing(Suture)) {
                    bool rescued = Reached("StitchIsFreedFromFleshMarker") || Reached("StitchIsInNoctasPalace");
                    if (Playing("Stitch_isDead")) {
                        current.Add(Recommendation("The Suture", "His death is recorded. Review the earlier conversation before relying on the reply about Areelu’s motives.", GameDataMessageType.Warning));
                    }
                    else {
                        Step(4, "The Suture", (rescued || Seen(Palace) ? "" : "If he is at the Fleshmarkets, free him before the palace audience. ")
                            + "When he appears with Areelu, mention him and then point out her reaction.", SutureReplies);
                    }
                }
                if (!Playing("TE_AudienceAreelu")) {
                    Step(4, "Nocticula’s palace", "Before accepting power, ask all six questions. If the laboratory question is missing, tell Areelu she followed you and listen to her explanation.", PalaceQuestions);
                    if (!Seen("3ccfe96869f229d4d992bac0a72f469d") && !Seen(Followed.Id)) {
                        (act == 4 ? current : later).Add(Checklist("Opening the laboratory question", [AscensionChoice(Followed, "Follow-up")]));
                    }
                }
                if (!inventory.SecondHalf && !Playing("TE_LexiconTrue")) {
                    Step(4, "Lexicon", "Look for the second half in Nocticula’s palace before leaving the Abyss.");
                }
                if (inventory.Fresh == 0 && !Playing("TE_FreshCrystallProject")) {
                    Step(4, "Colyphyr", "Use a Midnight Bolt against Baphomet and collect the fresh crystal for research.");
                }
            }
            if (!persuaded && !Playing("TE_LexiconTrue") && inventory.FirstHalf && inventory.SecondHalf) {
                current.Add(Recommendation("Lexicon · Both halves found", inventory.Page
                    ? "Join the halves, then place the Storyteller’s blank page between them and read the secret writings."
                    : "Join the halves and decipher the text. The Storyteller’s blank page offers another way to read the secret writings."));
            }
            if (act >= 5 && !Playing(Suture) && !persuaded && !Seen(ThresholdReplies[2].Id)) {
                current.Add(Recommendation("Review the Suture conversation", "The reply about Areelu’s motives requires knowing that she cares about the Suture. Check the palace conversation before relying on your seven arguments.", GameDataMessageType.Warning));
            }
            if (!Seen(Cell) || !Playing("TE_ALR_CorrectSequence") || !Playing("TE_ALR_HardMode")) {
                var tasks = new List<string>();
                if (!Seen(Cell)) {
                    tasks.Add("Visit Areelu’s cell.");
                }
                if (!Playing("TE_ALR_CorrectSequence")) {
                    tasks.Add("Inspect the cradle, the child’s drawings and the magic schoolbook in that order, then collect the Embroidered Gloves.");
                }
                if (!Playing("TE_ALR_HardMode")) {
                    tasks.Add("Put the Vial of Magical Formula in the chest by the summoning circle to trigger the harder encounter.");
                }
                Step(5, "Return to the laboratory", string.Join(" ", tasks));
            }
            if (!Playing(Priestess)) {
                Step(5, "Ineluctable Prison", "Speak to Hepzamirah’s ghost about her father. Hear how an archpriest can summon a demon lord before leaving.", Hepzamirah);
            }
            if (!Playing("DeskariKilledInIz") && !Playing("TE_DeskariKilledInThreshold")) {
                Step(5, "Iz", "Defeat Deskari. His defeat at Threshold also counts if that encounter is available on your path.");
            }
            if (act <= 5 && !persuaded) {
                var missing = Research.Where(project => !Playing(project.Etude)).Select(project => project.Title).ToArray();
                if (missing.Length > 0) {
                    Step(5, "Before Threshold", "Complete these requirements before leaving for Threshold. Still missing · " + string.Join(", ", missing));
                }
                Step(5, "Timing", "Plan the final conversation for 15–21 Gozran. It checks the date when you speak.");
            }
            if (!persuaded) {
                Step(6, "Persuade Areelu", "Ask whether her experiment really failed. Say you want the truth, mention her concern for the Suture and present five arguments before ending the discussion.", ThresholdReplies);
            }
            if (!Seen("af156d2bcf454534684dc954c380ad7a")) {
                var target = act >= 6 || persuaded ? current : later;
                target.Add(Recommendation("Threshold · Propose ascension", ProposalStep()));
            }
        }

        private string ProposalStep()
        {
            if (Seen("bb30ee6ab838dac4cba66ca2da58d394")) {
                return "Ask Areelu to summon Baphomet and Deskari.";
            }
            if (Seen("007d542616af8ef4896757b475a0e8ae") || Seen("e22ba2dc3f89fde49ba902641893bb2c")) {
                return "Discuss Pulura’s records and explain why today is the right date. Then ask Areelu to summon both lords.";
            }
            if (Seen("b533c00bb4ff1e547b4f4bb1018d7fea") || Seen("f17c859a09935124fbf312072fad6abf")) {
                return "Use Hepzamirah’s secret and explain how Areelu succeeds both the Echo and Hepzamirah. Then explain why both demon lords are vulnerable.";
            }
            return "Discuss the Lexicon, crystal, laboratory notes and Sword of Valor before drawing your conclusion. Explain how the two archpriests can summon their lords, then why the lords are vulnerable. Use Pulura’s records to explain the date and ask Areelu to summon them.";
        }
    }
}
