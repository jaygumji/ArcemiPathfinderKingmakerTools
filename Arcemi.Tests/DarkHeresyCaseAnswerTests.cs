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
    public class DarkHeresyCaseAnswerTests
    {
        private readonly string _question = Guid.NewGuid().ToString("N");
        private readonly string _other = Guid.NewGuid().ToString("N");
        private readonly string _right = Guid.NewGuid().ToString("N");
        private readonly string _wrong = Guid.NewGuid().ToString("N");
        private readonly string _clue = Guid.NewGuid().ToString("N");
        private static byte[] Link(string id) => [32, .. Encoding.ASCII.GetBytes(id)];

        private W40KDHCaseCatalogue Catalogue(string owner)
        {
            static BlueprintMetadataEntry Entry(string id, string type) => new() {
                Guid = id, TypeFullName = W40KDHCaseCatalogue.Prefix + "Blueprint" + type
            };
            var catalogue = new W40KDHCaseCatalogue([Entry(owner, "Case"), Entry(_question, "CaseQuestion"),
                Entry(_other, "CaseQuestion"), Entry(_right, "CaseAnswer"), Entry(_wrong, "CaseAnswer"), Entry(_clue, "Clue")]);
            catalogue.Read(owner, [.. new byte[25], 2, 0, 0, 0, .. Link(_question), .. Link(_other)], null);
            catalogue.Read(_question, [.. new byte[37], .. Link(_right), 1, 0, 0, 0, .. Link(_wrong)], null);
            catalogue.Read(_right, [.. new byte[27], .. Link(_clue), 2, 0, 0, 0,
                0, 0, 0, 0, 0, 0, 1, 0, 0, 0, .. Link(_clue)], null);
            return catalogue;
        }

        [Fact]
        public void OnlyCountedChoicesAndEvidenceAreOffered()
        {
            string owner = Guid.NewGuid().ToString("N");
            var catalogue = Catalogue(owner);
            Assert.Equal(_right, catalogue.RightAnswer(_question));
            var evidence = catalogue.AnswerEvidence(_right);
            Assert.Equal(_clue, evidence.Related);
            Assert.Empty(evidence.Degrees[0]);
            Assert.Equal(_clue, Assert.Single(evidence.Degrees[1]));
            catalogue.Read(_question, [.. new byte[37], .. Link(_right), 2, 0, 0, 0, .. Link(_wrong)], null);
            Assert.Null(catalogue.RightAnswer(_question));
            Assert.Empty(catalogue.Options(_question));
            catalogue.Read(owner, [.. new byte[25], 1, 0, 0, 0, .. Link(_question), .. Link(_other)], null);
            Assert.Empty(catalogue.Options(owner));
        }

        [Fact]
        public void ClosedCasesDistinguishFailureFromAnIncorrectAnswer()
        {
            string owner = Guid.NewGuid().ToString("N");
            var item = new W40KDHInvestigationEntry(owner, "Closed", _question, null, 0, null);
            var saved = new W40KDHInvestigations([item], [], []) { Layout = new() };
            Assert.Equal("Closed", saved.CaseStatus(item));
            var range = new OwlFieldRange(1, 2, 1);
            saved.Layout.Decisions.Add(owner, new(range, range));
            Assert.Equal("Closed · Failed", saved.CaseStatus(item));
            Assert.Equal("Closed · Failed", saved.CaseStatus(item with { Question = null }));
            Assert.Equal("Closed · Answered", saved.CaseStatus(item with { Answer = _wrong }));
            Assert.Equal("Closed · Answered", saved.CaseStatus(item with { Answer = _right }));
        }

        [Fact]
        public void RecordingValidatesThePairAndRejectsStaleSelections()
        {
            string owner = Guid.NewGuid().ToString("N");
            var saved = new W40KDHInvestigations([new(owner, "Opened", null, null, 0, null)], [], [], []) { Layout = new() };
            var range = new OwlFieldRange(1, 2, 1);
            saved.Layout.Cases.Add(owner, 5);
            saved.Layout.Decisions.Add(owner, new(range, range));
            var progress = new W40KDHInvestigationProgress(saved, Catalogue(owner));
            var item = saved.Cases[0];
            Assert.False(progress.Record(item, _other, _wrong));
            Assert.False(progress.Record(item, _wrong, null));
            Assert.False(progress.HasChanges);
            Assert.True(progress.Record(item, _question, _wrong));
            Assert.False(progress.Record(item, _question, _right));
            Assert.True(progress.Record(progress.Current.Cases[0], _question, _right));
            Assert.True(progress.Record(progress.Current.Cases[0], _other, null));
            Assert.Null(progress.Current.Cases[0].Answer);
            Assert.Equal(_other, progress.Current.Cases[0].Question);
            Assert.True(progress.SetClosed(owner, false));
            Assert.False(progress.DecisionsChanged);
        }

        [Fact]
        public void FirstAnswerReplacementAndReopenRoundTripWithTheCaseDictionary()
        {
            string path = Environment.GetEnvironmentVariable("ARCEMI_DARK_HERESY_ETUDES_SAVE");
            if (string.IsNullOrEmpty(path)) {
                return;
            }
            using var archive = ZipFile.OpenRead(path);
            using var source = archive.GetEntry("player.owl").Open();
            using var stream = new MemoryStream();
            source.CopyTo(stream);
            byte[] bytes = stream.ToArray();
            var player = W40KDHOwlTraversal.ReadPlayer(bytes);
            string owner = player.Investigations.Cases.First(c => c.Status == "Opened").Blueprint;
            var catalogue = Catalogue(owner);
            foreach (string answer in new[] { _right, _wrong, null, null }) {
                var progress = new W40KDHInvestigationProgress(player.Investigations, catalogue);
                var item = progress.Current.Cases.Single(c => c.Blueprint == owner);
                bool reopen = item.Status == "Closed" && item.Answer == null;
                Assert.True(reopen ? progress.SetClosed(owner, false) : progress.Record(item, _question, answer));
                var edits = new List<(int Start, int End, byte[] Value)>();
                var writer = new W40KDHPlayerWriter(bytes, player.Library, player.TypeCount, edits);
                int growth = progress.StageEdits(bytes, writer);
                writer.StageLibrary();
                edits.Add((player.Scene.LengthOffset, player.Scene.PayloadOffset, W40KDHOwlWriter.Length(player.Scene.Length + growth)));
                bytes = W40KDHOwlWriter.ApplyEdits(bytes, edits);
                player = W40KDHOwlTraversal.ReadPlayer(bytes);
                Assert.True(progress.MatchesDecisions(player.Investigations));
                var result = player.Investigations.Cases.Single(c => c.Blueprint == owner);
                Assert.Equal(reopen ? "Opened" : "Closed", result.Status);
                Assert.Equal(reopen ? null : _question, result.Question);
                Assert.Equal(answer, result.Answer);
            }
        }
    }
}
