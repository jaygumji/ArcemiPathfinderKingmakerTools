using Arcemi.Models;
using Arcemi.Models.Kingmaker;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace Arcemi.Tests
{
    public sealed class KingmakerCatalogTests : IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();
        private const string Id = "12345678901234567890123456789012";
        private static GameDefinition Game => GameDefinition.Pathfinder_Kingmaker;
        public void Dispose() => _root.Delete(true);

        [Fact]
        public async Task ReadsNativeCatalogAndInvalidatesCachedDialogue()
        {
            string folder = CreateGame();
            string locale = Path.Combine(folder, "StreamingAssets", "Localization", "enGBextra.json");
            var stages = new List<BlueprintLoadStage>();
            var args = new BlueprintProviderSetupArgs(Game, _root.FullName, _root.FullName) { ReportProgress = stages.Add };
            var provider = new KingmakerBlueprintProvider();

            Assert.Equal(folder, GameFolderDiscovery.ResolveGameFolder(_root.FullName, Game));
            Assert.Equal(folder, GameFolderDiscovery.ResolveGameFolder(folder, Game));
            Assert.Null(GameFolderDiscovery.ResolveGameFolder(folder, GameDefinition.Pathfinder_WrathOfTheRighteous));
            await provider.SetupAsync(args);
            Assert.Equal("My answer", provider.GetNameOrBlueprint(Id));
            Assert.Equal("Answer_001", Assert.Single(provider.GetEntries(KingmakerBlueprintProvider.Answer)).Name.Original);
            Assert.Contains(BlueprintLoadStage.WritingLocalizationCache, stages);
            Assert.False(provider.LocalizationCache.LoadedFromCache);
            Assert.True(provider.LocalizationCache.SizeBytes > 0);
            Assert.Equal(1, provider.LocalizationCache.LocalizedNameCount);

            stages.Clear();
            await provider.SetupAsync(args);
            Assert.Equal("My answer", provider.GetNameOrBlueprint(Id));
            Assert.DoesNotContain(BlueprintLoadStage.IndexingGameAssets, stages);
            Assert.True(provider.LocalizationCache.LoadedFromCache);

            File.WriteAllText(locale, File.ReadAllText(locale).Replace("My answer", "Other answer"));
            await provider.SetupAsync(args);
            Assert.Equal("Other answer", provider.GetNameOrBlueprint(Id));
            Assert.Contains(BlueprintLoadStage.IndexingGameAssets, stages);

            File.WriteAllText(Path.Combine(_root.FullName, "KingmakerCatalog.json"), "{");
            await provider.SetupAsync(args);
            Assert.Equal("Other answer", provider.GetNameOrBlueprint(Id));

            File.WriteAllText(locale, "invalid");
            await provider.SetupAsync(args);
            Assert.Equal("Answer_001", provider.Get(Id).Name.Original);
            Assert.NotEqual("Other answer", provider.GetNameOrBlueprint(Id));
        }

        [Fact]
        public async Task MissingAndUnsupportedAssetsUseBundledKingmakerData()
        {
            string folder = CreateGame();
            File.WriteAllBytes(Path.Combine(folder, "sharedassets1.assets"), new byte[20]);
            var provider = new KingmakerBlueprintProvider();
            foreach (string path in new[] { folder, null }) {
                await provider.SetupAsync(new BlueprintProviderSetupArgs(Game, _root.FullName, path));
                Assert.Equal("LongswordPlus2", provider.Get("193972650bc0e40409a6773e924ad612").Name.Original);
                Assert.False(provider.TryGet(Id, out _));
            }
        }

        [Fact]
        public async Task InstalledKingmakerResolvesItemsFeaturesAndAnswers()
        {
            string path = Environment.GetEnvironmentVariable("ARCEMI_KINGMAKER_GAME");
            if (string.IsNullOrWhiteSpace(path)) {
                return;
            }
            var provider = new KingmakerBlueprintProvider();
            await provider.SetupAsync(new BlueprintProviderSetupArgs(Game, _root.FullName, path));
            Assert.True(provider.Entries.Count > 80000);
            Assert.Equal("Pariah", provider.GetNameOrBlueprint("455e4905a0571d446a0ce4945958de6b"));
            Assert.Equal("Belt of Mighty Constitution +6", provider.GetNameOrBlueprint("f2c5555b4cce199488f9e6d3796a661f"));
            Assert.Equal("Scroll of Vanish", provider.GetNameOrBlueprint("cd384c463dada4a4b97a521eab2539c0"));
            var sword = provider.Get("193972650bc0e40409a6773e924ad612");
            Assert.Equal("Longsword +2", sword.DisplayName);
            Assert.Same(KingmakerBlueprintProvider.ItemWeapon, sword.Type);
            Assert.IsType<BlueprintItemName>(sword.Name);
            Assert.Equal("Power Attack", provider.GetNameOrBlueprint("9972f33f977fc724c838e59641b2fca5"));
            Assert.NotEmpty(provider.Description("9972f33f977fc724c838e59641b2fca5"));
            Assert.Contains("studied curses", provider.GetNameOrBlueprint("c91d7c79a02be894195873a5bdf83b7d"));
        }

        private string CreateGame()
        {
            string folder = _root.CreateSubdirectory("Kingmaker_Data").FullName;
            string locale = Directory.CreateDirectory(Path.Combine(folder, "StreamingAssets", "Localization")).FullName;
            File.WriteAllText(Path.Combine(locale, "enGBextra.json"),
                """{"strings":[{"Key":"answer","Value":"{n}My answer{/n}"}]}""");
            WriteAssets(Path.Combine(folder, "globalgamemanagers.assets"), 115,
                w => Script(w, "LibraryScriptableObject", "Kingmaker.Blueprints"),
                w => Script(w, "BlueprintAnswer", "Kingmaker.DialogSystem.Blueprints"));
            WriteAssets(Path.Combine(folder, "sharedassets1.assets"), 114, w => {
                Header(w, 1, "BlueprintLibrary");
                w.Write(1);
                w.Write(0);
                w.Write(2L);
            }, w => {
                Header(w, 2, "Answer_001");
                w.Write(new byte[16]);
                Text(w, Id);
                w.Write(new byte[16]);
                Text(w, "answer");
                w.Write(new byte[12]);
            });
            return folder;
        }

        private static void Script(BinaryWriter writer, string name, string ns)
        {
            Text(writer, name);
            writer.Write(new byte[20]);
            Text(writer, name);
            Text(writer, ns);
        }

        private static void Header(BinaryWriter writer, long script, string name)
        {
            writer.Write(new byte[16]);
            writer.Write(1);
            writer.Write(script);
            Text(writer, name);
        }

        private static void Text(BinaryWriter writer, string value)
        {
            byte[] data = Encoding.UTF8.GetBytes(value);
            writer.Write(data.Length);
            writer.Write(data);
            writer.Write(new byte[(-data.Length) & 3]);
        }

        private static void WriteAssets(string path, int type, params Action<BinaryWriter>[] objects)
        {
            using var file = new BinaryWriter(File.Create(path));
            using var data = new MemoryStream();
            using var writer = new BinaryWriter(data);
            file.Write(new byte[20]);
            file.Write("2018.4.10f1\0"u8);
            file.Write(new byte[5]);
            file.Write(1);
            file.Write(type);
            file.Write(new byte[type == 114 ? 35 : 19]);
            file.Write(objects.Length);
            file.Write(new byte[(-file.BaseStream.Position) & 3]);
            for (int i = 0; i < objects.Length; i++) {
                int offset = (int)data.Position;
                objects[i](writer);
                file.Write((long)i + 1);
                file.Write(offset);
                file.Write((int)data.Position - offset);
                file.Write(0);
            }
            int start = (int)file.BaseStream.Position;
            file.Write(data.ToArray());
            file.BaseStream.Position = 0;
            file.Write(BinaryPrimitives.ReverseEndianness(start - 20));
            file.Write(BinaryPrimitives.ReverseEndianness((int)file.BaseStream.Length));
            file.Write(BinaryPrimitives.ReverseEndianness(17));
            file.Write(BinaryPrimitives.ReverseEndianness(start));
        }
    }
}
