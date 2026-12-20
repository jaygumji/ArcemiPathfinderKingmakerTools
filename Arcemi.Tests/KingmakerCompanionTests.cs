using Arcemi.Models;
using Arcemi.Models.Kingmaker;
using Newtonsoft.Json.Linq;
using System;
using System.IO;
using System.Linq;
using Xunit;
using static Arcemi.Models.Kingmaker.KingmakerStoryIds;

namespace Arcemi.Tests
{
    public sealed class KingmakerCompanionTests
    {
        private static (KingmakerStoryGuide Guide, FlagsContainerModel Flags) Create(params (string Id, int Value)[] values)
        {
            return CreateWithHistory([], [], null, values);
        }

        private static (KingmakerStoryGuide Guide, FlagsContainerModel Flags) CreateWithHistory(
            string[] dialogs, string[] quests, string gender, params (string Id, int Value)[] values)
        {
            var data = new JObject {
                ["$id"] = "1",
                ["ShownCues"] = new JArray(),
                ["ShownDialogs"] = new JArray(dialogs),
                ["PersistentQuests"] = new JArray(quests.Select((id, i) => new JObject {
                    ["$id"] = (i + 2).ToString(), ["Blueprint"] = id, ["m_State"] = "Completed", ["PersistentObjectives"] = new JArray()
                })),
                ["SelectedAnswers"] = new JArray(),
                ["m_UnlockedFlags"] = new JArray(values.Select(x => new JObject { ["Key"] = x.Id, ["Value"] = x.Value }))
            };
            var refs = new References();
            refs.VisitTree(null, data);
            var accessor = new ModelDataAccessor(data, refs);
            var flags = new FlagsContainerModel(accessor);
            var provider = new KingmakerBlueprintProvider();
            var history = new KingmakerDialogue(accessor, provider);
            var book = new KingmakerGameStateQuestBookModel(new QuestBookModel(accessor));
            return (new KingmakerStoryGuide(flags.Items, history, provider, _ => false, book, () => gender), flags);
        }

        private static IGameDataTabs Tabs(IGameDataObject section) => section.Properties.OfType<IGameDataTabs>().Single();

        private static IGameDataObject Details(IGameDataTabs tabs, string name) =>
            tabs.Pages.Single(e => e.Name == name);

        private static System.Collections.Generic.IEnumerable<IGameData> Contents(IGameDataObject page) =>
            page.Properties.Concat(page.Properties.OfType<IGameDataObject>().SelectMany(section => section.Properties));

        private static GameDataCheck Check(IGameDataTabs tabs, string name, string label) =>
            Contents(Details(tabs, name)).OfType<IGameDataChecklist>().SelectMany(list => list.Items).Single(c => c.Label == label);

        private static IGameDataAction Edit(IGameDataTabs tabs, string name, string title) =>
            Contents(Details(tabs, name)).OfType<IGameDataRecommendation>().Single(x => x.Title == title).Action;

        [Fact]
        public void ChoiceZeroIsDifferentFromMissingAndDoesNotGrantHouseClearance()
        {
            var (guide, flags) = Create();
            var tabs = Tabs(guide.Companions());
            Assert.Equal("Absent", Check(tabs, "Harrim", "Personal choice").Status);
            Edit(tabs, "Harrim", "Wandering preacher").Invoke();
            Assert.Equal("0", Check(tabs, "Harrim", "Personal choice").Status);
            Assert.Equal(GameDataCheckState.Pending, Check(tabs, "Harrim", "House at the Edge of Time").State);
            Assert.Equal(HarrimQ3Done, Assert.Single(flags.Items).Key);
        }

        [Fact]
        public void ASharedRomanceNeedsBothClearancesAndUsesItsOwnWeddingFlag()
        {
            var (guide, flags) = Create((OctaviaRomanceCounterValue, 100), (RegongarRomanceCounterValue, 100),
                (ClearedOctavia, 0), (OctaviaRomanceWeddingPlanned, 0));
            var tabs = Tabs(guide.Romances());
            Assert.Equal(GameDataCheckState.Pending, Check(tabs, "Octavia", "Shared ending").State);
            Assert.Equal(GameDataCheckState.Pending, Check(tabs, "Octavia", "Wedding decision").State);
            Edit(tabs, "Regongar", "Plan the wedding").Invoke();
            Assert.Equal(GameDataCheckState.Complete, Check(tabs, "Octavia", "Wedding decision").State);
            Assert.Equal(0, flags.Items.Single(f => f.Key == OctaviaRegongarRomanceWeddingPlanned).Value);
            Assert.Contains(flags.Items, f => f.Key == OctaviaRomanceWeddingPlanned);
            var cleared = flags.Items.Insert(flags.Items.Count);
            cleared.Key = ClearedRegongar;
            cleared.Value = 0;
            Assert.Equal(GameDataCheckState.Complete, Check(tabs, "Regongar", "Shared ending").State);
        }

