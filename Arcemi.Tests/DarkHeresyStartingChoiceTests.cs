using Arcemi.Models;
using Arcemi.Models.Warhammer40KDarkHeresy;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Xunit;

namespace Arcemi.Tests
{
    public class DarkHeresyStartingChoiceTests
    {
        private readonly string _original = Guid.NewGuid().ToString("N");
        private readonly string _replacement = Guid.NewGuid().ToString("N");
        private readonly string _path = Guid.NewGuid().ToString("N");
        private readonly string _selection = Guid.NewGuid().ToString("N");

        private W40KDHBlueprintProvider Provider()
        {
            var provider = new W40KDHBlueprintProvider();
            provider.SetEntries([
                new() { Guid = _original, Name = "A", TypeFullName = W40KDHOwlFeatureWriter.FeatureBlueprintType },
                new() { Guid = _replacement, Name = "B", TypeFullName = W40KDHOwlFeatureWriter.FeatureBlueprintType },
                new() { Guid = _selection, Name = "Player_CharGen_HomeworldSelection", TypeFullName = W40KDHCreationCatalogue.SelectionType }
            ]);
            byte[] selection = new byte[145];
            selection[30] = selection[67] = 36;
            selection[104] = 32;
            selection[137] = 6;
            selection[141] = 1;
            provider.Creation.Read(_selection, W40KDHCreationCatalogue.SelectionType, selection);
            byte[] component = [.. new Guid("00cc9fe0-a3f8-4bc1-8117-64509b4282aa").ToByteArray(), 58,
                .. Encoding.ASCII.GetBytes("$AddFeaturesToLevelUp$" + Guid.NewGuid().ToString("D")), .. new byte[6],
                6, 0, 0, 0, 2, 0, 0, 0, 32, .. Encoding.ASCII.GetBytes(_original), 32, .. Encoding.ASCII.GetBytes(_replacement)];
            provider.Creation.Read(_path, W40KDHCreationCatalogue.OriginType, component);
            return provider;
        }

        private static readonly OwlRecordList Records = new(new(0, 0, 100), new(0, 0, 100), 1);
        private static readonly Dictionary<string, OwlWritableType> Types = new() {
            [W40KDHOwlFeatureWriter.FeatureBlueprintType] = new(57, [0])
        };

        private static W40KDHChoiceReferences Index(byte[] bytes, params W40KDHParsedUnitStats[] units)
        {
            var scene = new OwlFieldRange(0, 0, bytes.Length);
            return new(new(units, null, scene, Types, 58), bytes, W40KDHOwlWriter.IndexReferences(bytes, scene));
        }

