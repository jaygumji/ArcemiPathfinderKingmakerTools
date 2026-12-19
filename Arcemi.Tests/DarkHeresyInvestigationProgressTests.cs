using Arcemi.Models;
using Arcemi.Models.Warhammer40KDarkHeresy;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Xunit;

namespace Arcemi.Tests
{
    public class DarkHeresyInvestigationProgressTests
    {
        private readonly string _case = Guid.NewGuid().ToString("N");
        private readonly string _first = Guid.NewGuid().ToString("N");
        private readonly string _second = Guid.NewGuid().ToString("N");
        private readonly string _choice = Guid.NewGuid().ToString("N");
        private readonly string _other = Guid.NewGuid().ToString("N");
        private readonly string _dependent = Guid.NewGuid().ToString("N");

        private W40KDHCaseCatalogue Catalogue(string owner, string first, string second)
        {
            static BlueprintMetadataEntry Entry(string id, string type) => new() {
                Guid = id, TypeFullName = W40KDHCaseCatalogue.Prefix + "Blueprint" + type
            };
            var data = new W40KDHCaseCatalogue([Entry(owner, "Case"), Entry(first, "Clue"), Entry(second, "Clue"),
                Entry(_choice, "Conclusion"), Entry(_other, "Conclusion"), Entry(_dependent, "Conclusion")]);
            static byte[] Link(string id) => [32, .. Encoding.ASCII.GetBytes(id)];
            byte[] Header(params string[] ids) => [.. new byte[26], .. Link(owner), .. new byte[6],
                (byte)ids.Length, 0, 0, 0, .. ids.SelectMany(Link)];
            byte[] Pair(string left, params string[] next) => [.. Header(next), 0, 1, 0, 0, 0,
                .. Link(left), .. Link(second), 0, 0, 0, 0];
            data.Read(owner, [.. new byte[25], .. Link(_choice), .. Link(_other), .. Link(_dependent)], null);
            data.Read(first, Header(_choice, _other), null);
            data.Read(second, Header(_choice, _other, _dependent), null);
            data.Read(_choice, Pair(first, _dependent), null);
            data.Read(_other, Pair(first), null);
            data.Read(_dependent, Pair(_choice), null);
            return data;
        }

        [Fact]
        public void ConflictsAndDependenciesRequireExplicitRemovalInOrder()
        {
            var evidence = new W40KDHEvidence(new(true, 0), new(true, 1), null);
            var saved = new W40KDHInvestigations([new(_case, "Opened", null, null, 0, null)], [
                new(_first, "Found", null, null, null, true) { Evidence = evidence },
                new(_second, "Observed", null, null, null, false)], [], []) { Layout = new() };
            var progress = new W40KDHInvestigationProgress(saved, Catalogue(_case, _first, _second));
            Assert.False(progress.SetClosed(_case, true));
            saved.Layout.Cases.Add(_case, 10);
            Assert.False(progress.SetMade(_choice, true));
            Assert.True(progress.SetClosed(_case, true));
            Assert.True(progress.SetClosed(_case, false));
            Assert.False(evidence.Hidden);
            Assert.True(progress.SetMade(_choice, true));
            Assert.False(evidence.CanRemove);
            Assert.False(evidence.CanRestore);
            Assert.Throws<InvalidOperationException>(() => evidence.SetHidden(true));
            Assert.False(progress.SetMade(_other, true));
            Assert.Equal(_choice, Assert.Single(progress.Preview(_other).Competing));
            Assert.True(progress.SetMade(_dependent, true));
            Assert.False(progress.SetMade(_choice, false));
            Assert.True(progress.SetMade(_dependent, false));
            Assert.True(progress.SetMade(_choice, false));
            Assert.True(evidence.CanRemove);
            Assert.Empty(progress.Current.Conclusions);
            Assert.True(progress.SetMade(_other, true));
            Assert.True(progress.SetClosed(_case, true));
            Assert.False(progress.SetMade(_other, false));
        }

        private W40KDHInvestigationProgress OpenCase(W40KDHCaseCatalogue catalogue, W40KDHEvidence evidence = null)
        {
            var saved = new W40KDHInvestigations([new(_case, "Opened", null, null, 0, null)], [
                new(_first, "Found", null, null, null, false) { Evidence = evidence },
                new(_second, "Observed", null, null, null, false)], [], []) { Layout = new() };
            saved.Layout.Cases.Add(_case, 10);
            return new W40KDHInvestigationProgress(saved, catalogue);
        }

