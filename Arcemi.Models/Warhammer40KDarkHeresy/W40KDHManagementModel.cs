using System;
using System.Collections.Generic;
using System.Linq;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHManagementModel : IGameManagementModel
    {
        public W40KDHManagementModel(W40KDHPlayerDocument player, W40KDHPartyData party, IGameResourcesProvider resources)
        {
            if (player?.Data.Investigations is { } investigations) {
                investigations = player.Progress?.Current ?? investigations;
                void Refresh()
                {
                    Overview = Investigations(investigations, resources);
                    _pages = null;
                }
                Refresh();
                if (player.Roster != null) {
                    player.Roster.Changed += () => _pages = null;
                }
                var evidencePage = new W40KDHEvidencePage(player, resources.Blueprints, Refresh);
                var progress = new W40KDHCaseProgressPage(player.Progress, resources.Blueprints,
                    (resources.Blueprints as W40KDHBlueprintProvider)?.Cases, Refresh).Create();
                _createPages = () => {
                    if (resources.Blueprints is W40KDHBlueprintProvider { Cases: { } catalogue } provider && catalogue.Cases.Any()) {
                        var roster = party.Units.Where(u => (player.Roster?.State(u) ?? u.CompanionState) is "InParty" or "InPartyDetached" or "Remote")
                            .Select(u => u.UnitBlueprint).ToHashSet();
                        var met = W40KDHCompanionGuide.MetCompanions(player.Data);
                        var discoveries = new W40KDHDiscoveryPage(player, party, provider, catalogue, Refresh);
                        return [evidencePage.Create(discoveries), discoveries.Studies(), progress,
                            new W40KDHCaseGuide(investigations, provider, catalogue, roster, met, player.Data.Quests).Create()];
                    }
                    return [evidencePage.Create(), GameDataModels.Object("Case guide", [
                        GameDataModels.Message("Set the Dark Heresy game folder to load the case catalogue and evidence links.")
                    ])];
                };
            }
            if (player?.Data.Reputation is { } reputation) {
                var rows = reputation.GetStandings().Select(x => GameDataModels.Object(x.Name, new IGameData[] {
                    GameDataModels.Integer("Respect", x, v => v.Respect,
                        player.CanEditReputation ? (v, n) => v.Respect = Math.Clamp(n, 0, 100) : null, 0, 100),
                    GameDataModels.Integer("Fear", x, v => v.Fear,
                        player.CanEditReputation ? (v, n) => v.Fear = Math.Clamp(n, 0, 100) : null, 0, 100)
                }));
                Resources = GameDataModels.Object("Faction reputation", new IGameData[] {
                    GameDataModels.Message("Respect and Fear range from 0 to 100. Changing them here does not trigger in-game reputation events."),
                    GameDataModels.RowList(new GameModelCollection<IGameDataObject>(rows))
                });
            }
        }

        private static IGameDataObject Investigations(W40KDHInvestigations investigations, IGameResourcesProvider resources)
        {
            var data = new List<IGameData>();
            var details = new List<IGameData>();
            Add("Cases", investigations.Cases, showCorrectCount: true);
            Add("Clues", investigations.Clues);
            Add("Conclusions", investigations.Conclusions);
            if (details.Count == 0) {
                data.Add(GameDataModels.Message("No investigations recorded in this save."));
            }
            data.AddRange(details);
            return GameDataModels.Object("Investigations", data);

            void Add(string title, IReadOnlyList<W40KDHInvestigationEntry> entries, bool showCorrectCount = false)
            {
                if (entries is null) {
                    details.Add(GameDataModels.Message($"Could not read {title.ToLowerInvariant()} from this save.", GameDataMessageType.Warning));
                    return;
                }
                data.Add(GameDataModels.Integer(title, entries, items => items.Count, minValue: 0));
                if (entries.Count == 0) return;
                details.Add(GameDataModels.Separator(title, GameDataSeparatorType.Header));
                var rows = entries.Select(entry => {
                    var name = entry.Blueprint.HasValue() ? resources.Blueprints.GetNameOrBlueprint(entry.Blueprint) : "Unknown";
                    if (entry.Question.HasValue()) name += " — " + resources.Blueprints.GetNameOrBlueprint(entry.Question);
                    var properties = new List<IGameData> {
                        GameDataModels.Text("Status", entry, x => x.Status.OrIfEmpty("Unknown"), size: GameDataSize.Medium)
                    };
                    if (showCorrectCount) {
                        properties.Add(GameDataModels.Text("Correct conclusions", entry, x => x.Correct?.ToString() ?? "—", size: GameDataSize.Small));
                    }
                    else {
                        properties.Add(GameDataModels.Text("Hidden", entry, x => x.Hidden switch { true => "Yes", false => "No", _ => "—" }, size: GameDataSize.Small));
                    }
                    return GameDataModels.Object(name, properties);
                });
                details.Add(GameDataModels.RowList(new GameModelCollection<IGameDataObject>(rows),
                    searchPredicate: (row, term) => row.Name.Contains(term, StringComparison.OrdinalIgnoreCase), nameSize: GameDataSize.Large));
            }
        }

        private readonly Func<IReadOnlyList<IGameDataObject>> _createPages;
        private IReadOnlyList<IGameDataObject> _pages;
        public IReadOnlyList<IGameDataObject> AdditionalPages => _pages ??= _createPages?.Invoke() ?? [];

        public bool IsSupported => Overview is not null || Resources is not null;
        public string DisplayName => "Inquisition";
        public ModelTypeName MemberTypeName { get; } = new ModelTypeName("Members", "Member");
        public IGameModelCollection<IGameManagementMemberModelEntry> Members { get; } = GameModelCollection<IGameManagementMemberModelEntry>.Empty;
        public IReadOnlyList<IGameManagementArmyModelEntry> Armies { get; } = Array.Empty<IGameManagementArmyModelEntry>();
        public IReadOnlyList<IGameManagementTaskModelEntry> Tasks { get; } = Array.Empty<IGameManagementTaskModelEntry>();
        public IGameDataObject Overview { get; private set; }
        public IGameDataObject Resources { get; }
        public IGameDataObject Places => null;
    }
}
