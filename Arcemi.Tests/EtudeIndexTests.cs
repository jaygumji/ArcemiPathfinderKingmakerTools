using Arcemi.Models;
using Arcemi.Models.PathfinderWotr;
using Arcemi.Models.Warhammer40KDarkHeresy;
using Newtonsoft.Json.Linq;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Arcemi.Tests
{
    public class EtudeIndexTests
    {
        private static JsonGameStateEtudes Create(params string[] ids)
        {
            var data = new JObject {
                ["m_EtudesData"] = new JArray(ids.Select(id => new JObject { ["Key"] = id, ["Value"] = "Started" })),
                ["Facts"] = new JObject { ["m_Facts"] = new JArray() }
            };
            var model = new EtudesSystemModel(new ModelDataAccessor(data, new References()));
            return new JsonGameStateEtudes(model);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void CompletionFollowsLiveChildrenAndUndoesAsOneEdit(bool rogueTrader)
        {
            var index = Create("parent", "selected", "sibling", "later");
            var data = index.AddFact("parent").GetAccessor().UnderlyingObject;
            var selected = index.AddFact("selected").GetAccessor().UnderlyingObject;
            var sibling = index.AddFact("sibling").GetAccessor().UnderlyingObject;
            var graph = new EtudeRelationships();
            graph.Add("parent", null, false, false, [], ["later"], [], [], []);
            graph.Add("selected", "parent", false, true, [], [], [], [], []);
            graph.Add("sibling", "parent", false, false, [], [], [], [], []);
            foreach (var child in new[] { selected, sibling }) {
                if (rogueTrader) {
                    child["m_Sources"] = new JArray(new JObject {
                        ["m_FactRef"] = new JObject { ["EntityId"] = "etudes_system", ["FactId"] = (string)data["UniqueId"] }
                    });
                }
                else {
                    child["SourceFact"] = new JObject { ["$ref"] = (string)data["$id"] };
                }
            }
            if (rogueTrader) {
                foreach (var fact in index.Facts.ToArray()) {
                    fact.GetAccessor().UnderlyingObject["$type"] = "Kingmaker.AreaLogic.Etudes.Etude, Code";
                }
            }
            var tree = data.Root.DeepClone();
            var model = new EtudesSystemModel(new ModelDataAccessor((JObject)data.Root, new References()));
            index = rogueTrader ? new JsonGameStateEtudes(model, "Kingmaker.AreaLogic.Etudes.Etude, Code", null)
                : new JsonGameStateEtudes(model);
            var preview = index.PreviewCompletion("selected", graph);
            Assert.Null(preview.Blocker);
            Assert.Equal(3, preview.Changes.Count);
            Assert.Empty(index.ModifiedIds);
            Assert.True(index.ApplyCompletion(preview, graph));
            Assert.Equal("Completed", index.State("selected"));
            Assert.Equal("Completed", index.State("parent"));
            Assert.Equal("Started", index.State("sibling"));
            Assert.False(index.IsModified("later"));
            Assert.Empty(index.Warnings("sibling", graph));
            Assert.All(index.Facts, f => Assert.True(f.CompletionInProgress && !f.IsCompleted));
            Assert.False(index.ApplyCompletion(preview, graph));
            Assert.Equal("selected", index.Undo());
            Assert.Null(index.Undo());
            Assert.True(JToken.DeepEquals(tree, data.Root));
            index.SetState("sibling", "Completed");
            Assert.False(index.ApplyCompletion(preview, graph));
            Assert.Equal("sibling", Assert.Single(index.ModifiedIds));
            index.Undo();
            if (rogueTrader) {
                sibling["m_Sources"][0]["m_FactRef"]["FactId"] = "missing";
            }
            else {
                sibling["SourceFact"]["$ref"] = "missing";
            }
            Assert.NotNull(index.PreviewCompletion("selected", graph).Blocker);
            Assert.Empty(index.ModifiedIds);
        }

        [Fact]
        public void CompletionRejectsMissingFactsAndParentCycles()
        {
            var index = Create("a", "b");
            var graph = new EtudeRelationships();
            graph.Add("a", "b", false, true, [], [], [], [], []);
            graph.Add("b", "a", false, true, [], [], [], [], []);
            Assert.Contains("cyclic", index.PreviewCompletion("a", graph).Blocker);
            graph = new EtudeRelationships();
            graph.Add("a", null, false, false, [], [], [], [], []);
            Assert.NotNull(index.PreviewCompletion("a", graph).Blocker);
            Assert.Empty(index.ModifiedIds);
        }

        [Fact]
        public void ManagedStartActivatesWaitingChildrenAndResetPreservesOutcomes()
        {
            var index = Create("waiting", "past");
            index.SetState("waiting", "PreStarted");
            index.SetState("past", "Completed");
            var graph = new EtudeRelationships();
            graph.Add("root", null, false, false, ["linked"], [], ["sync"], [], []);
            graph.Add("selected", "root", true, false, [], [], [], [], []);
            foreach (var id in new[] { "linked", "waiting", "past", "sync" }) {
                graph.Add(id, "root", false, false, [], [], [], [], []);
            }
            var preview = index.PreviewTransition("selected", false, graph);
            Assert.Null(preview.Blocker);
            Assert.Equal(4, preview.Changes.Count);
            Assert.Empty(index.Facts);
            Assert.True(index.ApplyTransition(preview, graph));
            Assert.Null(index.State("sync"));
            Assert.Equal("Completed", index.State("past"));
            Assert.Equal(4, index.Facts.Count());
            var root = index.LiveFacts().Single(f => f.Id == "root");
            Assert.All(index.LiveFacts().Where(f => f.Id != "root"), f => Assert.Equal(root.Key, f.ParentKey));
            var reset = index.PreviewTransition("root", true, graph);
            Assert.Null(reset.Blocker);
            Assert.True(index.ApplyTransition(reset, graph));
            Assert.Null(index.State("root"));
            Assert.Equal("PreCompleted", index.State("past"));
            Assert.Equal("PreStarted", index.State("selected"));
            Assert.Empty(index.Facts);
            Assert.Equal("root", index.Undo());
            Assert.Equal("Completed", index.State("past"));
            Assert.Equal(4, index.Facts.Count());
            Assert.Equal("selected", index.Undo());
            Assert.Empty(index.Facts);
            Assert.Null(index.State("selected"));
            Assert.Equal("PreStarted", index.State("waiting"));
        }

        [Fact]
        public void StartDefersWithoutParentAndRejectsChangedDependencies()
        {
            var index = Create();
            var graph = new EtudeRelationships();
            graph.Add("a", null, false, false, [], [], [], [], [], ["main"]);
            graph.Add("b", "a", false, false, [], [], [], [], []);
            Assert.NotNull(index.PreviewTransition("b", false, graph).Blocker);
            index.Campaign = "main";
            var preview = index.PreviewTransition("b", false, graph);
            Assert.Equal("PreStarted", Assert.Single(preview.Changes).After);
            Assert.True(index.ApplyTransition(preview, graph));
            Assert.Empty(index.Facts);
            index.Undo();
            index.AddEntry("a");
            index.AddFact("a");
            Assert.False(index.ApplyTransition(preview, graph));
            Assert.Null(index.State("b"));
            index.SetFact("a", "CompletionInProgress", true);
            Assert.NotNull(index.PreviewTransition("b", false, graph).Blocker);
            Assert.NotNull(index.PreviewTransition("a", true, graph).Blocker);
        }

        [Fact]
        public void ReviewOnlyFlagsConcurrentActiveGroupMembers()
        {
            var index = Create("a", "b");
            var graph = new EtudeRelationships();
            foreach (string id in index.Ids.ToArray()) {
                graph.Add(id, null, false, false, [], [], [], ["group"], []);
                index.AddFact(id);
            }
            index.SetFact("a", "IsActive", true);
            Assert.Empty(index.Review(graph));
            index.SetFact("b", "IsActive", true);
            Assert.Equal(2, index.Review(graph).Count());
            index.Undo();
            Assert.Empty(index.Review(graph));
        }

        private static BlueprintMetadataEntry Entry(string id, string name) =>
            new() { Guid = id, Name = name, TypeFullName = WotrBlueprintProvider.Etude.FullName };

        [Fact]
        public void UndoRestoresStateFactAndMembershipInReverseOrder()
        {
            var index = Create("original");
            index.Prepare(new WotrBlueprintProvider());
            index.AddEntry("new");
            var fact = index.AddFact("new");
            index.SetFact("new", nameof(fact.IsActive), true);
            index.SetState("original", "Completed");
            Assert.Equal(2, index.ModifiedIds.Count());
            Assert.Equal("original", index.Undo());
            Assert.Equal("Started", index.State("original"));
            Assert.Equal("new", Assert.Single(index.ModifiedIds));
            Assert.True(fact.IsActive);
            index.Undo();
            Assert.False(fact.IsActive);
            index.Undo();
            Assert.Empty(index.Facts);
            index.Undo();
            Assert.Empty(index.ModifiedIds);
            Assert.Equal("original", Assert.Single(index.Search()));
            Assert.Null(index.Undo());
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void UndoRemovalPreservesReferencesAndOrdering(bool nested)
        {
            var data = JObject.Parse("""
                {
                    "m_EtudesData": [{"Key":"first","Value":"Started"},{"Key":"second","Value":"Started"}],
                    "Facts": {"m_Facts":[
                        {"$id":"1","$type":"Kingmaker.AreaLogic.Etudes.Etude, Assembly-CSharp","Blueprint":"first",
                         "Context":{"$id":"2","Extra":"preserve"}},
                        {"$id":"3","$type":"Kingmaker.AreaLogic.Etudes.Etude, Assembly-CSharp","Blueprint":"second",
                         "SourceFact":{"$ref":"1"}}
                    ]}
                }
                """);
            if (nested) {
                data["Facts"]["m_Facts"][1]["SourceFact"]["$ref"] = "2";
            }
            var expected = data.DeepClone();
            var references = new References();
            references.VisitTree(null, data);
            var index = new JsonGameStateEtudes(new EtudesSystemModel(new ModelDataAccessor(data, references)));
            var first = index.Facts.First();
            for (int i = 0; i < 2; i++) {
                index.Remove(index.Entries.First(), first);
                Assert.Equal("first", Assert.Single(index.ModifiedIds));
                Assert.Equal(nested ? "2" : "1", (string)data["Facts"]["m_Facts"][0]["SourceFact"]["$id"]);
                Assert.Equal("first", index.Undo());
                Assert.Same(first, index.Facts.First());
                Assert.True(JToken.DeepEquals(expected, data));
                Assert.Empty(index.ModifiedIds);
            }
        }

        [Fact]
        public void ReviewDistinguishesInactiveFromMissingAndChecksParents()
        {
            var index = Create("parent", "child");
            index.AddFact("child");
            index.SetState("parent", "PreCompleted");
            var graph = new EtudeRelationships();
            graph.Add("child", "parent", false, false, [], [], [], [], []);
            Assert.Empty(index.Review(null));
            Assert.Equal("child", Assert.Single(index.Review(graph)));
            index.SetState("parent", "Started");
            Assert.Equal("parent", Assert.Single(index.Review(graph)));
            index.AddFact("parent");
            Assert.Empty(index.Review(graph));
            index.SetFact("child", nameof(EtudeFactItemModel.IsActive), true);
            index.SetState("child", "Completed");
            Assert.Equal("child", Assert.Single(index.Review(graph)));
            index.Undo();
            Assert.Empty(index.Review(graph));
        }

        [Fact]
        public void GuideRepairIsTrackedWithoutPartialUndo()
        {
            var index = Create("first");
            index.SetState("first", "Completed");
            index.AddEntry("repair", fromGuide: true);
            Assert.Null(index.UndoLabel);
            Assert.True(index.GuideEdited);
            index.SetState("repair", "Completed");
            index.Undo();
            Assert.Equal("Started", index.State("repair"));
            Assert.Equal(2, index.ModifiedIds.Count());
        }

        [Fact]
        public void SearchUsesCachedNamesAndLiveAccessorValues()
        {
            var provider = new WotrBlueprintProvider();
            provider.SetEntries([Entry("ab123", "Story_Romance"), Entry("def", "A_Event")]);
            var index = Create("ab123", "def", "unresolved");
            index.Prepare(provider);
            var saved = index.Search();
            index.Prepare(provider);
            Assert.Same(saved, index.Search());
            Assert.Equal("def", saved.First());
            Assert.Equal("ab123", Assert.Single(index.Search(" STORY_ROMANCE ")));
            Assert.Equal("ab123", Assert.Single(index.Search("B12")));
            Assert.Equal("unresolved", Assert.Single(index.Search("unresolved")));
            index.SetState("ab123", "Completed");
            Assert.Equal("Completed", index.Entries.First().Value);
            Assert.Equal("ab123", Assert.Single(index.Search("completed")));
            index.Entries.First().Value = "PreStarted";
            Assert.Empty(index.Search(state: "Completed"));
            Assert.Equal("ab123", Assert.Single(index.Search(state: "PreStarted")));
            provider.SetEntries([Entry("ab123", "Revised")]);
            index.Prepare(provider);
            Assert.Equal("ab123", Assert.Single(index.Search("revised")));
            Assert.Empty(index.Search("romance"));
        }

        [Fact]
        public void AddAndRemoveSynchronizeCatalogFactsAndGuides()
        {
            var provider = new WotrBlueprintProvider();
            provider.SetEntries([Entry("a", "Alpha"), Entry("b", "Beta")]);
            var index = Create("b");
            index.Prepare(provider);
            Assert.Equal("a", Assert.Single(index.Search(available: true)));
            var added = index.AddEntry("a");
            Assert.Equal(new[] { "a", "b" }, index.Search());
            Assert.Empty(index.Search(available: true));
            Assert.Equal(2, index.Search(fact: "Missing").Count);
            var fact = index.AddFact("a");
            Assert.Equal("a", Assert.Single(index.Search(fact: "Inactive")));
            fact.IsActive = true;
            Assert.Equal("a", Assert.Single(index.Search(fact: "Active")));
            index.Remove(added, fact);
            Assert.Empty(index.EntriesById["a"]);
            Assert.Empty(index.FactsById["a"]);
            Assert.Equal("b", Assert.Single(index.Search()));
            Assert.Equal("a", Assert.Single(index.Search(available: true)));
        }

        [Fact]
        public void AmbiguousAndReadOnlyEntriesAreInspectable()
        {
            var provider = new WotrBlueprintProvider();
            var index = Create("same", "same");
            index.Prepare(provider);
            Assert.Single(index.Search());
            Assert.Empty(index.Options("same"));
            var owl = new W40KDHEtudes(null, new Dictionary<string, string> { ["scene"] = "PreCompleted" });
            owl.Prepare(provider);
            Assert.Equal("scene", Assert.Single(owl.Search(state: "PreCompleted")));
            Assert.Empty(owl.Options("scene"));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => owl.SetState("scene", "Started"));
        }
    }
}
