using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using static Arcemi.Models.GameDataModels;

namespace Arcemi.Models.PathfinderWotr
{
    public static class WotrCrusadeRelics
    {
        // World/Crusade/Events/Relics in blueprints.zip. Selection is the index in m_EventSolutions
        // across ALL forms. Some events interleave their solutions by enchantment instead of form.
        private sealed record Relic(string Name, string SourceName, int Act, string Source, string Etude, string ReforgeProject,
            string ReforgeEvent, string EnchantEvent, Form[] Forms);
        private sealed record Form(string Name, int? Selection, string Project, string Intermediate, Outcome[] Outcomes);
        private sealed record Outcome(int Selection, string Item, string Name, string ChoiceKey, string DescriptionKey);
        private const string Unknown = "Not recorded";
        private const string Completed = "Completed";

        private static readonly Relic[] Catalogue = Load();

        private static Relic[] Load()
        {
            using var stream = typeof(WotrCrusadeRelics).Assembly.GetManifestResourceStream(
                "Arcemi.Models.PathfinderWotr.WotrCrusadeRelics.json");
            using var reader = new StreamReader(stream);
            return JsonConvert.DeserializeObject<Relic[]>(reader.ReadToEnd());
        }

        internal static IEnumerable<string> TextKeys => Catalogue.SelectMany(r => r.Forms)
            .SelectMany(f => f.Outcomes).SelectMany(o => new[] { o.ChoiceKey, o.DescriptionKey });

        public static IGameDataObject Create(PlayerModel player, InventoryModel inventory = null)
        {
            return Object("Relics", [new GameDataBrowser(() => Entries(player, inventory), [
                new("Found only", entry => entry.Status != Unknown, true),
                new("Hide completed", entry => entry.Status != Completed)
            ])]);
        }

        private static IReadOnlyList<GameDataBrowserEntry> Entries(PlayerModel player, InventoryModel inventory)
        {
            var kingdom = player.Kingdom;
            var history = (kingdom?.EventHistory ?? []).Where(e => !e.WasIgnored).ToLookup(e => e.Event);
            var active = (kingdom?.ActiveEvents ?? []).Where(e => !e.IsFinished).Select(e => e.EventBlueprint).ToHashSet();
            var started = (kingdom?.ActiveTasks ?? []).Where(t => t.IsStarted).Select(t => t.Event?.EventBlueprint)
                .Where(id => id != null).ToHashSet();
            var items = new HashSet<string>();
            foreach (var container in new[] { inventory, player.SharedStash }) {
                if (container?.Items != null) {
                    items.UnionWith(container.Items.Select(item => item.Blueprint));
                }
            }
            items.Remove(null);
            var etudes = player.EtudesSystem?.EtudesData?
                .Where(e => e.Value is EtudeStates.Started or EtudeStates.Completed).Select(e => e.Key).ToHashSet();

            var entries = new List<GameDataBrowserEntry>();
            foreach (var relic in Catalogue.OrderBy(r => r.Act).ThenBy(r => r.Name)) {
                var final = history[relic.EnchantEvent].LastOrDefault();
                var first = history[relic.ReforgeEvent].LastOrDefault();
                var outcomes = relic.Forms.SelectMany(f => f.Outcomes);
                var reward = final != null
                    ? outcomes.FirstOrDefault(o => o.Selection == final.SelectedSolutionIndex)
                    : outcomes.FirstOrDefault(o => o.Item != relic.Source && items.Contains(o.Item));
                var chosen = relic.Forms.FirstOrDefault(f => f.Outcomes.Contains(reward))
                    ?? relic.Forms.FirstOrDefault(f => f.Selection.HasValue && f.Selection == first?.SelectedSolutionIndex)
                    ?? relic.Forms.FirstOrDefault(f => items.Contains(f.Intermediate) || active.Contains(f.Project)
                        || started.Contains(f.Project) || history.Contains(f.Project));

                string status;
                if (final != null || reward != null) {
                    status = Completed;
                }
                else if (active.Contains(relic.EnchantEvent) || relic.Forms.Any(f => history.Contains(f.Project))) {
                    status = "Choose enchantment";
                }
                else if (relic.Forms.Any(f => started.Contains(f.Project))) {
                    status = "Enchanting";
                }
                else if (chosen != null || first != null) {
                    status = "Ready to enchant";
                }
                else if (relic.ReforgeEvent != null && (active.Contains(relic.ReforgeEvent) || history.Contains(relic.ReforgeProject))) {
                    status = "Choose item type";
                }
                else if (started.Contains(relic.ReforgeProject)) {
                    status = "Restoring";
                }
                else if (items.Contains(relic.Source) || etudes?.Contains(relic.Etude) == true
                    || (relic.ReforgeProject != null && active.Contains(relic.ReforgeProject))) {
                    status = "Found";
                }
                else {
                    status = Unknown;
                }
                entries.Add(Entry(relic, status, chosen, reward));
            }
            return entries;
        }

        private static GameDataBrowserEntry Entry(Relic relic, string status, Form chosen, Outcome reward)
        {
            var provider = GameDefinition.Pathfinder_WrathOfTheRighteous.Resources.Blueprints as WotrBlueprintProvider;
            string Text(string key) => Regex.Replace(provider?.DialogueText(key) ?? "", @"\{/?g[^}]*\}|\[Choice effects\]", "").Trim();

            var pages = new List<(IGameDataObject Page, string Search)>();
            foreach (var form in relic.Forms.OrderByDescending(f => f == chosen)) {
                var rows = new List<GameDataCheck>();
                var search = new List<string> { form.Name };
                foreach (var outcome in form.Outcomes) {
                    string choice = Text(outcome.ChoiceKey);
                    string effect = Text(outcome.DescriptionKey);
                    search.AddRange([outcome.Name, choice, effect]);
                    bool selected = reward == outcome;
                    rows.Add(new GameDataCheck(outcome.Name, selected ? "Selected" : $"Option {rows.Count + 1}",
                        selected ? GameDataCheckState.Complete : GameDataCheckState.Neutral,
                        (choice.Length > 0 ? choice + "\n" : "") + (effect.Length > 0 ? effect
                            : "Item description unavailable. Check the WotR game folder and English localization files.")));
                }
                string title = form == chosen && relic.Forms.Length > 1 ? $"{form.Name} (selected)" : form.Name;
                string heading = relic.SourceName == relic.Name ? "Enchantment choices" : $"Enchantment choices · {relic.SourceName}";
                pages.Add((Object(title, [Checklist(heading, rows)]), string.Join("\n", search)));
            }
            return new GameDataBrowserEntry(relic.Name, $"Act {relic.Act}", status,
                string.Join("\n", pages.Select(p => p.Search).Prepend(relic.SourceName)),
                term => Tabs(() => pages.OrderByDescending(p => p.Search.Contains(term, StringComparison.OrdinalIgnoreCase))
                    .Select(p => p.Page).ToArray()));
        }
    }
}
