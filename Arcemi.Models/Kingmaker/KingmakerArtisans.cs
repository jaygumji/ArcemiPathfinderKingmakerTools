using Newtonsoft.Json.Linq;
using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;
using static Arcemi.Models.GameDataCheckState;

namespace Arcemi.Models.Kingmaker
{
    internal sealed partial class KingmakerDevelopment
    {
        private sealed record Artisan(string Name, string Id, string Masterpiece, string TierFlag, string Quest, params string[] Shops);

        // BlueprintKingdomArtisan references the base shop. Workshop and studio upgrades count as the same shop.
        private static readonly Artisan[] Craftspeople = [
            new("Bokken", "eeedccb590cf3884a85e62e997d20d09", "5219d5846529ae949b88c87858c1bb9e", "7d9ebe367d17f264fad1b8b93020f41c", "0d1b53b36686fc2478c03707c8e83fa2", "d23c15ce981a2924783ad03015313eb9", "73847f56335b7cd4daeb02b847dfe146", "c834eed5cebae454f9447d0d59845ad1"),
            new("Dragn", "d6682ba106d6fb747aa1385150a3235c", "d8ee7209715003b44bbcb02164c6692d", "0f3b0f01f8dc376459c64bfa97db3818", "14432994aea6d064d94f749b782c7cc1", "2f0672f641a3bb242aaa6c4d7a7cb360", "fa1c922adebec194886cf3d445e65c11", "a6594e38a849222458b83b79f25cb89a"),
            new("Irlene", "42efca2aecce9ff43ad3ed2d4d516124", "f7887d35eab0a8144b7e6c29794b0865", "44591e3221ce106448f0fcfa3cd6cf05", "53215a2339cc7c741876c4b61dbc5d0d", "7d7dfc9f2ef232148a8acbc79ab30aa9", "8aff9b4ca3d6fa944859791baf2fc603", "1fcb3a9865d29ef4c98415a95f80a666"),
            new("Kimo", "670c334ec3ecd1640b70024ea93d9229", "2a01ad1ad8ef3e44e8c1798c6e02aab6", "59caefc7fa97c8640a280069d5b7e875", "2bf82dfb4706c8947881156bf7d29e77", "4695028fd92efa044bfdaefa660f3086", "7de2a9bfcf9e7d84ea6f0c50d75ebe6e", "06f44eb28eec8fa438fcb52ef0f475a2"),
            new("Mim", "74f37a644a9575341892785c7ff45cff", "459cff3f67aea3846a228e0119f5e522", "a787fd240cb71b6499cd90b4829655f2", "0eec902ee1167b040bae3724cab623a3", "fc6bb69ae534a334684964aa15c26db0", "739b7131486c59148b19c559eaadb1c4", "d0921dfd5700e70438db337f9c95b0af"),
            new("Nazrielle", "8486f11f90cfd6644b9e89a6a7fa9140", "b3977451f2d9e64498b3208bd78a5394", "4ca0d456dc1029e4badb4e6d3aa02050", "b6b98cc9ea01b8340a41284975afd963", "ce0b8422a7521c248b44f79e06619f82", "8623aef9eb6e5854fb3d70e71ad42340", "92283c33aa413b64596cc7c6ff5d4fba"),
            new("Sharel", "26ed2598870d9ab47ad1a7c8ba019a1e", "aeead5298c3326c4b99e69862a2b6c37", "ae614192c72fcb24581a4c3eaffb6604", "2bf82dfb4706c8947881156bf7d29e77", "458d232cd5c0f56409fe80784de4a282", "2739470aebccbd44d8804947f36053e0", "ed4de25602ae57b49a96b08d04d2d44e"),
            new("Shaynih’a", "92786b894213e9347a388ada74c39916", "2d9c8adc444adfb4e903fbd1bbd489e6", "2da9a0b8fd0d29b4582119f60ac83a4c", "2a4ba0dfcfcf18e44901f7ec57e58f9f", "ade21867ec97050448241f83066a237a", "e54d43ece7ac0c9499ffd4eec85ff479", "4b9eca229dcb4f0479d613ef3343f2fa"),
            new("Tirval", "2668988de32b3d64dad4bd7e50f17114", "84a07e2c12cc3b2469d57c7a348d4858", "fa1f5a8ec100eaa45bc78963d65db22b", "645b900a994bc324ebaff2d38b27d749", "5c9ef5f240fe3e5428960a8623d02120", "e09e7f387dd706b4490870f044e83d54", "870bebe876750fb46aec571e8c3d62b0"),
            new("Varrask", "239af2565672f7b4e8d405ea85d3d83e", "dcd3cd67ccb1a424e86f03f3f3b3c07e", "0c95d9fbdf5f18e4c947b54a85e8dd80", "e4f23331b4293594abe5de2e87b7315e", "eefc525bc85740143b6d0704a7fc70b4", "e8907e3dd9791ab4c852a5c3962a3a8e", "00f6c5ca01bc144468ef789d61fe36ca")
        ];

