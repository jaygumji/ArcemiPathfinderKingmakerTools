using Arcemi.Models;
using Arcemi.Models.Warhammer40KDarkHeresy;
using System;
using System.IO;
using System.Linq;
using Xunit;

namespace Arcemi.Tests
{
    public class DarkHeresyAdvancementTests
    {
        [Theory]
        [InlineData("23921e40f1954693ae36538629767030", 5)]
        [InlineData("963d7ad946374a9c9033d853091ed55e", 10)]
        public void AggregatePreservesExistingRanksOnUndo(string id, int step)
        {
            var definition = W40KDHAdvancementCatalog.Find(id);
            bool removed = false;
            var first = new W40KDHAdvancementStat(id, definition, 3, 10);
            var second = new W40KDHAdvancementStat(id, definition, 2, 20, trim: value => removed = value);
            var extra = new W40KDHAdvancementStat(id, definition, 0, null, canGrant: true);
            var bonus = new W40KDHAdvancementBonus([first, second, extra]);
            Assert.Equal(5 * step, bonus.Value);
            Assert.Null(bonus.Maximum);
            Assert.False(bonus.TrySetValue(step - 1));
            Assert.False(bonus.TrySetValue(7 * step + 1));
            Assert.True(bonus.TrySetValue(10 * step));
            Assert.Equal((4, 4, 2), (first.Rank, second.Rank, extra.Rank));
            bonus.Value = step;
            Assert.True(removed);
            Assert.False(extra.NeedsInsertion);
            bonus.Value = 5 * step;
            Assert.False(removed);
            Assert.Equal((3, 2, 0), (first.Rank, second.Rank, extra.Rank));
            Assert.False(first.HasChanged || second.HasChanged || extra.HasChanged);
        }

        [Fact]
        public void AdditionalAthleticsContributesToTheTotalWithoutChangingItsRank()
        {
            const string id = "f53f3695352f4a25968ee22fc00eaed8";
            const string alternate = "7ebcd4987ba9414bb191e5639a464bf7";
            var definition = W40KDHAdvancementCatalog.Find(id);
            var regular = new W40KDHAdvancementStat(id, definition, 4, 10);
            var fixedBonus = new W40KDHAdvancementStat(alternate, W40KDHAdvancementCatalog.Find(alternate), 1, 20);
            var extra = new W40KDHAdvancementStat(id, definition, 0, null, canGrant: true);
            var bonus = new W40KDHAdvancementBonus([regular, fixedBonus, extra]);
            Assert.Equal(50, bonus.Value);
            bonus.Value = 70;
            Assert.Equal((4, 1, 2), (regular.Rank, fixedBonus.Rank, extra.Rank));
            Assert.False(bonus.TrySetValue(10));
            Assert.Equal(70, bonus.Value);
        }

        [Fact]
        public void MultipleAdvancementsRoundTripAcrossIncreasesAndReductions()
        {
            string path = Environment.GetEnvironmentVariable("ARCEMI_DARK_HERESY_ETUDES_SAVE");
            if (!File.Exists(path)) {
                return;
            }
            var directory = Directory.CreateTempSubdirectory();
            try {
                string raised = Path.Combine(directory.FullName, "raised.zks");
                string changed = Path.Combine(directory.FullName, "changed.zks");
                string restored = Path.Combine(directory.FullName, "restored.zks");
                using var original = new SaveGameDocument(path);
                Stat(original, "Strength").Value = 50;
                Stat(original, "Awareness").Value = 100;
                original.Save(raised, null);
                using var edited = new SaveGameDocument(raised);
                Check(edited, "Strength", 50, 4, 4, 2);
                Check(edited, "Awareness", 100, 4, 4, 2);
                Stat(edited, "Strength").Value = 5;
                Stat(edited, "Awareness").Value = 130;
                edited.Save(changed, null);
                using var reduced = new SaveGameDocument(changed);
                Check(reduced, "Strength", 5, 1);
                Check(reduced, "Awareness", 130, 4, 4, 4, 1);
                Stat(edited, "Strength").Value = 50;
                Stat(edited, "Awareness").Value = 100;
                edited.Save(restored, null);
                using var reopened = new SaveGameDocument(restored);
                Check(reopened, "Strength", 50, 4, 4, 2);
                Check(reopened, "Awareness", 100, 4, 4, 2);
            }
            finally {
                directory.Delete(true);
            }

            static IGameUnitStatsEntry Stat(SaveGameDocument doc, string name) =>
                Assert.Single(doc.Game.MainCharacter.Stats.Groupings.SelectMany(g => g), s => s.Name == name);

            static void Check(SaveGameDocument doc, string name, int expected, params int[] ranks)
            {
                Assert.Equal(expected, Stat(doc, name).Value);
                Assert.Equal(ranks, doc.Game.MainCharacter.Feats
                    .Where(f => W40KDHAdvancementCatalog.Find(f.Blueprint)?.Name == name).Select(f => f.Rank));
            }
        }

        [Fact]
        public void LoreImperiumBlueprintIsAnAdditionalAthleticsBonus()
        {
            const string alternate = "7ebcd4987ba9414bb191e5639a464bf7";
            var definition = W40KDHAdvancementCatalog.Find(alternate);
            var stat = new W40KDHAdvancementStat(alternate, definition, 1, 42);
            Assert.Equal("Athletics (additional)", stat.Name);
            Assert.Equal(10, stat.Value);
            Assert.True(stat.IsReadOnly);
            var standard = Assert.Single(W40KDHAdvancementCatalog.Grants, entry => entry.Value.Name == "Athletics");
            Assert.Equal("f53f3695352f4a25968ee22fc00eaed8", standard.Key);
            Assert.Equal(4, standard.Value.MaximumRank);
            Assert.DoesNotContain(W40KDHAdvancementCatalog.Grants, entry => entry.Key == alternate);
        }
    }
}
