using Arcemi.Models;
using Arcemi.Models.Warhammer40KRogueTrader;
using Newtonsoft.Json;
using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Arcemi.Tests.W40KRT
{
    public class W40KRTBlueprintProviderTests
    {
        private static W40KRTSoulMarkFactItemModel Iconoclast()
        {
            return new W40KRTSoulMarkFactItemModel(new ModelDataAccessor(new JObject {
                ["Blueprint"] = "676567cf7bb8459abded7ee617d1625e",
                ["Rank"] = 11,
                ["m_Sources"] = new JArray()
            }, new References()));
        }

        [Fact]
        public async Task BiographyUsesLocalizedRewardsAndOnlyAdjustsTotalsWhenEnabled()
        {
            var root = Directory.CreateTempSubdirectory("arcemi-biography-").FullName;
            try {
                var bundleFolder = Directory.CreateDirectory(Path.Combine(root, "Bundles")).FullName;
                var localeFolder = Directory.CreateDirectory(Path.Combine(root, "WH40KRT_Data", "StreamingAssets", "Localization")).FullName;
                File.WriteAllText(Path.Combine(localeFolder, "enGB.json"), """{"strings":{"key":{"Text":"Saved the crew."}}}""");
                var moddingFolder = Directory.CreateDirectory(Path.Combine(root, "Modding")).FullName;
                var archivePath = Path.Combine(moddingFolder, "WhRtModificationTemplate.tar");
                File.WriteAllBytes(archivePath, []);
                var assets = new JObject();
                var entries = new JArray();
                string Add(string direction, int points, BlueprintType type, bool shared = false, string key = "key")
                {
                    var id = Guid.NewGuid().ToString("N");
                    entries.Add(new JObject { ["Guid"] = id, ["Name"] = "Answer_7", ["TypeFullName"] = type.FullName });
                    assets[id] = new JObject {
                        ["Data"] = new JObject {
                            ["SoulMarkShift"] = new JObject {
                                ["Direction"] = direction, ["Value"] = points,
                                ["Description"] = shared ? new JObject { ["Shared"] = new JObject { ["stringkey"] = key } }
                                    : new JObject { ["m_Key"] = key }
                            }
                        }
                    };
                    return id;
                }
                var answer = Add("Hope", 5, W40KRTBlueprintProvider.Answer);
                var cue = Add("Hope", 7, W40KRTBlueprintProvider.Cue, shared: true);
                var wrong = Add("Faith", 3, W40KRTBlueprintProvider.Answer);
                Add("None", 2, W40KRTBlueprintProvider.Answer);
                Add("Hope", 0, W40KRTBlueprintProvider.Answer);
                Add("Hope", 3, W40KRTBlueprintProvider.Answer, key: "missing");
                File.WriteAllText(Path.Combine(bundleFolder, "cheatdata.json"), new JObject { ["Entries"] = entries }.ToString());
                File.WriteAllText(Path.Combine(root, "cache.blueprints.json"), JsonConvert.SerializeObject(new {
                    BlueprintDataVersion = 3, TimestampUtc = File.GetLastWriteTimeUtc(archivePath), BlueprintAssets = assets
                }));
                var provider = new W40KRTBlueprintProvider();
                await provider.SetupAsync(new BlueprintProviderSetupArgs(GameDefinition.Warhammer40K_RogueTrader, root, root));
                var mark = Iconoclast();
                var properties = W40KRTBiography.CreateProperties(provider, [mark]);
                var toggle = properties.OfType<IGameDataBoolean>().Single();
                var list = properties.OfType<IGameDataObject>().Single().Properties.OfType<IGameDataRowList>().Single().Entries;
                Assert.Equal(new[] { "Saved the crew. (+5)", "Saved the crew. (+7)" }, list.AvailableEntries.Select(e => e.DisplayName));
                Assert.Throws<InvalidOperationException>(() => list.AddByBlueprint(wrong));
                var row = list.AddByBlueprint(answer);
                Assert.Equal(5, mark.Sources.Single().PathRank);
                Assert.Equal(11, mark.Rank);
                Assert.Equal(cue, Assert.Single(list.AvailableEntries).Id);
                Assert.Throws<InvalidOperationException>(() => list.AddByBlueprint(answer));
                Assert.True(list.Remove(row));
                Assert.Equal(11, mark.Rank);
                toggle.Value = true;
                row = list.AddByBlueprint(cue);
                Assert.Equal(18, mark.Rank);
                mark.Sources.Single().PathRank = 4;
                Assert.True(list.Remove(row));
                Assert.Equal(14, mark.Rank);
                row = list.AddByBlueprint(answer);
                mark.Rank = 2;
                Assert.True(list.Remove(row));
                Assert.Equal(1, mark.Rank);
            }
            finally {
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public async Task InstalledAssetsResolveDisplayNamesAfterComponents()
        {
            var gameFolder = Environment.GetEnvironmentVariable("ARCEMI_ROGUE_TRADER_ASSETS_ONLY_FOLDER");
            if (string.IsNullOrEmpty(gameFolder)) return;

            var directory = Directory.CreateTempSubdirectory("arcemi-localization-");
            try {
                Assert.False(File.Exists(Path.Combine(gameFolder, "Modding", "WhRtModificationTemplate.tar")));
                Assert.False(File.Exists(Path.Combine(gameFolder, "WhRtModificationTemplate-release.rar")));
                var provider = new W40KRTBlueprintProvider();
                await provider.SetupAsync(new BlueprintProviderSetupArgs(GameDefinition.Warhammer40K_RogueTrader, directory.FullName, gameFolder));

                AssertDisplayName("0013f823fa3741c59d2617484888b89b", "Yrliet's Charm");
                AssertDisplayName("000d41d069204fa98ee5394c060f71ab", "Phase Oscillator");
                AssertDisplayName("002e97f567a6425aa2907d6c50ab3501", "Phase Oscillator");
                AssertDisplayName("414023054a0c46a29c9ba8cfdb7ba84b", "Stalking");
                AssertDisplayName("424be27885554491922629381106a03a", "Blood of a Debased Pirate");

                var initial = provider.LocalizationCache;
                Assert.NotNull(initial);
                Assert.False(initial.LoadedFromCache);
                Assert.Null(initial.Warning);
                Assert.True(initial.SizeBytes > 0);
                Assert.True(initial.LocalizedNameCount > 0);
                Assert.True(File.Exists(initial.Path));

                var settings = new BlueprintProviderSetupArgs(GameDefinition.Warhammer40K_RogueTrader, directory.FullName, gameFolder);
                await provider.SetupAsync(settings);
                Assert.True(provider.LocalizationCache.LoadedFromCache);
                var biography = W40KRTBiography.CreateProperties(provider, [Iconoclast()]);
                var choices = biography.OfType<IGameDataObject>().Single().Properties.OfType<IGameDataRowList>().Single().Entries;
                Assert.Contains(choices.AvailableEntries, entry => entry.Id == "d7690b1976a241019eacee0d452f5935"
                    && entry.DisplayName == "Showed concern for the ship's choir by providing them with supplies. (+2)");

                var stages = new System.Collections.Generic.List<BlueprintLoadStage>();
                await provider.SetupAsync(new BlueprintProviderSetupArgs(GameDefinition.Warhammer40K_RogueTrader, directory.FullName, gameFolder) {
                    RebuildLocalizationCache = true,
                    ReportProgress = stages.Add,
                });
                Assert.False(provider.LocalizationCache.LoadedFromCache);
                Assert.Equal(initial.LocalizedNameCount, provider.LocalizationCache.LocalizedNameCount);
                Assert.Contains(BlueprintLoadStage.IndexingGameAssets, stages);
                Assert.Contains(BlueprintLoadStage.WritingLocalizationCache, stages);
                AssertDisplayName("002e97f567a6425aa2907d6c50ab3501", "Phase Oscillator");

                void AssertDisplayName(string id, string name)
                {
                    Assert.True(provider.TryGet(id, out var entry));
                    Assert.Equal(name, entry.DisplayName);
                }
            }
            finally {
                directory.Delete(recursive: true);
            }
        }

        [Fact]
        public async Task UnreadableInstalledBundleUsesCachedModdingNames()
        {
            const string id = "c427f3530c4e444e8130a8cbe64d0058";
            const string key = "ec0d3ea4-caf7-4a4d-b17b-4441e976101b";
            const string localizedName = "Note From the Cache in the Old Tunnel";
            var root = Directory.CreateTempSubdirectory("arcemi-localization-").FullName;
            try {
                var bundleFolder = Directory.CreateDirectory(Path.Combine(root, "Bundles")).FullName;
                var bundlePath = Path.Combine(bundleFolder, "blueprint.assets");
                File.WriteAllText(bundlePath, "Unsupported bundle");
                File.WriteAllBytes(Path.Combine(bundleFolder, "blueprints-pack.bbp"), []);
                File.WriteAllText(Path.Combine(bundleFolder, "cheatdata.json"), JsonConvert.SerializeObject(new {
                    Entries = new[] { new { Guid = id, Name = "ArcheoTonnelNote", TypeFullName = W40KRTBlueprintProvider.ItemNote.FullName } }
                }));

                var localeFolder = Directory.CreateDirectory(Path.Combine(root, "WH40KRT_Data", "StreamingAssets", "Localization")).FullName;
                File.WriteAllText(Path.Combine(localeFolder, "enGB.json"), JsonConvert.SerializeObject(new {
                    strings = new System.Collections.Generic.Dictionary<string, object> { [key] = new { Text = localizedName } }
                }));

                var moddingFolder = Directory.CreateDirectory(Path.Combine(root, "Modding")).FullName;
                var archivePath = Path.Combine(moddingFolder, "WhRtModificationTemplate.tar");
                File.WriteAllBytes(archivePath, []);
                var cachePath = Path.Combine(root, "cache.blueprints.json");
                var cache = $$"""
                    {
                      "BlueprintDataVersion": 3,
                      "TimestampUtc": "{{File.GetLastWriteTimeUtc(archivePath):O}}",
                      "BlueprintAssets": {
                        "{{id}}": {
                          "Data": { "m_DisplayName": { "Shared": { "stringkey": "{{key}}" } } }
                        }
                      }
                    }
                    """;
                File.WriteAllText(cachePath, cache);

                var provider = new W40KRTBlueprintProvider();
                await provider.SetupAsync(new BlueprintProviderSetupArgs(GameDefinition.Warhammer40K_RogueTrader, root, root));

                Assert.True(provider.TryGet(id, out var entry));
                Assert.Equal(localizedName, entry.DisplayName);
                Assert.Contains("Could not read names from the game assets", provider.LocalizationCache.Warning);
                Assert.Equal(cache, File.ReadAllText(cachePath));
                Assert.False(File.Exists(Path.Combine(root, "cache.asset-localization.json")));
                using var reopened = File.Open(bundlePath, FileMode.Open, FileAccess.Read, FileShare.None);
            }
            finally {
                Directory.Delete(root, recursive: true);
            }
        }
    }
}