        internal IGameDataObject Artisans() => Object("Artisans", [Tabs(ArtisanPages)]);

        private IReadOnlyList<IGameDataObject> ArtisanPages()
        {
            var pages = new List<IGameDataObject>();
            var overview = new List<GameDataCheck>();
            var saved = new HashSet<string>();
            foreach (var region in Regions) {
                var source = region.GetAccessor();
                if (source.UnderlyingObject["Artisans"] is not JArray) {
                    continue;
                }
                var settlement = source.Object<RefModel>("Settlement")?.GetAccessor();
                var buildings = Buildings(settlement).ToArray();
                string location = settlement?.Value<string>("Name") ?? provider.GetNameOrBlueprint(source.Value<string>("Blueprint"));
                foreach (var model in source.List<RefModel>("Artisans")) {
                    var artisan = model.GetAccessor();
                    var info = Craftspeople.FirstOrDefault(c => c.Id == artisan.Value<string>("Blueprint"));
                    if (info == null || !saved.Add(info.Id)) {
                        continue;
                    }
                    var shop = buildings.FirstOrDefault(b => info.Shops.Contains(b.Value<string>("Blueprint")));
                    pages.Add(ArtisanPage(info, artisan, shop, location, overview));
                }
            }
            foreach (var missing in Craftspeople.Where(c => !saved.Contains(c.Id))) {
                overview.Add(new(missing.Name, "Not recorded", Neutral, provider.GetNameOrBlueprint(missing.Masterpiece)));
            }
            pages.Sort((x, y) => string.CompareOrdinal(x.Name, y.Name));
            pages.Insert(0, Object("Overview", [
                Message($"Kingdom day {Kingdom.CurrentDay}. A masterpiece counts as produced when work starts. The due date alone does not guarantee collection."),
                Checklist("Artisans and masterpieces", overview.OrderBy(c => c.Label).ToArray())
            ]));
            return pages;
        }

