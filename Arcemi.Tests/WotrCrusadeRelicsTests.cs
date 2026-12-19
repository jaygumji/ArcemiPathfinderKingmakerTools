using Arcemi.Models;
using Arcemi.Models.PathfinderWotr;
using Newtonsoft.Json.Linq;
using System.Linq;
using Xunit;

namespace Arcemi.Tests
{
    [Collection("SharedGameResources")]
    public class WotrCrusadeRelicsTests
    {
        private const string Source = "8f99a446661fba24ca882c491e5b218f";
        private const string Project = "2b4b794b56a6b524bbd8ea438faa3e9b";
        private const string Reforge = "47ee9fa9b061449e97e6e4c8ca466841";
        private const string Enchant = "9349c2f244244c0dba549d53949f56da";

        private static GameDataBrowser Browser(JObject kingdom, string item = null)
        {
            kingdom["$id"] = "1";
            var data = new JObject {
                ["Kingdom"] = kingdom,
                ["SharedStash"] = new JObject {
                    ["$id"] = "2",
                    ["m_Items"] = item == null ? new JArray() : new JArray(new JObject {
                        ["$id"] = "3", ["m_Blueprint"] = item
                    })
                }
            };
            var refs = new References();
            refs.VisitTree(null, data);
            var player = new PlayerModel(new ModelDataAccessor(data, refs));
            var original = data.DeepClone();
            var browser = Assert.IsType<GameDataBrowser>(Assert.Single(WotrCrusadeRelics.Create(player).Properties));
            browser.Entries();
            Assert.True(JToken.DeepEquals(original, data));
            return browser;
        }

        private static GameDataBrowserEntry Altar(GameDataBrowser browser) =>
            browser.Entries().Single(e => e.Name == "Altar of the First Retriever");

        [Fact]
        public void CatalogueSearchIncludesItemsAndOpensMatchingForm()
        {
            var browser = Browser(new JObject(), Source);
            var entries = browser.Entries();
            Assert.Equal(19, entries.Count);
            var forms = entries.SelectMany(e => ((IGameDataTabs)e.Details("")).Pages).ToArray();
            Assert.Equal(104, forms.Sum(f => ((IGameDataChecklist)Assert.Single(f.Properties)).Items.Count));
            var found = browser.Filters.Single(f => f.InitiallyEnabled);
            var entry = Assert.Single(entries, e => found.Include(e));
            Assert.Equal("Branch of the Last Ash", Assert.Single(entries, e => e.Matches("Map of Sarkoris")).Name);
            Assert.Equal("Found", entry.Status);
            Assert.True(entry.Matches("web strider"));
            Assert.True(entry.Matches("shirt"));
            Assert.Equal("Shirt", ((IGameDataTabs)entry.Details("shirt")).Pages.First().Name);
        }

        [Theory]
        [InlineData(true, "Restoring")]
        [InlineData(false, "Found")]
        public void AvailableProjectOnlyCountsAsRestoringWhenStarted(bool started, string expected)
        {
            var browser = Browser(new JObject {
                ["ActiveEvents"] = new JArray(new JObject { ["$id"] = "4", ["EventBlueprint"] = Project }),
                ["ActiveTasks"] = new JArray(new JObject {
                    ["$id"] = "5", ["IsStarted"] = started, ["Event"] = new JObject { ["$ref"] = "4" }
                })
            });
            Assert.Equal(expected, Altar(browser).Status);
        }

        [Fact]
        public void CompletedEventUsesInterleavedSolutionIndexEvenAfterSellingItem()
        {
            var browser = Browser(new JObject {
                ["EventHistory"] = new JArray(new JObject {
                    ["$id"] = "4", ["Event"] = Enchant, ["SelectedSolutionIndex"] = 2
                })
            });
            var entry = Altar(browser);
            Assert.Equal("Completed", entry.Status);
            Assert.False(browser.Filters.Single(f => f.Label == "Hide completed").Include(entry));
            var page = ((IGameDataTabs)entry.Details("")).Pages.First();
            Assert.Equal("Padded Armor (selected)", page.Name);
            var rows = ((IGameDataChecklist)Assert.Single(page.Properties)).Items;
            Assert.Equal("Web Strider", rows.Single(row => row.State == GameDataCheckState.Complete).Label);
        }

        [Fact]
        public void ReforgedItemOpensSelectedFormAndKeepsAlternatives()
        {
            var entry = Altar(Browser(new JObject {
                ["EventHistory"] = new JArray(new JObject {
                    ["$id"] = "4", ["Event"] = Reforge, ["SelectedSolutionIndex"] = 1
                })
            }));
            Assert.Equal("Ready to enchant", entry.Status);
            Assert.Equal(new[] { "Shirt (selected)", "Padded Armor" },
                ((IGameDataTabs)entry.Details("")).Pages.Select(p => p.Name));
        }
    }
}
