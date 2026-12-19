using Arcemi.Models;
using Arcemi.Models.Warhammer40KDarkHeresy;
using System;
using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace Arcemi.Tests
{
    public class DarkHeresyItemRulesTests
    {
        [Fact]
        public async Task InstalledBlueprintsDistinguishDepletedItemsFromUnchargedGear()
        {
            string folder = Environment.GetEnvironmentVariable("ARCEMI_DARK_HERESY_GAME");
            if (!Directory.Exists(folder)) {
                return;
            }
            var game = GameDefinition.Warhammer40K_DarkHeresy;
            var provider = new W40KDHBlueprintProvider();
            await provider.SetupAsync(new BlueprintProviderSetupArgs(game, Path.GetTempPath(), folder));
            using var resources = new GameResources(game, provider);
            const string medikit = "10b3319b17334d089cdf1b53f08595d3";
            const string qaKit = "cfac359557054b4aa7c3f5669edb4e34";
            const string portrait = "654a37c34e52446d9021ddd20ab6f5ed";
            const string cape = "e57bed3deb1042dfa570b3e30624b0f2";
            Assert.Equal(new W40KDHItemRules(true, 1), provider.ItemRules(medikit));
            Assert.Equal(new W40KDHItemRules(true, 0), provider.ItemRules(qaKit));
            Assert.Equal(new W40KDHItemRules(true, 0), provider.ItemRules(cape));
            Assert.Equal(new W40KDHItemRules(false, 0), provider.ItemRules(portrait));
            var inventory = new W40KDHInventoryData([
                new("a", medikit, W40KDHOwlItemWriter.UsableItemType, 1, 4, 0, 8),
                new("b", portrait, W40KDHOwlItemWriter.SimpleItemType, 2, 12, 1, 16)
            ], false, null);
            var items = new W40KDHInventoryModel("Party", inventory, resources, true).Items;
            Assert.True(items[0].CanEditQuantity);
            Assert.True(items[0].CanEditCharges);
            Assert.False(items[1].CanEditQuantity);
            Assert.False(items[1].CanEditCharges);
            var stash = new W40KDHInventoryModel("Stash", inventory with { ForceStackable = true }, resources, true);
            Assert.True(stash.Items[1].CanEditQuantity);
        }
    }
}
