using Arcemi.Models;
using Newtonsoft.Json.Linq;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Xunit;

namespace Arcemi.Tests.W40KRT
{
    public class RogueTraderProgressionTests
    {
        [Fact]
        public void ChangingStarterChoicesRollsBackTheirGrantsAndKeepsIndependentAbilities()
        {
            const string origin = "45181a40472441a8904a5282f83693f4";
            const string priest = "d840a5dc947546e0b4ac939287191fd8";
            const string psyker = "1518d1434ed646039215da3fdda6b096";
            const string soldier = "567936698f674003bba05fa02e7130ae";
            const string soldierPath = "06f4f78a9c1a472b85cd79a9a142153d";
            const string soldierAscension = "7354c0ae9bf84c49adf82f95c05d4d5c";
            const string operative = "81c325968f774360a61536404a57c2ec";
            const string operativePath = "1529e5a0e7844bf3bb8d0cc0501264d4";
            const string warHymnFeat = "33638b28fa5e49748f4a7a5eed5ec035";
            const string warHymnAbility = "c647c1c4a1a14c9cb31217ee439164ff";
            using var file = new RogueTraderSave(new JArray(
                Choice(origin, 0, "ff001e095e7240ac99b40ceb2bdadf0a", priest),
                Choice(origin, 0, "f889a299ac7746cfb9b59438fc79018e", soldier),
                Choice(soldierPath, 2, "choice-one", "skill", 1),
                Choice(soldierPath, 2, "choice-two", "skill", 2)), new JArray(
                Feature(priest, "priest"),
                Feature(warHymnFeat, "hymn-feat", Grant("priest")),
                Ability(warHymnAbility, "hymn", Grant("hymn-feat")),
                Ability("shared", "shared", Grant("hymn-feat"), Grant("other")),
                Feature(soldier, "soldier"),
                Feature(soldierPath, "path", rank: 2),
                Feature(soldierAscension, "ascension", Grant("path")),
                Feature("skill", "skill", PathSource(soldierPath, 2, 1), 2, PathSource(soldierPath, 2, 2))
            ), level: 2);

            var unit = file.Document.Game.MainCharacter;
            var occupation = unit.Progression.Selections.Single(s => s.Name == "Occupation");
            occupation.Feature = psyker;
            Assert.DoesNotContain(unit.Feats, f => f.Blueprint == priest || f.Blueprint == warHymnFeat);
            Assert.DoesNotContain(unit.Abilities, a => a.Blueprint == warHymnAbility);
            Assert.Contains(unit.Abilities, a => a.Blueprint == "shared");
            Assert.Single(unit.Progression.Selections, s => s.Name == "Sanctioned Psyker");
            occupation.Feature = priest;
            Assert.DoesNotContain(unit.Progression.Selections, s => s.Name == "Sanctioned Psyker");
            occupation.Feature = psyker;
            Assert.Single(unit.Progression.Selections, s => s.Name == "Sanctioned Psyker");

            unit.Progression.Selections.Single(s => s.Feature == soldier).Feature = operative;
            Assert.Equal(1, unit.Progression.CurrentLevel);
            Assert.Equal(500, unit.Progression.Experience);
            Assert.DoesNotContain(unit.Feats, f => new[] { soldier, soldierPath, soldierAscension, "skill" }.Contains(f.Blueprint));
            Assert.Contains(unit.Feats, f => f.Blueprint == operativePath);
            Assert.DoesNotContain(unit.Progression.Selections, s => s.Level > 1);

            using var reopened = file.Reopen();
            var facts = reopened.Game.MainCharacter.Ref.Facts.Items;
            Assert.All(facts.GroupBy(f => f.UniqueId), group => Assert.Single(group));
            Assert.Single(facts.Single(f => f.Blueprint == "shared").GetAccessor().UnderlyingObject["m_Sources"]);
        }