        [Fact]
        public void ReplacementPreviewListsCompetitorAndDependentAndRefreshesThePage()
        {
            var catalogue = Catalogue(_case, _first, _second);
            var evidence = new W40KDHEvidence(new(true, 0), new(false, 1), null);
            var progress = OpenCase(catalogue, evidence);
            Assert.True(progress.SetMade(_choice, true));
            var stale = progress.Preview(_other);
            Assert.True(progress.SetMade(_dependent, true));
            Assert.False(progress.Apply(stale));
            Assert.True(progress.Made(_choice));
            Assert.True(progress.Made(_dependent));
            Assert.False(progress.Made(_other));

            int refreshes = 0;
            var page = new W40KDHCaseProgressPage(progress, new W40KDHBlueprintProvider(), catalogue, () => refreshes++).Create();
            var browser = Assert.Single(page.Properties.OfType<GameDataBrowser>());
            var entry = browser.Entries().Single(e => e.Name == _other);
            Assert.Equal("Can replace", entry.Status);
            var detail = Assert.IsAssignableFrom<IGameDataObject>(entry.Details(""));
            var checks = Assert.Single(detail.Properties.OfType<IGameDataChecklist>()).Items;
            Assert.Equal(new[] { _other, _choice, _dependent }, checks.Select(c => c.Label));
            Assert.Equal(new[] { "Make", "Remove", "Remove" }, checks.Select(c => c.Status));
            var action = Assert.Single(detail.Properties.OfType<IGameDataRecommendation>()).Action;
            Assert.True(action.IsEnabled);
            action.Invoke();
            Assert.False(action.IsEnabled);
            action.Invoke();
            Assert.Equal(1, refreshes);
            Assert.Equal("Made", browser.Entries().Single(e => e.Name == _other).Status);
            Assert.Equal(_other, Assert.Single(progress.Current.Conclusions).Blueprint);
            Assert.False(evidence.CanRemove);
            Assert.True(progress.SetMade(_other, false));
            Assert.True(evidence.CanRemove);
        }

        [Fact]
        public void RemovalRequiresCurrentPreviewAndKeepsEvidence()
        {
            var progress = OpenCase(Catalogue(_case, _first, _second));
            Assert.True(progress.SetMade(_choice, true));
            Assert.True(progress.SetMade(_dependent, true));
            var plan = progress.Preview(_choice);
            Assert.Equal(_dependent, Assert.Single(plan.Dependent));
            Assert.True(progress.SetClosed(_case, true));
            Assert.False(progress.Apply(plan));
            Assert.NotNull(progress.Preview(_other).Blocker);
            Assert.True(progress.SetClosed(_case, false));
            Assert.False(progress.Apply(plan));
            Assert.True(progress.Apply(progress.Preview(_choice)));
            Assert.Empty(progress.Current.Conclusions);
            Assert.True(progress.Visible(_first));
            Assert.True(progress.Visible(_second));
        }

        [Fact]
        public void NoteRequiresItsParentEvenWhenAnotherLinkedClueIsVisible()
        {
            string note = Guid.NewGuid().ToString("N");
            BlueprintMetadataEntry Entry(string id, string type) => new() {
                Guid = id, TypeFullName = W40KDHCaseCatalogue.Prefix + "Blueprint" + type
            };
            var catalogue = new W40KDHCaseCatalogue([Entry(_case, "Case"), Entry(_first, "Clue"), Entry(_second, "Clue"),
                Entry(note, "ClueAddendum"), Entry(_choice, "Conclusion")]);
            static byte[] Link(string id) => [32, .. Encoding.ASCII.GetBytes(id)];
            byte[] header = [.. new byte[26], .. Link(_case), .. new byte[10]];
            catalogue.Read(_case, [.. new byte[25], .. Link(_choice)], null);
            catalogue.Read(_first, header, null);
            catalogue.Read(_second, [.. header[..^4], 1, 0, 0, 0, .. Link(_choice)], null);
            catalogue.Read(note, [.. header, 0, .. Link(_first), .. Link(_second)], null);
            catalogue.Read(_choice, [.. header, 0, 1, 0, 0, 0, .. Link(_second), .. Link(note), 0, 0, 0, 0], null);
            var parent = new W40KDHEvidence(new(true, 0), new(true, 1), null);
            var saved = new W40KDHInvestigations([new(_case, "Opened", null, null, 0, null)], [
                new(_first, "Found", null, null, null, true) { Evidence = parent },
                new(_second, "Found", null, null, null, false)], [],
                [new(note, "Found", null, null, null, false)]) { Layout = new() };
            saved.Layout.Cases.Add(_case, 10);
            var progress = new W40KDHInvestigationProgress(saved, catalogue);
            Assert.True(progress.Visible(note));
            Assert.False(progress.AvailableSource(note));
            Assert.False(progress.SetMade(_choice, true));
            parent.SetHidden(false);
            Assert.True(progress.AvailableSource(note));
            Assert.True(progress.SetMade(_choice, true));
            Assert.False(parent.CanRemove);
            Assert.True(progress.SetMade(_choice, false));
            Assert.True(parent.CanRemove);
        }

