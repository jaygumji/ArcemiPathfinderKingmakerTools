using Arcemi.Models;
using Arcemi.Models.Kingmaker;
using Newtonsoft.Json.Linq;
using System;
using System.IO;
using System.Linq;
using Xunit;

namespace Arcemi.Tests
{
    public sealed class KingmakerKingdomTests
    {
        private static PlayerModel Player(JObject data)
        {
            var refs = new References();
            refs.VisitTree(null, data);
            return new PlayerModel(new ModelDataAccessor(data, refs));
        }

        private static IGameDataObject Page(IGameDataObject section, string name) =>
            section.Properties.OfType<IGameDataTabs>().Single().Pages.Single(p => p.Name == name);

        private static GameDataTable Table(IGameDataObject page) => page.Properties.OfType<GameDataTable>().Single();

        [Fact]
        public void ProjectHistoryIsIndependentOfTheResearchFlagAndActiveTask()
        {
            var data = JObject.Parse("""
                {"$id":"1","m_UnlockableFlags":{"$id":"2","m_UnlockedFlags":[{"Key":"3600f309e5279fb45b83f45b186b927b","Value":0}]},
                 "Kingdom":{"$id":"3","EventHistory":[{"$id":"4","Event":"a9b2fcf803a9dce418e470d589d09978"}],
                 "ActiveEvents":[{"$id":"5","EventBlueprint":"fd97e4ab25ca97840b7cf2887b4b8c29"},
                                 {"$id":"6","EventBlueprint":"ab1e7a16409c2cb44852ed980dd4569c"}],
                 "ActiveTasks":[{"$id":"7","IsStarted":true,"Event":{"$ref":"5"}}]}}
                """);
            var player = Player(data);
            var section = new KingmakerProjects(player, new KingmakerBlueprintProvider()).Create();
            var page = Page(section, "Curse research");
            var checks = page.Properties.OfType<IGameDataChecklist>().ToArray();
            Assert.Equal("1 of 16", checks[0].Items[0].Status);
            Assert.Equal("Completed", checks[1].Items.Single(c => c.Label == "Vordakai").Status);
            Assert.Equal("In progress", checks[1].Items.Single(c => c.Label == "Tristian").Status);
            Assert.Equal("Offered", checks[1].Items.Single(c => c.Label == "Bald Hilltop").Status);
            var before = data["Kingdom"].DeepClone();
            page.Properties.OfType<IGameDataInteger>().Single().Value = 13;
            Assert.True(JToken.DeepEquals(before, data["Kingdom"]));
            Assert.Equal(GameDataCheckState.Complete, Page(section, "Curse research").Properties
                .OfType<IGameDataChecklist>().First().Items[1].State);
        }

        [Fact]
        public void DevelopmentChangesDatesAndPercentagesWithoutActivatingBuildings()
        {
            var data = JObject.Parse("""
                {"$id":"1","Kingdom":{"$id":"2","CurrentDay":41,"RankupTimeModifier":-0.25,
                "Regions":[{"$id":"3","Blueprint":"region","IsClaimed":true,"Settlement":{"$id":"4","Name":"Home",
                "m_Buildings":{"$id":"5","m_Facts":[
                {"$id":"6","Blueprint":"mill","IsFinished":false,"FinishedOn":50},
                {"$id":"7","Blueprint":"tower","IsFinished":true,"FinishedOn":35}]}}}]}}
                """);
            var section = new KingmakerDevelopment(Player(data), new KingmakerBlueprintProvider(), null).Development();
            var construction = Table(Page(section, "Construction"));
            var row = Assert.Single(construction.Rows);
            construction.IntegerCell(row, 2).Value = 40;
            var modifier = Page(section, "Modifiers").Properties.OfType<IGameDataDouble>().Single();
            Assert.Equal(-25, modifier.Value);
            modifier.Value = -50;
            var buildings = data["Kingdom"]["Regions"][0]["Settlement"]["m_Buildings"]["m_Facts"];
            Assert.False(buildings[0]["IsFinished"].Value<bool>());
            Assert.Equal(40, buildings[0]["FinishedOn"].Value<int>());
            Assert.Equal(35, buildings[1]["FinishedOn"].Value<int>());
            Assert.Equal(-0.5, data["Kingdom"]["RankupTimeModifier"].Value<double>());
        }