        [Fact]
        public void StellaKeepsHerMiraculistOriginWhenSwitchingFromAndBackToZealot()
        {
            const string chargen = "68eaf96bad9748739ca44fedc7b5c7c4";
            const string occupation = "ff001e095e7240ac99b40ceb2bdadf0a";
            const string tierOne = "f889a299ac7746cfb9b59438fc79018e";
            const string stella = "749a845097f94b0186c2a30db8ce620f";
            const string miraculist = "08082ac19aad440e846d629c2e05bc92";
            const string innate = "c00ac521d3804e03b9e97c108e572c79";
            const string zealot = "00132e45df4d459b89cf18f87d689607";
            const string path = "0c0b6f27111c43028e7d2a63da34cccd";
            const string throwFeat = "06314019c38e4cd982fa98628198b935";
            const string echo = "4ca34993d30e42589dd6a49fc33ff253";
            const string ultimate = "129cddc923af40339ed62e148387b371";
            const string ascension = "57480e07346147579f77e7056b329318";
            const string soldier = "567936698f674003bba05fa02e7130ae";
            const string throwAbility = "e68ac4d106ab4202bcc9f518cbb3b4f2";
            var originGrant = Grant("origin");
            originGrant["m_FactRef"]["EntityId"] = "companion";
            var throwGrant = Grant("throw");
            throwGrant["m_FactRef"]["EntityId"] = "companion";
            using var file = new RogueTraderSave(new JArray(
                Choice(chargen, 0, occupation, miraculist),
                Choice(chargen, 0, tierOne, zealot)),
                new JArray(Feature(miraculist, "origin"), Feature(innate, "innate", originGrant),
                    Feature(zealot, "marker"), Feature(path, "zealot", rank: 4),
                    Feature(throwFeat, "throw", PathSource(path, 1, 1)), Feature(echo, "echo", PathSource(path, 1, 1)),
                    Feature(ultimate, "ultimate", PathSource(path, 4, 1)), Feature(ascension, "ascension"),
                    Ability(throwAbility, "throw-ability", throwGrant)),
                level: 4, companion: true, blueprint: stella);

            var unit = file.Document.Game.Characters.Last();
            var origin = unit.Progression.Selections.Single(selection => selection.Name == "Occupation");
            Assert.True(origin.IsReadOnly);
            origin.Feature = "d840a5dc947546e0b4ac939287191fd8";
            Assert.Equal(miraculist, origin.Feature);

            var archetype = unit.Progression.Selections.Single(selection => selection.Feature == zealot);
            unit.Progression.CurrentLevel = 3;
            Assert.DoesNotContain(unit.Feats, feat => feat.Blueprint == ultimate);

            archetype.Feature = soldier;
            Assert.Equal(1, unit.Progression.CurrentLevel);
            Assert.Equal(500, unit.Progression.Experience);
            Assert.DoesNotContain(unit.Feats, feat => new[] { zealot, path, throwFeat, echo, ascension }.Contains(feat.Blueprint));
            Assert.DoesNotContain(unit.Abilities, ability => ability.Blueprint == throwAbility);
            Assert.Contains(unit.Feats, feat => feat.Blueprint == innate);

            archetype.Feature = zealot;
            using var reopened = file.Reopen();
            var restored = reopened.Game.Characters.Last();
            Assert.Contains(restored.Progression.Selections, selection => selection.Feature == zealot);
            foreach (var blueprint in new[] { miraculist, innate, path, throwFeat, echo, ascension }) {
                Assert.Single(restored.Feats, feat => feat.Blueprint == blueprint);
            }
        }

