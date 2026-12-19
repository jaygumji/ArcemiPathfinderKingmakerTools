using Arcemi.Models;
using Arcemi.Models.Warhammer40KDarkHeresy;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace Arcemi.Tests
{
    public class DarkHeresyDifficultyTests
    {
        [Theory]
        [InlineData("invalid")]
        [InlineData("{}")]
        [InlineData("""{"List":{"settings.difficulty.game-difficulty":"Unknown"}}""")]
        [InlineData("""{"List":{"settings.difficulty.game-difficulty":"Normal","settings.difficulty.game-difficulty":"Hard"}}""")]
        public void UnsupportedSettingsRemainUntouched(string json)
        {
            Assert.Null(W40KDHDifficulty.Parse(Encoding.UTF8.GetBytes(json)));
        }

        [Theory]
        [InlineData("Story", true, "Reduced", "Story", 30, 0, -15, -30, 1, 1, -2, -1)]
        [InlineData("Casual", true, "Reduced", "Story", 0, 0, 0, 0, 0, 0, 0, 0)]
        [InlineData("Normal", true, "Standard", "Normal", 10, 0, 0, -15, 0, 1, -1, 0)]
        [InlineData("Daring", false, "Standard", "Daring", 0, 0, 0, 0, 0, 0, 0, 0)]
        [InlineData("Core", false, "Enlarged", "Daring", 0, 0, 0, 0, 0, 0, 0, 0)]
        [InlineData("Hard", false, "Enlarged", "Hard", -10, 0, 10, 15, -1, -1, 1, 1)]
        [InlineData("Unfair", false, "Enlarged", "Unfair", 0, 3, 0, 0, 0, 0, 0, 0)]
        public void PresetUpdatesAllSettingsAndSupportsIndividualOverrides(string name, bool respec, string capacity,
            string enemy, int skill, int movement, int dodge, int enemySkill, int partyGain, int partyLoss, int enemyGain, int enemyLoss)
        {
            const string prefix = "settings.difficulty.";
            var expected = new JsonObject {
                [prefix + "game-difficulty"] = name == "Core" ? "Custom" : name,
                [prefix + "only-one-save"] = true,
                [prefix + "respec-allowed"] = respec,
                [prefix + "combat-encounters-capacity"] = capacity,
                [prefix + "enemy-durability"] = enemy,
                [prefix + "enemy-damage"] = enemy,
                [prefix + "skill-check-modifier"] = skill,
                [prefix + "enemy-movement-points"] = movement,
                [prefix + "enemy-dodge-modifier"] = dodge,
                [prefix + "enemy-skill-modifier"] = enemySkill,
                [prefix + "party-positive-morale-change-modifier"] = partyGain,
                [prefix + "party-negative-morale-change-modifier"] = partyLoss,
                [prefix + "enemy-positive-morale-change-modifier"] = enemyGain,
                [prefix + "enemy-negative-morale-change-modifier"] = enemyLoss,
                [prefix + "enemy-damage-modifier"] = 0,
                [prefix + "party-damage-modifier"] = 0,
                [prefix + "party-resolve-modifier"] = 0,
                ["unrelated"] = "untouched"
            };
            var initial = expected.DeepClone();
            initial[prefix + "game-difficulty"] = "Custom";
            initial[prefix + "party-resolve-modifier"] = 17;
            var difficulty = W40KDHDifficulty.Parse(Encoding.UTF8.GetBytes(new JsonObject { ["List"] = initial }.ToJsonString()));
            var fields = Assert.IsAssignableFrom<IGameDataObject>(difficulty.View.Content).Properties;
            var preset = fields.OfType<IGameDataOptions>().Single(f => f.Label == "Difficulty preset");
            var modifier = fields.OfType<IGameDataInteger>().Single(f => f.Label == "Skill check modifier");
            Assert.All(fields.OfType<IGameDataValue>().Where(f => !f.IsReadOnly), f => Assert.True(f.RefreshOnChange));
            preset.Value = "Hard";
            preset.Value = "Story";
            preset.Value = name;
            Assert.Equal(skill, modifier.Value);
            modifier.Value++;
            Assert.Equal("Custom", preset.Value);
            modifier.Value = skill;
            Assert.Equal(name == "Core" ? "Custom" : name, preset.Value);
            var changes = new Dictionary<string, byte[]>();
            difficulty.StageChanges(changes);
            Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(changes["settings.json"])["List"]));
            preset.Value = "Custom";
            Assert.Equal(skill, modifier.Value);
            Assert.Equal("Custom", preset.Value);
        }

        [Fact]
        public void CustomSettingsPreserveUnknownFieldsAndRestoreOriginalBytes()
        {
            byte[] original = """
                {"List":{
                    "settings.difficulty.game-difficulty":"Normal",
                    "settings.difficulty.respec-allowed":false,
                    "settings.difficulty.only-one-save":true,
                    "settings.difficulty.enemy-skill-modifier":0,
                    "settings.difficulty.enemy-damage":"Normal",
                    "settings.difficulty.enemy-durability":"Future",
                    "settings.difficulty.party-resolve-modifier":"bad",
                    "extra":[1,true]
                }, "version":3}
                """u8.ToArray();
            var difficulty = W40KDHDifficulty.Parse(original);
            var fields = Assert.IsAssignableFrom<IGameDataObject>(difficulty.View.Content).Properties;
            var damage = Assert.Single(fields.OfType<IGameDataOptions>());
            var skill = Assert.Single(fields.OfType<IGameDataInteger>());
            var respec = Assert.Single(fields.OfType<IGameDataBoolean>(), f => !f.IsReadOnly);
            Assert.True(Assert.Single(fields.OfType<IGameDataBoolean>(), f => f.IsReadOnly).Value);
            var changes = new Dictionary<string, byte[]>();
            damage.Value = "Invalid";
            skill.Value = -5;
            skill.Value = 0;
            difficulty.StageChanges(changes);
            Assert.Empty(changes);
            damage.Value = "Hard";
            skill.Value = -7;
            respec.Value = true;
            difficulty.StageChanges(changes);
            var expected = JsonNode.Parse(original);
            var list = expected["List"];
            list["settings.difficulty.game-difficulty"] = "Custom";
            list["settings.difficulty.enemy-damage"] = "Hard";
            list["settings.difficulty.enemy-skill-modifier"] = -7;
            list["settings.difficulty.respec-allowed"] = true;
            Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(changes["settings.json"])));
            difficulty.AcceptChanges();
            changes.Clear();
            difficulty.StageChanges(changes);
            Assert.Empty(changes);
            Assert.Empty(fields.OfType<IGameDataAction>());
            damage.Value = "Normal";
            skill.Value = 0;
            respec.Value = false;
            difficulty.StageChanges(changes);
            Assert.Equal(original, changes["settings.json"]);
        }
    }
}
