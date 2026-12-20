using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;

namespace Arcemi.Models.Kingmaker
{
    internal sealed partial class KingmakerDevelopment(PlayerModel player, BlueprintProvider provider, IGameStateQuestBook quests)
    {
        private PlayerKingdomModel Kingdom => player.Kingdom;
        private IEnumerable<RefModel> Regions => Kingdom.GetAccessor().List<RefModel>("Regions") ?? Enumerable.Empty<RefModel>();

        private static IEnumerable<ModelDataAccessor> Buildings(ModelDataAccessor settlement)
        {
            var owner = settlement?.Object<RefModel>("m_Buildings")?.GetAccessor();
            if (owner?.UnderlyingObject["m_Facts"] is JArray) {
                foreach (var fact in owner.List<RefModel>("m_Facts")) {
                    if (fact != null) {
                        yield return fact.GetAccessor();
                    }
                }
            }
        }

        internal IGameDataObject Development() => Object("Development", [Tabs(() => {
            var regions = new List<string[]>();
            var construction = new List<string[]>();
            var dates = new Dictionary<string[], ModelDataAccessor>();
            foreach (var region in Regions) {
                var source = region.GetAccessor();
                string name = provider.GetNameOrBlueprint(source.Value<string>("Blueprint"));
                var settlement = source.Object<RefModel>("Settlement")?.GetAccessor();
                string town = settlement?.Value<string>("Name");
                bool claimed = source.Value<bool>("IsClaimed");
                int variant = source.Value<int>("UpgradeVariantSelected", defaultValue: -1);
                var buildings = Buildings(settlement).ToArray();
                regions.Add([name, claimed ? "Claimed" : "Unclaimed", variant >= 0 ? $"Variant {variant}" : "—",
                    town ?? "—", settlement?.Value<string>("Level") ?? "—", buildings.Length.ToString()]);
                foreach (var building in buildings) {
                    if (building.Value<bool>("IsFinished") || !building.HasProperty("FinishedOn")) {
                        continue;
                    }
                    string[] row = [provider.GetNameOrBlueprint(building.Value<string>("Blueprint")), town, building.Value<int>("FinishedOn").ToString()];
                    dates.Add(row, building);
                    construction.Add(row);
                }
            }
            var modifiers = new List<IGameData> {
                Message("Enter percentages relative to the base cost or time. Zero keeps the base amount. A value of −50 halves it.")
            };
            var kingdom = Kingdom.GetAccessor();
            foreach (var (key, label) in Modifiers) {
                if (kingdom.HasProperty(key)) {
                    modifiers.Add(Double(label, kingdom, a => Math.Round(a.Value<double>(key) * 100, 4),
                        (a, v) => a.Value(v / 100, key), minValue: -100));
                }
            }
            return [
                Object("Regions", [new GameDataTable(["Region", "Claim", "Upgrade", "Settlement", "Level", "Buildings"], regions) {
                    CompactColumns = [1, 2, 4, 5],
                    Description = "Change settlement names and levels under Settlements. Upgrade numbers are the saved variant indices."
                }]),
                Object("Construction", [new GameDataTable(["Building", "Settlement", "Finish day"], construction) {
                    CompactColumns = [2],
                    Description = $"Current day {Kingdom.CurrentDay}. The game activates unfinished buildings when the current day is later than the finish day.",
                    IntegerCell = (row, column) => column == 2 ? Integer($"Finish day for {row[0]}", dates[row],
                        a => a.Value<int>("FinishedOn"), (a, value) => {
                            a.Value(value, "FinishedOn");
                            row[2] = value.ToString();
                        }, minValue: 0) : null
                }]),
                Object("Modifiers", modifiers)
            ];
        })]);

        private static readonly (string Key, string Label)[] Modifiers = [
            ("ClaimCostModifier", "Claim and upgrade cost (%)"), ("ClaimTimeModifier", "Claim and upgrade time (%)"),
            ("RankupTimeModifier", "Rank-up time (%)"), ("BuildingTimeModifier", "Building time (%)")
        ];
    }
}
