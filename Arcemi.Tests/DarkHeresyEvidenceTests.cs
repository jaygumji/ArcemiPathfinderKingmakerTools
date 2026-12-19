using Arcemi.Models;
using Arcemi.Models.Warhammer40KDarkHeresy;
using System;
using System.IO;
using System.Text;
using Xunit;

namespace Arcemi.Tests
{
    public class DarkHeresyEvidenceTests
    {
        [Fact]
        public void DiscoveryPreservesObservationAndVisibilityAndValidatesOriginalBytes()
        {
            var clue = new W40KDHEvidence(new(true, 0), new(true, 1), new(true, 2));
            clue.CheckDependencies(new([], [], []), null, "clue");
            clue.SetFound(false);
            Assert.Equal("Not found", clue.Status);
            Assert.Throws<InvalidOperationException>(() => clue.SetObserved(false));
            Assert.Throws<InvalidDataException>(() => clue.WriteTo([0, 1, 1]));
            byte[] player = [1, 1, 1];
            clue.WriteTo(player);
            Assert.Equal(new byte[] { 0, 1, 1 }, player);
            clue.SetFound(true);
            Assert.Equal("Observed", clue.Status);
            Assert.False(clue.HasChanges);
        }

        [Fact]
        public void MadeConclusionsRequireVerifiedIndependentEvidenceForRemoval()
        {
            string inquiry = Guid.NewGuid().ToString("N");
            string note = Guid.NewGuid().ToString("N");
            string conclusion = Guid.NewGuid().ToString("N");
            var catalogue = new W40KDHCaseCatalogue([
                new BlueprintMetadataEntry { Guid = inquiry, TypeFullName = W40KDHCaseCatalogue.Prefix + "BlueprintCase" },
                new BlueprintMetadataEntry { Guid = note, TypeFullName = W40KDHCaseCatalogue.Prefix + "BlueprintClueAddendum" },
                new BlueprintMetadataEntry { Guid = conclusion, TypeFullName = W40KDHCaseCatalogue.Prefix + "BlueprintConclusion" }
            ]);
            var saved = new W40KDHInvestigations([], [], [new(conclusion, "Made", null, null, null, true)]);
            var evidence = new W40KDHEvidence(new(true, 0), new(false, 1), null);
            Assert.Throws<InvalidOperationException>(() => evidence.SetObserved(true));
            evidence.CheckDependencies(saved, catalogue, note);
            Assert.False(evidence.CanRemove);
            byte[] header = [.. new byte[26], 32, .. Encoding.ASCII.GetBytes(inquiry), .. new byte[6]];
            catalogue.Read(note, [.. header, 1, 0, 0, 0, 32, .. Encoding.ASCII.GetBytes(conclusion)], null);
            Assert.Equal(conclusion, Assert.Single(catalogue.PossibleConclusions(note)));
            evidence.CheckDependencies(saved, catalogue, note);
            Assert.Throws<InvalidOperationException>(() => evidence.SetFound(false));
            catalogue.Read(note, [.. header, 0, 0, 0, 0], null);
            evidence.CheckDependencies(saved, catalogue, note);
            Assert.True(evidence.CanRemove);
            evidence.CheckDependencies(saved with { ConclusionsVerified = false }, catalogue, note);
            Assert.False(evidence.CanRemove);
        }
    }
}
