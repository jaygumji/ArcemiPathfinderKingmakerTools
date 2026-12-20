using Arcemi.Models;
using Arcemi.Models.Warhammer40KDarkHeresy;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Xunit;

namespace Arcemi.Tests
{
    public class DarkHeresyStoryTests
    {
        [Fact]
        public void EtudesRequireKnownStatesAndHandleLengthPrefixGrowth()
        {
            var etudes = new W40KDHEtudes(new OwlFieldRange(0, 1, 127), new Dictionary<string, string> { ["story"] = "Started" });
            etudes.Register("unknown", "Failed", 5);
            etudes.Register("outside", "Started", 127);
            Assert.False(etudes.CanEdit);
            etudes.Register("story", "Started", 5);
            Assert.Empty(etudes.Options("unknown"));
            Assert.Equal(new[] { "Started", "Completed" }, etudes.Options("story"));
            Assert.Throws<ArgumentOutOfRangeException>(() => etudes.SetState("story", "Failed"));
            Assert.False(etudes.HasChanges);
            etudes.SetState("story", "Completed");
            byte[] data = new byte[128];
            Assert.Throws<System.IO.InvalidDataException>(() => etudes.StageEdits(data, []));
            data[0] = 127;
            data[1] = 13;
            data[4] = 7;
            "Started"u8.CopyTo(data.AsSpan(5));
            var edits = new List<(int Start, int End, byte[] Value)>();
            Assert.Equal(3, etudes.StageEdits(data, edits));
            var updated = W40KDHOwlWriter.ApplyEdits(data, edits);
            Assert.Equal(131, updated.Length);
            Assert.Equal(new byte[] { 129, 1, 13, 0, 0, 9 }, updated[..6]);
            Assert.Equal("Completed", Encoding.UTF8.GetString(updated, 6, 9));
            etudes.AcceptChanges();
            Assert.False(etudes.HasChanges);
            etudes.SetState("story", "Started");
            Assert.True(etudes.HasChanges);
        }

        [Fact]
        public void FlagsOnlyWriteKnownFieldsAndRejectUnexpectedBytes()
        {
            var flags = new W40KDHFlags(new Dictionary<string, W40KDHOwlScalar<int>> { ["id"] = new(0, 1) });
            string[] row = ["Counter", "0", "id"];
            Assert.Null(flags.Cell(row, 0));
            Assert.Null(flags.Cell(["Other", "0", "unknown"], 1));
            var cell = flags.Cell(row, 1);
            cell.Value = -1;
            Assert.True(flags.HasChanges);
            Assert.Equal("-1", row[1]);
            byte[] player = [8, 0, 0, 0, 0, 9];
            flags.WriteTo(player);
            Assert.Equal(new byte[] { 8, 255, 255, 255, 255, 9 }, player);
            Assert.Throws<System.IO.InvalidDataException>(() => flags.WriteTo(player));
            flags.AcceptChanges();
            Assert.False(flags.HasChanges);
            cell.Value = 0;
            Assert.True(flags.HasChanges);
        }

