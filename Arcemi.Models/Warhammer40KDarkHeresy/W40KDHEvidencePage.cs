using System;
using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHEvidencePage(W40KDHPlayerDocument player, BlueprintProvider provider, Action changed)
    {
        private readonly W40KDHCaseCatalogue _catalogue = (provider as W40KDHBlueprintProvider)?.Cases;

        public IGameDataObject Create(W40KDHDiscoveryPage discoveries = null)
        {
            var saved = player.Progress?.Current ?? player.Data.Investigations;
            var content = new List<IGameData> {
                Message("Existing evidence keeps its source and location. Changes do not run discovery events or award XP.")
            };
            if (saved.Clues == null || saved.Addendums == null) {
                content.Add(Message("Some evidence records could not be read.", GameDataMessageType.Warning));
            }
            var entries = (saved.Clues ?? []).Select(e => (Entry: e, Kind: "Clue"))
                .Concat((saved.Addendums ?? []).Select(e => (Entry: e, Kind: "Note")))
                .GroupBy(item => Name(item.Entry.Blueprint))
                .SelectMany(group => group.Select((item, index) => Build(item.Entry, item.Kind,
                    group.Count() == 1 ? group.Key : $"{group.Key} ({index + 1})")))
                .ToArray();
            if (entries.Length == 0) {
                content.Add(Message("No saved clues or notes are available."));
            }
            else {
                content.Add(new GameDataBrowser(() => entries.Select(create => create()).ToArray(), []));
            }
            if (player.Progress != null && discoveries != null) {
                content.Add(new GameDataDisclosure("Add missing evidence · Spoilers",
                    discoveries.Missing()));
            }
            return Object("Evidence", content);
        }

        private string Name(string id) => id.HasValue() ? provider.GetNameOrBlueprint(id) : "Unknown";

        private Func<GameDataBrowserEntry> Build(W40KDHInvestigationEntry entry, string kind, string name)
        {
            string id = entry.Blueprint;
            string Link(string type) => id.HasValue() ? _catalogue?.Links(id, type).FirstOrDefault() : null;
            string owner = Link("BlueprintCase");
            string parent = kind == "Note" ? Link("BlueprintClue") : null;
            string group = owner == null ? kind + "s" : Name(owner);
            string source = _catalogue?.Source(entry.Source) ?? Name(entry.Source);
            string area = _catalogue?.Source(entry.PlaceOfIssue) ?? Name(entry.PlaceOfIssue);
            string description = id.HasValue() ? _catalogue?.Description(id) : null;
            string search = $"{kind} {group} {id} {source} {area} {Name(parent)} {description}";
            return () => {
                string status = $"{kind} · {entry.Status ?? "Unknown"}" + (entry.Hidden == true ? " · Hidden" : "");
                return new GameDataBrowserEntry(name, group, status, search + " " + status,
                    _ => Details(entry, status, parent, source, area, description));
            };
        }

        private IGameDataObject Details(W40KDHInvestigationEntry entry, string status, string parent,
            string source, string area, string description)
        {
            var data = new List<IGameData> { Message(status) };
            if (parent != null) {
                data.Add(Message("Clue · " + Name(parent)));
                if (entry is { Status: "Found", Hidden: false } && player.Progress?.Visible(parent) == false) {
                    data.Add(Message($"This note is recorded. The game also requires the {Name(parent)} clue to be visible before the note can support a conclusion."));
                }
            }
            if (description.HasValue() && description != Name(entry.Blueprint)) {
                data.Add(Message(description));
            }
            data.Add(Message($"Source · {source}"));
            data.Add(Message($"Location · {area}"));
            data.Add(Message(entry.Blueprint ?? "Unknown blueprint"));
            if (entry.Evidence is { } evidence && player.CanEditEvidence(evidence)) {
                void Add(string label, Action change) => data.Add(GameDataModels.Action(label, () => {
                    change();
                    changed();
                }));

                if (!evidence.Found || evidence.CanRemove) {
                    Add(evidence.Found ? "Mark not found" : "Mark found", () => evidence.SetFound(!evidence.Found));
                }
                else {
                    data.Add(Message("Removal and hiding are locked because a conclusion depends on this evidence or its dependencies could not be verified.", GameDataMessageType.Warning));
                }
                if (evidence.Found && (evidence.Hidden || evidence.CanRemove)) {
                    Add(evidence.Hidden ? "Reveal" : "Hide", () => evidence.SetHidden(!evidence.Hidden));
                }
                if (evidence.Observed is bool observed) {
                    data.Add(Message($"Observed · {(observed ? "Yes" : "No")}. Editing this flag does not award or reverse XP. Marking a clue unobserved may let the game award XP again."));
                    if (evidence.Found) {
                        Add(observed ? "Mark unobserved" : "Mark observed", () => evidence.SetObserved(!observed));
                    }
                }
            }
            else {
                bool added = !(player.Data.Investigations.Clues ?? []).Concat(player.Data.Investigations.Addendums ?? []).Contains(entry);
                data.Add(Message(added ? "New evidence. Further edits are available after saving and reopening."
                    : "Read-only. The evidence record or save checksum could not be verified."));
            }
            return Object("", data);
        }
    }
}