        private IGameDataObject ArtisanPage(Artisan info, ModelDataAccessor artisan, ModelDataAccessor shop,
            string location, List<GameDataCheck> overview)
        {
            bool unlocked = artisan.Value<bool>("MasterpieceUnlocked");
            bool produced = artisan.Value<bool>("MasterpieceProduced");
            var items = artisan.UnderlyingObject["CurrentProduction"] is JArray ? artisan.ListValue<string>("CurrentProduction") : null;
            bool crafting = items?.Count > 0;
            string masterpiece = provider.GetNameOrBlueprint(info.Masterpiece);
            string status = items?.Contains(info.Masterpiece) == true ? "Masterpiece scheduled"
                : produced ? "Produced" : unlocked ? "Unlocked" : "Locked";
            overview.Add(new(info.Name, status, produced ? Complete : Pending, $"{location} · {masterpiece}"));

            var tiers = artisan.UnderlyingObject["TiersUnlocked"] is JArray ? artisan.ListValue<bool>("TiersUnlocked") : null;
            bool all = tiers?.Count > 0 && tiers.All(x => x);
            bool shopReady = shop != null && shop.Value<bool>("IsFinished") && !shop.Value<bool>("IsDisabled");
            var quest = quests?.Entries.FirstOrDefault(q => q.Blueprint == info.Quest);
            bool varrask = info.Id == "239af2565672f7b4e8d405ea85d3d83e";
            bool questMet = varrask ? quest?.Objectives.Any(o => o.Blueprint is "8d4d425a4186d38408da302c14340c8a" or "66941c389b63fef42b78ca32a3de03ca" && o.State == "Completed") == true
                : quest?.IsCompleted == true;
            var flags = player.UnlockableFlags?.Items?.Where(f => f?.Key == info.TierFlag).ToArray() ?? [];
            int ends = artisan.Value<int>("ProductionEndsOn");
            var data = new List<IGameData> {
                Checklist($"{location} · {masterpiece}", [
                    new("Masterpiece", status, produced ? Complete : Pending, "Unlocking allows a chance at the next automatic production roll."),
                    new("Shop access", artisan.Value<bool>("BuildingUnlocked") ? "Unlocked" : "Locked", Neutral),
                    new("Local shop", shop == null ? "Missing" : shop.Value<bool>("IsDisabled") ? "Disabled" : shopReady ? "Built" : "Under construction",
                        shopReady ? Complete : Pending, "The game requires an active shop to update production."),
                    new("Crafting tiers", $"{tiers?.Count(x => x) ?? 0} of {tiers?.Count ?? 0}", all ? Complete : Pending,
                        "All tiers must be unlocked. The five higher tiers check the artisan’s tier counter against 1–10 through 5–10."),
                    new(quest?.Name ?? provider.GetNameOrBlueprint(info.Quest), questMet ? "Met" : "Unmet", questMet ? Complete : Pending,
                        varrask ? "Either the quest finale or the enemy blood delivery objective must be complete." : "This quest must be complete for the automatic masterpiece unlock."),
                    new("Current gift", !crafting ? "None" : ends <= Kingdom.CurrentDay ? "Due" : $"Day {ends}", Neutral,
                        crafting ? string.Join(", ", items.Select(provider.GetNameOrBlueprint)) : "No gift scheduled.")
                ])
            };
            if (flags.Length == 1) {
                data.Add(Integer("Tier counter", flags[0], f => f.Value, (f, value) => f.Value = value, 0, 10));
            }
            if (crafting && artisan.HasProperty("ProductionEndsOn")) {
                data.Add(Integer("Gift due day", artisan, a => a.Value<int>("ProductionEndsOn"),
                    (a, value) => a.Value(value, "ProductionEndsOn"), minValue: 0, refreshOnChange: true));
            }
            if (artisan.HasProperty("TurnsWithoutMasterpiece")) {
                data.Add(Integer("Turns without a masterpiece", artisan, a => a.Value<int>("TurnsWithoutMasterpiece"),
                    (a, value) => a.Value(value, "TurnsWithoutMasterpiece"), minValue: 0));
            }
            if (!all && tiers?.Count == 6) {
                data.Add(Recommendation("Unlock all six tiers", "Changes only the saved tier switches. The counter, shop and quest stay unchanged.",
                    action: Action("Unlock tiers", () => {
                        for (int i = 0; i < tiers.Count; i++) {
                            tiers[i] = true;
                        }
                    })));
            }
            if (!produced && !unlocked && artisan.HasProperty("MasterpieceUnlocked")) {
                data.Add(Recommendation("Allow masterpiece production", "Bypasses the tier and quest checks for the unlock. Leaves the current gift and production date unchanged.",
                    action: Action("Unlock masterpiece", () => artisan.Value(true, "MasterpieceUnlocked"))));
            }
            return Object(info.Name, data);
        }
    }
}