        [Fact]
        public void RepairEogunnPreservesOfficerAndTheExistingForgeWorldGrant()
        {
            const string eogunn = "2e5e746cc6d043ab8d395c67d07ac56b";
            const string manipulus = "b901e045ca514d53bae43f4a9ecdf0b4";
            const string analyticsPreset = "57cc775543b84400a00fce0a93681dfc";
            const string analytics = "06a6304a4bb64df39f03319ca284de40";
            const string officerPath = "33725d84e95e4323ac46d8fbf899b250";
            using var file = new RogueTraderSave(new JArray(), new JArray(
                Feature("6ba65fc6da1e40cf929d922f5b021a52", "forge"), Feature(analyticsPreset, "analytics"),
                Feature(manipulus, "occupation"), Feature(officerPath, "officer", rank: 15)),
                level: 15, companion: true, blueprint: eogunn);
            var unit = file.Document.Game.Characters.Last();
            unit.Progression.RepairSelections();
            using var reopened = file.Reopen();
            var restored = reopened.Game.Characters.Last();
            Assert.Equal(15, restored.Progression.CurrentLevel);
            var occupation = restored.Progression.Selections.Single(s => s.Name == "Occupation");
            Assert.True(occupation.IsReadOnly);
            Assert.Equal(manipulus, occupation.Feature);
            Assert.Contains("Manipulus", Assert.Single(occupation.Options).Name);
            Assert.Equal(analytics, restored.Progression.Selections.Single(s => s.Name == "Forge World").Feature);
            Assert.Contains(restored.Progression.Selections, s => s.Feature == "93d2b8c0a10d4cd0a20a897124cbf3e5");
            Assert.Single(restored.Feats, f => f.Blueprint == analyticsPreset);
            Assert.DoesNotContain(restored.Feats, f => f.Blueprint == analytics);
            Assert.Single(restored.Feats, f => f.Blueprint == manipulus);
        }

        [Theory]
        [InlineData("884b70bd817640dda143966166587b98", "fc99021ab6c74f87b1fea95f40451e53")]
        [InlineData("cabf247f1fb3494289f48a48512132f3", "fc99021ab6c74f87b1fea95f40451e53")]
        [InlineData("73c59c9ec5bd4c929be80e15d7f88c73", "903eb1ca6d81465f87f06337ccd81a6a")]
        [InlineData("c222cb0668ea49f4a9ac04de2a3e25ba", "b65508c9f2b04ce9ab389c87587d4cd7")]
        public void RepairKeepsCompanionOccupationsOutOfPlayerChoices(string blueprint, string occupation)
        {
            const string unknown = "7882e53a3f1b412989ed3e45ba1592a0";
            using var file = new RogueTraderSave(new JArray(), new JArray(Feature(occupation, "occupation")),
                level: 20, companion: true, blueprint: blueprint);
            var unit = file.Document.Game.Characters.Last();
            unit.Progression.RepairSelections();
            Assert.Contains(unit.Progression.Selections, s => s.Feature == occupation && s.IsReadOnly);
            if (blueprint == "c222cb0668ea49f4a9ac04de2a3e25ba") {
                Assert.Contains(unit.Progression.Selections, s => s.Feature == unknown && s.IsReadOnly);
            }
            using var player = new RogueTraderSave(new JArray(), new JArray(), level: 1);
            var captain = player.Document.Game.MainCharacter;
            captain.Progression.RepairSelections();
            Assert.DoesNotContain(captain.Progression.Selections.SelectMany(s => s.Options),
                option => option.Id == occupation || option.Id == unknown || option.Id == "b901e045ca514d53bae43f4a9ecdf0b4");
        }

