using System;
using System.Collections.Generic;
using System.Linq;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHGameStateModel : IGameStateModel
    {
        public W40KDHGameStateModel(W40KDHPlayerData player, W40KDHPartyData party, IGameResourcesProvider resources, W40KDHFlags flags, W40KDHEtudes etudes,
            W40KDHRoster roster = null, W40KDHInvestigationProgress progress = null)
        {
            if (player?.Story != null) {
                var saved = player.Story.FirstOrDefault(g => g.Name == "Etudes")?.Values;
                if (saved != null) {
                    EtudeIndex = etudes ?? new W40KDHEtudes(null, saved);
                }
                _sections = new Lazy<IReadOnlyList<IGameDataObject>>(() => {
                    var sections = new List<IGameDataObject>();
                    var alignment = party.Units.FirstOrDefault(u => u.IsMainCharacter)?.Alignment;
                    if (alignment != null) {
                        sections.Add(alignment.Create(resources.Blueprints));
                    }
                    if (resources.Blueprints is W40KDHBlueprintProvider provider) {
                        sections.Add(W40KDHCompanionGuide.Create(player, party, provider, flags, EtudeIndex, roster, progress));
                        sections.Add(provider.Decisions.Outcomes(player.Story, provider, EtudeIndex));
                    }
                    foreach (var group in player.Story.Where(g => !g.IsDialogue && (g.Name != "Etudes" || EtudeIndex == null))) {
                        sections.Add(GameDataModels.Object(group.Name, [Table(group, resources, flags)]));
                    }
                    var dialogue = player.Story.Where(g => g.IsDialogue).Select(group =>
                        GameDataModels.Object(group.Name, [Table(group, resources)])).ToArray();
                    sections.Add(GameDataModels.Object("Dialogue", [
                        GameDataModels.Message("The save records which conversations and choices occurred without their chronological order."),
                        GameDataModels.Tabs(() => dialogue)
                    ]));
                    return sections;
                });
            }
            var quests = player?.Quests;
            if (quests is not null) {
                foreach (var record in W40KDHQuestState.All(quests)) {
                    record.Name = resources.Blueprints.GetNameOrBlueprint(record.Blueprint);
                }
                QuestBook = new QuestBookModel(quests);
            }
        }

        private static IGameData Table(W40KDHStateGroup group, IGameResourcesProvider resources, W40KDHFlags flags = null)
        {
            if (group.Values == null) {
                return GameDataModels.Message($"Could not read {group.Name.ToLowerInvariant()} from this save.", GameDataMessageType.Warning);
            }
            var rows = group.Values.Select(pair => new[] {
                resources.Blueprints.GetNameOrBlueprint(pair.Key), pair.Value, pair.Key
            }).OrderBy(row => row[0]).ToList();
            bool editable = group.Name == "Flags" && flags != null;
            return new GameDataTable(["Name", group.Name == "Flags" ? "Value" : "State", "Blueprint"], rows) {
                Description = editable ? "Adding a flag sets it to zero. A zero value still counts as present. Removing the flag clears its value. Related quests and etudes stay unchanged." : null,
                CompactColumns = [1, 2],
                FlagId = group.Name == "Flags" ? row => row[2] : null,
                FlagEditor = editable ? flags.Attach(rows, resources.Blueprints) : null,
                IntegerCell = editable ? flags.Cell : null
            };
        }

        public EtudeIndex EtudeIndex { get; }
        public bool IsSupported => QuestBook is not null || Sections.Count > 0;
        public IGameStateQuestBook QuestBook { get; }
        private readonly Lazy<IReadOnlyList<IGameDataObject>> _sections;
        public IReadOnlyList<IGameDataObject> Sections => _sections?.Value ?? [];

        private sealed record QuestBookModel(IReadOnlyList<IGameStateQuestEntry> Entries) : IGameStateQuestBook;
    }
}
