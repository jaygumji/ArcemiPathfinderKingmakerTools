using Arcemi.Models;
using Arcemi.Models.Warhammer40KDarkHeresy;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Xunit;

namespace Arcemi.Tests
{
    public class DarkHeresyDecisionsTests
    {
        private static byte[] Action(string name)
        {
            string tag = "$" + name + "$" + Guid.NewGuid().ToString("N");
            return [.. new byte[16], (byte)tag.Length, .. Encoding.ASCII.GetBytes(tag)];
        }

        private static byte[] Shift(int axis, int points) => [
            .. Action("AddAlignmentRank"), .. Action("PlayerCharacter"),
            .. BitConverter.GetBytes(axis), .. BitConverter.GetBytes(points)
        ];

        private static W40KDHStateGroup Selected(string key) =>
            new("Selected answers", new Dictionary<string, string> { [key] = "Selected" }, true);

        [Fact]
        public void ReadsMultipleShiftsAndSignedReputationButSkipsConditionalAndTruncatedActions()
        {
            var decisions = new W40KDHDecisions();
            var provider = new W40KDHBlueprintProvider();
            decisions.ReadAnswer("first", [.. Shift(4, 1), .. Shift(8, 3), .. Action("AddReputation"),
                .. BitConverter.GetBytes(4), .. BitConverter.GetBytes(1), .. Action("IntConstant"), .. BitConverter.GetBytes(-5)]);
            var result = decisions.Create([Selected("first")], provider);
            var choice = Assert.Single(Assert.Single(result.Properties.OfType<IGameDataChecklist>()).Items);
            Assert.Equal("Monodominance +1 · Torian +3 · Astra Militarum · Fear -5", choice.Detail);
            decisions.ReadAnswer("branch", [.. Action("Conditional"), .. Shift(2, 1)]);
            decisions.ReadAnswer("partial", Shift(1, 2)[..^1]);
            foreach (string key in new[] { "branch", "partial" }) {
                Assert.Empty(decisions.Create([Selected(key)], provider).Properties.OfType<IGameDataChecklist>());
            }
        }

        [Fact]
        public void NeutralAnswerCanRevealAlternativesOnlyForAShownList()
        {
            string neutral = Guid.NewGuid().ToString("N");
            string alternative = Guid.NewGuid().ToString("N");
            var decisions = new W40KDHDecisions();
            var provider = new W40KDHBlueprintProvider();
            provider.SetEntries(new[] { neutral, alternative }.Select(id => new BlueprintMetadataEntry {
                Name = "Answer", Guid = id, TypeFullName = "Kingmaker.DialogSystem.Blueprints.BlueprintAnswer"
            }).ToArray());
            decisions.ReadAnswer(alternative, Shift(1, 4));
            decisions.ReadList("group", [.. new byte[29], .. BitConverter.GetBytes(2),
                .. Encoding.ASCII.GetBytes($" {neutral} {alternative}")], provider);
            Assert.Empty(decisions.Create([Selected(neutral)], provider).Properties.OfType<GameDataDisclosure>());
            var shown = new W40KDHStateGroup("Answer lists", new Dictionary<string, string> { ["group"] = "Shown" }, true);
            var result = decisions.Create([Selected(neutral), shown], provider);
            var disclosure = Assert.Single(result.Properties.OfType<GameDataDisclosure>());
            var content = Assert.IsAssignableFrom<IGameDataObject>(disclosure.Content);
            var rows = Assert.Single(content.Properties.OfType<IGameDataChecklist>()).Items;
            Assert.Equal("Selected", rows[0].Status);
            Assert.Equal("Xenophilia +4", rows[1].Detail);
        }

        [Fact]
        public void SelectedAnswerDoesNotImplySparedOutcome()
        {
            var decisions = new W40KDHDecisions();
            var etudes = new W40KDHEtudes(null, new Dictionary<string, string>());
            var guide = decisions.Outcomes([
                new("Selected answers", new Dictionary<string, string> { ["d639b6535ff646599577d133e0d7b238"] = "Selected" }, true)
            ], new W40KDHBlueprintProvider(), etudes);
            var pages = Assert.Single(guide.Properties.OfType<IGameDataTabs>()).Pages;
            var rows = Assert.Single(pages[0].Properties.OfType<IGameDataChecklist>()).Items;
            Assert.Equal("Selected", rows[0].Status);
            Assert.Equal("Not recorded", rows[1].Status);
        }

        [Fact]
        public void CompanionRosterIsIndependentOfDialogueAndRomanceGroups()
        {
            var party = new W40KDHPartyData([new W40KDHParsedUnitStats {
                UnitBlueprint = "95109c09e28a430f9fb37b3de8a9aac4", CompanionState = "InParty", CharacterLevel = 2
            }], null, null, null, 0);
            var player = new W40KDHPlayerData(null, null, null, null, null, null, null, null, null, [], null, null, [
                new("Dialogs", new Dictionary<string, string> { ["749b0d377edf489d9f554fc585a7f5cb"] = "Shown" }, true),
                new("Etudes", new Dictionary<string, string> { ["Spy_Romance"] = "Started" }, false)
            ]);
            var guide = W40KDHCompanionGuide.Create(player, party, new W40KDHBlueprintProvider());
            var entries = Assert.Single(guide.Properties.OfType<IGameDataTabs>()).Pages.Skip(1).ToList();
            Assert.Equal(3, entries.Count);
            Assert.Equal("In party · Level 2", entries.Single(e => e.Name == "Saro").Properties.OfType<IGameDataMessage>().First().Text);
            Assert.Equal("No roster entry", entries.Single(e => e.Name == "Haymar Devos").Properties.OfType<IGameDataMessage>().First().Text);
            Assert.DoesNotContain(entries, e => e.Name.Contains("Touma"));
        }
    }
}