        [Fact]
        public void RepairingStellasMissingSelectionsRestoresHerMiraculistAndZealotChoices()
        {
            const string stella = "749a845097f94b0186c2a30db8ce620f";
            const string miraculist = "08082ac19aad440e846d629c2e05bc92";
            const string zealot = "00132e45df4d459b89cf18f87d689607";
            const string path = "0c0b6f27111c43028e7d2a63da34cccd";
            using var file = new RogueTraderSave(new JArray(),
                new JArray(Feature(miraculist, "origin"), Feature(path, "zealot", rank: 4)),
                level: 4, companion: true, blueprint: stella);
            var unit = file.Document.Game.Characters.Last();
            Assert.True(unit.Progression.IsSelectionsRepairable);

            unit.Progression.RepairSelections();
            Assert.Contains(unit.Progression.Selections, selection => selection.IsReadOnly && selection.Feature == miraculist);
            Assert.Contains(unit.Progression.Selections, selection => selection.Feature == zealot);
            Assert.Equal(4, unit.Progression.CurrentLevel);
            Assert.Single(unit.Feats, feat => feat.Blueprint == miraculist);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ForgeWorldSwitchWritesAnEquippedItemAndItsEffectsAndRemovesThemOnReversal(bool companion)
        {
            const string origin = "45181a40472441a8904a5282f83693f4";
            const string fortress = "b504a419af314de1ab85c86bc8b54907";
            const string forge = "6ba65fc6da1e40cf929d922f5b021a52";
            const string analytics = "96fd88d5d1fe4ba1a35746cde88aaf3c";
            const string locomotion = "49572d6dd2064c718231d60b31abf3f4";
            const string locomotionItem = "b986d0399c6e4165a43596b8101abf8c";
            const string locomotionEffect = "eda2be0dda7841ce9cce6186ef6e0ce1";
            using var file = new RogueTraderSave(new JArray(Choice(origin, 0, "10fefb03369d430e88b65aabaf68deac", fortress)),
                new JArray(Feature(fortress, "fortress")), level: 1, companion: companion);
            var game = file.Document.Game;
            var unit = game.Characters.Last();
            unit.Progression.Selections.Single().Feature = forge;
            Assert.Contains(unit.Feats, f => f.Blueprint == analytics);
            var augment = unit.Progression.Selections.Single(s => s.Name == "Forge World");
            augment.Feature = locomotion;
            Assert.DoesNotContain(unit.Feats, f => f.Blueprint == analytics);
            Assert.Contains(unit.Feats, f => f.Blueprint == locomotionEffect);
            Assert.Single(unit.Body.AdditionalSlots);
            Assert.Empty(game.SharedInventory.Sections.Single().Items);

            using var reopened = file.Reopen();
            var restored = reopened.Game.Characters.Last();
            var slot = Assert.Single(restored.Body.AdditionalSlots);
            var equippedId = slot.Slot.ItemRef;
            var item = reopened.Game.SharedInventory.FindEquipped(equippedId);
            Assert.Equal(locomotionItem, item.Blueprint);
            Assert.Contains(restored.Feats, f => f.Blueprint == locomotionEffect);
            restored.Progression.Selections.Single(s => s.Name == "Homeworld").Feature = fortress;
            Assert.DoesNotContain(restored.Feats, f => f.Blueprint == locomotionEffect || f.Blueprint == locomotion);
            Assert.Empty(restored.Body.AdditionalSlots);
            Assert.Null(reopened.Game.SharedInventory.FindEquipped(equippedId));
        }

        [Fact]
        public void DowngradeKeepsSharedObjectsWhenTheirFirstDefinitionWasInsideARemovedFact()
        {
            const string path = "06f4f78a9c1a472b85cd79a9a142153d";
            var temporary = Feature("temporary", "temporary");
            temporary["Data"] = JObject.Parse("""
                {"Item":{"$id":"20","Blueprint":"retained-item","UniqueId":"item",
                  "Abilities":[{"$id":"21","$type":"Kingmaker.UnitLogic.Abilities.Ability, Code","Blueprint":"retained-ability","UniqueId":"ability"}]}}
                """);
            using var file = new RogueTraderSave(
                new JArray(Choice(path, 2, "choice", "temporary")),
                new JArray(Feature(path, "career", rank: 2), temporary, new JObject { { "$ref", "21" } }),
                level: 2, inventory: new JArray(new JObject { { "$ref", "20" } }));

            file.Document.Game.MainCharacter.Progression.CurrentLevel = 1;
            using var reopened = file.Reopen();
            Assert.Contains(reopened.Game.MainCharacter.Abilities, a => a.Blueprint == "retained-ability");
            Assert.Contains(reopened.Game.SharedInventory.Sections.Single().Items, i => i.Blueprint == "retained-item");
        }

        private static JObject Choice(string path, int level, string id, string blueprint, int rank = 1) =>
            new JObject { { "Path", path }, { "Level", level }, { "Selection", id }, { "Feature", blueprint }, { "Rank", rank } };

        private static JObject Feature(string blueprint, string id, JObject source = null, int rank = 1, JObject second = null) =>
            new JObject {
                { "$type", "Kingmaker.UnitLogic.Feature, Code" }, { "Blueprint", blueprint }, { "UniqueId", id },
                { "Rank", rank }, { "m_Sources", new JArray(new[] { source, second }.Where(s => s != null)) }
            };

        private static JObject Ability(string blueprint, string id, params JObject[] sources) =>
            new JObject {
                { "$type", "Kingmaker.UnitLogic.Abilities.Ability, Code" }, { "Blueprint", blueprint },
                { "UniqueId", id }, { "m_Sources", new JArray(sources) }
            };

        private static JObject Grant(string fact) => new JObject {
            { "m_FactRef", new JObject { { "EntityId", "captain" }, { "FactId", fact } } }
        };

        private static JObject PathSource(string path, int level, int rank) => new JObject {
            { "m_Blueprint", path }, { "m_PathFeatureSource", path }, { "m_PathRank", level }, { "m_FeatureRank", rank }
        };

        private sealed class RogueTraderSave : System.IDisposable
        {
            private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();

            public RogueTraderSave(JArray selections, JArray facts, int level, JArray inventory = null, bool companion = false, string blueprint = null)
            {
                var source = Path.Combine(_directory.FullName, "source.zks");
                using (var archive = ZipFile.Open(source, ZipArchiveMode.Create)) {
                    Write(archive, "header.json", """{"m_DlcRewards":[]}""");
                    Write(archive, "player.json", """
                        {"MainCharacter":"captain","StarSystemsState":{},"FractionsReputation":[],"m_QuestBook":{"Facts":{"m_Facts":[]}}}
                        """);
                    var party = JObject.Parse("""
                        {"m_EntityData":[{"UniqueId":"captain","Blueprint":"captain-blueprint","Facts":{"m_Facts":[]},"Parts":{"Container":[
                          {"$type":"Kingmaker.UnitLogic.PartUnitProgression, Code","Experience":500},
                          {"$type":"Kingmaker.UnitLogic.Parts.PartInventory, Code","CollectionConverter":{"m_Items":[]}},
                          {"$type":"Kingmaker.Items.PartUnitBody, Code","m_HandsEquipmentSets":[],"m_QuickSlots":[]}
                        ]}}]}
                        """);
                    var units = (JArray)party["m_EntityData"];
                    var unit = units[0];
                    if (inventory is not null) {
                        unit["Parts"]["Container"][1]["CollectionConverter"]["m_Items"] = inventory;
                    }
                    if (companion) {
                        unit = unit.DeepClone();
                        unit["UniqueId"] = "companion";
                        unit["$type"] = "Kingmaker.EntitySystem.Entities.UnitEntity, Code";
                        var parts = (JArray)unit["Parts"]["Container"];
                        parts.RemoveAt(1);
                        parts.Add(JObject.Parse("""
                            {"$type":"Kingmaker.UnitLogic.Parts.UnitPartCompanion, Code","State":"InParty"}
                            """));
                        units.Add(unit);
                    }
                    if (blueprint is not null) unit["Blueprint"] = blueprint;
                    unit["Facts"]["m_Facts"] = facts;
                    var progression = unit["Parts"]["Container"][0];
                    progression["CharacterLevel"] = level;
                    progression["m_Selections"] = selections;
                    Write(archive, "party.json", party.ToString());
                }
                Document = new SaveGameDocument(source);
            }

            public SaveGameDocument Document { get; }

            public SaveGameDocument Reopen()
            {
                var target = Path.Combine(_directory.FullName, "target.zks");
                Document.Save(target, target + ".bck");
                return new SaveGameDocument(target);
            }

            public void Dispose()
            {
                Document.Dispose();
                _directory.Delete(recursive: true);
            }

            private static void Write(ZipArchive archive, string name, string content)
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write(content);
            }
        }
    }
}
