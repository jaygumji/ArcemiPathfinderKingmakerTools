using System;
using System.Collections.Generic;
using System.Linq;

namespace Arcemi.Models.Warhammer40KRogueTrader
{
    public static class W40KRTBiography
    {
        public static List<IGameData> CreateProperties(W40KRTBlueprintProvider provider, W40KRTSoulMarkFactItemModel[] marks)
        {
            var paths = new[] {
                (Name: "Iconoclast", Direction: "Hope", Id: "676567cf7bb8459abded7ee617d1625e"),
                (Name: "Dogmatic", Direction: "Faith", Id: "1aa7cb5ae17c4ed19aa2596b6bcca9d3"),
                (Name: "Heretical", Direction: "Corruption", Id: "175d1fd853b24f188a4078306ca066ad")
            };
            var properties = new List<IGameData>();
            var lists = new List<IGameData>();
            bool adjustTotals = false;
            foreach (var path in paths) {
                var mark = marks.FirstOrDefault(m => m.Blueprint.Eq(path.Id));
                if (mark is null) {
                    continue;
                }
                // The game stores one base rank in addition to the displayed conviction points.
                properties.Add(GameDataModels.Integer(path.Name, mark, m => m.Rank - 1, (m, v) => m.Rank = v + 1, 0, int.MaxValue - 1));
                var writer = new ChoiceWriter(provider, marks, mark, path.Direction, () => adjustTotals);
                lists.Add(GameDataModels.Object(path.Name, new[] {
                    GameDataModels.RowList(mark.Sources, source => GameDataModels.Object(writer.Label(source.Blueprint), new[] {
                        GameDataModels.Integer("Saved points", source, s => s.PathRank, (s, v) => s.PathRank = v)
                    }, source), source => source.PathRank > 0, writer, itemName: "Choice", nameSize: GameDataSize.Large)
                }, isCollapsable: true));
            }
            if (lists.Count == 0) {
                return properties;
            }
            if (provider.BiographyChoices.Count > 0) {
                properties.Add(GameDataModels.Boolean("Adjust conviction totals when adding or removing known choices",
                    marks, _ => adjustTotals, (_, value) => adjustTotals = value, GameDataSize.Row));
                properties.Add(GameDataModels.Message("Editing biography history does not replay story events. The game displays the original reward even if saved points differ."));
            }
            else {
                properties.Add(GameDataModels.Message("No biography choices loaded. Check the Rogue Trader game folder and localization cache in Settings."));
            }
            properties.AddRange(lists);
            return properties;
        }

        private sealed class ChoiceWriter(W40KRTBlueprintProvider provider, W40KRTSoulMarkFactItemModel[] marks,
            W40KRTSoulMarkFactItemModel mark, string direction, Func<bool> adjustTotals)
            : GameModelCollectionWriter<IGameDataObject, W40KRTSoulMarkSourceModel>
        {
            public override bool IsAddEnabled => provider.BiographyChoices.Count > 0;

            private W40KRTBiographyEntry Find(string id) =>
                id.HasValue() && provider.BiographyChoices.TryGetValue(id, out var choice) && choice.Direction == direction ? choice : null;

            public string Label(string id) => Find(id)?.DisplayName ?? provider.GetNameOrBlueprint(id);

            private IEnumerable<string> ExistingIds() => marks.Where(m => m.Sources is not null)
                .SelectMany(m => m.Sources).Select(source => source.Blueprint);

            public override IReadOnlyList<IBlueprintMetadataEntry> GetAvailableEntries(IEnumerable<IGameDataObject> current)
            {
                var used = ExistingIds().ToHashSet(StringComparer.OrdinalIgnoreCase);
                return provider.BiographyChoices.Values
                    .Where(entry => entry.Direction == direction && !used.Contains(entry.Id))
                    .OrderBy(entry => entry.DisplayName).ToArray();
            }

            public override void BeforeAdd(BeforeAddCollectionItemArgs args)
            {
                if (Find(args.Blueprint) is not { } choice || ExistingIds().Contains(args.Blueprint, StringComparer.OrdinalIgnoreCase)) {
                    throw new InvalidOperationException("Select an unused biography choice for this conviction.");
                }
                args.Obj.Add("m_Blueprint", args.Blueprint);
                args.Obj.Add("m_PathRank", choice.Points);
            }

            public override void AfterAdd(AfterAddCollectionItemArgs<IGameDataObject, W40KRTSoulMarkSourceModel> args)
            {
                if (adjustTotals()) {
                    mark.Rank = (int)Math.Min(int.MaxValue, (long)mark.Rank + args.Model.PathRank);
                }
            }

            public override void AfterRemove(AfterRemoveCollectionItemArgs<IGameDataObject, W40KRTSoulMarkSourceModel> args)
            {
                if (adjustTotals() && Find(args.Model.Blueprint) is not null) {
                    mark.Rank = Math.Max(1, mark.Rank - args.Model.PathRank);
                }
            }
        }
    }
}
