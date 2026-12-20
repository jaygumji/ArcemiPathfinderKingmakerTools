using Arcemi.Models;
using Arcemi.Models.Warhammer40KDarkHeresy;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

namespace Arcemi.Tests
{
    public class DarkHeresyProgressTests
    {
        private static byte[] Ref(string id) => Encoding.ASCII.GetBytes(" " + id);

        [Fact]
        public void DashboardHidesMissingEvidenceAndKeepRefutationsOutOfPairs()
        {
            var entries = new List<BlueprintMetadataEntry>();
            string Add(string type, string name)
            {
                string id = Guid.NewGuid().ToString("N");
                entries.Add(new BlueprintMetadataEntry { Guid = id, Name = name,
                    TypeFullName = W40KDHCaseCatalogue.Prefix + "Blueprint" + type });
                return id;
            }
            string inquiry = Add("Case", "Inquiry");
            string camp = Add("Clue", "Camp");
            string secret = Add("Clue", "Secret");
            string note = Add("ClueAddendum", "Letter");
            string missing = Add("ClueAddendum", "Diary");
            string conclusion = Add("Conclusion", "Solution");
            string rebuttal = Add("Clue", "Rebuttal");
            var provider = new W40KDHBlueprintProvider();
            provider.SetEntries(entries);
            var catalogue = new W40KDHCaseCatalogue(entries);
            catalogue.Read(inquiry, [.. new byte[25], .. Ref(camp), .. Ref(secret), .. Ref(conclusion)], null);
            catalogue.Read(note, [.. new byte[25], .. Ref(inquiry), .. Ref(secret)], null);
            catalogue.Read(missing, [.. new byte[25], .. Ref(inquiry), .. Ref(camp)], null);
            byte[] data = [.. new byte[26], .. Ref(inquiry), .. new byte[11], .. BitConverter.GetBytes(2),
                .. Ref(camp), .. Ref(note), .. Ref(camp), .. Ref(missing), .. BitConverter.GetBytes(1), .. Ref(rebuttal)];
            catalogue.Read(conclusion, data, null);
            var state = new W40KDHInvestigations([new(inquiry, "Opened", null, null, 0, null)],
                [new(camp, "Found", null, null, null, false)], [], [new(note, "Found", null, null, null, false)],
                new HashSet<string>(), new HashSet<string>());
            var guide = new W40KDHCaseGuide(state, provider, catalogue).Create();
            var dashboard = Assert.Single(guide.Properties.OfType<GameDataTable>());
            Assert.Equal(new[] { "Inquiry", "Opened", "1", "1", "0", "0", "0" }, Assert.Single(dashboard.Rows));
            var current = Assert.Single(guide.Properties.OfType<GameDataBrowser>().Single().Entries());
            Assert.True(current.Matches("Letter"));
            Assert.False(current.Matches("Secret"));
            Assert.False(current.Matches("Solution"));
            var details = Assert.IsAssignableFrom<IGameDataObject>(current.Details(""));
            Assert.Empty(details.Properties.OfType<IGameDataRecommendation>());
            var hidden = details.Properties.OfType<GameDataDisclosure>().Single(d => d.Label.Contains("undiscovered"));
            var missingClues = Assert.IsAssignableFrom<IGameDataObject>(hidden.Content);
            Assert.Equal("Secret", Assert.Single(missingClues.Properties.OfType<GameDataTable>().Single().Rows)[0]);
            var disclosure = details.Properties.OfType<GameDataDisclosure>().Single(d => d.Label.Contains("one source"));
            var content = Assert.IsAssignableFrom<IGameDataObject>(disclosure.Content);
            var needed = Assert.Single(content.Properties.OfType<GameDataTable>());
            Assert.Equal(2, needed.Rows.Count);
            Assert.All(needed.Rows, row => {
                Assert.Equal("Solution", row[0]);
                Assert.Equal("Camp", row[1]);
            });
            Assert.Contains("Note found", Assert.Single(needed.Search("Secret"))[3]);
            Assert.Equal("Missing", Assert.Single(needed.Search("Diary"))[3]);
            Assert.Empty(needed.Search("Rebuttal"));
            // One complete pair is sufficient, even if an alternative pair still lacks a note.
            var ready = new W40KDHCaseGuide(state with {
                Clues = [.. state.Clues, new(secret, "Found", null, null, null, false)]
            }, provider, catalogue).Create();
            var active = Assert.Single(ready.Properties.OfType<GameDataBrowser>().Single().Entries());
            var complete = Assert.IsAssignableFrom<IGameDataObject>(active.Details(""));
            Assert.DoesNotContain(complete.Properties.OfType<GameDataDisclosure>(), d => d.Label.Contains("one source"));
            var pair = Assert.Single(complete.Properties.OfType<IGameDataChecklist>().Single(c => c.Title == "Evidence pairs to compare").Items);
            Assert.Contains("Camp", pair.Label);
            Assert.Contains("Letter", pair.Label);
            Assert.DoesNotContain("Solution", pair.Label);
            Assert.DoesNotContain("Diary", pair.Label);
            Assert.False(active.Matches("Solution"));
            var reveal = Assert.Single(guide.Properties.OfType<GameDataDisclosure>());
            var full = Assert.Single(Assert.IsType<GameDataBrowser>(reveal.Content).Entries());
            var pages = Assert.IsAssignableFrom<IGameDataObject>(full.Details("")).Properties.OfType<IGameDataTabs>().Single().Pages;
            var table = Assert.Single(pages.Single(p => p.Name == "Evidence checklist").Properties.OfType<GameDataTable>());
            Assert.Equal(2, table.Rows.Count);
            Assert.Contains("parent clue unavailable", Assert.Single(table.Search("Letter"))[5]);
            Assert.Equal("Missing", Assert.Single(table.Search("Diary"))[5]);
            Assert.Empty(table.Search("Rebuttal"));
            catalogue.Read(conclusion, data[..^40], null);
            Assert.Empty(catalogue.Pairs(conclusion));
        }

