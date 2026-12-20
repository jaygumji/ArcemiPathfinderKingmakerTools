using Arcemi.Models;
using Arcemi.Models.Kingmaker;
using Newtonsoft.Json.Linq;
using System;
using System.IO;
using System.Linq;
using Xunit;

namespace Arcemi.Tests
{
    public sealed class KingmakerWorldStateTests
    {
        private const string Research = "3600f309e5279fb45b83f45b186b927b";
        private const string Accepted = "862a95e0d08925b40a7e3da8020a8888";
        private const string Answer = "c91d7c79a02be894195873a5bdf83b7d";
        private const string Armag = "aeb515a0d080af54e8bc5ab88f6a8645";

        private static IGameDataTabs Tabs(IGameDataObject section) => section.Properties.OfType<IGameDataTabs>().Single();

        private static GameDataTable Table(IGameDataTabs tabs, string name) =>
            tabs.Pages.Single(p => p.Name == name).Properties.OfType<GameDataTable>().Single();

        private static GameDataCheck Check(IGameDataTabs guide, string label) =>
            guide.Pages[0].Properties.OfType<IGameDataChecklist>().Single().Items.Single(x => x.Label == label);

        private static (IGameDataTabs Guide, IGameDataTabs Dialogue) Create(JObject data)
        {
            var provider = new KingmakerBlueprintProvider();
            provider.SetEntries([
                new() { Guid = Answer, Name = "Answer_0008", TypeFullName = KingmakerBlueprintProvider.Answer.FullName },
                new() { Guid = Armag, Name = "Cue_0036", TypeFullName = KingmakerBlueprintProvider.Cue.FullName }
            ]);
            var refs = new References();
            refs.VisitTree(null, data);
            var accessor = new ModelDataAccessor(data, refs);
            var history = new KingmakerDialogue(accessor, provider);
            var flags = new FlagsContainerModel(accessor);
            var guide = new KingmakerStoryGuide(flags.Items, history, provider, _ => false);
            return (Tabs(guide.Create()), Tabs(history.Create()));
        }

        [Theory]
        [InlineData(12, false)]
        [InlineData(13, true)]
        [InlineData(100, true)]
        [InlineData(101, false)]
        public void ChecksInclusiveResearchRangeAndPresenceOfZeroFlag(int value, bool expected)
        {
            var data = JObject.Parse($$"""
                {"$id":"1","SelectedAnswers":[],"ShownCues":[],"m_UnlockedFlags":[
                    {"Key":"{{Research}}","Value":{{value}}},{"Key":"{{Accepted}}","Value":0}]}
                """);
            var (guide, _) = Create(data);
            Assert.Equal(expected, Check(guide, "Curse research").State == GameDataCheckState.Complete);
            Assert.Equal(GameDataCheckState.Complete, Check(guide, "Agreement at the Edge").State);
        }

        [Fact]
        public void RepairsAreIndependentAndVisibleInBothTabs()
        {
            var data = JObject.Parse($$"""
                {"$id":"1","SelectedAnswers":[],"ShownCues":["unknown"],"m_UnlockedFlags":[],
                 "AnswerChecks":[{"Key":"{{Answer}}","Value":"Failed"}]}
                """);
            var (guide, dialogue) = Create(data);
            var original = data.DeepClone();
            var checks = Table(dialogue, "Answer checks");
            var answers = Table(dialogue, "Selected answers");
            var cues = Table(dialogue, "Shown cues");
            Assert.True(JToken.DeepEquals(original, data));
            checks.OptionsCell(checks.Rows.Single(), 1).Value = "Passed";
            Assert.Equal("Passed", data["AnswerChecks"][0]["Value"].Value<string>());
            Assert.Empty((JArray)data["SelectedAnswers"]);
            var answer = answers.Rows.Single();
            Assert.False(answers.IsRecorded(answer));
            answers.OptionsCell(answer, 1).Value = "Selected";
            Assert.True(answers.IsRecorded(answer));
            Assert.Equal(GameDataCheckState.Pending, Check(guide, "Tartuk or Armag").State);
            var cue = cues.Rows.Single(r => r[2] == Armag);
            var choice = cues.OptionsCell(cue, 1);
            choice.Value = "Seen";
            choice.Value = "Seen";
            Assert.Equal(GameDataCheckState.Complete, Check(guide, "Tartuk or Armag").State);
            choice.Value = "Not recorded";
            Assert.Equal("unknown", Assert.Single(data["ShownCues"]).Value<string>());
            var actions = guide.Pages.Single(p => p.Name == "Curse research").Properties.OfType<IGameDataRecommendation>().ToArray();
            actions.Single(a => a.Title == "Curse research").Action.Invoke();
            actions.Single(a => a.Title == "Tartuk").Action.Invoke();
            var alternative = actions.Single(a => a.Title == "Armag").Action;
            Assert.False(alternative.IsEnabled);
            alternative.Invoke();
            Assert.Equal("13", Check(guide, "Curse research").Status);
            Assert.Equal(GameDataCheckState.Complete, Check(guide, "Tartuk or Armag").State);
            Assert.Equal(2, Table(dialogue, "Shown cues").Rows.Count(r => r[1] == "Seen"));
            Assert.Single(data["m_UnlockedFlags"]);
            Assert.Equal(GameDataCheckState.Pending, Check(guide, "Agreement at the Edge").State);
        }

