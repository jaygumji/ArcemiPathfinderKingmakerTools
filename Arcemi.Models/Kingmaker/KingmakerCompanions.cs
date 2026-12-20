using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;
using static Arcemi.Models.GameDataCheckState;
using static Arcemi.Models.Kingmaker.KingmakerStoryIds;

namespace Arcemi.Models.Kingmaker
{
    internal sealed partial class KingmakerStoryGuide
    {
        private sealed record Choice(int Value, string Outcome, string AnswerId = null, string Hint = null);

        internal IGameDataObject Companions() => Object("Companions", [
            Tabs(() => GuidePages("Companions", "The list shows the direction of each story choice. Open a companion to check the remaining epilogue conditions. Repairs change the saved choice without replaying quests or dialogue.",
                CompanionEntries()))
        ]);

        // Epilogues sequences 0189–0223. Page conditions are separate from
        // individual text variants and from the romance sequence (0225).
        private IReadOnlyList<GuidePage> CompanionEntries() => [
            Story("Amiri", ClearedAmiri, AmiriFinalChoice, [
                new(1, "The Six Bears scatter", "a222efeb61a3c8149ab793f4d1a2c2c2", "Offer Akaia as the sacrifice."),
                new(3, "Nilak leads the Six Bears", "d9875a0c59c88b54392c5e492ed28025", "Offer yourself as chieftain."),
                new(4, "The Six Bears scatter", "5419ab7fca81e8849b8ea273ad220979", "Destroy the ghost.")
            ], [
                Check("Tiger Lords addendum", Flag(BarbarianNewChief) == 1, "The chief choice adds a passage about Amiri to both versions."),
                Gate("Disappearance instead", !Flag(ClearedAmiri).HasValue && Completed("455e4905a0571d446a0ce4945958de6b"),
                    "Without House clearance, completing Pariah enables the passage where Amiri disappears.")
            ]),
            Story("Ekundayo", ClearedEkun, EkunQ2Done, [
                new(0, "Monster hunter", "01ac1021f4ee38344834f487e8e9b589", "Leave the decision to Ekun."),
                new(1, "Carpenter", "94f847417a6f01246a0dc257606da4f6", "Urge him to give up revenge."),
                new(2, "Monster hunter", "802f4da4922905847bb2a96207cfb77c", "Ask what his life has become.")
            ]),
            Story("Harrim", ClearedHarrim, HarrimQ3Done, [
                new(0, "Wandering preacher", "bd14931b737b62c4bbce6e545d5ee304", "Let the ghost rest."),
                new(1, "Respected by the dwarves", "4ec2d1068d0f05f44abc053afe5bdc96", "Acknowledge Harrim’s conclusion about the clan."),
                new(2, "Respected by the dwarves")
            ]),
            Story("Jaethal", ClearedJaethal, JaethalQ3Done, [
                new(0, "Leaves for Geb", "5d69631ade09a624cbf5483bf9d4b9ef", "Praise the powers of undeath."),
                new(1, "Nortellara attends her funeral", "d94cce99c9557ed48887171acc6f999e", "Speak about the pleasures of life."),
                new(2, "Inquisitor of Pharasma", "4662fce884132f049bc2312bb31d3a1b", "Challenge the bloodshed in her life.")
            ], [Check("Handed to the elves", Flag(JaethalQ3Done) == 3, "This choice has no matching personal page in Jaethal’s sequence.")]),
            Story("Jubilost", ClearedJubilost, JubilostImmortalityGift, [
                new(1, "Immortal explorer", "8593b7b999a926c49872f24531e24fcd", "Challenge Jubilost’s reasons for refusing immortality."),
                new(2, "Traveler • gift to Xae", "536b88121f052b04590bfd89ff1c2a63", "Give Xae the gift."),
                new(3, "Traveler • gift to a living gnome", "8dc0d102cf89d5a40be3e8a8999ecb4a", "Give the gift to a living gnome.")
            ]),
            Linzi(),
            NokNok(),
            Story("Octavia", ClearedOctavia, OctaviaStoryEnd, [
                new(1, "Rebellion in Numeria", "3d9a4f8be91a8ec458819030a1e4edab", "Discuss forgiving her mother."),
                new(2, "Advisor in the capital", "b88251eb76a376f42915aa0cdbbe9e32", "Discuss the burning of her mother’s house.")
            ], romance: OctaviaRomanceCounterValue),
            Story("Regongar", ClearedRegongar, RegongarStoryEnd, [
                new(1, "Rebellion in Numeria", "c686ace31bba3774685f56a8f9bba144", "Discuss forgiving the tribe."),
                new(2, "Life of luxury", "a512dce0a98050b42aa5c928c1e21b51", "Discuss the old man’s death.")
            ], romance: RegongarRomanceCounterValue),
            Story("Tristian", ClearedTristian, TristianStoryEnd, [
                new(1, "Returns to Sarenrae", "e9a41bd4080655640b62dcb07b11a858", "Encourage him to return to Sarenrae."),
                new(2, "Stays on Golarion", "15a3eda40cbebed41bda768c00642552", "Ask him to remain on Golarion.")
            ], romance: TristianRomanceCounterValue),
            Story("Valerie", ClearedValerie, ValerieVerdict, [
                new(1, "Enforcer of the law"), new(2, "Muse to artists and warriors")
            ], [
                new GameDataCheck("Tribunal votes", $"For {Display(Flag(ValerieNotGuilty))} · Against {Display(Flag(ValerieGuilty))}", Neutral,
                    "A tie favors Valerie. Silence when she says she never wanted to insult anyone adds one vote for her. Silence when she defends protecting Jamandi adds one against. Changing the saved verdict leaves the votes alone."),
                Gate("No wedding decision", !Flag(ValerieRomanceWeddingPlanned).HasValue && !Flag(ValerieRomanceNoWeddingPlanned).HasValue,
                    "Both verdict pages require both wedding decision flags to be absent. Either flag suppresses them, even at zero."),
                Gate("Family with a farmer", !Completed("9803b9cde6935db4d82dc40824eb1c73") && Flag(ClearedValerie).HasValue,
                    "This separate page checks that Judgment of the Gods is incomplete and Valerie cleared the House.")
            ]),
            Twins(),
            Entry("Tartuk", Flag(TartukCompanion).HasValue ? "Companion" : "No companion flag", [
                Check("Companion flag", Flag(TartukCompanion).HasValue, "The companion passage requires TartukCompanion."),
                Gate("Shared passage still available", !history.Seen("2e0acafee942a9344b00e88450d88869"),
                    "The Trobold sequence can already show the passage about the kobolds. The companion sequence avoids repeating it.")
            ], guidance: TartukGuidance())
        ];