        [Fact]
        public void AlignmentRewardsUseTheAxisAndMarkOfEachGrantAndRejectTruncation()
        {
            string feature = Guid.NewGuid().ToString("N");
            var bytes = new List<byte>(new byte[26]);
            bytes.AddRange(BitConverter.GetBytes(20));
            foreach (int axis in new[] { 1, 2, 4, 8 }) {
                foreach (int points in new[] { 20, 50, 80, 120, 165 }) {
                    bool grant = axis == 8 && points == 50;
                    bytes.AddRange(BitConverter.GetBytes(axis));
                    bytes.AddRange(BitConverter.GetBytes(points));
                    bytes.AddRange(BitConverter.GetBytes(grant ? 1 : 0));
                    if (grant) {
                        bytes.AddRange(Ref(feature));
                    }
                }
            }
            byte[] data = bytes.ToArray();
            Assert.Equal(new[] { 0, 20, 50, 80, 120, 165 }, W40KDHAlignment.ReadThresholds(data, out var rewards));
            Assert.Equal(new W40KDHMarkReward("Torian", 2, 50, feature), Assert.Single(rewards));
            Assert.Null(W40KDHAlignment.ReadThresholds(data[..^1], out var incomplete));
            Assert.Empty(incomplete);
            Assert.Equal("Deal [variable] damage.", W40KDHMarkReward.Describe("Deal {uip|Damage|123} {g|f:id}<u>damage</u>{/g}."));
        }

        [Fact]
        public void CompanionReviewUsesShownAnswerListAndStopsAfterTheChoice()
        {
            const string answer = "98af81f3cdac406aaaef041b9f1a609d";
            const string list = "e6ccb25326154883a278ff7ad3b2c5e7";
            var provider = new W40KDHBlueprintProvider();
            provider.SetEntries([new BlueprintMetadataEntry { Guid = answer, Name = "HaymarChoice",
                TypeFullName = "Kingmaker.DialogSystem.Blueprints.BlueprintAnswer" }]);
            var shown = new Dictionary<string, string>();
            var selected = new Dictionary<string, string>();
            var player = new W40KDHPlayerData(null, 0, null, null, null, null, null, null, null, [], null, null, [
                new("Dialogs", new Dictionary<string, string> { ["749b0d377edf489d9f554fc585a7f5cb"] = "Shown" }, true),
                new("Answer lists", shown, true), new("Selected answers", selected, true)
            ]);
            var party = new W40KDHPartyData([new W40KDHParsedUnitStats {
                UnitBlueprint = "5820bb4a67764af2b99ed6a01e6cb86b", CompanionState = "InParty"
            }], null, null, null, 0);
            var tabs = W40KDHCompanionGuide.Create(player, party, provider).Properties.OfType<IGameDataTabs>().Single();
            IEnumerable<IGameDataChecklist> Checks() => tabs.Pages.Single(p => p.Name == "Haymar Devos")
                .Properties.OfType<IGameDataChecklist>();
            Assert.DoesNotContain(Checks(), c => c.Title == "Choices and effects");
            shown[list] = "Shown";
            Assert.Contains(Checks(), c => c.Title == "Choices and effects");
            selected[answer] = "Selected";
            Assert.DoesNotContain(Checks(), c => c.Title == "Choices and effects");
            Assert.Equal("Selected", Checks().Single(c => c.Title.StartsWith("Selected replies")).Items.Single().Status);
            Assert.DoesNotContain(Checks().Single(c => c.Title == "Recorded milestones").Items, c => c.Label.Contains("Chorda"));
        }