        [Fact]
        public void LostEvidenceBlocksAnAlreadyPreviewedChange()
        {
            var evidence = new W40KDHEvidence(new(true, 0), new(false, 1), null);
            var catalogue = Catalogue(_case, _first, _second);
            var progress = OpenCase(catalogue, evidence);
            evidence.CheckDependencies(progress.Current, catalogue, _first);
            var plan = progress.Preview(_choice);
            Assert.True(progress.CanApply(plan));
            evidence.SetHidden(true);
            Assert.False(progress.Apply(plan));
            Assert.False(progress.HasChanges);
            Assert.Empty(progress.Current.Conclusions);
        }

        [Fact]
        public void FirstConclusionsAndReputationShareOneLibraryAndSurviveReopening()
        {
            string path = Environment.GetEnvironmentVariable("ARCEMI_DARK_HERESY_ETUDES_SAVE");
            if (string.IsNullOrWhiteSpace(path)) {
                return;
            }
            using var archive = ZipFile.OpenRead(path);
            using var source = archive.GetEntry("player.owl").Open();
            using var stream = new MemoryStream();
            source.CopyTo(stream);
            byte[] bytes = stream.ToArray();
            var player = W40KDHOwlTraversal.ReadPlayer(bytes);
            var saved = player.Investigations;
            string owner = saved.Cases.First(c => c.Status == "Opened" && saved.Layout.Cases.ContainsKey(c.Blueprint)).Blueprint;
            var clues = saved.Clues.Where(c => c.Hidden == false && c.Status is "Found" or "Observed").Take(2).ToArray();
            var catalogue = Catalogue(owner, clues[0].Blueprint, clues[1].Blueprint);
            var progress = new W40KDHInvestigationProgress(saved, catalogue);
            Assert.True(progress.SetMade(_choice, true));
            Assert.True(progress.SetMade(_dependent, true));
            Assert.True(progress.SetClosed(owner, true));
            player.Reputation.GetStandings().First().Fear = 37;
            var edits = new List<(int Start, int End, byte[] Value)>();
            var writer = new W40KDHPlayerWriter(bytes, player.Library, player.TypeCount, edits);
            int growth = player.Reputation.StageEdits(bytes, writer) + progress.StageEdits(bytes, writer);
            writer.StageLibrary();
            edits.Add((player.Scene.LengthOffset, player.Scene.PayloadOffset, W40KDHOwlWriter.Length(player.Scene.Length + growth)));
            byte[] result = W40KDHOwlWriter.ApplyEdits(bytes, edits);
            var reopened = W40KDHOwlTraversal.ReadPlayer(result);
            Assert.Equal(37, reopened.Reputation.GetStandings().First().Fear);
            var current = new W40KDHInvestigationProgress(reopened.Investigations, catalogue);
            Assert.True(current.Made(_choice));
            Assert.True(current.Made(_dependent));
            Assert.True(current.SetClosed(owner, false));
            Assert.True(current.SetMade(_dependent, false));
            Assert.True(current.SetMade(_choice, false));
            edits.Clear();
            writer = new W40KDHPlayerWriter(result, reopened.Library, reopened.TypeCount, edits);
            Assert.Equal(0, current.StageEdits(result, writer));
            writer.StageLibrary();
            Assert.Empty(edits);
            var restored = W40KDHOwlTraversal.ReadPlayer(result).Investigations;
            Assert.Equal("Opened", restored.Cases.Single(c => c.Blueprint == owner).Status);
            Assert.Equal("Not made", restored.Conclusions.Single(c => c.Blueprint == _choice).Status);
        }
    }
}