        [Theory]
        [InlineData(79, 99, false, false)]
        [InlineData(80, 100, true, true)]
        [InlineData(100, 101, true, false)]
        [InlineData(101, 0, false, false)]
        public void BriarRequiresAnInclusiveRomanceRangeButChecksExactRivalValues(int romance, int rival, bool ready, bool blocked)
        {
            var data = JObject.Parse($$"""
                {"$id":"1","SelectedAnswers":[],"ShownCues":[],"m_UnlockedFlags":[
                    {"Key":"816b7cc721f372041a3475144a6176d4","Value":{{romance}}},
                    {"Key":"7fc0dfd051b33194fa5da429d166da0f","Value":{{rival}}}]}
                """);
            var (guide, _) = Create(data);
            var briar = guide.Pages.Single(p => p.Name == "Returning Briar");
            var checks = briar.Properties.OfType<IGameDataChecklist>().First().Items;
            Assert.Equal(ready, checks.Single(x => x.Label == "Nyrissa romance").State == GameDataCheckState.Complete);
            Assert.Equal(blocked, checks.Single(x => x.Label == "Other romance counters").State == GameDataCheckState.Warning);
            if (!ready) {
                briar.Properties.OfType<IGameDataRecommendation>().Single().Action.Invoke();
                Assert.Equal(80, data["m_UnlockedFlags"][0]["Value"].Value<int>());
                Assert.Equal(rival, data["m_UnlockedFlags"][1]["Value"].Value<int>());
            }
        }

        [Fact]
        public void PreservesDuplicateAndUnrecognizedRecords()
        {
            var data = JObject.Parse("""
                {"$id":"1","SelectedAnswers":["same","same"],"ShownCues":[],"m_UnlockedFlags":[],
                 "AnswerChecks":[{"Key":"old","Value":"Unknown"}]}
                """);
            var (_, dialogue) = Create(data);
            var answers = Table(dialogue, "Selected answers");
            Assert.Null(answers.OptionsCell(answers.Rows.First(), 1));
            var checks = Table(dialogue, "Answer checks");
            Assert.Null(checks.OptionsCell(checks.Rows.Single(), 1));
            Assert.Equal(2, data["SelectedAnswers"].Count());
        }

        [Fact]
        public void RealSavePersistsIndependentHistoryChanges()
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
                string id;
                string result;
                using (var document = new SaveGameDocument(source)) {
                    var sections = document.Game.State.Sections;
                    var guide = Tabs(sections.Single(s => s.Name == "Story guides"));
                    Assert.NotEmpty(guide.Pages);
                    var dialogue = Tabs(sections.Single(s => s.Name == "Dialogue"));
                    var table = Table(dialogue, "Selected answers");
                    var row = table.Rows.First(table.IsRecorded);
                    id = row[2];
                    table.OptionsCell(row, 1).Value = "Not recorded";
                    var checks = Table(dialogue, "Answer checks");
                    var check = checks.Rows.First();
                    result = check[1] == "Passed" ? "Failed" : "Passed";
                    checks.OptionsCell(check, 1).Value = result;
                    document.Save(target, Path.Combine(directory.FullName, "backup.zks"));
                }
                using var reopened = new SaveGameDocument(target);
                var saved = Tabs(reopened.Game.State.Sections.Single(s => s.Name == "Dialogue"));
                var answers = Table(saved, "Selected answers");
                Assert.DoesNotContain(answers.Rows, r => answers.IsRecorded(r) && r[2] == id);
                Assert.Equal(result, Table(saved, "Answer checks").Rows.First()[1]);
            }
            finally {
                directory.Delete(true);
            }
        }
    }
}
