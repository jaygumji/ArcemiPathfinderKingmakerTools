using Arcemi.Models;
using Arcemi.Models.Warhammer40KDarkHeresy;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace Arcemi.Tests
{
    public class DarkHeresyDiscoveryTests
    {
        private readonly string _owner = Guid.NewGuid().ToString("N");
        private readonly string _clue = Guid.NewGuid().ToString("N");
        private readonly string _note = Guid.NewGuid().ToString("N");
        private readonly string _study = Guid.NewGuid().ToString("N");
        private readonly W40KDHCaseCatalogue _catalogue;
        private readonly W40KDHInvestigationProgress _progress;
        private readonly byte[] _data;

        public DarkHeresyDiscoveryTests()
        {
            static BlueprintMetadataEntry Entry(string id, string type) => new() {
                Guid = id, TypeFullName = W40KDHCaseCatalogue.Prefix + "Blueprint" + type
            };
            static byte[] Link(string id) => [32, .. Encoding.ASCII.GetBytes(id)];
            _catalogue = new([Entry(_owner, "Case"), Entry(_clue, "Clue"), Entry(_note, "ClueAddendum"),
                Entry(_study, "ClueStudy")]);
            byte[] header = [.. new byte[26], .. Link(_owner), .. new byte[10]];
            _catalogue.Read(_clue, header, null);
            _catalogue.Read(_note, [.. header, 0, .. Link(_clue)], null);
            byte[] condition = Guid.Parse("5f27f28124f64272a46fc2b0804ac06e").ToByteArray();
            _data = [.. new byte[26], .. Link(_owner), .. Link(_clue), 0, .. new byte[4], 1, 0, 0, 0,
                .. condition, 0, 0, .. Link(_clue), 1, 0, 0, 1, 0, 0, 0, .. Link(_note)];
            _catalogue.Read(_study, _data, null);
            var range = new OwlFieldRange(1, 2, 11);
            var layout = new W40KDHInvestigationLayout {
                Studies = range, Notes = new(range, "Note", 1, "NoteState", 2),
                Area = Guid.NewGuid().ToString("N"), AreaReference = 9
            };
            layout.Cases.Add(_owner, 10);
            layout.Unlocked.Add(_study, 10);
            var saved = new W40KDHInvestigations([new(_owner, "Opened", null, null, 0, null)],
                [new(_clue, "Found", null, null, null, false)], [], [], new HashSet<string> { _study },
                new HashSet<string>()) { Layout = layout };
            _progress = new(saved, _catalogue);
        }

        [Fact]
        public void StudySeparatesConditionsFromRewardsAndRejectsTruncatedData()
        {
            var rule = _catalogue.Rule(_study);
            Assert.Equal(new W40KDHCaseCatalogue.Requirement(_clue, false, true, false), Assert.Single(rule.Requirements));
            Assert.Equal(_note, Assert.Single(rule.Rewards));
            _catalogue.Read(_study, _data[..^1], null);
            Assert.Null(_catalogue.Rule(_study));
            Assert.False(_progress.Discover(_progress.PreviewDiscovery(_study)));
        }

        [Fact]
        public void StudyRequiresVerifiedReferencesAndRecordsItsRewardOnce()
        {
            var layout = _progress.Current.Layout;
            layout.AreaReference = 0;
            Assert.False(_progress.Discover(_progress.PreviewDiscovery(_study)));
            layout.AreaReference = 9;
            layout.Unlocked.Clear();
            Assert.False(_progress.Discover(_progress.PreviewDiscovery(_study)));
            Assert.False(_progress.HasDiscoveries);
            layout.Unlocked.Add(_study, 10);
            var plan = _progress.PreviewDiscovery(_study);
            Assert.Null(plan.Blocker);
            Assert.True(_progress.Discover(plan));
            Assert.Equal(_study, Assert.Single(_progress.Current.Studies));
            var note = Assert.Single(_progress.Current.Addendums);
            Assert.Equal(_study, note.Source);
            Assert.Equal(layout.Area, note.PlaceOfIssue);
            Assert.False(_progress.Discover(_progress.PreviewDiscovery(_study)));
        }

        [Fact]
        public void ManualDiscoveryInvalidatesStudyPreviewAndPreservesOriginalSource()
        {
            var stale = _progress.PreviewDiscovery(_study);
            Assert.Equal(_note, Assert.Single(stale.Additions));
            Assert.True(_progress.Discover(_progress.PreviewDiscovery(_note)));
            Assert.False(_progress.Discover(stale));
            var updated = _progress.PreviewDiscovery(_study);
            Assert.Empty(updated.Additions);
            Assert.True(_progress.Discover(updated));
            Assert.Null(Assert.Single(_progress.Current.Addendums).Source);
        }

        [Fact]
        public async Task StudyRewardsAndReferencesSurvivePlayerRoundTrip()
        {
            string path = Environment.GetEnvironmentVariable("ARCEMI_DARK_HERESY_ETUDES_SAVE");
            string folder = Environment.GetEnvironmentVariable("ARCEMI_DARK_HERESY_GAME");
            if (!File.Exists(path) || !Directory.Exists(folder)) {
                return;
            }
            var provider = new W40KDHBlueprintProvider();
            await provider.SetupAsync(new BlueprintProviderSetupArgs(GameDefinition.Warhammer40K_DarkHeresy,
                Path.GetTempPath(), folder));
            using var archive = ZipFile.OpenRead(path);
            using var source = archive.GetEntry("player.owl").Open();
            using var stream = new MemoryStream();
            source.CopyTo(stream);
            byte[] bytes = stream.ToArray();
            var player = W40KDHOwlTraversal.ReadPlayer(bytes);
            var progress = new W40KDHInvestigationProgress(player.Investigations, provider.Cases);
            foreach (string id in progress.Current.UnlockedStudies) {
                var plan = progress.PreviewDiscovery(id);
                if (plan.Blocker == null) {
                    Assert.True(progress.Discover(plan));
                }
            }
            Assert.True(progress.Current.Addendums.Count > player.Investigations.Addendums.Count);
            var edits = new List<(int Start, int End, byte[] Value)>();
            var writer = new W40KDHPlayerWriter(bytes, player.Library, player.TypeCount, edits);
            int growth = progress.StageEdits(bytes, writer);
            writer.StageLibrary();
            edits.Add((player.Scene.LengthOffset, player.Scene.PayloadOffset, W40KDHOwlWriter.Length(player.Scene.Length + growth)));
            var reopened = W40KDHOwlTraversal.ReadPlayer(W40KDHOwlWriter.ApplyEdits(bytes, edits));
            Assert.True(progress.MatchesDiscoveries(reopened.Investigations));
        }
    }
}
