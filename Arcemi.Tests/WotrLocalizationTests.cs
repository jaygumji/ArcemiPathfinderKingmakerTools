using Arcemi.Models;
using Arcemi.Models.PathfinderWotr;
using System;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace Arcemi.Tests
{
    public sealed class WotrLocalizationTests : IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();
        private readonly WotrBlueprintProvider _provider = new();
        private string Archive => Path.Combine(_root.FullName, "Blueprints.zip");
        private string Locale => Path.Combine(_root.FullName, "Wrath_Data", "StreamingAssets", "Localization", "enGB.json");

        public WotrLocalizationTests()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Locale));
            File.WriteAllText(Locale, """{"strings":{"s":"Sword","t":"<b>Ask</b> {g|link}about{/g} {name}","u":"Other"}}""");
            var entries = new[] {
                new { Guid = "1", Name = "BladePlus1ITem", TypeFullName = WotrBlueprintProvider.ItemWeapon.FullName },
                new { Guid = "2", Name = "BladePlus2", TypeFullName = WotrBlueprintProvider.ItemWeapon.FullName },
                new { Guid = "3", Name = "Answer_001", TypeFullName = WotrBlueprintProvider.Answer.FullName },
                new { Guid = "4", Name = "MissingFeature", TypeFullName = WotrBlueprintProvider.Feature.FullName }
            };
            string folder = _root.CreateSubdirectory("Bundles").FullName;
            File.WriteAllText(Path.Combine(folder, "cheatdata.json"), JsonSerializer.Serialize(new { Entries = entries }));
            WriteArchive("t");
        }

        private void WriteArchive(string answer)
        {
            File.Delete(Archive);
            using var zip = ZipFile.Open(Archive, ZipArchiveMode.Create);
            void Add(string id, object data)
            {
                using var output = zip.CreateEntry(id + ".jbp").Open();
                JsonSerializer.Serialize(output, new { AssetId = id, Data = data });
            }
            Add("1", new { m_DisplayNameText = new { m_Key = "u", Shared = new { stringkey = "s" } } });
            Add("2", new { m_DisplayNameText = new { m_Key = "s" } });
            Add("3", new System.Collections.Generic.Dictionary<string, object> {
                ["Text"] = new { m_Key = answer }, ["$type"] = "guid, BlueprintAnswer"
            });
            Add("4", new { m_Description = new { m_Key = "s" }, Components = new { m_DisplayName = new { m_Key = "s" } } });
        }

        private Task Load(bool rebuild = false) => _provider.SetupAsync(new BlueprintProviderSetupArgs(
            GameDefinition.Pathfinder_WrathOfTheRighteous, _root.FullName, _root.FullName) { RebuildLocalizationCache = rebuild });

        [Fact]
        public async Task UsesSharedKeysAndPreservesItemIdentity()
        {
            await Load();
            var item = Assert.IsType<BlueprintItemName>(_provider.Get("1").Name);
            Assert.Equal("BladePlus1ITem", item.Original);
            Assert.Equal(1, item.Enhancement);
            Assert.Equal("Sword +1", item.DisplayName);
            Assert.Equal("Sword +2", _provider.Get("2").DisplayName);
            Assert.Equal("Ask about {name}", _provider.Get("3").DisplayName);
            Assert.Equal("Missing", _provider.Get("4").DisplayName);
            Assert.Equal(3, _provider.LocalizationCache.LocalizedNameCount);
        }

        [Fact]
        public async Task RebuildsAfterSourceChangesCorruptionAndManualRequest()
        {
            await Load();
            Assert.False(_provider.LocalizationCache.LoadedFromCache);
            await Load();
            Assert.True(_provider.LocalizationCache.LoadedFromCache);
            await Load(rebuild: true);
            Assert.False(_provider.LocalizationCache.LoadedFromCache);
            File.WriteAllText(_provider.LocalizationCache.Path, "broken");
            await Load();
            Assert.False(_provider.LocalizationCache.LoadedFromCache);
            Assert.Equal("Sword +1", _provider.Get("1").DisplayName);
            File.WriteAllText(Locale, """{"strings":{"s":"New sword","u":"Other"}}""");
            await Load();
            Assert.Equal("New sword +1", _provider.Get("1").DisplayName);
            WriteArchive("u");
            File.SetLastWriteTimeUtc(Archive, DateTime.UtcNow.AddMinutes(-5));
            await Load();
            Assert.Equal("Other", _provider.Get("3").DisplayName);
            File.Delete(Archive);
            await Load();
            Assert.NotNull(_provider.LocalizationCache.Warning);
            Assert.DoesNotContain("sword", _provider.Get("1").DisplayName);
        }

        [Fact]
        public async Task SkipsDamagedRecordsWithoutCachingPartialResults()
        {
            using (var zip = ZipFile.Open(Archive, ZipArchiveMode.Update)) {
                using var output = new StreamWriter(zip.CreateEntry("bad.jbp").Open());
                output.Write("{");
            }
            await Load();
            Assert.NotNull(_provider.LocalizationCache.Warning);
            Assert.False(File.Exists(_provider.LocalizationCache.Path));
            Assert.Equal("Sword +2", _provider.Get("2").DisplayName);
            File.WriteAllText(Archive, "invalid");
            await Load();
            Assert.Null(_provider.LocalizationCache.LocalizedNameCount);
            Assert.Equal("BladePlus2", _provider.Get("2").Name.Original);
        }

        public void Dispose() => _root.Delete(true);
    }
}