        [Fact]
        public void EndAndReopenRomanceChangeAllThreeFlagsAndRejectStalePreviews()
        {
            var (guide, flags) = Create((ValerieRomanceCounterValue, 40), (ValerieRomanceLowerCutOff, 1),
                (ValerieRomanceUpperCutOff, 60), (ValerieRomanceNoWeddingPlanned, 1));
            var tabs = Tabs(guide.Romances());
            var stale = Edit(tabs, "Valerie", "Set the final romance score");
            Edit(tabs, "Valerie", "End this romance").Invoke();
            Assert.False(stale.IsEnabled);
            stale.Invoke();
            Assert.All(flags.Items.Take(3), f => Assert.Equal(-1, f.Value));
            Edit(tabs, "Valerie", "Set the final romance score").Invoke();
            Assert.All(flags.Items.Take(3), f => Assert.Equal(100, f.Value));
            Assert.Contains(flags.Items, f => f.Key == ValerieRomanceNoWeddingPlanned);
            Edit(tabs, "Valerie", "Plan the wedding").Invoke();
            Assert.DoesNotContain(flags.Items, f => f.Key == ValerieRomanceNoWeddingPlanned);
            Assert.Contains(flags.Items, f => f.Key == ValerieRomanceWeddingPlanned && f.Value == 1);
        }

        private static IGameDataRecommendation[] Tips(IGameDataTabs tabs, string name) =>
            Details(tabs, name).Properties.OfType<IGameDataRecommendation>().Where(t => t.Action == null).ToArray();

        [Theory]
        [InlineData(14, 0)]
        [InlineData(15, 1)]
        [InlineData(29, 1)]
        [InlineData(30, 0)]
        [InlineData(44, 1)]
        [InlineData(45, 2)]
        [InlineData(59, 2)]
        [InlineData(60, 0)]
        [InlineData(85, 2)]
        [InlineData(99, 2)]
        [InlineData(100, 0)]
        public void ValerieShowsOnlyCampChoicesInTheCurrentRange(int score, int expected)
        {
            var (guide, _) = Create((ValerieRomanceCounterValue, score));
            var tabs = Tabs(guide.Romances());
            Assert.Equal(expected, Tips(tabs, "Valerie").Count(t => t.Title.StartsWith("Camp ·")));
            if (score < 100) {
                Assert.Contains(Details(tabs, "Valerie").Properties.OfType<IGameDataObject>(),
                    o => o.IsCollapsable && o.Name == "Later choices · Spoilers");
            }
        }

        [Fact]
        public void ValerieChecksQuestAndEventFlagAndStopsAtTheLaterQuest()
        {
            const string chosen = "148cc90845bafb64a8368ad320fa0b59";
            const string judgment = "9803b9cde6935db4d82dc40824eb1c73";
            const string buckle = "51542f5a64fd184419305f17401cacac";
            var (guide, flags) = CreateWithHistory([], [chosen], "Male", (ValerieRomanceCounterValue, 29));
            var tabs = Tabs(guide.Romances());
            Assert.Contains(Tips(tabs, "Valerie"), t => t.Title.Contains("A little help"));
            var item = flags.Items.Insert(flags.Items.Count);
            item.Key = buckle;
            item.Value = 0;
            Assert.Contains("beautiful", Assert.Single(Tips(tabs, "Valerie")).Detail);
            var (late, _) = CreateWithHistory([], [chosen, judgment], "Male", (ValerieRomanceCounterValue, 29), (buckle, 0));
            Assert.Contains("closed", Assert.Single(Tips(Tabs(late.Romances()), "Valerie")).Detail);
        }

        [Fact]
        public void ValerieChecksGenderAndCompetingRomances()
        {
            var (guide, _) = CreateWithHistory([], [], "Female", (ValerieRomanceCounterValue, 59));
            Assert.Contains("female", Assert.Single(Tips(Tabs(guide.Romances()), "Valerie")).Detail);
            var (conflict, _) = Create((ValerieRomanceCounterValue, 59), (OctaviaRomanceCounterValue, 1));
            Assert.Contains(Tips(Tabs(conflict.Romances()), "Valerie"), t => t.Title == "Competing romance");
        }