        private GuidePage Story(string name, string cleared, string id, Choice[] choices,
            GameDataCheck[] extra = null, string romance = null)
        {
            int? value = Flag(id);
            var active = choices.FirstOrDefault(c => c.Value == value);
            string status = active?.Outcome ?? (value.HasValue ? $"Other choice ({value})" : "Choice pending");
            var checks = new List<GameDataCheck> {
                new("Personal choice", Display(value), active == null ? Pending : Complete, status),
                House(cleared)
            };
            if (romance != null) {
                checks.Add(Gate("Personal page", Flag(romance) != 100,
                    "At exactly 100 the romance sequence takes over. Check Romances for the partner and wedding conditions."));
            }
            if (extra != null) {
                checks.AddRange(extra);
            }

            var answers = choices.Where(c => c.AnswerId != null)
                .Select(c => Answer(c.Outcome, c.AnswerId, c.Hint)).ToArray();
            IGameData decision = answers.Length > 0 ? Checklist("Choices and outcomes", answers) : null;
            if (id == ValerieVerdict) {
                decision = Checklist("Tribunal", [extra[0]]);
            }
            var guidance = CompanionGuidance(id, status, active != null, Flag(cleared).HasValue, decision);
            if (romance != null && Flag(romance) == 100) {
                guidance.Insert(1, Recommendation("Romance ending", "At 100 the romance replaces the personal epilogue. Check Romances for the partner and wedding conditions."));
            }
            return Entry(name, status, checks, () => {
                var details = new List<IGameData>();
                foreach (var choice in choices.Where(c => c.Value != value)) {
                    OfferEdit(details, choice.Outcome, choice.Hint ?? "Change the personal choice.", (id, choice.Value));
                }
                return details;
            }, guidance);
        }

        private GuidePage NokNok()
        {
            bool hero = Flag(NokNokHeroFinal).HasValue;
            bool jester = Flag(NokNokJesterFinal).HasValue;
            string outcome = hero && jester ? "Conflicting roles" : hero ? "Hero" : jester ? "Jester" : "Choice pending";
            var guidance = CompanionGuidance(NokNokHeroFinal, outcome, hero || jester, Flag(ClearedNokNok).HasValue,
                Checklist("Choices and outcomes", [
                    Answer("Hero", "617260745d1378a428feee1e0720809a", "Set limits on a hero’s access to the treasury."),
                    Answer("Jester", "da047824e9d730b44a3d39765f0c7f5e", "Tell Nok-Nok you may call on him.")
                ]));
            return Entry("Nok-Nok", outcome, [
                House(ClearedNokNok),
                Check("Hero", hero, "The hero passage checks NokNokHeroFinal."),
                Check("Jester", jester, "The jester passage checks NokNokJesterFinal.")
            ], () => {
                var details = new List<IGameData>();
                OfferEdit(details, "Hero", "Keep only the hero flag.", (NokNokHeroFinal, 0), (NokNokJesterFinal, null));
                OfferEdit(details, "Jester", "Keep only the jester flag.", (NokNokHeroFinal, null), (NokNokJesterFinal, 0));
                return details;
            }, guidance);
        }

