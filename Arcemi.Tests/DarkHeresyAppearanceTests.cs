using Arcemi.Models;
using Arcemi.Models.Warhammer40KDarkHeresy;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Arcemi.Tests
{
    public class DarkHeresyAppearanceTests
    {
        [Fact]
        public void GenderAndVisibilityRoundTripWithRenameAndRestore()
        {
            string path = Environment.GetEnvironmentVariable("ARCEMI_DARK_HERESY_ETUDES_SAVE");
            if (!File.Exists(path)) {
                return;
            }
            var directory = Directory.CreateTempSubdirectory();
            try {
                using var document = new SaveGameDocument(path);
                var player = document.Game.MainCharacter;
                var fields = Assert.Single(player.Sections, s => s.Name == "Appearance").Properties;
                var gender = Assert.Single(fields.OfType<IGameDataOptions>(), f => f.Label == "Gender");
                var original = player.CustomName;
                player.CustomName = "Appearance test";
                gender.Value = gender.Value == "Male" ? "Female" : "Male";
                var switches = fields.OfType<IGameDataBoolean>().ToArray();
                Assert.Equal(7, switches.Length);
                foreach (var toggle in switches) {
                    toggle.Value = !toggle.Value;
                }

                string target = Path.Combine(directory.FullName, "appearance.zks");
                document.Save(target, null);
                using var reopened = new SaveGameDocument(target);
                Assert.Equal(player.CustomName, reopened.Game.MainCharacter.CustomName);
                var saved = reopened.Game.MainCharacter.Sections.Single(s => s.Name == "Appearance").Properties;
                Assert.Equal(gender.Value, saved.OfType<IGameDataOptions>().Single(f => f.Label == "Gender").Value);
                Assert.Equal(switches.Select(f => f.Value), saved.OfType<IGameDataBoolean>().Select(f => f.Value));
                player.CustomName = original;
                Assert.Empty(fields.OfType<IGameDataAction>());
                gender.Value = gender.Value == "Male" ? "Female" : "Male";
                foreach (var toggle in switches) {
                    toggle.Value = !toggle.Value;
                }
                string restored = Path.Combine(directory.FullName, "restored.zks");
                document.Save(restored, null);
                Assert.Equal(PartyBytes(path), PartyBytes(restored));
            }
            finally {
                directory.Delete(true);
            }
        }

        [Fact]
        public async Task BuiltInPortraitAndVoiceChangesPreserveOtherCharacters()
        {
            string path = Environment.GetEnvironmentVariable("ARCEMI_DARK_HERESY_ETUDES_SAVE");
            string folder = Environment.GetEnvironmentVariable("ARCEMI_DARK_HERESY_GAME");
            if (!File.Exists(path) || !Directory.Exists(folder)) {
                return;
            }
            var game = GameDefinition.Warhammer40K_DarkHeresy;
            var provider = new W40KDHBlueprintProvider();
            await provider.SetupAsync(new BlueprintProviderSetupArgs(game, Path.GetTempPath(), folder));
            using var resources = new GameResources(game, provider);
            using var document = new SaveGameDocument(path);
            var bytes = PartyBytes(path);
            var party = W40KDHOwlTraversal.ReadParty(bytes);
            var references = W40KDHOwlWriter.IndexReferences(bytes, party.Scene);
            var header = document.Header.GetAccessor().UnderlyingObject["PartyPortraits"];
            var originalHeader = header.DeepClone();
            var main = party.Units.Single(u => u.IsMainCharacter);
            var companion = party.Units.First(u => u.IsCompanion && u.IsInParty && u.PortraitBlueprint == null);
            var edits = new Dictionary<W40KDHParsedUnitStats, W40KDHAppearance>();
            var ids = provider.Portraits.Except(header.Select(p => (string)p["m_Blueprint"])).Take(2).ToArray();
            foreach (var unit in new[] { main, companion }) {
                var appearance = new W40KDHAppearance(unit, resources, document.Header, bytes, party.WritableFeatureTypes, references);
                Assert.True(appearance.CanSet);
                string id = ids[edits.Count];
                Assert.False(appearance.CanSelect(new Portrait(id, null, PortraitCategory.Custom, isCustom: true)));
                Assert.False(appearance.CanSelect(new Portrait(unit.UnitBlueprint, null, PortraitCategory.Others)));
                appearance.Set(new Portrait(id, null, PortraitCategory.Others));
                Assert.Contains(header, p => (string)p["m_Blueprint"] == id && (bool)p["m_IsMainCharacter"] == unit.IsMainCharacter);
                edits.Add(unit, appearance);
            }
            var model = edits[main].Sections.Single().Properties.OfType<IGameDataOptions>().Single(f => f.Label == "3D model gender");
            model.Value = main.ModelGender == "Male" ? "Female" : "Male";
            var preset = edits[main].Sections.Single().Properties.OfType<IGameDataOptions>().Single(f => f.Label == "Body preset");
            preset.Value = preset.Options.First(o => o.Id != preset.Value).Id;
            var voice = edits[main].Sections.Single().Properties.OfType<IGameDataOptions>().Single(f => f.Label == "Voice");
            voice.Value = voice.Options.First(o => o.Id != voice.Value).Id;
            var result = W40KDHOwlTraversal.ReadParty(W40KDHAppearance.Apply(bytes, edits));
            foreach (var unit in party.Units) {
                var saved = result.Units.Single(u => u.EntityId == unit.EntityId);
                Assert.Equal(edits.TryGetValue(unit, out var edit) ? edit.Blueprint : unit.PortraitBlueprint, saved.PortraitBlueprint);
                Assert.Equal(unit == main ? model.Value : unit.ModelGender, saved.ModelGender);
                Assert.Equal(unit.CustomGender, saved.CustomGender);
                Assert.Equal(unit == main ? preset.Value : unit.BodyPreset, saved.BodyPreset);
                Assert.Equal(unit == main ? voice.Value : unit.CustomVoice, saved.CustomVoice);
            }
            foreach (var edit in edits.Values) {
                edit.Restore();
            }
            Assert.True(JToken.DeepEquals(header, originalHeader));
            Assert.Equal(bytes, W40KDHAppearance.Apply(bytes, edits));
        }

        private static byte[] PartyBytes(string path)
        {
            using var archive = ZipFile.OpenRead(path);
            using var stream = archive.GetEntry("party.owl").Open();
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            return buffer.ToArray();
        }
    }
}
