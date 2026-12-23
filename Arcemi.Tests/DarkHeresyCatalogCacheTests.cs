using Arcemi.Models;
using Arcemi.Models.Warhammer40KDarkHeresy;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace Arcemi.Tests
{
    public sealed class DarkHeresyCatalogCacheTests : IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();
        private readonly List<BlueprintLoadStage> _stages = new();
        private const string Dialog = "11111111111111111111111111111111";
        private const string Answer = "22222222222222222222222222222222";
        private const string Key = "12345678-1234-1234-1234-123456789012";
        private string Catalog => Path.Combine(_root.FullName, "Bundles", "cheatdata.json");
        private string Pack => Path.Combine(_root.FullName, "Bundles", "blueprints-pack.bbp");
        private string Locale => Path.Combine(_root.FullName, "WH40KDH_Data", "StreamingAssets", "Localization", "enGB.json");

        public DarkHeresyCatalogCacheTests()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Catalog));
            Directory.CreateDirectory(Path.GetDirectoryName(Locale));
            var entries = new[] {
                new { Guid = Dialog, Name = "Conversation", TypeFullName = "Kingmaker.DialogSystem.Blueprints.BlueprintDialog" },
                new { Guid = Answer, Name = "Answer_001", TypeFullName = "Kingmaker.DialogSystem.Blueprints.BlueprintAnswer" }
            };
            File.WriteAllText(Catalog, JsonSerializer.Serialize(new { Entries = entries }));
            SetText("Ask about the clue");
            using var writer = new BinaryWriter(File.Create(Pack), Encoding.ASCII);
            const int start = 4 + 2 * 20;
            writer.Write(2);
            writer.Write(Guid.Parse(Dialog).ToByteArray());
            writer.Write(start);
            writer.Write(Guid.Parse(Answer).ToByteArray());
            writer.Write(start + 25 + 33 + 33);
            writer.Write(new byte[25]);
            writer.Write(Answer);
            writer.Write(Dialog);
            writer.Write(new byte[25]);
            writer.Write(Key);
            writer.Write(Answer);
        }

        public void Dispose() => _root.Delete(true);

        private void SetText(string text) => File.WriteAllText(Locale,
            JsonSerializer.Serialize(new { strings = new Dictionary<string, object> { [Key] = new { text } } }));

        private async Task<W40KDHBlueprintProvider> Load(bool rebuild = false, string directory = null)
        {
            _stages.Clear();
            var provider = new W40KDHBlueprintProvider();
            await provider.SetupAsync(new BlueprintProviderSetupArgs(GameDefinition.Warhammer40K_DarkHeresy,
                directory ?? _root.FullName, _root.FullName) { RebuildLocalizationCache = rebuild, ReportProgress = _stages.Add });
            return provider;
        }

        [Fact]
        public async Task CachedCatalogRestoresNamesAndDialogueLinksAcrossProviders()
        {
            var first = await Load();
            Assert.Contains(BlueprintLoadStage.WritingLocalizationCache, _stages);
            Assert.True(first.LocalizationCache.SizeBytes > 0);
            var cached = await Load();
            Assert.True(cached.LocalizationCache.LoadedFromCache);
            Assert.DoesNotContain(BlueprintLoadStage.IndexingGameAssets, _stages);
            Assert.Equal(1, cached.LocalizationCache.LocalizedNameCount);
            Assert.Equal("Ask about the clue", cached.Get(Answer).DisplayName);
            Assert.Equal("Answer_001", cached.Get(Answer).Name.Original);
            Assert.Equal("Ask about the clue", cached.Cases.Source(Answer));
            var selected = new Dictionary<string, IReadOnlyDictionary<string, string>> {
                ["Selected answers"] = new Dictionary<string, string> { [Answer] = "Selected" }
            };
            Assert.Equal(Answer, Assert.Single(cached.Conversations.Selected(Dialog, selected)));
            Assert.Empty(cached.Conversations.Selected(Dialog, new Dictionary<string, IReadOnlyDictionary<string, string>>()));
        }

        [Fact]
        public async Task RebuildsOnRequestAndAfterChangesToAnySource()
        {
            await Load();
            Assert.False((await Load(rebuild: true)).LocalizationCache.LoadedFromCache);
            Assert.DoesNotContain(BlueprintLoadStage.ReadingLocalizationCache, _stages);
            SetText("Follow up");
            Assert.Equal("Follow up", (await Load()).Get(Answer).DisplayName);
            File.AppendAllText(Catalog, " ");
            Assert.False((await Load()).LocalizationCache.LoadedFromCache);
            File.SetLastWriteTimeUtc(Pack, DateTime.UtcNow.AddMinutes(-5));
            Assert.False((await Load()).LocalizationCache.LoadedFromCache);
            File.Delete(Locale);
            var missing = await Load();
            Assert.Null(missing.Cases);
            Assert.NotNull(missing.LocalizationCache.Warning);
            Assert.NotEqual("Follow up", missing.Get(Answer).DisplayName);
        }

        [Fact]
        public async Task RecoversFromCorruptionAndUsesGameDataIfCacheCannotBeWritten()
        {
            var first = await Load();
            File.WriteAllText(first.LocalizationCache.Path, "invalid");
            var repaired = await Load();
            Assert.False(repaired.LocalizationCache.LoadedFromCache);
            Assert.True((await Load()).LocalizationCache.LoadedFromCache);
            var blocked = await Load(directory: Catalog);
            Assert.NotNull(blocked.LocalizationCache.Warning);
            Assert.Equal("Ask about the clue", blocked.Get(Answer).DisplayName);
            Assert.Empty(Directory.GetFiles(_root.FullName, "*.tmp"));
        }

        [Fact]
        public async Task InstalledPackAndCachedCatalogProduceTheSameGameData()
        {
            string folder = Environment.GetEnvironmentVariable("ARCEMI_DARK_HERESY_GAME");
            if (!Directory.Exists(folder)) {
                return;
            }

            var args = new BlueprintProviderSetupArgs(GameDefinition.Warhammer40K_DarkHeresy, _root.FullName, folder);
            var first = new W40KDHBlueprintProvider();
            var second = new W40KDHBlueprintProvider();
            await first.SetupAsync(args);
            await second.SetupAsync(args);
            Assert.True(second.LocalizationCache.LoadedFromCache);
            Assert.NotEmpty(second.Cases.Cases);
            Assert.NotEmpty(second.Creation.PlayerCareers);
            Assert.NotEmpty(second.MarkRewards);
            Assert.Equal(first.Entries.Select(e => (e.Id, e.DisplayName, first.ItemRules(e.Id), first.MarkDescription(e.Id))),
                second.Entries.Select(e => (e.Id, e.DisplayName, second.ItemRules(e.Id), second.MarkDescription(e.Id))));
            static string Data(W40KDHBlueprintProvider p) => Newtonsoft.Json.JsonConvert.SerializeObject(new {
                p.Creation, p.Presets, p.AlignmentThresholds, p.MarkRewards, p.Cases, p.Decisions, p.Conversations
            });
            Assert.Equal(Data(first), Data(second));
        }
    }
}