        [Fact]
        public void ComparisonUsesIdsAndDistinguishesZeroFromMissing()
        {
            var before = new SaveSnapshot();
            var after = new SaveSnapshot();
            before.Add("Flags", new Dictionary<string, SaveValue> {
                ["one"] = new("Counter", "0"), ["two"] = new("Counter", "1")
            });
            after.Add("Flags", new Dictionary<string, SaveValue> {
                ["two"] = new("Counter", "2"), ["three"] = new("New", "0")
            });
            before.Add("Etudes", null);
            after.Add("Etudes", new Dictionary<string, SaveValue> { ["four"] = new("Story", "Started") });

            var changes = before.CompareTo(after).Properties;
            var rows = Assert.Single(changes.OfType<GameDataTable>());
            Assert.Equal(3, rows.Rows.Count);
            Assert.Equal(2, rows.Search("COUNTER").Count());
            Assert.Equal(new[] { "Flags", "Counter", "0", "—", "one" }, Assert.Single(rows.Search("one")));
            Assert.Equal(new[] { "Flags", "Counter", "1", "2", "two" }, Assert.Single(rows.Search("two")));
            Assert.Equal(new[] { "Flags", "New", "—", "0", "three" }, Assert.Single(rows.Search("three")));
            Assert.Contains("Etudes", Assert.Single(changes.OfType<IGameDataMessage>()).Text);
            Assert.Empty(after.CompareTo(after).Properties.OfType<GameDataTable>());
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void CaseGuideHidesUndiscoveredEvidenceAndOnlyRevealsVerifiedAnswers(bool complete)
        {
            var entries = new List<BlueprintMetadataEntry>();
            string Add(string type, string name)
            {
                var id = Guid.NewGuid().ToString("N");
                entries.Add(new BlueprintMetadataEntry { Guid = id, Name = name,
                    TypeFullName = W40KDHCaseCatalogue.Prefix + "Blueprint" + type });
                return id;
            }
            var caseId = Add("Case", "Inquiry");
            var clue = Add("Clue", "Letter");
            var hidden = Add("Clue", "Secret");
            var note = Add("ClueAddendum", "Distinctive scar");
            var secretNote = Add("ClueAddendum", "Sealed record");
            var missingNote = Add("ClueAddendum", "Missing record");
            var conclusion = Add("Conclusion", "Deduction");
            var question = Add("CaseQuestion", "Who");
            var right = Add("CaseAnswer", "Witness");
            var wrong = Add("CaseAnswer", "Suspect");
            var provider = new W40KDHBlueprintProvider();
            provider.SetEntries(entries);
            var catalogue = new W40KDHCaseCatalogue(entries);
            static byte[] Record(string fields) => Encoding.ASCII.GetBytes(new string('\0', 25) + fields);
            catalogue.Read(caseId, Record($" {clue} {hidden} {conclusion} {question}"), null);
            foreach (string id in new[] { note, secretNote, missingNote }) {
                catalogue.Read(id, Record($" {clue}"), null);
            }
            catalogue.Read(conclusion, Record($" {clue} {hidden}"), null);
            catalogue.Read(question, Record($" {right}\x01\0\0\0 " + (complete ? wrong : "")), null);
            catalogue.ReadSource("area", "Lower Town");
            catalogue.ReadSource("conversation", "Look at the {g|Encyclopedia:Letter}letter{/g}");
            catalogue.ReadSource("unseen", "Unknown witness");
            var saved = new W40KDHInvestigations(
                [new(caseId, "Open", question, wrong, 0, null)],
                [new(clue, "Found", null, null, null, false, "conversation", "area"), new(hidden, "Not found", null, null, null, true)],
                [new(conclusion, "Made", null, null, null, false)],
                [new(note, "Found", null, null, null, false, "conversation", "area"),
                 new(secretNote, "Found", null, null, null, true, "unseen", "area"),
                 new(missingNote, "Not found", null, null, null, false)]);
            var guide = new W40KDHCaseGuide(saved, provider, catalogue).Create();
            var visible = Assert.Single(Assert.Single(guide.Properties.OfType<GameDataBrowser>()).Entries());
            Assert.True(visible.Matches("Letter"));
            Assert.True(visible.Matches("Lower Town"));
            Assert.False(visible.Matches("Unknown witness"));
            var pages = Assert.IsAssignableFrom<IGameDataObject>(visible.Details("")).Properties.OfType<IGameDataTabs>().Single().Pages;
            var sources = Assert.Single(pages.SelectMany(p => p.Properties).OfType<GameDataTable>());
            var row = Assert.Single(sources.Rows);
            Assert.Contains("Distinctive scar", row[0]);
            Assert.Equal("Lower Town", row[1]);
            Assert.Equal("Look at the letter", row[2]);
            Assert.True(visible.Matches("Distinctive scar"));
            Assert.False(visible.Matches("Sealed record"));
            Assert.False(visible.Matches("Missing record"));
            Assert.False(visible.Matches("Secret"));
            Assert.False(visible.Matches("Witness"));
            var disclosure = Assert.Single(guide.Properties.OfType<GameDataDisclosure>());
            var full = Assert.Single(Assert.IsType<GameDataBrowser>(disclosure.Content).Entries());
            Assert.True(full.Matches("Secret"));
            Assert.Equal(complete, full.Matches("Witness"));
            var details = Assert.IsAssignableFrom<IGameDataObject>(full.Details(""));
            var check = Assert.Single(Assert.Single(details.Properties.OfType<IGameDataChecklist>()).Items);
            Assert.Equal(complete ? "Incorrect" : "Answered", check.Status);
        }

        [Fact]
        public void ConnectionsGroupEvidencePairsWithoutExposingHiddenOrUnrelatedClues()
        {
            var entries = new List<BlueprintMetadataEntry>();
            string Add(string name, string type = "Clue")
            {
                string id = Guid.NewGuid().ToString("N");
                entries.Add(new BlueprintMetadataEntry { Guid = id, Name = name,
                    TypeFullName = W40KDHCaseCatalogue.Prefix + "Blueprint" + type });
                return id;
            }
            string caseId = Add("Inquiry", "Case");
            string camp = Add("Camp");
            string letter = Add("Letter");
            string agent = Add("Agent");
            string log = Add("Log");
            string hidden = Add("Secret");
            string unknown = Add("Unknown");
            string outside = Add("Elsewhere");
            var provider = new W40KDHBlueprintProvider();
            provider.SetEntries(entries);
            var catalogue = new W40KDHCaseCatalogue(entries);
            void Link(string id, params string[] links) =>
                catalogue.Read(id, Encoding.ASCII.GetBytes(new string('\0', 25) + " " + string.Join(" ", links)), null);
            Link(caseId, camp, letter, agent, log, hidden, unknown);
            Link(camp, letter, hidden, unknown, outside);
            Link(letter, camp);
            Link(log, agent);
            var saved = new W40KDHInvestigations([], [
                new(camp, "Found", null, null, null, false, "cue"),
                new(letter, "Observed", null, null, null, false, "cue"),
                new(agent, "Found", null, null, null, false, "cue"),
                new(log, "Found", null, null, null, false),
                new(hidden, "Found", null, null, null, true, "cue"),
                new(unknown, "Not found", null, null, null, false),
                new(outside, "Found", null, null, null, false, "cue")
            ], []);
            var guide = new W40KDHCaseGuide(saved, provider, catalogue).Create();
            var current = Assert.Single(guide.Properties.OfType<GameDataBrowser>().Single().Entries());
            var details = Assert.IsAssignableFrom<IGameDataObject>(current.Details(""));
            var pages = Assert.Single(details.Properties.OfType<IGameDataTabs>()).Pages;
            var page = Assert.Single(pages, p => p.Name == "Connections (4)");
            var table = Assert.Single(page.Properties.OfType<GameDataTable>());
            Assert.Equal(4, table.Rows.Count);
            Assert.Equal(new[] { "Camp", "Letter", "Clue reference and shared source" }, Assert.Single(table.Search("and shared")));
            Assert.Equal(2, table.Rows.Count(row => row[2] == "Shared source"));
            Assert.Equal(new[] { "Agent", "Log", "Clue reference" }, Assert.Single(table.Search("Log")));
            Assert.Empty(table.Search("Secret"));
            Assert.Empty(table.Search("Elsewhere"));
            Assert.Empty(table.Search("Unknown"));
        }

        [Fact]
        public void AnalysisUsesOwningClueAndHidesUnrecruitedCompanionsAndUnmetConditions()
        {
            var entries = new List<BlueprintMetadataEntry>();
            string Add(string type, string name)
            {
                string id = Guid.NewGuid().ToString("N");
                entries.Add(new BlueprintMetadataEntry { Guid = id, Name = name,
                    TypeFullName = W40KDHCaseCatalogue.Prefix + "Blueprint" + type });
                return id;
            }
            string caseId = Add("Case", "Inquiry");
            string clue = Add("Clue", "Camp");
            string hidden = Add("Clue", "Secret");
            string study = Add("ClueStudy", "Assessment");
            string locked = Add("ClueStudy", "Locked");
            string unseen = Add("ClueStudy", "Unseen");
            const string companion = "e1dbaf72f5654c82aa81a9a49eb5d02f";
            var provider = new W40KDHBlueprintProvider();
            provider.SetEntries(entries);
            var catalogue = new W40KDHCaseCatalogue(entries);
            void Link(string id, params string[] links) =>
                catalogue.Read(id, Encoding.ASCII.GetBytes(new string('\0', 25) + " " + string.Join(" ", links)), null);
            Link(caseId, clue, hidden);
            Link(study, caseId, clue, companion, hidden);
            Link(locked, caseId, clue);
            Link(unseen, caseId, hidden, clue);
            var saved = new W40KDHInvestigations([], [new(clue, "Found", null, null, null, false),
                new(hidden, "Found", null, null, null, true)], [], [],
                new HashSet<string> { study, unseen }, new HashSet<string>());
            GameDataBrowserEntry Current(W40KDHInvestigations state, params string[] roster)
            {
                var guide = new W40KDHCaseGuide(state, provider, catalogue, roster.ToHashSet()).Create();
                return Assert.Single(guide.Properties.OfType<GameDataBrowser>().Single().Entries());
            }
            var opened = saved with { Cases = [new(caseId, "Opened", null, null, 0, null)] };
            IEnumerable<IGameDataRecommendation> Leads(W40KDHInvestigations state, params string[] units) =>
                Assert.IsAssignableFrom<IGameDataObject>(Current(state, units).Details("")).Properties.OfType<IGameDataRecommendation>();
            Assert.Empty(Leads(opened));
            Assert.Equal("Review pending analyses", Assert.Single(Leads(opened, companion)).Title);
            Assert.Empty(Leads(opened with { Studies = new HashSet<string> { study } }, companion));
            Assert.Empty(Leads(opened with { Cases = [new(caseId, "Closed", null, null, 0, null)] }, companion));
            Assert.Empty(Leads(opened with { Clues = [new(clue, "Found", null, null, null, true)] }, companion));
            var entry = Current(saved);
            Assert.True(entry.Matches("Condition met"));
            Assert.True(entry.Matches("Outside roster"));
            Assert.False(entry.Matches("Laarthyr"));
            Assert.False(entry.Matches("Locked"));
            Assert.False(entry.Matches("Unseen"));
            Assert.False(entry.Matches("Secret"));
            var metGuide = new W40KDHCaseGuide(saved, provider, catalogue, new HashSet<string>(),
                new HashSet<string> { companion }).Create();
            var met = Assert.Single(metGuide.Properties.OfType<GameDataBrowser>().Single().Entries());
            Assert.True(met.Matches("Laarthyr"));
            Assert.True(met.Matches("Outside roster"));
            var metDetails = Assert.IsAssignableFrom<IGameDataObject>(met.Details(""));
            Assert.Empty(metDetails.Properties.OfType<IGameDataRecommendation>());
            var recorded = Current(saved with { Studies = new HashSet<string> { study } }, companion);
            Assert.True(recorded.Matches("Laarthyr"));
            Assert.True(recorded.Matches("Study recorded"));
            Assert.False(recorded.Matches("Condition met"));
        }

        [Fact]
        public void InvestigationSavePreservesFoundCluesAndSeparateNotes()
        {
            string path = Environment.GetEnvironmentVariable("ARCEMI_DARK_HERESY_CLUES_SAVE");
            if (string.IsNullOrWhiteSpace(path)) {
                return;
            }
            using var archive = System.IO.Compression.ZipFile.OpenRead(path);
            using var stream = archive.GetEntry("player.owl").Open();
            using var bytes = new System.IO.MemoryStream();
            stream.CopyTo(bytes);
            var investigations = W40KDHOwlTraversal.ReadPlayer(bytes.ToArray()).Investigations;
            Assert.Equal(2, investigations.Cases.Count(c => c.Status == "Opened"));
            Assert.Equal(3, investigations.Clues.Count(c => c.Status == "Found" && c.Hidden == false));
            Assert.Equal(2, investigations.Addendums.Count(c => c.Status == "Found" && c.Hidden == false));
            Assert.Empty(investigations.Conclusions);
            var evidence = investigations.Clues.Concat(investigations.Addendums).ToArray();
            Assert.All(evidence, entry => Assert.True(Guid.TryParseExact(entry.Source, "N", out _)));
            Assert.Equal(3, evidence.Select(entry => entry.Source).Distinct().Count());
            Assert.Equal("bfc08f03ec2e4a00bfec87deac724967", Assert.Single(evidence.Select(entry => entry.PlaceOfIssue).Distinct()));
        }

        [Fact]
        public void BetaStoryReadsFlagsEtudesAndDialogueWithoutChangingTheSnapshot()
        {
            string path = Environment.GetEnvironmentVariable("ARCEMI_DARK_HERESY_BETA_SAVE");
            if (string.IsNullOrWhiteSpace(path)) {
                return;
            }
            using var document = new SaveGameDocument(path);
            var sections = document.Game.State.Sections;
            GameDataTable Table(string name) =>
                Assert.IsType<GameDataTable>(Assert.Single(sections.Single(s => s.Name == name).Properties));
            Assert.NotEmpty(Table("Flags").Rows);
            Assert.All(Table("Flags").Rows, row => Assert.True(int.TryParse(row[1], out _)));
            Assert.Contains(document.Game.State.EtudeIndex.Ids, id => document.Game.State.EtudeIndex.State(id) == "Started");
            var dialogue = Assert.Single(sections.Single(s => s.Name == "Dialogue").Properties.OfType<IGameDataTabs>());
            Assert.Equal(4, dialogue.Pages.Count);
            Assert.All(dialogue.Pages, p => Assert.NotEmpty(Assert.IsType<GameDataTable>(Assert.Single(p.Properties)).Rows));
            using var reopened = new SaveGameDocument(path);
            var first = ((IComparableSave)document.Game).Snapshot;
            var second = ((IComparableSave)reopened.Game).Snapshot;
            Assert.Empty(first.CompareTo(second).Properties.OfType<GameDataTable>());
        }
    }
}
