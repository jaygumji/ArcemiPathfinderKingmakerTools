using Arcemi.Models;
using Arcemi.Models.Warhammer40KRogueTrader;
using Newtonsoft.Json.Linq;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Arcemi.Tests.W40KRT
{
    [Collection("SharedGameResources")]
    public class W40KRTStoryGuideTests
    {
        private const string Cassia = "471142502edc45b5b5b7855f5b85cf5b";
        private const string Yrliet = "2b870ce787b44c34a690546c8a4da1ba";
        private const string Kibellah = "9646b257597a418fa9baf37637db0278";
        private const string TrueEnding = "1f06d7a99f3b40dc8fed0477e7e6487c";
        private const string JaeBreakup = "3b4592871ab54753bc7a2558ab406ecf";

        private static W40KRTGameStateModel State(params string[] active)
        {
            var data = new JObject {
                ["m_QuestBook"] = new JObject {
                    ["$id"] = "1",
                    ["Facts"] = new JObject { ["$id"] = "2", ["m_Facts"] = new JArray() }
                },
                ["EtudesSystem"] = new JObject {
                    ["$id"] = "3",
                    ["m_EtudesData"] = new JArray(active.Select(id => new JObject { ["Key"] = id, ["Value"] = "Started" })),
                    ["Facts"] = new JObject {
                        ["$id"] = "4",
                        ["m_Facts"] = new JArray(active.Select((id, i) => new JObject {
                            ["$id"] = (10 + i).ToString(), ["$type"] = "Kingmaker.AreaLogic.Etudes.Etude, Code",
                            ["Blueprint"] = id, ["IsActive"] = true
                        }))
                    }
                },
                ["m_UnlockableFlags"] = new JObject {
                    ["$id"] = "5",
                    ["m_UnlockedFlags"] = new JArray(new JObject { ["Key"] = "2c1b64135ed645ec84d3b50d0f9ac30c", ["Value"] = 0 })
                },
                ["m_Dialog"] = new JObject { ["SelectedAnswers"] = new JArray("8fa0a37925ef45b7a94cffcfbdb44b53") }
            };
            var refs = new References();
            refs.VisitTree(null, data);
            return new W40KRTGameStateModel(new PlayerModel(new ModelDataAccessor(data, refs)), []);
        }

        private static IReadOnlyList<IGameDataObject> Pages(W40KRTGameStateModel state, string section = "Romances")
        {
            return state.Sections.Single(s => s.Name == section).Properties.OfType<IGameDataTabs>().Single().Pages;
        }

        private static GameDataCheck Row(IGameDataObject page, string label)
        {
            return page.Properties.OfType<IGameDataChecklist>().SelectMany(c => c.Items).Single(c => c.Label == label);
        }

        [Fact]
        public void RecognizesRouteFactsAndDistinguishesJealousyFromEndings()
        {
            var state = State(Yrliet, TrueEnding, JaeBreakup, Kibellah);
            var pages = Pages(state);
            Assert.Equal(9, pages.Count);
            Assert.Equal("True ending", Row(pages[0], "Yrliet").Status);
            Assert.Equal("Jealousy breakup", Row(pages[0], "Jae").Detail);
            Assert.Equal("Active", Row(pages[0], "Kibellah").Status);
            Assert.Equal("2 active romances", pages[0].Properties.OfType<IGameDataRecommendation>().Single().Title);
            var details = pages.Single(p => p.Name == "Yrliet").Properties.OfType<IGameDataObject>();
            Assert.Contains(details.SelectMany(d => d.Properties.OfType<IGameDataChecklist>()).SelectMany(c => c.Items),
                c => c.Detail == "Selected in this save" && c.Status == "Start");
        }

        [Fact]
        public void ReopeningGuideReflectsInactiveFactsAndDistinguishesZeroFromMissing()
        {
            var state = State(Cassia, "5a63dbccbc704e7cb1f28e481f49b88e"); // Heinrix timeline, not romance
            var pages = Pages(state);
            var cassia = pages.Single(p => p.Name == "Cassia");
            Assert.Equal("0", Row(cassia, "Melting").Status);
            Assert.Equal("Not recorded", Row(cassia, "Defences").Status);
            Assert.Equal("Active", Row(pages[0], "Cassia").Status);
            Assert.Equal("No start recorded", Row(pages[0], "Heinrix").Status);
            state.Etudes.Facts.Single(f => f.Blueprint == Cassia).IsActive = false;
            Assert.Equal("Inactive", Row(Pages(state)[0], "Cassia").Status);
        }

        [Fact]
        public void ArgentaRepairBreaksTieAndRejectsStalePreview()
        {
            var state = State("3c7d79b868a04c9d8e507c3287f242cf", "91917c8933f048019097b226b2b333bf", "c490cfbd52ff43d0a594aefef723ade8");
            var flags = state.Player.UnlockableFlags.Items;
            var fire = flags.Add();
            fire.Key = "2e55e436b415488babaf019256e29691";
            fire.Value = 0;
            var page = Pages(state, "Decisions").Single();
            Assert.Contains("Tied", page.Properties.OfType<IGameDataMessage>().First().Text);
            var edits = page.Properties.OfType<IGameDataRecommendation>().ToArray();
            Assert.Equal(3, edits.Length);
            edits.Single(e => e.Title.Contains("Fury")).Action.Invoke();
            edits.Single(e => e.Title.Contains("Fire")).Action.Invoke();
            Assert.Equal(0, fire.Value);
            Assert.Equal(1, flags.Single(f => f.Key == "003d8b5812144dbf9b54689549caa09b").Value);
            Assert.Equal("Fury leads (1)", Row(Pages(state, "Companions")[0], "Argenta").Detail);
        }

        [Fact]
        public void RecordedArgentaAlignmentClosesCounterRepair()
        {
            var state = State("002d5982afc745d2abd6c3d55b1a41ac");
            state.Player.UnlockableFlags.Items.Add().Key = "2e55e436b415488babaf019256e29691";
            var page = Pages(state, "Decisions").Single();
            Assert.Empty(page.Properties.OfType<IGameDataRecommendation>());
            Assert.Contains("Fire", page.Properties.OfType<IGameDataMessage>().First().Text);
        }

        [Fact]
        public void CompanionChoicesFollowTheChapterAndKeepPastScenesCollapsed()
        {
            var state = State();
            state.Player.Chapter = 1;
            var fire = state.Player.UnlockableFlags.Items.Add();
            fire.Key = "2e55e436b415488babaf019256e29691";
            var tabs = state.Sections.Single(s => s.Name == "Companions").Properties.OfType<IGameDataTabs>().Single();
            var page = tabs.Pages.Single(p => p.Name == "Argenta");
            Assert.Contains(page.Properties.OfType<IGameDataChecklist>(), c => c.Title == "Orphans");
            Assert.Contains(page.Properties.OfType<IGameDataObject>(), c => c.IsCollapsable && c.Name == "Later chapters · Spoilers");
            state.Player.Chapter = 3;
            page = tabs.Pages.Single(p => p.Name == "Argenta");
            Assert.DoesNotContain(page.Properties.OfType<IGameDataChecklist>(), c => c.Title == "Orphans");
            Assert.Contains(page.Properties.OfType<IGameDataChecklist>(), c => c.Title.Contains("Confession") && c.Items.Count == 2);
        }

        [Fact]
        public void StartedQuestWarnsOnBothPagesUntilCompleted()
        {
            var state = State(Cassia);
            state.Player.Chapter = 2;
            state.Player.QuestBook.Facts.Items.Add((_, obj) => {
                obj["$type"] = QuestFactItemModel.TypeRefCode;
                obj["Blueprint"] = "9a429ba139d14ae8a3cac6c30d4e0370";
                obj["m_State"] = "Started";
                obj["PersistentObjectives"] = new JArray();
            });
            IEnumerable<IGameDataRecommendation> Tips(string section) => Pages(state, section)
                .Single(p => p.Name == "Cassia").Properties.OfType<IGameDataRecommendation>();
            Assert.Contains(Tips("Companions"), r => r.Title == "Before Chapter 3");
            Assert.Contains(Tips("Romances"), r => r.Detail.Contains("ends an active romance"));
            state.Player.QuestBook.Facts.Items.OfType<QuestFactItemModel>().Single().State = "Completed";
            Assert.DoesNotContain(Tips("Companions"), r => r.Title == "Before Chapter 3");
            Assert.DoesNotContain(Tips("Romances"), r => r.Title == "Before Chapter 3");
        }

        [Theory]
        [InlineData(2, false)]
        [InlineData(3, true)]
        [InlineData(99, true)]
        [InlineData(100, false)]
        public void JaeChecksSincerityWithoutPredictingAnEnding(int score, bool meets)
        {
            var state = State("112436eb0cce413dba57462aa2c2ad22");
            state.Player.Chapter = 4;
            var flag = state.Player.UnlockableFlags.Items.Add();
            flag.Key = "a81bab7f4cb047a6a289ace6a4b4ca6d";
            flag.Value = score;
            var pages = Pages(state);
            Assert.Equal("Active", Row(pages[0], "Jae").Status);
            var tip = pages.Single(p => p.Name == "Jae").Properties.OfType<IGameDataRecommendation>().Single();
            Assert.Equal(meets, tip.Detail.Contains("meets"));
        }

        [Fact]
        public void CassiaSpecialRouteRequiresPlayingFactsAndStopsAfterAnEnding()
        {
            var state = State(Cassia, "3320f9579a164761bb7ee6fb2a2b9d76");
            state.Player.Chapter = 4;
            var page = Pages(state).Single(p => p.Name == "Cassia");
            Assert.Equal(GameDataCheckState.Complete, Row(page, "Courtly love route").State);
            Assert.Equal(GameDataCheckState.Pending, Row(page, "Freedom").State);
            state = State(Cassia, "6b5e84d0215a4adc8749c4168d98702a");
            state.Player.Chapter = 4;
            Assert.Equal("Special route", Row(Pages(state)[0], "Cassia").Status);
            Assert.Empty(Pages(state).Single(p => p.Name == "Cassia").Properties.OfType<IGameDataRecommendation>());
        }

        [Fact]
        public void YrlietNeedsCompletedBeautyEncounterBeforeChapterThree()
        {
            const string beauty = "7b69666ddfa647e4b759d6c0d968d1ee";
            var state = State(Yrliet, beauty);
            state.Player.Chapter = 2;
            IEnumerable<IGameDataRecommendation> Tips() => Pages(state).Single(p => p.Name == "Yrliet")
                .Properties.OfType<IGameDataRecommendation>();
            Assert.Contains(Tips(), r => r.Title == "Before Chapter 3");
            state.Etudes.EntriesById[beauty].Single().Value = "Completed";
            Assert.DoesNotContain(Tips(), r => r.Title == "Before Chapter 3");
        }

        [Fact]
        public void PersonalQuestShowsHistoryWithoutAssumingRecruitment()
        {
            var state = State();
            Assert.Single(Pages(state, "Companions"));
            state.Player.QuestBook.Facts.Items.Add((_, obj) => {
                obj["$type"] = QuestFactItemModel.TypeRefCode;
                obj["Blueprint"] = "a0241ab76757434d8d484e971ee0dd64";
                obj["m_State"] = "Failed";
            });
            var pages = Pages(state, "Companions");
            Assert.Equal("Story recorded", Row(pages[0], "Abelard").Status);
            Assert.Equal(GameDataCheckState.Warning, Row(pages[0], "Abelard").State);
            Assert.Equal("Failed", Row(pages[1], "Dark Echelons").Status);
        }
    }
}
