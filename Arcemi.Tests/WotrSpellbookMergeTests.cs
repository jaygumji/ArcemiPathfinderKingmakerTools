using Arcemi.Models;
using Arcemi.Models.PathfinderWotr;
using Newtonsoft.Json.Linq;
using System.Linq;
using Xunit;

namespace Arcemi.Tests
{
    [Collection("SharedGameResources")]
    public class WotrSpellbookMergeTests
    {
        private const string Azata = "9a3b2c63afa79744cbca46bea0da9a16";
        private const string Angel = "a5a9fe8f663d701488bd1db8ea40484e";
        private const string AngelSelection = "e1fbb0e0e610a3a4d91e5e5284587939";
        private const string Target = "587066af76a74f47a904bb017697ba08";

        private static JObject Book(string id, string blueprint, bool source)
        {
            static JArray Slots() => new JArray(Enumerable.Range(0, 11).Select(_ => new JArray()));
            return new JObject {
                ["Key"] = blueprint,
                ["Value"] = new JObject {
                    ["$id"] = id, ["Blueprint"] = blueprint,
                    ["m_Type"] = source ? "StandaloneMythic" : "Normal",
                    ["m_BaseLevelInternal"] = source ? 8 : 13,
                    ["m_MythicLevelInternal"] = source ? 0 : 1,
                    ["m_KnownSpells"] = Slots(), ["m_CustomSpells"] = Slots(), ["m_SpecialSpells"] = Slots(),
                    ["m_MemorizedSpells"] = Slots(), ["m_SpecialLists"] = source ? new JArray("path-list") : new JArray()
                }
            };
        }

        private static WotrGameUnitSpellCasterModel Create(string path = Azata, bool shortcut = false)
        {
            var source = Book("10", "source", true);
            var target = Book("11", Target, false);
            var known = (JArray)source["Value"]["m_KnownSpells"][2];
            known.Add(new JObject { ["$id"] = "12", ["Blueprint"] = "song", ["IsFromMythicSpellList"] = true });
            known.Add(new JObject { ["$id"] = "13", ["Blueprint"] = "aid" });
            ((JArray)source["Value"]["m_CustomSpells"][1]).Add(new JObject {
                ["$id"] = "14", ["Blueprint"] = "custom", ["MetamagicData"] = new JObject { ["$id"] = "15", ["MetamagicMask"] = "Quicken" }
            });
            var unit = new JObject {
                ["$id"] = "1", ["Facts"] = new JObject {
                    ["$id"] = "2", ["m_Facts"] = new JArray(new JObject {
                        ["$id"] = "3", ["$type"] = FeatureFactItemModel.TypeRef, ["Blueprint"] = AngelSelection
                    })
                },
                ["Descriptor"] = new JObject {
                    ["$id"] = "4", ["m_Spellbooks"] = new JArray(target, source),
                    ["Progression"] = new JObject {
                        ["$id"] = "5", ["MythicExperience"] = 5,
                        ["Classes"] = new JArray(
                            new JObject { ["$id"] = "6", ["Level"] = 13, ["CharacterClass"] = "base", ["Spellbook"] = Target },
                            new JObject { ["$id"] = "7", ["Level"] = 2, ["CharacterClass"] = "247aa787806d5da4f89cfc3dff0b217f" },
                            new JObject { ["$id"] = "8", ["Level"] = 2, ["CharacterClass"] = path, ["Spellbook"] = "source" })
                    }
                }
            };
            if (shortcut) {
                unit["Shortcut"] = new JObject { ["$ref"] = "14" };
            }
            var refs = new References();
            refs.VisitTree(null, unit);
            return new WotrGameUnitSpellCasterModel(new UnitEntityModel(new ModelDataAccessor(unit, refs)));
        }

        private static SpellbookMergePreview Preview(IGameUnitSpellCasterModel caster, SpellbookMergeOptions options = null)
        {
            var source = caster.SpellBooks[1];
            return caster.Merger.Preview(source, Assert.Single(caster.Merger.Targets(source)), options ?? new());
        }

        [Theory]
        [InlineData(SpellLevelHandling.Original, 6, "1,2,3,4,5,6,7,8,9,10")]
        [InlineData(SpellLevelHandling.Cap, 4, "1,2,3,4,4,4,4,4,4,4")]
        [InlineData(SpellLevelHandling.Proportional, 6, "1,2,2,3,3,4,5,5,6,6")]
        [InlineData(SpellLevelHandling.Proportional, 4, "1,1,2,2,2,3,3,4,4,4")]
        [InlineData(SpellLevelHandling.InaccessibleOnly, 6, "1,2,3,4,5,6,5,5,6,6")]
        public void MapAngelLevels(SpellLevelHandling handling, int maximum, string expected)
        {
            var map = SpellLevelMapping.Create(10, maximum, new(Handling: handling));
            Assert.True(map.IsValid);
            Assert.Equal(0, map.Destination(0));
            Assert.Equal(expected, string.Join(",", Enumerable.Range(1, 10).Select(map.Destination)));
        }

        [Theory]
        [InlineData(7, 4, SpellLevelHandling.Proportional)]
        [InlineData(10, 6, SpellLevelHandling.Proportional)]
        [InlineData(7, 7, SpellLevelHandling.Original)]
        [InlineData(5, 6, SpellLevelHandling.Original)]
        public void DefaultOnlyCompressesLongerLists(int source, int target, SpellLevelHandling expected)
        {
            var map = SpellLevelMapping.Create(source, target, new());
            Assert.Equal(expected, map.Handling);
            Assert.Equal(System.Math.Min(source, target), map.Destination(source));
        }