        private (byte[] Party, W40KDHParsedUnitStats Unit) Unit()
        {
            byte[] party = [2, 77, 12, 0, 0, 57, 0, 0, 36, 12, 0, 1, 32, .. Encoding.ASCII.GetBytes(_original),
                1, 77, 12, 0, 0, 1, 77, 12, 0, 0];
            var unit = new W40KDHParsedUnitStats { IsMainCharacter = true };
            unit.ProgressionSelections.Add(new() {
                FeatureBlueprint = _original, IsFeatureFact = true, SingleSource = true, ActiveFactRankOffset = 1,
                Rank = 1, Record = new(Records, 0, 50, "fact", new(0, 0, 45))
            });
            unit.ProgressionSelections.Add(new() {
                Level = 0, FeatureBlueprint = _original, Rank = 1, FeatureReference = 50,
                PathBlueprint = _path, SelectionBlueprint = _selection
            });
            return (party, unit);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void CompanionPresetMatchesOnlyDirectGrantsAndKeepsActivationIndependent(bool inherited)
        {
            string component = "$AddFacts$" + Guid.NewGuid().ToString("D");
            byte[] Header(string type, string name)
            {
                byte[] label = [(byte)name.Length, .. Encoding.ASCII.GetBytes(name)];
                byte[] source = inherited ? [32, .. Encoding.ASCII.GetBytes(_selection), .. label] : new byte[2];
                return [.. new Guid(type).ToByteArray(), .. label, .. new byte[4], .. source];
            }
            byte[] blueprint = [
                .. new byte[16], 32, .. Encoding.ASCII.GetBytes(_selection), .. new byte[4], 2, 0, 0, 0,
                .. Header("d79ad4ed064aa4f43ace0e9c238fb9b9", component),
                1, 0, 0, 0, 32, .. Encoding.ASCII.GetBytes(_original), .. new byte[8],
                .. Header("e85c079c48fe4978beddcb7b61475362", "$ApplyCareerPath$" + Guid.NewGuid().ToString("D")),
                32, .. Encoding.ASCII.GetBytes(_path), 3, 0, 0, 0
            ];
            Assert.Null(W40KDHCompanionPreset.Read(blueprint.AsSpan(0, blueprint.Length - 1)));
            var provider = Provider();
            provider.Presets.Read(new() { Guid = _selection, Name = "Example_FeatureList" }, blueprint);
            provider.Presets.Read(new() { Guid = _original, Name = "ExampleCompanion_Occupation_Feature" }, []);
            provider.Presets.Read(new() { Guid = _replacement, Name = "Noble_Occupation_Feature" }, []);
            var (party, unit) = Unit();
            unit.IsMainCharacter = false;
            unit.CompanionState = "InParty";
            unit.ProgressionSelections.Clear();
            unit.ProgressionSelections.Add(new() {
                IsFeatureFact = true, FeatureBlueprint = _selection, FactId = "parent", ActiveFlag = new(true, 50), Rank = 1
            });
            W40KDHParsedProgressionSelection Child(string source) => new() {
                FeatureBlueprint = _original, IsFeatureFact = true, SingleSource = true, ActiveFactRankOffset = 1,
                Rank = 1, Record = new(Records, 0, 50, "fact", new(0, 0, 45)), ParentFactId = source, GrantComponent = component
            };
            unit.ProgressionSelections.Add(Child("other"));
            provider.Presets.Match(unit);
            Assert.Null(unit.Preset);
            unit.ProgressionSelections[1] = Child("parent");
            provider.Presets.Match(unit);
            Assert.Equal(3, unit.Preset.Layout.Ranks);
            Assert.Equal(_path, unit.Preset.Layout.Career);
            party = party[..51];
            var model = new W40KDHProgressionModel(unit, provider, true, [], Index(party, unit));
            var choice = Assert.Single(model.Selections);
            Assert.Equal("Preset · Occupation", choice.OverviewLabel);
            Assert.False(choice.IsCreation);
            choice.Feature = _replacement;
            var edited = party.ToArray();
            model.WriteTo(edited);
            Assert.Equal(_replacement, Encoding.ASCII.GetString(edited, 13, 32));
            Assert.Equal(1, edited[50]);
            model.AcceptChanges();
            Assert.False(model.HasChanges);
            unit.Preset.Active = false;
            Assert.True(model.HasChanges);
            edited = party.ToArray();
            model.WriteTo(edited);
            Assert.Equal(0, edited[50]);
            Assert.All(unit.ProgressionSelections, f => Assert.True(f.IsFeatureFact));
        }

        [Fact]
        public void RollbackFollowsGrantedDescendantsAndRemovesLostPrerequisitesUntilUndo()
        {
            var (party, unit) = Unit();
            var provider = Provider();
            unit.ProgressionSelections[0].FactId = "root";
            unit.ProgressionSelections.Add(new() {
                IsFeatureFact = true, Sources = [new(null, null, null, "root", 0, 0)], FactId = "child", FeatureBlueprint = "passive", ActiveFactRankOffset = 2
            });
            unit.ProgressionSelections.Add(new() {
                IsFeatureFact = true, Sources = [new(null, null, null, "child", 0, 0)], FactId = "grandchild", FeatureBlueprint = "nested", ActiveFactRankOffset = 3
            });
            unit.FactStatuses.Add(new("Abilities", "linked", true, null, "grandchild", null, null));
            unit.FactStatuses.Add(new("Abilities", "inactive", false, null, "child", null, null));
            unit.FactStatuses.Add(new("Abilities", "unrelated", true, null, "other", null, null));
            var prerequisite = new byte[254];
            prerequisite[30] = prerequisite[67] = 36;
            prerequisite[104] = 32;
            prerequisite[141] = prerequisite[149] = 1;
            "$PrerequisiteFact$"u8.CopyTo(prerequisite.AsSpan(170));
            prerequisite[221] = 32;
            Encoding.ASCII.GetBytes(_original, prerequisite.AsSpan(222));
            provider.Creation.Read("nestedChoice", W40KDHCreationCatalogue.SelectionType, prerequisite);
            unit.ProgressionSelections.Add(new() {
                FeatureBlueprint = "dependent", Level = 0, Rank = 1, SelectionBlueprint = "nestedChoice"
            });
            var model = new W40KDHProgressionModel(unit, provider, true, [], Index(party, unit));
            var choices = model.Selections.ToArray();
            Assert.Null(model.Reset);
            choices[0].Feature = _replacement;
            Assert.Contains("child", model.Reset.RemovedFacts);
            Assert.Contains("grandchild", model.Reset.RemovedFacts);
            Assert.True(model.Reset.Removes(unit.ProgressionSelections.Last()));
            Assert.Contains("requires", choices[1].EditNote);
            choices[0].Feature = _original;
            Assert.Null(model.Reset);
            Assert.False(model.HasChanges);
        }

        [Theory]
        [InlineData(2, 1)]
        [InlineData(3, 2)]
        public void RemovingStartingGrantRollsBackOnlyAffectedLevels(int dependentLevel, int expected)
        {
            var (party, unit) = Unit();
            var provider = Provider();
            unit.CharacterLevel = 3;
            unit.Experience = new(4200, 0);
            unit.ProgressionSelections[0].FactId = "origin";
            byte[] selection = new byte[254];
            selection[30] = selection[67] = 36;
            selection[104] = 32;
            selection[141] = selection[149] = 1;
            "$PrerequisiteFact$"u8.CopyTo(selection.AsSpan(170));
            selection[221] = 32;
            Encoding.ASCII.GetBytes(_original, selection.AsSpan(222));
            provider.Creation.Read("requiresOrigin", W40KDHCreationCatalogue.SelectionType, selection);
            for (int level = 1; level <= 3; level++) {
                string id = Guid.NewGuid().ToString("N");
                unit.ProgressionSelections.Add(new() {
                    IsFeatureFact = true, SingleSource = true, Rank = 1, FactId = $"rank{level}",
                    FeatureBlueprint = id, Sources = [new(_path, level, 1, null, 0, 0)]
                });
                unit.ProgressionSelections.Add(new() {
                    Level = level, Rank = 1, PathBlueprint = _path, FeatureBlueprint = id,
                    SelectionBlueprint = level == dependentLevel ? "requiresOrigin" : "other"
                });
            }
            var model = new W40KDHProgressionModel(unit, provider, true, [], Index(party, unit));
            var choice = model.Selections.First();
            choice.Feature = _replacement;
            Assert.Equal(expected, model.CurrentLevel);
            Assert.Equal(4200, model.Experience);
            Assert.Equal(3 - expected, model.Reset.RemovedFacts.Count);
            Assert.DoesNotContain("rank1", model.Reset.RemovedFacts);
            Assert.Equal(expected + 1, model.Selections.Count(s => s.ShowInOverview));
            choice.Feature = choice.OriginalFeature;
            Assert.Equal(3, model.CurrentLevel);
            Assert.Null(model.Reset);
        }

        [Fact]
        public void ChangingParentRefreshesOptionsAndPreservesCurrentValueAndUndo()
        {
            var (party, unit) = Unit();
            var provider = Provider();
            string child = Guid.NewGuid().ToString("N");
            string extra = Guid.NewGuid().ToString("N");
            var second = party.ToArray();
            second[1] = second[46] = second[51] = 78;
            Encoding.ASCII.GetBytes(child, second.AsSpan(13));
            party = [.. party, .. second];
            unit.ProgressionSelections.Add(new() {
                FeatureBlueprint = child, IsFeatureFact = true, SingleSource = true, ActiveFactRankOffset = 56,
                Rank = 1, Record = new(Records, 55, 105, "second", new(54, 55, 45))
            });
            unit.ProgressionSelections.Add(new() {
                Level = 3, FeatureBlueprint = child, Rank = 1, FeatureReference = 105,
                PathBlueprint = _path, SelectionBlueprint = _selection
            });
            provider.SetEntries([
                new() { Guid = _original, Name = "A", TypeFullName = W40KDHOwlFeatureWriter.FeatureBlueprintType },
                new() { Guid = _replacement, Name = "B", TypeFullName = W40KDHOwlFeatureWriter.FeatureBlueprintType },
                new() { Guid = child, Name = "Child", TypeFullName = W40KDHOwlFeatureWriter.FeatureBlueprintType },
                new() { Guid = extra, Name = "Extra", TypeFullName = W40KDHOwlFeatureWriter.FeatureBlueprintType }
            ]);
            byte[] component = [.. new Guid("00cc9fe0-a3f8-4bc1-8117-64509b4282aa").ToByteArray(), 58,
                .. Encoding.ASCII.GetBytes("$AddFeaturesToLevelUp$" + Guid.NewGuid().ToString("D")), .. new byte[6],
                6, 0, 0, 0, 1, 0, 0, 0, 32, .. Encoding.ASCII.GetBytes(extra)];
            provider.Creation.Read(_replacement, W40KDHOwlFeatureWriter.FeatureBlueprintType, component);
            Encoding.ASCII.GetBytes(child, component.AsSpan(component.Length - 32));
            provider.Creation.Read(_path, W40KDHCreationCatalogue.OriginType, component);
            var model = new W40KDHProgressionModel(unit, provider, true, [], Index(party, unit));
            var parent = model.Selections.First();
            var choice = model.Selections.Last();
            Assert.DoesNotContain(choice.Options, o => o.Id == extra);
            parent.Feature = _replacement;
            Assert.DoesNotContain(parent.Options, o => o.Id == extra);
            Assert.Contains(choice.Options, o => o.Id == extra);
            choice.Feature = extra;
            parent.Feature = _original;
            Assert.Contains(choice.Options, o => o.Id == extra);
            choice.Feature = child;
            Assert.DoesNotContain(choice.Options, o => o.Id == extra);
            Assert.False(model.HasChanges);
        }

        [Fact]
        public void LaterGrantUsesAnIndependentInlineSourceAndUpdatesEnclosingLengths()
        {
            var bytes = new byte[81];
            var scene = new OwlFieldRange(0, 1, 80);
            var records = new OwlRecordList(new(2, 3, 78), new(4, 5, 76), 2);
            var unit = new W40KDHParsedUnitStats { EntityId = "owner" };
            var party = new W40KDHPartyData([unit], null, scene, Types, 58);
            bytes[16] = 9;
            bytes[18] = 5;
            bytes[19] = 1;
            bytes[20] = 11;
            bytes[30] = 1;
            bytes[31] = 12;
            var fact = new W40KDHParsedProgressionSelection {
                FactId = "ability", SingleSource = true, GrantField = new(18, 19, 5), SourceRange = new(16, 17, 9),
                Record = new(records, 16, 28, "ability", null)
            };
            var grant = new W40KDHParsedProgressionSelection {
                FeatureBlueprint = _replacement, Record = new(records, 29, 40, "grant", new(29, 30, 5))
            };
            var writer = new W40KDHGrantWriter(bytes, party);
            writer.Redirect(unit, fact, grant);
            var result = writer.Apply();
            Assert.Equal(121, result.Length);
            Assert.Equal(120, result[0]);
            Assert.Equal(118, result[2]);
            Assert.Equal(116, result[4]);
            Assert.Equal(49, result[16]);
            Assert.Equal(45, result[18]);
            Assert.Equal(2, result[19]);
            Assert.Equal(_replacement, Encoding.ASCII.GetString(result, 32, 32));
            Assert.Equal(bytes[24..], result[64..]);
            unit.ProgressionSelections.Add(fact);
            Assert.Throws<InvalidDataException>(() => writer.Verify(party));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void CareerEditSplitsSharedReferencesAndRestoresOriginalPath(bool changeOwner)
        {
            var provider = Provider();
            provider.SetEntries([
                new() { Guid = _original, Name = "First", TypeFullName = W40KDHCreationCatalogue.CareerType },
                new() { Guid = _replacement, Name = "Second", TypeFullName = W40KDHCreationCatalogue.CareerType }
            ]);
            provider.Creation.RegisterOrigin(new() { Guid = _selection, Name = "Player_CharGen_CareerSelection" });
            provider.Creation.RegisterOrigin(new() { Guid = _path, Name = "Player_CharGen_CareerPath" });
            foreach (string id in new[] { _original, _replacement }) {
                byte[] ranks = [25, 0, 0, 0, 1, 0, 0, 0, 32, .. Encoding.ASCII.GetBytes(id), .. new byte[196]];
                provider.Creation.ReadCareer(id, ranks[..^1]);
                Assert.Null(provider.Creation.Career(id));
                provider.Creation.ReadCareer(id, ranks);
            }
            byte[] bytes = [2, 77, 12, 0, 0, 58, 0, 0, 36, 12, 0, 1, 32, .. Encoding.ASCII.GetBytes(_original),
                1, 77, 12, 0, 0, 5, 1, 77, 12, 0, 0, 1, 77, 12, 0, 0];
            W40KDHParsedUnitStats Character(int start, int end)
            {
                var unit = new W40KDHParsedUnitStats { CompanionState = "InParty", CharacterLevel = 3 };
                unit.ProgressionSelections.Add(new() {
                    IsFeatureFact = true, FeatureBlueprint = _original, Rank = 3, ActiveFactRankOffset = 1,
                    FactId = "path", Record = new(Records, start, end, "path", new(Math.Max(0, start - 1), start, end - start))
                });
                unit.ProgressionSelections.Add(new() {
                    FeatureBlueprint = _selection, PathBlueprint = _original, PathReference = end, Level = 2, Rank = 1
                });
                return unit;
            }
            var owner = Character(0, 45);
            var companion = Character(51, 56);
            var types = new Dictionary<string, OwlWritableType>(Types) { [W40KDHCreationCatalogue.CareerType] = new(58, [0]) };
            var scene = new OwlFieldRange(0, 0, bytes.Length);
            var index = new W40KDHChoiceReferences(new([owner, companion], null, scene, types, 59), bytes,
                W40KDHOwlWriter.IndexReferences(bytes, scene));
            var selected = changeOwner ? owner : companion;
            var other = changeOwner ? companion : owner;
            var model = new W40KDHProgressionModel(selected, provider, true, [], index);
            var career = Assert.Single(model.Selections.OfType<W40KDHCareerChoice>());
            career.Feature = _replacement;
            Assert.True(model.HasChanges);
            Assert.True(index.HasEdits);
            Assert.Equal(_replacement, selected.ProgressionSelections[1].PathBlueprint);
            Assert.Equal(_original, other.ProgressionSelections[1].PathBlueprint);
            Assert.Equal(1, model.CurrentLevel);
            Assert.Equal(_replacement, Assert.Single(model.Reset.StartingFeatures));
            var edits = new Dictionary<OwlRecordList, OwlListEdit>();
            index.Stage(bytes, new(types, bytes), edits);
            var written = W40KDHOwlWriter.ApplyEdits(bytes, edits[Records].Changes);
            Assert.Equal(changeOwner ? _replacement : _original, Encoding.ASCII.GetString(written, 13, 32));
            Assert.Equal(changeOwner ? _original : _replacement, Encoding.ASCII.GetString(written, 64, 32));
            Assert.Equal(45, written[50]);
            Assert.Equal(written[52..56], written[97..101]);
            career.Feature = _original;
            Assert.False(index.HasEdits);
            Assert.False(model.HasChanges);
        }

        [Fact]
        public void CareerRowsShowSavedPathRankAndFollowSelectedFeature()
        {
            var (party, unit) = Unit();
            var provider = Provider();
            provider.SetEntries([
                new() { Guid = _path, Name = "Example_CareerPath", TypeFullName = "Kingmaker.UnitLogic.Progression.Paths.BlueprintCareerPath" },
                new() { Guid = _original, Name = "A", TypeFullName = W40KDHOwlFeatureWriter.FeatureBlueprintType },
                new() { Guid = _replacement, Name = "B", TypeFullName = W40KDHOwlFeatureWriter.FeatureBlueprintType }
            ]);
            unit.ProgressionSelections[1].Level = 2;
            unit.ProgressionSelections[0] = new() {
                FeatureBlueprint = _original, IsFeatureFact = true, SingleSource = true, ActiveFactRankOffset = 1,
                PathBlueprint = _path, PathRank = 2, Rank = 1, Record = unit.ProgressionSelections[0].Record
            };
            unit.ProgressionSelections.Add(new() {
                IsFeatureFact = true, FeatureBlueprint = _path, Rank = 3, ActiveFactRankOffset = 3
            });
            var model = new W40KDHProgressionModel(unit, provider, true, [], Index(party, unit));
            var group = Assert.Single(model.Data.Properties.OfType<IGameDataObject>());
            Assert.Contains("rank 3", group.Name);
            var row = Assert.Single(group.Properties.OfType<IGameDataText>());
            Assert.Equal("Rank 2 · selection", row.Label);
            Assert.True(row.IsReadOnly);
            Assert.Single(model.Selections).Feature = _replacement;
            Assert.Equal("B", row.Value);
        }

        [Fact]
        public void ReplacesLinkedFeatureAndSupportsRepeatedSaveAndUndo()
        {
            var (party, unit) = Unit();
            var model = new W40KDHProgressionModel(unit, Provider(), true, [], Index(party, unit));
            var choice = Assert.Single(model.Selections);
            Assert.Equal("Homeworld", choice.Name);
            Assert.False(choice.IsReadOnly);
            choice.Feature = Guid.NewGuid().ToString("N");
            Assert.False(model.HasChanges);
            choice.Feature = _replacement;
            Assert.True(model.HasChanges);
            Assert.All(unit.ProgressionSelections, s => Assert.Equal(_replacement, s.FeatureBlueprint));
            var edited = party.ToArray();
            model.WriteTo(edited);
            Assert.Equal(_replacement, Encoding.ASCII.GetString(edited, 13, 32));
            Assert.Equal(party[45..], edited[45..]);
            model.AcceptChanges();
            Assert.False(model.HasChanges);
            var repeated = party.ToArray();
            model.WriteTo(repeated);
            Assert.Equal(edited, repeated);
            Assert.Throws<InvalidDataException>(() => model.WriteTo(edited));
            choice.Feature = choice.OriginalFeature;
            Assert.True(model.HasChanges);
            var restored = party.ToArray();
            model.WriteTo(restored);
            Assert.Equal(party, restored);
        }

        [Fact]
        public void SharedReferencesAndUnsupportedSavesCannotChangeStartingFeatures()
        {
            var (party, unit) = Unit();
            W40KDHStartingChoice Choice(byte[] bytes, bool writable) =>
                new(unit, unit.ProgressionSelections.Last(), Provider(), writable, Index(bytes, unit));
            Assert.True(Choice(party, false).IsReadOnly);
            Assert.True(Choice(party[..49], true).IsReadOnly);
            var shared = Choice([.. party, .. party[50..]], true);
            Assert.True(shared.IsReadOnly);
            shared.Feature = _replacement;
            Assert.Equal(_original, shared.Feature);
            unit.IsMainCharacter = false;
            Assert.True(Choice(party, true).IsReadOnly);
        }

        [Fact]
        public void CompanionChoicesSwapTogetherAndRestoreAllOriginalFeatures()
        {
            var (first, unit) = Unit();
            byte[] second = first.ToArray();
            second[1] = second[46] = second[51] = 78;
            Encoding.ASCII.GetBytes(_replacement, second.AsSpan(13));
            byte[] party = [.. first, .. second];
            unit.IsMainCharacter = false;
            unit.CompanionState = "InParty";
            unit.ProgressionSelections[1].Level = 2;
            unit.ProgressionSelections.Add(new() {
                FeatureBlueprint = _replacement, IsFeatureFact = true, SingleSource = true, ActiveFactRankOffset = 56,
                Rank = 1, Record = new(Records, 55, 105, "second", new(54, 55, 45))
            });
            unit.ProgressionSelections.Add(new() {
                Level = 3, FeatureBlueprint = _replacement, Rank = 1, FeatureReference = 105,
                PathBlueprint = _path, SelectionBlueprint = _selection
            });
            var model = new W40KDHProgressionModel(unit, Provider(), true, [], Index(party, unit));
            var choices = model.Selections.ToArray();
            Assert.All(choices, c => {
                Assert.False(c.IsCreation);
                Assert.True(c.ShowInOverview);
                Assert.False(c.IsReadOnly);
            });
            Assert.Contains("swap", choices[0].Options.Single(o => o.Id == _replacement).Name);
            choices[0].Feature = _replacement;
            Assert.Equal(_original, choices[1].Feature);
            byte[] edited = party.ToArray();
            model.WriteTo(edited);
            Assert.Equal(_replacement, Encoding.ASCII.GetString(edited, 13, 32));
            Assert.Equal(_original, Encoding.ASCII.GetString(edited, 68, 32));
            choices[0].Feature = _original;
            Assert.False(model.HasChanges);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void SharedDefinitionIsSplitWithoutChangingTheOtherCharacter(bool editOwner)
        {
            var (original, owner) = Unit();
            var companion = new W40KDHParsedUnitStats { CompanionState = "InParty" };
            byte[] party = [.. original, 5, .. original[50..], .. original[50..], .. original[50..]];
            companion.ProgressionSelections.Add(new() {
                FeatureBlueprint = _original, IsFeatureFact = true, SingleSource = true, ActiveFactRankOffset = 57,
                Rank = 1, Record = new(Records, 55, 66, "second", new(55, 56, 5))
            });
            companion.ProgressionSelections.Add(new() {
                Level = 3, FeatureBlueprint = _original, Rank = 1, FeatureReference = 66,
                PathBlueprint = _path, SelectionBlueprint = _selection
            });
            var index = Index(party, owner, companion);
            var model = new W40KDHProgressionModel(editOwner ? owner : companion, Provider(), true, [], index);
            var choice = Assert.Single(model.Selections);
            choice.Feature = _replacement;
            Assert.True(index.HasEdits);
            var edited = party.ToArray();
            model.WriteTo(edited);
            var edits = new Dictionary<OwlRecordList, OwlListEdit>();
            index.Stage(edited, new W40KDHOwlFeatureWriter(Types, party), edits);
            edited = W40KDHOwlWriter.ApplyEdits(edited, edits[Records].Changes);
            Assert.Equal(editOwner ? _replacement : _original, Encoding.ASCII.GetString(edited, 13, 32));
            Assert.Equal(editOwner ? _original : _replacement, Encoding.ASCII.GetString(edited, 69, 32));
            Assert.Equal(45, edited[55]);
            uint id = BinaryPrimitives.ReadUInt32LittleEndian(edited.AsSpan(57));
            Assert.NotEqual(BinaryPrimitives.ReadUInt32LittleEndian(edited.AsSpan(1)), id);
            Assert.Equal(id, BinaryPrimitives.ReadUInt32LittleEndian(edited.AsSpan(102)));
            Assert.Equal(id, BinaryPrimitives.ReadUInt32LittleEndian(edited.AsSpan(107)));
            choice.Feature = _original;
            Assert.False(index.HasEdits);
        }

        [Theory]
        [InlineData(2)]
        [InlineData(1)]
        public async System.Threading.Tasks.Task BetaPartyDowngradeKeepsExperienceAndEarlierChoices(int level)
        {
            string path = Environment.GetEnvironmentVariable("ARCEMI_DARK_HERESY_ETUDES_SAVE");
            string game = Environment.GetEnvironmentVariable("ARCEMI_DARK_HERESY_GAME");
            if (!File.Exists(path) || !Directory.Exists(game)) {
                return;
            }
            var provider = new W40KDHBlueprintProvider();
            await provider.SetupAsync(new BlueprintProviderSetupArgs(GameDefinition.Warhammer40K_DarkHeresy, Path.GetTempPath(), game));
            using var archive = ZipFile.OpenRead(path);
            using var stream = archive.GetEntry("party.owl").Open();
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            var bytes = buffer.ToArray();
            var party = W40KDHOwlTraversal.ReadParty(bytes);
            var references = new W40KDHChoiceReferences(party, bytes, W40KDHOwlWriter.IndexReferences(bytes, party.Scene));
            var plans = new Dictionary<string, W40KDHProgressionReset>();
            foreach (var unit in party.Units.Where(u => (u.IsMainCharacter || u.IsCompanion) && u.CharacterLevel > level)) {
                var model = new W40KDHProgressionModel(unit, provider, true, [], references);
                if (model.IsLevelReadOnly) {
                    continue;
                }
                int opening = model.CurrentLevel;
                model.CurrentLevel = 0;
                Assert.Equal(opening, model.CurrentLevel);
                model.CurrentLevel = level;
                Assert.True(model.HasChanges);
                Assert.Equal(level, model.CurrentLevel);
                model.CurrentLevel = opening;
                Assert.False(model.HasChanges);
                Assert.Null(model.Reset);
                model.CurrentLevel = level;
                plans.Add(unit.EntityId, model.Reset);
            }
            Assert.NotEmpty(plans);
            var result = W40KDHOwlTraversal.ReadParty(new W40KDHResetWriter(bytes, party).Apply(plans));
            foreach (var unit in party.Units.Where(u => plans.ContainsKey(u.EntityId))) {
                var after = result.Units.Single(u => u.EntityId == unit.EntityId);
                Assert.Equal(level, after.CharacterLevel);
                Assert.Equal(unit.Experience?.Value, after.Experience?.Value);
                Assert.Equal(unit.ProgressionSelections.Where(s => !s.IsFeatureFact && s.Level <= level).Select(s => s.FeatureBlueprint),
                    after.ProgressionSelections.Where(s => !s.IsFeatureFact).Select(s => s.FeatureBlueprint));
            }
        }

        [Fact]
        public async System.Threading.Tasks.Task BetaPartyCareerResetPreservesExperienceAndOtherCharacters()
        {
            string path = Environment.GetEnvironmentVariable("ARCEMI_DARK_HERESY_ETUDES_SAVE");
            string game = Environment.GetEnvironmentVariable("ARCEMI_DARK_HERESY_GAME");
            if (!File.Exists(path) || !Directory.Exists(game)) {
                return;
            }
            var provider = new W40KDHBlueprintProvider();
            await provider.SetupAsync(new BlueprintProviderSetupArgs(GameDefinition.Warhammer40K_DarkHeresy, Path.GetTempPath(), game));
            using var archive = ZipFile.OpenRead(path);
            using var stream = archive.GetEntry("party.owl").Open();
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            var bytes = buffer.ToArray();
            var party = W40KDHOwlTraversal.ReadParty(bytes);
            var main = party.Units.Single(u => u.IsMainCharacter);
            var references = new W40KDHChoiceReferences(party, bytes, W40KDHOwlWriter.IndexReferences(bytes, party.Scene));
            var model = new W40KDHProgressionModel(main, provider, true, [], references);
            var career = Assert.Single(model.Selections.OfType<W40KDHCareerChoice>());
            career.Feature = career.Options.First(o => o.Id != career.OriginalFeature).Id;
            var edits = new Dictionary<OwlRecordList, OwlListEdit>();
            references.Stage(bytes, new(party.WritableFeatureTypes, bytes), edits);
            var staged = W40KDHOwlFeatureWriter.Apply(bytes, party.Scene, edits, new());
            var writer = new W40KDHResetWriter(staged, W40KDHOwlTraversal.ReadParty(staged));
            var result = W40KDHOwlTraversal.ReadParty(writer.Apply(new() { [main.EntityId] = model.Reset }));
            var player = result.Units.Single(u => u.IsMainCharacter);
            Assert.Equal(1, player.CharacterLevel);
            Assert.Equal(main.Experience?.Value, player.Experience?.Value);
            Assert.DoesNotContain(player.ProgressionSelections, s => !s.IsFeatureFact && s.Level > 1);
            Assert.All(model.Reset.StartingFeatures, id => Assert.Contains(player.ProgressionSelections,
                f => f.IsFeatureFact && f.FeatureBlueprint == id && f.ActiveFactRankOffset.HasValue));
            foreach (var companion in party.Units.Where(u => u.IsCompanion && !u.IsMainCharacter)) {
                var reopened = result.Units.Single(u => u.EntityId == companion.EntityId);
                Assert.Equal(companion.CharacterLevel, reopened.CharacterLevel);
                Assert.Equal(companion.ProgressionSelections.Select(Key), reopened.ProgressionSelections.Select(Key));
            }

            static (string, string, int) Key(W40KDHParsedProgressionSelection f) => (f.FeatureBlueprint, f.PathBlueprint, f.Rank);
        }

        [Fact]
        public void BetaCreationSelectionsResolveBothPathAndSelectionOnThePlayer()
        {
            string path = Environment.GetEnvironmentVariable("ARCEMI_DARK_HERESY_ETUDES_SAVE");
            if (string.IsNullOrWhiteSpace(path)) {
                return;
            }
            using var archive = ZipFile.OpenRead(path);
            using var stream = archive.GetEntry("party.owl").Open();
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            var party = W40KDHOwlTraversal.ReadParty(buffer.ToArray());
            var main = party.Units.Single(u => u.IsMainCharacter);
            var choices = main.ProgressionSelections.Where(s => !s.IsFeatureFact && s.Level == 0).ToArray();
            Assert.NotEmpty(choices);
            Assert.All(choices, choice => {
                Assert.True(Guid.TryParseExact(choice.PathBlueprint, "N", out _));
                Assert.True(Guid.TryParseExact(choice.SelectionBlueprint, "N", out _));
                Assert.Contains(main.ProgressionSelections, f => f.IsFeatureFact && f.FeatureBlueprint == choice.FeatureBlueprint);
            });
        }
    }
}