        [Fact]
        public void ArtisanTierAndMasterpieceEditsPreserveCurrentGift()
        {
            var data = JObject.Parse("""
                {"$id":"1","Kingdom":{"$id":"2","CurrentDay":10,"Regions":[{"$id":"3","Blueprint":"region","Artisans":[
                {"$id":"4","Blueprint":"eeedccb590cf3884a85e62e997d20d09","TiersUnlocked":[true,false,false,false,false,false],
                "MasterpieceProduced":false,"MasterpieceUnlocked":false,"ProductionEndsOn":42,"CurrentProduction":["potion"]}]}]}}
                """);
            var section = new KingmakerDevelopment(Player(data), new KingmakerBlueprintProvider(), null).Artisans();
            var page = Page(section, "Bokken");
            foreach (var tip in page.Properties.OfType<IGameDataRecommendation>()) {
                tip.Action.Invoke();
            }
            var artisan = data["Kingdom"]["Regions"][0]["Artisans"][0];
            Assert.All(artisan["TiersUnlocked"], tier => Assert.True(tier.Value<bool>()));
            Assert.True(artisan["MasterpieceUnlocked"].Value<bool>());
            Assert.False(artisan["MasterpieceProduced"].Value<bool>());
            Assert.Equal("potion", Assert.Single(artisan["CurrentProduction"]).Value<string>());
            Assert.Equal(42, artisan["ProductionEndsOn"].Value<int>());
        }

        [Theory]
        [InlineData("ARCEMI_KINGMAKER_SAVE")]
        [InlineData("ARCEMI_KINGMAKER_KINGDOM_SAVE")]
        public void KingdomEditsPersistAcrossLeaderFormats(string variable)
        {
            string path = Environment.GetEnvironmentVariable(variable);
            if (string.IsNullOrEmpty(path)) {
                return;
            }
            var directory = Directory.CreateTempSubdirectory();
            try {
                string source = Path.Combine(directory.FullName, "copy.zks");
                string target = Path.Combine(directory.FullName, "edited.zks");
                File.Copy(path, source);
                string id;
                string artisan;
                int bonus;
                int due;
                using (var document = new SaveGameDocument(source)) {
                    var game = document.Game;
                    foreach (string section in new[] { "Romances", "Companions", "Story guides" }) {
                        var guide = game.State.Sections.Single(s => s.Name == section);
                        var tabs = Assert.IsAssignableFrom<IGameDataTabs>(Assert.Single(guide.Properties));
                        Assert.NotEmpty(tabs.Pages.First().Properties.OfType<IGameDataChecklist>());
                        if (section == "Story guides") {
                            Assert.NotEmpty(Page(guide, "Quest checks").Properties);
                        }
                        else {
                            Assert.Equal("Overview", tabs.Pages.First().Name);
                        }
                    }
                    var kingdom = game.Management;
                    var advisor = kingdom.Members.First(a => !string.IsNullOrEmpty(a.Blueprint));
                    id = advisor.Blueprint;
                    var table = Table(advisor.Overview);
                    var cell = table.IntegerCell(table.Rows.Single(r => r[3] == id), 2);
                    bonus = ++cell.Value;
                    Assert.All(kingdom.Tasks, t => Assert.False(string.IsNullOrEmpty(t.Name)));
                    var pages = kingdom.AdditionalPages;
                    Assert.NotEmpty(Table(Page(pages.Single(s => s.Name == "Development"), "Regions")).Rows);
                    Assert.NotEmpty(Page(pages.Single(s => s.Name == "Projects"), "Curse research").Properties);
                    var artisans = pages.Single(s => s.Name == "Artisans").Properties.OfType<IGameDataTabs>().Single();
                    var active = artisans.Pages.First(p => p.Properties.OfType<IGameDataInteger>().Any(f => f.Label == "Gift due day"));
                    artisan = active.Name;
                    var date = active.Properties.OfType<IGameDataInteger>().Single(f => f.Label == "Gift due day");
                    due = ++date.Value;
                    document.Save(target, Path.Combine(directory.FullName, "backup.zks"));
                }
                using var reopened = new SaveGameDocument(target);
                var saved = reopened.Game.Management;
                var advisors = Table(saved.Members.First(a => a.Blueprint == id).Overview);
                Assert.Equal(bonus, advisors.IntegerCell(advisors.Rows.Single(r => r[3] == id), 2).Value);
                var crafts = Page(saved.AdditionalPages.Single(s => s.Name == "Artisans"), artisan);
                Assert.Equal(due, crafts.Properties.OfType<IGameDataInteger>().Single(f => f.Label == "Gift due day").Value);
            }
            finally {
                directory.Delete(true);
            }
        }
    }
}
