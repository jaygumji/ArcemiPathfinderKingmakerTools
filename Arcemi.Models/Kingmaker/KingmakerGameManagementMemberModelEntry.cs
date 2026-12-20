using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using static Arcemi.Models.GameDataModels;

namespace Arcemi.Models.Kingmaker
{
    internal class KingmakerGameManagementMemberModelEntry : IGameManagementMemberModelEntry
    {
        private readonly IGameResourcesProvider Res = GameDefinition.Pathfinder_Kingmaker.Resources;
        private readonly IReadOnlyList<IGameUnitModel> _units;

        public KingmakerGameManagementMemberModelEntry(PlayerKingdomLeaderModel @ref, IReadOnlyList<IGameUnitModel> units)
        {
            Ref = @ref;
            _units = units;
            // Older Kingmaker saves serialize LeaderSelection directly as a unit blueprint.
            var selection = @ref.GetAccessor().UnderlyingObject["LeaderSelection"];
            if (selection?.Type == JTokenType.String) {
                Blueprint = selection.Value<string>();
            }
            else if (selection is JObject) {
                var leader = @ref.LeaderSelection;
                var unitId = (leader?.GetAccessor().UnderlyingObject["m_Unit"] as JObject)?.Value<string>("m_UniqueId");
                Blueprint = leader?.Blueprint ?? (unitId == null ? null : units.FirstOrDefault(u => u.UniqueId == unitId)?.Ref.Descriptor.Blueprint);
            }
            var fields = new List<IGameData> {
                Text("Advisor role", @ref, r => r.Type?.AsDisplayable()),
                Text("Assignment", @ref, r => r.AssignedTask is { IsStarted: true } task
                    ? Res.Blueprints.GetNameOrBlueprint(task.Event?.EventBlueprint) ?? task.Name : "No active task")
            };
            if (!string.IsNullOrEmpty(Blueprint)) {
                fields.Add(Text("Blueprint", this, member => member.Blueprint));
            }
            if (@ref.GetAccessor().UnderlyingObject["SpecificBonuses"] is JArray) {
                fields.Add(Bonuses());
            }
            Overview = Object(fields);
        }

        private GameDataTable Bonuses()
        {
            var bonuses = Ref.GetAccessor().List<PlayerKingdomLeaderSpecificBonusModel>("SpecificBonuses");
            var candidates = Ref.GetAccessor().UnderlyingObject["PossibleLeaders"] is JArray ? Ref.PossibleLeaders : [];
            var rows = candidates.Append(Blueprint).Concat(bonuses.Select(b => b?.Key))
                .Where(id => !string.IsNullOrEmpty(id)).Distinct(System.StringComparer.OrdinalIgnoreCase)
                .Select(id => new[] { Res.GetLeaderName(id).OrIfEmpty(id), id.Eq(Blueprint) ? "Assigned" : "—",
                    (bonuses.FirstOrDefault(b => b?.Key.Eq(id) == true)?.Value ?? 0).ToString(), id }).ToArray();
            return new GameDataTable(["Advisor", "Role", "Bonus", "Blueprint"], rows) {
                CompactColumns = [1, 2],
                Description = "This bonus applies to the named advisor in this role. Candidate records do not guarantee current availability.",
                IntegerCell = (row, column) => {
                    if (column != 2 || bonuses.Count(b => b?.Key.Eq(row[3]) == true) > 1) {
                        return null;
                    }
                    return Integer($"Bonus for {row[0]}", row, r => int.Parse(r[2]), (r, value) => {
                        var bonus = bonuses.FirstOrDefault(b => b?.Key.Eq(r[3]) == true);
                        if (bonus == null) {
                            bonus = bonuses.Add();
                            bonus.Key = r[3];
                        }
                        bonus.Value = value;
                        r[2] = value.ToString();
                    }, int.MinValue);
                }
            };
        }
        public string Name
        {
            get {
                var leaderName = Res.GetLeaderName(Blueprint);
                if (leaderName.HasValue()) return leaderName;
                return string.Concat("<", Ref.Type.AsDisplayable(), ">");
            }
        }
        public string Blueprint { get; }
        public string PortraitPath
        {
            get {
                if (string.IsNullOrEmpty(Blueprint)) return Res.AppData.Portraits.GetUnknownUri();

                if (Res.TryGetLeader(Blueprint, out var leader)) return Res.GetPortraitsUri(leader.Portrait);
                var unit = _units.FirstOrDefault(u => u.Ref.Descriptor.Blueprint.Eq(Blueprint));
                if (unit is object) return unit.Portrait.Path;
                var id = Res.GetCharacterPotraitIdentifier(Blueprint);
                return Res.GetPortraitsUri(id);
            }
        }
        public IGameDataObject Overview { get; }

        public PlayerKingdomLeaderModel Ref { get; }
    }
}