        [Theory]
        [InlineData("Started", true, true)]
        [InlineData("Started", false, false)]
        [InlineData("Completed", true, false)]
        [InlineData("Failed", true, false)]
        public void QuestAdviceRequiresVisibleStepInActiveQuest(string state, bool visible, bool expected)
        {
            var player = new W40KDHPlayerData(null, 0, null, null, null, null, null, null, null, [
                new("quest", state, [new("a480816cfc0b409a8591d208cd4743bd", "Started", visible)])
            ], null, null, []);
            var guide = W40KDHCompanionGuide.Create(player, new W40KDHPartyData([], null, null, null, 0), new W40KDHBlueprintProvider());
            var page = guide.Properties.OfType<IGameDataTabs>().Single().Pages.Single(p => p.Name == "Haymar Devos");
            Assert.Equal(expected, page.Properties.OfType<IGameDataRecommendation>().Any(r => r.Detail == "Find the fighter"));
        }

        [Fact]
        public void PreCompletedEtudeCountsAsCompleteAndPreservesSavedStatus()
        {
            var player = new W40KDHPlayerData(null, null, null, null, null, null, null, null, null, [], null, null, [
                new("Etudes", new Dictionary<string, string> { ["34521a3336044604a8f34d6c705fb3a3"] = "PreCompleted" }, false)
            ]);
            var party = new W40KDHPartyData([], null, null, null, 0);
            var guide = W40KDHCompanionGuide.Create(player, party, new W40KDHBlueprintProvider());
            var details = Assert.Single(guide.Properties.OfType<IGameDataTabs>().Single().Pages.Skip(1));
            var milestone = Assert.Single(details.Properties.OfType<IGameDataChecklist>().Single().Items);
            Assert.Equal("PreCompleted", milestone.Status);
            Assert.Equal(GameDataCheckState.Complete, milestone.State);
        }

        [Fact]
        public void RecruitmentInterestDoesNotAddACompanionToTheRoster()
        {
            const string id = "e1dbaf72f5654c82aa81a9a49eb5d02f";
            var player = new W40KDHPlayerData(null, null, null, null, null, null, null, null, null, [], null, null, [
                new("Dialogs", new Dictionary<string, string> { ["20f80d33866547e8996163effd520f77"] = "Shown" }, true),
                new("Etudes", new Dictionary<string, string> { ["34521a3336044604a8f34d6c705fb3a3"] = "Started" }, false)
            ]);
            Assert.Equal(id, Assert.Single(W40KDHCompanionGuide.MetCompanions(player)));
            var party = new W40KDHPartyData([], null, null, null, 0);
            GameDataCheck Entry(W40KDHPartyData data) => Assert.Single(W40KDHCompanionGuide.Create(player,
                data, new W40KDHBlueprintProvider()).Properties.OfType<IGameDataTabs>().Single().Pages[0]
                .Properties.OfType<IGameDataChecklist>().Single().Items);
            Assert.Equal("Recruitment interest", Entry(party).Status);
            var recruited = party with { Units = [new W40KDHParsedUnitStats { UnitBlueprint = id, CompanionState = "InParty" }] };
            Assert.Equal("In party", Entry(recruited).Status);
        }

        [Fact]
        public void AlignmentOppositionAndMainAxisOnlyBlockTheRelevantMarks()
        {
            var marks = new Dictionary<string, int> {
                ["Monodominance"] = 1, ["Torian"] = 2, ["Xanthite"] = 4, ["Xenophilia"] = 0
            };
            var alignment = new W40KDHAlignment(null, marks, []);
            Assert.Null(alignment.Blocker("Xenophilia", 1));
            Assert.Contains("Xanthite", alignment.Blocker("Xenophilia", 2));
            Assert.Contains("Torian", alignment.Blocker("Monodominance", 2));
            Assert.Null(alignment.Blocker("Torian", 3));
            Assert.Contains("Xanthite", alignment.Blocker("Torian", 4));
            Assert.Null(alignment.Blocker("Xanthite", 5));
        }

