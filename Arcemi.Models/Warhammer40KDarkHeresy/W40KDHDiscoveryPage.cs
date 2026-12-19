using System;
using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHDiscoveryPage(W40KDHPlayerDocument player, W40KDHPartyData party,
        BlueprintProvider provider, W40KDHCaseCatalogue catalogue, Action changed)
    {
        private W40KDHInvestigationProgress Progress => player.Progress;
        private W40KDHInvestigations Saved => Progress?.Current ?? player.Data.Investigations;
        private string Name(string id) => provider.GetNameOrBlueprint(id);
        private string Person(string id) => W40KDHCompanionGuide.NameFor(id) ?? Name(id);

        public IGameDataObject Studies()
        {
            var content = new List<IGameData> {
                Message("The game checks studies on visible clues in open cases. A saved unlock records an earlier check. The game checks the conditions and companion again when you study the clue.")
            };
            if (Saved.Studies == null || Saved.UnlockedStudies == null) {
                content.Add(Message("Some study records could not be read.", GameDataMessageType.Warning));
            }
            if (StudyEntries(false).Count > 0) {
                content.Add(new GameDataBrowser(() => StudyEntries(false), []));
            }
            else {
                content.Add(Message("No studies recorded for visible clues."));
            }
            if (StudyEntries(true).Count > 0) {
                content.Add(new GameDataDisclosure("Other studies for discovered clues · Spoilers",
                    new GameDataBrowser(() => StudyEntries(true), [])));
            }
            return Object("Studies", content);
        }

        private IReadOnlyList<GameDataBrowserEntry> StudyEntries(bool unrecorded)
        {
            var entries = new List<GameDataBrowserEntry>();
            foreach (var item in Saved.Cases ?? []) {
                foreach (var study in catalogue.Studies(item.Blueprint)) {
                    string status = Saved.StudyStatus(study.Id);
                    if (unrecorded != (status == null) || Saved.Clues?.Any(c => c.Blueprint == study.Clue
                        && c.Hidden == false && c.Status is "Found" or "Observed") != true) {
                        continue;
                    }
                    string name = Name(study.Clue) + " · " + (study.Companion == null ? Name(study.Id) : Person(study.Companion));
                    entries.Add(new(name, Name(item.Blueprint), status ?? "No unlock recorded",
                        $"{study.Id} {study.Clue} {Name(item.Blueprint)} {Name(study.Id)}",
                        _ => Study(study.Id, study.Clue)));
                }
            }
            return Unique(entries);
        }

        private W40KDHCompanionModel Companion(string id)
        {
            var unit = party.Units.FirstOrDefault(u => u.UnitBlueprint == id);
            return unit == null ? null : new W40KDHCompanionModel(unit, player.Roster);
        }

        private IGameDataObject Study(string id, string clue)
        {
            var content = new List<IGameData> { Message(Name(clue)), Message(Name(id)) };
            var rule = catalogue.Rule(id);
            if (rule == null) {
                content.Add(Message("The study script could not be decoded. Its requirements and rewards are unknown."));
                return Object("", content);
            }
            if (rule.Companion != null) {
                content.Add(Message($"{Person(rule.Companion)} · {Companion(rule.Companion)?.State ?? "No matching roster entry"}. The companion must be active. A reserve companion can also qualify in capital party mode."));
            }
            if (rule.Requirements.Length > 0) {
                content.Add(Checklist("Unlock conditions", rule.Requirements.Select(Check).ToArray()));
            }
            else {
                content.Add(Message("No additional unlock conditions."));
            }
            content.Add(new GameDataDisclosure("Study rewards · Spoilers", Checklist("Evidence", rule.Rewards.Select(key =>
                new GameDataCheck(Name(key), Record(key)?.Status ?? "Not recorded", GameDataCheckState.Neutral,
                    catalogue.ParentClue(key) is string parent ? "Note for " + Name(parent) : "Clue")).ToArray())));
            if (Saved.Studies?.Contains(id) != true) {
                Offer(content, id);
            }
            return Object("", content);
        }

        private W40KDHInvestigationEntry Record(string id) => (catalogue.EvidenceType(id) switch {
            "BlueprintConclusion" => Saved.Conclusions,
            "BlueprintClue" => Saved.Clues,
            _ => Saved.Addendums
        })?.FirstOrDefault(e => e.Blueprint == id);

        private GameDataCheck Check(W40KDHCaseCatalogue.Requirement condition)
        {
            var record = Record(condition.Id);
            bool present = condition.ActiveCompanion ? Companion(condition.Id)?.IsInParty == true
                : record?.Status is "Found" or "Observed" or "Made" && (!condition.ExcludeHidden || record.Hidden == false);
            string label = condition.ActiveCompanion ? Person(condition.Id) + " in active squad" : Name(condition.Id);
            string requirement = condition.Negated ? "Must be absent" : "Required";
            if (condition.ExcludeHidden) {
                requirement += " · Hidden evidence does not count";
            }
            return new(label, present != condition.Negated ? "Met" : "Unmet",
                present != condition.Negated ? GameDataCheckState.Complete : GameDataCheckState.Pending, requirement);
        }

        internal IGameDataObject Missing()
        {
            return Object([
                Message("Select a clue or note from an open case. Adding it directly leaves the discovery source empty. Use Studies to record an analysis together with its rewards."),
                new GameDataBrowser(MissingEntries, [])
            ]);
        }

        private IReadOnlyList<GameDataBrowserEntry> MissingEntries()
        {
            var open = Saved.Cases.Where(c => c.Status == "Opened").Select(c => c.Blueprint).ToHashSet();
            var entries = new List<GameDataBrowserEntry>();
            foreach (string id in catalogue.EvidenceIds.Where(id => open.Contains(Progress.Owner(id)) && Record(id) == null).OrderBy(Name)) {
                string parent = catalogue.ParentClue(id);
                string group = Name(Progress.Owner(id));
                entries.Add(new(Name(id), group, parent == null ? "Clue" : "Note · " + Name(parent),
                    $"{id} {group} {Name(parent)}", _ => {
                        var content = new List<IGameData>();
                        if (catalogue.Description(id) is string text) {
                            content.Add(Message(text));
                        }
                        if (parent != null) {
                            content.Add(Message($"Parent clue · {Name(parent)}. Adding this note leaves the parent clue unchanged."));
                        }
                        Offer(content, id);
                        return Object("", content);
                    }));
            }
            return Unique(entries);
        }

        private static GameDataBrowserEntry[] Unique(List<GameDataBrowserEntry> entries) =>
            entries.GroupBy(e => e.Name).SelectMany(g => g.Select((e, i) => g.Count() == 1
                ? e : e with { Name = $"{e.Name} ({i + 1})" })).ToArray();

        private void Offer(List<IGameData> content, string id)
        {
            if (Progress == null) {
                content.Add(Message("Investigation edits are unavailable for this save."));
                return;
            }
            var plan = Progress.PreviewDiscovery(id);
            if (plan.Blocker != null) {
                content.Add(Message(plan.Blocker));
                return;
            }
            string label = plan.Study ? "Record study" : "Add evidence";
            string detail = plan.Study ? "Records completion and skips the in-game availability check. Existing evidence keeps its source." : "No discovery source will be recorded.";
            if (plan.Additions.Length > 0) {
                detail += $" New evidence in {Name(Saved.Layout.Area)} · {string.Join(" · ", plan.Additions.Select(Name))}.";
            }
            detail += " Discovery scripts and automatic replacements will not run.";
            content.Add(Recommendation(label, detail, GameDataMessageType.Warning, GameDataModels.Action(label, () => {
                if (Progress.Discover(plan)) {
                    changed();
                }
            }, () => Progress.CanDiscover(plan))));
        }
    }
}