        [Fact]
        public void NyrissaUsesTheSameGuidanceInBothTabsAndSkipsSeenConversations()
        {
            var (guide, _) = CreateWithHistory(["f1bca7611d8b14648bf514025c82f2dd"], [], null, (NyrissaRomanceCounterValue, 40));
            var romance = Tips(Tabs(guide.Romances()), "Nyrissa");
            Assert.Equal(romance, Tips(Tabs(guide.Create()), "Secret ending"));
            Assert.Contains(romance, t => t.Title == "Dream · The curse");
            Assert.DoesNotContain(romance, t => t.Title == "First meeting");
        }

        [Fact]
        public void NyrissaStopsSuggestingBriarAfterAgreementAndFinale()
        {
            var (guide, flags) = Create(("862a95e0d08925b40a7e3da8020a8888", 0), (ValerieRomanceCounterValue, 100));
            var tabs = Tabs(guide.Romances());
            Assert.Contains("Final battle", Assert.Single(Tips(tabs, "Nyrissa")).Title);
            var item = flags.Items.Insert(flags.Items.Count);
            item.Key = Chapter7Finale;
            item.Value = 1;
            Assert.Equal("Finale recorded", Assert.Single(Tips(tabs, "Nyrissa")).Title);
        }

        [Theory]
        [InlineData(39, false, false)]
        [InlineData(40, true, false)]
        [InlineData(54, true, false)]
        [InlineData(55, true, true)]
        public void OctaviaCampChoicesFollowTheCurrentScore(int score, bool leaving, bool running)
        {
            var (guide, _) = Create((OctaviaRomanceCounterValue, score));
            var tips = Tips(Tabs(guide.Romances()), "Octavia");
            Assert.Equal(leaving, tips.Any(t => t.Title == "Camp · Leaving"));
            Assert.Equal(running, tips.Any(t => t.Title == "Camp · Running away"));
        }

        [Fact]
        public void JointCampScenesRequireBothScoresAndRefreshAfterEndingOneRomance()
        {
            var (guide, _) = Create((RegongarRomanceCounterValue, 99), (OctaviaRomanceCounterValue, 79));
            var tabs = Tabs(guide.Romances());
            Assert.Contains(Tips(tabs, "Regongar"), t => t.Title == "Camp · Their past");
            Assert.DoesNotContain(Tips(tabs, "Regongar"), t => t.Title == "Camp · Together");
            Edit(tabs, "Octavia", "End this romance").Invoke();
            Assert.Contains(Tips(tabs, "Regongar"), t => t.Title.Contains("Solo ending"));
            Assert.DoesNotContain(Tips(tabs, "Regongar"), t => t.Title.Contains("Shared ending"));
        }

        [Fact]
        public void TristianDistinguishesTheCoronationFromALaterSave()
        {
            var (before, _) = Create((TristianRomanceCounterValue, 65));
            Assert.Contains("another chance", Assert.Single(Tips(Tabs(before.Romances()), "Tristian")).Detail);
            var (after, _) = CreateWithHistory([], ["06d2bd987e75fe540a2ee2a6857830d2"], "Female", (TristianRomanceCounterValue, 65));
            Assert.Equal("Coronation completed", Assert.Single(Tips(Tabs(after.Romances()), "Tristian")).Title);
        }

        [Fact]
        public void KalikkeCampRequiresAnExplicitZeroAndTheTwinsCanShareTheProposal()
        {
            var (guide, flags) = Create((KalikkeRomanceCounterValue, 20), (KanerahRomanceCounterValue, 80));
            var tabs = Tabs(guide.Romances());
            Assert.Equal(GameDataCheckState.Pending, Check(tabs, "Kalikke", "Sweet Teeth outcome").State);
            var fate = flags.Items.Insert(flags.Items.Count);
            fate.Key = "cba133b301cbfd146860455e0068177c";
            fate.Value = 0;
            Assert.Equal(GameDataCheckState.Complete, Check(tabs, "Kalikke", "Sweet Teeth outcome").State);
            flags.Items.First().Value = 80;
            Assert.Contains("both sisters", Assert.Single(Tips(tabs, "Kalikke")).Detail);
            Assert.Contains("both sisters", Assert.Single(Tips(tabs, "Kanerah")).Detail);
        }

        [Fact]
        public void VarnDistinguishesDlcFromImportedEnding()
        {
            var (guide, flags) = CreateWithHistory([], ["da5e1a3a844089d469753f503a66d52c"], null, (VarnRomanceCounterValue, 40));
            var tabs = Tabs(guide.Romances());
            Assert.Contains(Tips(tabs, "Maegar Varn"), t => t.Title.Contains("Portal farewell"));
            var ending = flags.Items.Insert(flags.Items.Count);
            ending.Key = DLC2Ending;
            ending.Value = 3;
            Assert.Contains("mourning", Assert.Single(Tips(tabs, "Maegar Varn")).Detail);
        }

