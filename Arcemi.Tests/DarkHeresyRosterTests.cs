using Arcemi.Models;
using Arcemi.Models.Warhammer40KDarkHeresy;
using Newtonsoft.Json.Linq;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Xunit;

namespace Arcemi.Tests
{
    public class DarkHeresyRosterTests
    {
        [Fact]
        public void SquadReferencesRequireCompleteUniqueDirectRecords()
        {
            var schema = new Dictionary<string, OwlWritableType> {
                ["list"] = new(50, []),
                ["unit"] = new(51, [0])
            };
            var writer = new W40KDHOwlObjectWriter(schema, []);
            const string first = "11111111111111111111111111111111";
            const string second = "22222222222222222222222222222222";
            byte[] Reference(string id) => writer.Object("unit", W40KDHOwlWriter.EncodeString(id));
            var payload = writer.List("list", Reference(first), Reference(second));
            var range = new OwlFieldRange(0, 1, payload.Length);
            Assert.Equal(new[] { first, second }, W40KDHPartyList.Read(payload, range, 51).Ids);
            Assert.Null(W40KDHPartyList.Read(payload.AsSpan(0, payload.Length - 1), range, 51));
            Assert.Null(W40KDHPartyList.Read(writer.List("list", Reference(first), Reference(first)), range, 51));
            Assert.Null(W40KDHPartyList.Read(payload, range, 52));
            payload[11] = 1;
            Assert.Null(W40KDHPartyList.Read(payload, range, 51));
            BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(7), int.MaxValue);
            Assert.Null(W40KDHPartyList.Read(payload, range, 51));
        }

        [Fact]
        public void RosterSwapsKeepThePlayerPortraitsAndPartyLocksAndRestoreOriginalEntries()
        {
            string path = Environment.GetEnvironmentVariable("ARCEMI_DARK_HERESY_ETUDES_SAVE");
            if (!File.Exists(path)) {
                return;
            }
            var directory = Directory.CreateTempSubdirectory();
            try {
                using var document = new SaveGameDocument(path);
                var game = Assert.IsType<W40KDHGameAccessor>(document.Game);
                var roster = Assert.IsType<W40KDHRoster>(game.Player.Roster);
                var section = game.Party.Data.Properties.OfType<GameDataDisclosure>().Single(d => d.Label == "Companion roster");
                var fields = Assert.IsAssignableFrom<IGameDataObject>(section.Content).Properties;
                var rows = fields.OfType<IGameDataRowList>().Single().Entries;
                IGameDataOptions Choice(string name) => rows.Single(r => r.Name == name).Properties.OfType<IGameDataOptions>().Single();

                string[] initial = roster.Squad.ToArray();
                var locked = Choice("Cogg");
                Assert.True(locked.IsReadOnly);
                locked.Value = "Remote";
                Assert.Equal(initial, roster.Squad);
                var former = Choice("Iraidis");
                Assert.Equal("ExCompanion", former.Value);
                var epione = game.Characters.Single(u => u.Name == "Epione Spes");
                var id = game.Characters.Single(u => u.Name == "Iraidis").UniqueId;
                int index = Array.IndexOf(initial, epione.UniqueId);
                former.Value = former.Options.Single(o => o.Name == "Replace Epione Spes").Id;
                Assert.Equal(id, roster.Squad[index]);
                Assert.Equal("Remote", Choice("Epione Spes").Value);
                Assert.False(epione.Companion.IsInParty);
                Assert.Equal(initial[0], roster.Squad[0]);

                void Verify(string name)
                {
                    string target = Path.Combine(directory.FullName, name + ".zks");
                    document.Save(target, null);
                    using var reopened = new SaveGameDocument(target);
                    var other = Assert.IsType<W40KDHGameAccessor>(reopened.Game);
                    Assert.Equal(roster.Squad, other.Player.Roster.Squad);
                    var portraits = (JArray)reopened.Header.GetAccessor().UnderlyingObject["PartyPortraits"];
                    Assert.Equal(roster.Squad.Select(key => other.Characters.Single(u => u.UniqueId == key).Portrait.Blueprint),
                        portraits.Select(p => (string)p["m_Blueprint"]));
                    foreach (var unit in other.OwlParty.Data.Units.Where(u => u.EntityId == epione.UniqueId || u.EntityId == id)) {
                        Assert.Equal(roster.State(game.OwlParty.Data.Units.Single(u => u.EntityId == unit.EntityId)), unit.CompanionState);
                        Assert.Equal(unit.IsInParty, unit.InGame?.Value);
                    }
                }

                Verify("swap");
                Assert.Empty(fields.OfType<IGameDataAction>());
                Choice("Epione Spes").Value = "swap:" + id;
                former.Value = "ExCompanion";
                Assert.Equal(initial, roster.Squad);
                Verify("undo");
                using var source = ZipFile.OpenRead(path);
                using var restored = ZipFile.OpenRead(Path.Combine(directory.FullName, "undo.zks"));
                foreach (var entry in source.Entries) {
                    Assert.Equal(Read(entry), Read(restored.GetEntry(entry.FullName)));
                }
                former.Value = "swap:" + epione.UniqueId;
                former.Value = "Remote";
                Verify("reserve");
                Choice("Epione Spes").Value = "InParty";
                Verify("return");
            }
            finally {
                directory.Delete(true);
            }
        }

        private static byte[] Read(ZipArchiveEntry entry)
        {
            using var stream = entry.Open();
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            return buffer.ToArray();
        }
    }
}