        [Fact]
        public void FinalMarkAndBlockedRankLeaveOtherAlignmentFieldsEditable()
        {
            var ranks = new Dictionary<string, int> {
                ["Monodominance"] = 51, ["Torian"] = 173, ["Xanthite"] = 21, ["Xenophilia"] = 0
            };
            var marks = new Dictionary<string, int> {
                ["Monodominance"] = 1, ["Torian"] = 5, ["Xanthite"] = 1, ["Xenophilia"] = 0
            };
            var offsets = new Dictionary<string, int> {
                ["Monodominance"] = 0, ["Torian"] = 4, ["Xanthite"] = 8, ["Xenophilia"] = 12
            };
            var alignment = new W40KDHAlignment(ranks, marks, [], offsets);
            alignment.EnableEditing([0, 20, 50, 80, 120, 165]);
            var fields = alignment.Create(new W40KDHBlueprintProvider()).Properties;
            var list = Assert.Single(fields.OfType<IGameDataRowList>());
            Assert.Equal(GameDataSize.Large, list.NameSize);
            Assert.Equal(3, list.Entries.Count);
            Assert.DoesNotContain(list.Entries, r => r.Name.StartsWith("Monodominance"));
            var finalRow = list.Entries.Single(r => r.Name.StartsWith("Torian"));
            var final = Assert.Single(finalRow.Properties.OfType<IGameDataInteger>());
            final.Value = 160;
            Assert.Equal(165, final.Value);
            final.Value = 173;
            Assert.Empty(finalRow.Properties.OfType<IGameDataAction>());
            var row = list.Entries.Single(r => r.Name.StartsWith("Xanthite"));
            var prepare = Assert.Single(row.Properties.OfType<IGameDataAction>());
            var points = Assert.Single(row.Properties.OfType<IGameDataInteger>());
            Assert.Equal(GameDataSize.Small, points.Size);
            Assert.Equal(GameDataSize.Medium, prepare.Size);
            prepare.Invoke();
            Assert.Equal(49, points.Value);
            Assert.False(prepare.IsEnabled);
            alignment.AcceptChanges();
            Assert.False(alignment.HasChanges);
            points.Value = 21;
            Assert.True(alignment.HasChanges);
            Assert.Equal(21, points.Value);
            Assert.Equal(51, alignment.Ranks["Monodominance"]);
        }

        [Fact]
        public void AlignmentLimitsEditsToSavedMarkAndVerifiesOriginalBytes()
        {
            var alignment = new W40KDHAlignment(new Dictionary<string, int> { ["Torian"] = 24 },
                new Dictionary<string, int> { ["Torian"] = 1 }, [], new Dictionary<string, int> { ["Torian"] = 2 });
            alignment.EnableEditing([0, 20, 50, 80, 120, 165]);
            var rows = Assert.Single(alignment.Create(new W40KDHBlueprintProvider()).Properties.OfType<IGameDataRowList>());
            var points = Assert.Single(rows.Entries.Single().Properties.OfType<IGameDataInteger>());
            points.Value = 12;
            Assert.Equal(20, points.Value);
            points.Value = 75;
            Assert.Equal(49, points.Value);
            byte[] bytes = [11, 12, 24, 0, 0, 0, 13];
            alignment.WriteTo(bytes);
            Assert.Equal(new byte[] { 11, 12, 49, 0, 0, 0, 13 }, bytes);
            Assert.Throws<InvalidDataException>(() => alignment.WriteTo(bytes));
            points.Value = 24;
            Assert.False(alignment.HasChanges);
            Assert.Null(W40KDHAlignment.ReadThresholds(new byte[15]));
        }

        [Fact]
        public void OnlySelectedRepliesReachableThroughShownDialogueAreListed()
        {
            string dialog = Guid.NewGuid().ToString("N");
            string cue = Guid.NewGuid().ToString("N");
            string unseen = Guid.NewGuid().ToString("N");
            string answer = Guid.NewGuid().ToString("N");
            string other = Guid.NewGuid().ToString("N");
            var provider = new W40KDHBlueprintProvider();
            provider.SetEntries(new[] { cue, unseen, answer, other }.Select(id => new BlueprintMetadataEntry {
                Guid = id, Name = "Entry", TypeFullName = "Kingmaker.DialogSystem.Blueprints.Blueprint"
                    + (id == cue || id == unseen ? "Cue" : "Answer")
            }).ToArray());
            var graph = new W40KDHConversations();
            graph.Read(dialog, [.. new byte[25], .. Ref(cue), .. Ref(unseen)], provider);
            graph.Read(cue, [.. new byte[25], .. Ref(answer)], provider);
            graph.Read(answer, [.. new byte[25], .. Ref(cue)], provider);
            graph.Read(unseen, [.. new byte[25], .. Ref(other)], provider);
            var groups = new Dictionary<string, IReadOnlyDictionary<string, string>> {
                ["Cues"] = new Dictionary<string, string> { [cue] = "Shown" },
                ["Selected answers"] = new Dictionary<string, string> { [answer] = "Selected", [other] = "Selected" }
            };
            Assert.Equal(answer, Assert.Single(graph.Selected(dialog, groups)));
        }
    }
}