        [Fact]
        public void CompanionProgressUsesLatestQuestAndKeepsLaterChoicesAndCorrectionsCollapsed()
        {
            var (guide, _) = CreateWithHistory([], ["2a20117047d10534788e92639359a8c2"], null);
            var tabs = Tabs(guide.Companions());
            var page = Details(tabs, "Harrim");
            Assert.Contains("The Unmaking", Assert.Single(Tips(tabs, "Harrim")).Title);
            Assert.Contains("Lost Dwarven Fortress", Assert.Single(Tips(tabs, "Harrim")).Detail);
            Assert.Contains(page.Properties.OfType<IGameDataObject>(), o => o.IsCollapsable && o.Name == "Dialogue choices · Spoilers");
            Assert.Contains(page.Properties.OfType<IGameDataObject>(), o => o.IsCollapsable && o.Name == "Corrections");
            Edit(tabs, "Harrim", "Wandering preacher").Invoke();
            Assert.Contains("Wandering preacher", Assert.Single(Tips(tabs, "Harrim")).Detail);
        }

        [Fact]
        public void HouseClearanceSuppressesEarlierInvitationsEvenWithAZeroScore()
        {
            var (guide, _) = Create((ClearedRegongar, 0), (RegongarRomanceCounterValue, 0));
            var tip = Assert.Single(Tips(Tabs(guide.Romances()), "Regongar"));
            Assert.Equal("Review the ending", tip.Title);
        }

        [Fact]
        public void DuplicateCounterPreventsPartialRepair()
        {
            var (guide, flags) = Create((TristianRomanceUpperCutOff, 10), (TristianRomanceUpperCutOff, 50));
            var details = Details(Tabs(guide.Romances()), "Tristian");
            Assert.DoesNotContain(Contents(details).OfType<IGameDataRecommendation>(), x => x.Title == "Set the final romance score");
            Assert.Equal(2, flags.Items.Count);
        }

        [Fact]
        public void PersonalAndRomanceBranchesRefreshIndependently()
        {
            var (guide, _) = Create((TristianStoryEnd, 1), (ClearedTristian, 0), (TristianRomanceCounterValue, 100));
            var companions = Tabs(guide.Companions());
            var romances = Tabs(guide.Romances());
            Assert.Equal(GameDataCheckState.Pending, Check(companions, "Tristian", "Personal page").State);
            Assert.Equal(GameDataCheckState.Pending, Check(romances, "Tristian", "Wedding passage").State);
            Edit(companions, "Tristian", "Stays on Golarion").Invoke();
            Assert.Equal(GameDataCheckState.Complete, Check(romances, "Tristian", "Wedding passage").State);
            Assert.Equal(GameDataCheckState.Pending, Check(romances, "Tristian", "Wedding decision").State);
        }

        [Fact]
        public void CompanionAndRomanceEditsPersistOnACopy()
        {
            string path = Environment.GetEnvironmentVariable("ARCEMI_KINGMAKER_SAVE");
            if (string.IsNullOrEmpty(path)) {
                return;
            }
            var directory = Directory.CreateTempSubdirectory();
            try {
                string source = Path.Combine(directory.FullName, "copy.zks");
                string target = Path.Combine(directory.FullName, "edited.zks");
                File.Copy(path, source);
                string expected;
                string outcome;
                using (var document = new SaveGameDocument(source)) {
                    var sections = document.Game.State.Sections;
                    var companions = Tabs(sections.Single(s => s.Name == "Companions"));
                    var romances = Tabs(sections.Single(s => s.Name == "Romances"));
                    foreach (var entry in companions.Pages.Concat(romances.Pages)) {
                        Assert.NotEmpty(entry.Properties);
                    }
                    var choice = Contents(Details(companions, "Tristian")).OfType<IGameDataRecommendation>().First(t => t.Action != null);
                    outcome = choice.Title;
                    choice.Action.Invoke();
                    var score = Check(romances, "Valerie", "Score").Status;
                    expected = score == "100" ? "-1" : "100";
                    Edit(romances, "Valerie", score == "100" ? "End this romance" : "Set the final romance score").Invoke();
                    document.Save(target, Path.Combine(directory.FullName, "backup.zks"));
                }
                using var reopened = new SaveGameDocument(target);
                var saved = reopened.Game.State.Sections;
                Assert.Equal(expected, Check(Tabs(saved.Single(s => s.Name == "Romances")), "Valerie", "Score").Status);
                Assert.Equal(outcome, Check(Tabs(saved.Single(s => s.Name == "Companions")), "Tristian", "Personal choice").Detail);
            }
            finally {
                directory.Delete(true);
            }
        }
    }
}
