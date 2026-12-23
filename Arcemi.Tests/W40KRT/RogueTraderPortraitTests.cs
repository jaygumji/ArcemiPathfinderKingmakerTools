using Arcemi.Models;
using Arcemi.Models.Warhammer40KRogueTrader;
using System.IO;
using System.Runtime.CompilerServices;
using Xunit;

namespace Arcemi.Tests.W40KRT
{
    public class RogueTraderPortraitTests
    {
        private static string WwwRoot([CallerFilePath] string file = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file), "..", "..", "Arcemi.SaveGameEditor", "wwwroot"));

        [Theory]
        [InlineData("2e5e746cc6d043ab8d395c67d07ac56b", "c150804fd68c4c328a9dac0f59546a57")] // Eogunn
        [InlineData("725300e314d74125b85d76675937c457", "a350677333ab4250b266c8b2c569200e")] // Nuncius
        [InlineData("88d4190122cd4b6c9c91d7fef4066651", "5ad8c1fce02e49c59ba05510f4e13246")] // Kibellah
        [InlineData("e1cfcddc1dc447278762a0725753c394", "504e94a92d2440fa9a0f2b5c9bcdd1b7")] // Pasqal
        [InlineData("c222cb0668ea49f4a9ac04de2a3e25ba", "bc7bbeac07a34e82b9d9a6a48f129448")] // Uralon
        [InlineData("9f1b785d6baa4189a54f3596024a91f2", "942c9ad5ac1146dea04f03d2d35c6bdf")] // Stein
        public void ResolvesBundledPortraitWithoutInstalledGame(string unit, string expected)
        {
            var game = GameDefinition.Warhammer40K_RogueTrader;
            using var resources = new GameResources(game, new W40KRTBlueprintProvider());
            string id = W40KRTGameUnitPortraitModel.DefaultPortraitId(resources, unit);
            Assert.Equal(expected, id);
            var portraits = new Portraits(new WwwRootResourceProvider(game, WwwRoot(), () => null));
            Assert.True(portraits.TryGetPortrait(id, out var portrait));
            Assert.Equal(expected + ".png", Path.GetFileName(portrait.Uri));
            Assert.Contains(portrait, portraits.Available);
        }
    }
}
