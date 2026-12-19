using Arcemi.Models;
using Arcemi.Models.Warhammer40KDarkHeresy;
using System;
using System.IO;
using System.Linq;
using Xunit;

namespace Arcemi.Tests
{
    public class DarkHeresyHealthTests
    {
        [Fact]
        public void HealthPreservesFractionAndRejectsInvalidEdits()
        {
            const float missing = 0.123456f;
            var stat = new W40KDHHealthStat(missing, 0);
            Assert.Equal(88, stat.Value);
            Assert.False(stat.TrySetValue(-1));
            Assert.False(stat.TrySetValue(101));
            Assert.False(stat.HasChanged);
            Assert.True(stat.TrySetValue(100));
            Assert.Equal(0f, stat.Missing);
            Assert.Throws<InvalidDataException>(() => stat.WriteTo(new byte[4]));
            stat.AcceptChanges();
            Assert.False(stat.HasChanged);
            stat.Value = 88;
            Assert.True(stat.HasChanged);
            Assert.Equal(missing, stat.Missing);
            Assert.Equal(99, new W40KDHHealthStat(0.001f, 0).Value);
            Assert.False(new W40KDHHealthStat(missing, null).TrySetValue(50));
            Assert.False(new W40KDHHealthStat(1.1f, 0).TrySetValue(50));
        }

        [Theory]
        [InlineData(0, 88, false, "Permanent")]
        [InlineData(5, 2, false, "3 rounds remaining")]
        [InlineData(5, 4, false, "1 round remaining")]
        [InlineData(5, 6, false, "0 rounds remaining")]
        [InlineData(5, 2, true, "Expired")]
        [InlineData(null, null, false, null)]
        public void BuffReportsSavedRounds(int? duration, int? round, bool expired, string expected)
        {
            var buff = new W40KDHBuffEntry("Effect", "id", false, new W40KDHBuffState(2, duration, round, expired, true));
            Assert.Equal(expected, buff.DurationText);
            Assert.Equal("Rank 2 · Suppressed", buff.Details);
            Assert.True(buff.IsReadOnly);
        }

        [Fact]
        public void PartyHealthRoundTripsAndRestoresWithoutChangingOtherUnits()
        {
            string path = Environment.GetEnvironmentVariable("ARCEMI_DARK_HERESY_ETUDES_SAVE");
            if (string.IsNullOrWhiteSpace(path)) {
                return;
            }
            var directory = Directory.CreateTempSubdirectory();
            try {
                using var document = new SaveGameDocument(path);
                var game = Assert.IsType<W40KDHGameAccessor>(document.Game);
                var original = game.OwlParty.Data.Units.ToDictionary(u => u.EntityId, u => u.MissingHpFraction);
                var companion = game.OwlParty.Data.Units.First(u => u.IsCompanion && u.HealthOffset.HasValue);
                var unit = game.Characters.Single(u => u.UniqueId == companion.EntityId);
                var health = unit.Stats.Groupings.SelectMany(group => group).Single(stat => stat.Name == "Health %");
                int initial = health.Value;
                health.Value = initial == 73 ? 40 : 73;
                string target = Path.Combine(directory.FullName, "edited.zks");
                document.Save(target, null);
                using var edited = new SaveGameDocument(target);
                var party = Assert.IsType<W40KDHGameAccessor>(edited.Game).OwlParty.Data;
                Assert.Equal(original.Count, party.Units.Count);
                Assert.Contains(party.Units, u => u.EntityId == unit.UniqueId);
                foreach (var other in party.Units) {
                    Assert.Equal(other.EntityId == unit.UniqueId ? (100 - health.Value) / 100f : original[other.EntityId],
                        other.MissingHpFraction);
                }
                health.Value = initial;
                string restored = Path.Combine(directory.FullName, "restored.zks");
                document.Save(restored, null);
                using var reopened = new SaveGameDocument(restored);
                foreach (var other in Assert.IsType<W40KDHGameAccessor>(reopened.Game).OwlParty.Data.Units) {
                    Assert.Equal(original[other.EntityId], other.MissingHpFraction);
                }
            }
            finally {
                directory.Delete(true);
            }
        }
    }
}
