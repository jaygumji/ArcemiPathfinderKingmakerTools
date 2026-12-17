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