        private GuidePage Linzi()
        {
            bool completed = Completed("aeb9890bcbacf2a4a8b35e254d479d3e");
            (string Id, string Name, string Answer, string Hint)[] endings = [
                (LinziFinalChaotic, "Daring books", "dde01211b37869e43a84a8c7adca8fdc", "Encourage her to stand by the book."),
                (LinziFinalGood, "Inspiring writers", "8b14eba1ca0c7ca42ab00f1d41e6a939", "Encourage her to fight for her ideals."),
                (LinziFinalBad, "Final silence", "66d0c26b3ae865a439226b7463954165", "Question the importance of her writing.")
            ];
            var matches = endings.Where(e => Flag(e.Id).HasValue || (e.Id == LinziFinalBad && !completed)).ToArray();
            bool recorded = endings.Any(e => Flag(e.Id).HasValue);
            string outcome = !recorded && !completed ? "Choice pending" : matches.Length switch {
                0 => "Choice pending", 1 => matches[0].Name, _ => "Multiple pages match"
            };
            var guidance = CompanionGuidance(LinziFinalGood, outcome, recorded, false,
                Checklist("Choices and outcomes", endings.Select(e => Answer(e.Name, e.Answer, e.Hint)).ToArray()));
            return Entry("Linzi", outcome, [
                Gate("A Bard’s Calling", completed, "An incomplete final quest enables the silent farewell even without its flag."),
                .. endings.Select(e => Check(e.Name, Flag(e.Id).HasValue, "This ending has a separate flag."))
            ], () => {
                var details = new List<IGameData>();
                foreach (var ending in endings) {
                    OfferEdit(details, ending.Name, "Keep only this ending flag. The quest state stays unchanged.",
                        endings.Select(e => (e.Id, e.Id == ending.Id ? (int?)0 : null)).ToArray());
                }
                return details;
            }, guidance);
        }

        private GuidePage Twins()
        {
            int? state = Flag(DLC1QuestFinalState);
            bool finale = Flag(Chapter6Finale).HasValue;
            bool cleared = Flag(ClearedTwins).HasValue;
            bool kalikke = Flag(KalikkeRomanceCounterValue) != 100;
            bool kanerah = Flag(KanerahRomanceCounterValue) != 100;
            return Entry("Kalikke and Kanerah", $"Final choice • {Display(state)}", [
                House(ClearedTwins),
                Gate("Kalikke’s life in the kingdom", cleared && kalikke && (finale || state is 11 or 12 or 21 or 51 or 52),
                    "Requires House clearance, a Kalikke score other than 100 and choice 11, 12, 21, 51 or 52, or the chapter six finale in place of that choice."),
                Gate("Kanerah’s business in the capital", cleared && kanerah && (finale || state is 11 or 12 or 22 or 51 or 52),
                    "Requires House clearance, a Kanerah score other than 100 and choice 11, 12, 22, 51 or 52, or the chapter six finale in place of that choice."),
                Gate("Kalikke searches for Kanerah", kalikke && state is 31 or 41, "Choice 31 or 41, unless Kalikke’s romance is at 100."),
                Gate("Kanerah searches for Kalikke", kanerah && state is 32 or 41, "Choice 32 or 41, unless Kanerah’s romance is at 100.")
            ], guidance: CompanionGuidance(DLC1QuestFinalState, $"Final choice · {Display(state)}", state.HasValue, cleared,
                Checklist("Choices and outcomes", [
                Answer("31 • Release Kanerah", "1f97a8cac5a33cf46a5937edcaa30423", "Let Kanerah go."),
                Answer("32 • Release Kalikke", "48e146688c18f9c4087741135ab6ecec", "Let Kalikke go."),
                Answer("41 • Fight", "0dc1fd5f781678a43a01c4a8e343a1b6", "Defend the sisters.")
                ])));
        }

        private sealed record GuidePage(GameDataCheck Summary, IGameDataObject Page);

        private static IReadOnlyList<IGameDataObject> GuidePages(string title, string description, IEnumerable<GuidePage> entries)
        {
            var pages = entries.ToArray();
            return [
                Object("Overview", [Message(description), Checklist(title, pages.Select(p => p.Summary).ToArray())]),
                .. pages.Select(p => p.Page)
            ];
        }

        private static GuidePage Entry(string name, string status, IReadOnlyList<GameDataCheck> checks,
            System.Func<IReadOnlyList<IGameData>> details = null, IReadOnlyList<IGameData> guidance = null)
        {
            bool warning = checks.Any(c => c.State == Warning)
                || guidance?.OfType<IGameDataChecklist>().Any(list => list.Items.Any(c => c.State == Warning)) == true
                || guidance?.OfType<IGameDataRecommendation>().Any(tip => tip.Type == GameDataMessageType.Warning) == true;
            var overview = new GameDataCheck(name, status, warning ? Warning : Neutral,
                checks.FirstOrDefault(c => c.Label == "House at the Edge of Time") is { } house
                    ? $"House at the Edge of Time · {house.Status}" : null);
            var content = new List<IGameData>(guidance);
            AddGuideSpoilers(content, "Epilogue conditions", [Checklist("Ending checks", checks)]);
            if (details?.Invoke() is { Count: > 0 } edits) {
                content.Add(Object("Corrections", edits, isCollapsable: true));
            }
            return new(overview, Object(name, content));
        }
    }
}