        [Fact]
        public void CustomMappingPreservesTheConfirmedPreviewAndRequiresOneValidDestinationPerLevel()
        {
            var original = SpellLevelMapping.Create(7, 4, new());
            var custom = SpellLevelMapping.Create(7, 4, new(Handling: SpellLevelHandling.Custom,
                CustomLevels: original.CustomDefaults().SetItem(6, 2)));
            Assert.True(custom.IsValid);
            Assert.Equal(2, custom.Destination(7));
            Assert.Equal(4, original.Destination(7));
            Assert.False((custom with { CustomLevels = custom.CustomLevels.RemoveAt(0) }).IsValid);
            Assert.False((custom with { CustomLevels = custom.CustomLevels.SetItem(0, 0) }).IsValid);
            Assert.False((custom with { CustomLevels = custom.CustomLevels.SetItem(0, 5) }).IsValid);
        }

        [Fact]
        public void MissingProgressionKeepsExistingMergeAndBlocksExplicitScaling()
        {
            var caster = Create();
            var fallback = Preview(caster);
            Assert.Null(fallback.Levels);
            Assert.Null(fallback.Blocker);
            Assert.NotNull(fallback.Warning);
            var scaled = Preview(caster, new(Handling: SpellLevelHandling.Proportional));
            Assert.NotNull(scaled.Blocker);
            Assert.NotNull(caster.Merger.Merge(scaled));
            Assert.Equal(2, caster.SpellBooks.Count);
        }

        [Theory]
        [InlineData(Azata, "Azata")]
        [InlineData(Angel, "Angel")]
        public void MergeUsesEarnedRanksAndRetainsSpellReferences(string path, string name)
        {
            var caster = Create(path, true);
            var preview = Preview(caster);
            Assert.Equal(SpellbookCompatibility.Tested, preview.Compatibility);
            Assert.Equal(17, preview.CasterLevel);
            Assert.Equal(4, preview.MythicLevel);
            Assert.Null(caster.Merger.Merge(preview));
            var book = Assert.Single(caster.SpellBooks);
            Assert.Equal(name, caster.Merger.MergedPath(book));
            Assert.Equal(17, caster.Merger.CasterLevel(book));
            Assert.Equal("Mythic", book.Type);
            Assert.Equal("path-list", Assert.Single(book.SpecialLists));
            Assert.Equal(2, book.KnownSpells[2].Count);
            Assert.Single(book.CustomSpells[1]);
            var data = caster.Ref.GetAccessor().UnderlyingObject;
            var moved = data["Descriptor"]["m_Spellbooks"][0]["Value"]["m_CustomSpells"][1][0];
            Assert.Equal((string)data["Shortcut"]["$ref"], (string)moved["$id"]);
            Assert.Equal("Quicken", (string)moved["MetamagicData"]["MetamagicMask"]);
            Assert.Equal(Target, (string)data["Descriptor"]["Progression"]["Classes"][2]["Spellbook"]);
            Assert.Equal(path == Angel ? Target : null, (string)data["Facts"]["m_Facts"][0]["Param"]?["Blueprint"]);
            Assert.NotNull(caster.Merger.Merge(preview));
            Assert.Empty(caster.Merger.Targets(book));
        }

        [Fact]
        public void SkippingOptionalTransfersKeepsOnlyMythicSpells()
        {
            var caster = Create();
            var preview = Preview(caster, new(false, false));
            Assert.Equal(1, preview.MythicSpells);
            Assert.Equal(0, preview.CustomSpells);
            Assert.Null(caster.Merger.Merge(preview));
            var book = Assert.Single(caster.SpellBooks);
            Assert.Equal("song", Assert.Single(book.KnownSpells[2]).Blueprint);
            Assert.Empty(book.CustomSpells[1]);
        }

        [Fact]
        public void DiscardingReferencedSpellIsBlockedWithoutChangingTheSave()
        {
            var caster = Create(shortcut: true);
            var data = caster.Ref.GetAccessor().UnderlyingObject;
            var before = data.DeepClone();
            var preview = Preview(caster, new(TransferCustom: false));
            Assert.NotNull(preview.Blocker);
            Assert.NotNull(caster.Merger.Merge(preview));
            Assert.True(JToken.DeepEquals(before, data));
        }

        [Fact]
        public void PreviewMustBeConfirmedAgainAfterLevelChange()
        {
            var caster = Create();
            var preview = Preview(caster);
            preview.Target.Level++;
            Assert.NotNull(caster.Merger.Merge(preview));
            Assert.Equal(2, caster.SpellBooks.Count);
            Assert.Equal("Normal", preview.Target.Type);
        }

        [Fact]
        public void TricksterActionRefreshesBooksAndCannotAddDuplicates()
        {
            var caster = Create();
            caster.AddSpellbook.Invoke();
            Assert.False(caster.AddSpellbook.IsEnabled);
            caster.AddSpellbook.Invoke();
            Assert.Equal(3, caster.SpellBooks.Count);
            Assert.Single(caster.Merger.Targets(caster.SpellBooks[1]));
        }
    }
}
