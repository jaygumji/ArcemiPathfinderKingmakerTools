using Arcemi.Models;
using Arcemi.Models.PathfinderWotr;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace Arcemi.Tests
{
    public class EtudeRelationshipsTests
    {
        private const string Child = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        private const string Parent = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
        private const string Other = "cccccccccccccccccccccccccccccccc";
        private const string Group = "dddddddddddddddddddddddddddddddd";

        [Fact]
        public async Task ArchiveIndexesForwardAndReverseLinksOncePerCatalog()
        {
            var directory = Directory.CreateTempSubdirectory();
            try {
                var entries = new[] { Child, Parent, Other }.Select(id => new {
                    Guid = id, Name = id, TypeFullName = EtudeRelationships.EtudeType, Path = "Blueprints\\" + id + ".jbp"
                }).ToList();
                entries.Add(new { Guid = Group, Name = "Flag", TypeFullName = "Test.BlueprintUnlockableFlag", Path = "Flag.jbp" });
                Directory.CreateDirectory(Path.Combine(directory.FullName, "Bundles"));
                File.WriteAllText(Path.Combine(directory.FullName, "Bundles", "cheatdata.json"),
                    JsonSerializer.Serialize(new { Entries = entries }));
                using (var zip = ZipFile.Open(Path.Combine(directory.FullName, "blueprints.zip"), ZipArchiveMode.Create)) {
                    using var stream = zip.CreateEntry(Child + ".jbp").Open();
                    JsonSerializer.Serialize(stream, new {
                        AssetId = Child,
                        Data = new {
                            m_Parent = "!bp_" + Parent, m_StartsParent = true, m_CompletesParent = true,
                            m_StartsWith = new[] { "!bp_" + Other, "!bp_" + Other, "!bp_" + Child, null, "invalid" },
                            m_StartsOnComplete = new[] { "!bp_" + Parent },
                            Components = new[] { new { m_Flag = "!bp_" + Group } },
                            m_Synchronized = new[] { "!bp_" + Other }
                        }
                    });
                }
                var provider = new WotrBlueprintProvider();
                var args = new BlueprintProviderSetupArgs(GameDefinition.Pathfinder_WrathOfTheRighteous, directory.FullName, directory.FullName);
                await provider.SetupAsync(args);
                var graph = await provider.GetEtudeRelationshipsAsync();
                Assert.Same(graph, await provider.GetEtudeRelationshipsAsync());
                Assert.Equal(1, graph.Count);
                Assert.Equal(new EtudeStoryReference(Group, "Flag", "Components"), Assert.Single(graph.Story(Child)));
                Assert.Equal(Child, Assert.Single(graph.Referencing(Group)));
                Assert.Equal(3, graph.Total);
                Assert.Contains(new EtudeLink("Parent", Parent, true, true), graph.Links(Child));
                Assert.Contains(new EtudeLink("Children", Child, true, true), graph.Links(Parent));
                Assert.Contains(new EtudeLink("Started on completion of", Child), graph.Links(Parent));
                Assert.Contains(new EtudeLink("Synchronized with", Child), graph.Links(Other));
                Assert.Single(graph.Links(Other), link => link.Relation == "Started by");
                Assert.Contains(new EtudeLink("Starts with this etude", Child), graph.Links(Child));
                Assert.DoesNotContain(new EtudeLink("Started by", Child), graph.Links(Child));
                await provider.SetupAsync(args);
                Assert.NotSame(graph, await provider.GetEtudeRelationshipsAsync());
            }
            finally {
                directory.Delete(recursive: true);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void PackedRelationshipsIgnoreScriptReferencesAndRejectWrongLayouts(bool exclusions)
        {
            var graph = new EtudeRelationships();
            var metadata = new BlueprintMetadataEntry { Name = "Child", Guid = Child };
            var types = new Dictionary<string, string> {
                [Parent] = "BlueprintEtude", [Other] = "BlueprintEtude",
                [Group] = exclusions ? "BlueprintEtudeExclusionGroup" : "BlueprintEtudeConflictingGroup"
            };
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream, Encoding.UTF8);
            writer.Write(Convert.FromHexString("4b6b1bde9bab342278a7bc8835ca81d7"));
            writer.Write(new byte[9]);
            writer.Write(Other);
            writer.Write("script action");
            writer.Write(Parent);
            writer.Write(new byte[16]);
            writer.Write(0); // Synchronized
            writer.Write((byte)0);
            writer.Write(0);
            writer.Write(true);
            writer.Write(0);
            writer.Write(1);
            writer.Write(Other);
            writer.Write(0);
            writer.Write(true);
            writer.Write(false);
            if (exclusions) {
                writer.Write(0);
                writer.Write(10);
            }
            writer.Write(1);
            writer.Write(Group);
            if (!exclusions) {
                writer.Write(10);
            }
            writer.Write(metadata.Name);
            writer.Write(Child);
            var bytes = stream.ToArray();
            PackedEtudeReader.ReadEntry(bytes.AsSpan(1), metadata, types, exclusions, graph);
            PackedEtudeReader.ReadEntry(bytes.AsSpan(0, bytes.Length - 1), metadata, types, exclusions, graph);
            Assert.Equal(0, graph.Count);
            PackedEtudeReader.ReadEntry(bytes, metadata, types, exclusions, graph);
            Assert.Equal(1, graph.Count);
            Assert.Contains(new EtudeLink("Parent", Parent, true), graph.Links(Child));
            Assert.Contains(new EtudeLink("Starts with this etude", Other), graph.Links(Child));
            Assert.Contains(new EtudeLink(exclusions ? "Exclusion group" : "Conflict group", Group), graph.Links(Child));
            Assert.Equal(Child, Assert.Single(graph.Members(Group)));
            Assert.Single(graph.Links(Child), link => link.Relation == "Parent");
        }
    }
}
