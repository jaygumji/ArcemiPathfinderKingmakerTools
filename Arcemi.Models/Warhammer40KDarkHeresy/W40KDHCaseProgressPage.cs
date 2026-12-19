using System;
using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHCaseProgressPage(W40KDHInvestigationProgress progress, BlueprintProvider provider,
        W40KDHCaseCatalogue catalogue, Action changed)
    {
        private const string NoAnswerEffect = "Story checks treat a case closed without an answer as failed. An incorrect answer still counts as answered.";

        private string Name(string id) => provider.GetNameOrBlueprint(id);

        public IGameDataObject Create()
        {
            if (progress == null) {
                return Object("Case progress", [Message("The editor could not verify the investigation fields or save checksum. Case progress is read-only.")]);
            }
            return Object("Case progress", [
                Message("Select a case to review questions, record an answer or reopen it. Conclusions appear when already made or when both sources of a pair are visible. A note also requires its parent clue."),
                Message("Editing the save does not run case scripts, trigger events or grant rewards.", GameDataMessageType.Warning),
                new GameDataBrowser(Entries, [])
            ]);
        }

        private IReadOnlyList<GameDataBrowserEntry> Entries()
        {
            var entries = new List<GameDataBrowserEntry>();
            foreach (var item in progress.Current.Cases.Where(c => c.Blueprint.HasValue())) {
                string owner = item.Blueprint;
                string group = Name(owner);
                entries.Add(new(group, "Cases", progress.Current.CaseStatus(item), owner, _ => Case(item)));
                foreach (string id in progress.Conclusions(owner)) {
                    bool made = progress.Made(id);
                    var pairs = catalogue.Pairs(id).Where(p => progress.AvailableSource(p.First) && progress.AvailableSource(p.Second))
                        .Select(p => $"{Name(p.First)} + {Name(p.Second)}").ToArray();
                    if (!made && pairs.Length == 0) {
                        continue;
                    }
                    var plan = progress.Preview(id);
                    string status = made ? progress.Visible(id) ? "Made" : "Made · Hidden"
                        : plan.Blocker != null ? "Blocked" : plan.ChangesOtherConclusions ? "Can replace" : "Available";
                    entries.Add(new(Name(id), group, status, $"{id} {group} {string.Join(" ", pairs)}",
                        _ => Conclusion(plan, pairs)));
                }
            }
            return entries.GroupBy(e => e.Name).SelectMany(g => g.Select((e, i) =>
                g.Count() == 1 ? e : e with { Name = $"{e.Name} ({i + 1})" })).ToArray();
        }

        private IGameDataObject Case(W40KDHInvestigationEntry item)
        {
            var data = new List<IGameData> {
                Message($"{progress.Current.CaseStatus(item)} · {progress.Conclusions(item.Blueprint).Count(progress.Made)} conclusions made")
            };
            if (item.Question != null) {
                data.Add(Message("Recorded question · " + Name(item.Question)));
                data.Add(Message(item.Answer == null ? "Closed without an answer" : "Recorded answer · " + Name(item.Answer)));
            }
            if (progress.CaseBlocker(item.Blueprint) is string reason) {
                data.Add(Message(reason, GameDataMessageType.Warning));
            }
            else {
                bool close = item.Status == "Opened";
                var questions = catalogue.Options(item.Blueprint);
                if (!close) {
                    data.Add(Message("Reopening clears the question and answer and reveals hidden clues, notes and conclusions for this case."));
                    data.Add(GameDataModels.Action("Reopen case", () => {
                        if (progress.SetClosed(item.Blueprint, false)) {
                            changed();
                        }
                    }, size: GameDataSize.Large));
                }
                if (questions.Count > 0) {
                    data.Add(Message("The game selects a question using story conditions. Choosing one here overrides those checks and closes the case. Conclusions stay unchanged."));
                    foreach (string question in questions) {
                        data.Add(new GameDataDisclosure(Name(question) + " · Spoilers", Choices(item, question)));
                    }
                }
                else if (close && !catalogue.Links(item.Blueprint, "BlueprintCaseQuestion").Any()) {
                    data.Add(Message("No verified questions are available. " + NoAnswerEffect));
                    data.Add(GameDataModels.Action("Close without answer", () => {
                        if (progress.SetClosed(item.Blueprint, true)) {
                            changed();
                        }
                    }, size: GameDataSize.Large));
                }
                else if (questions.Count == 0) {
                    data.Add(Message("The question list could not be verified."));
                }
            }
            return Object("", data);
        }

        private IGameDataObject Choices(W40KDHInvestigationEntry item, string question)
        {
            var content = new List<IGameData>();
            var answers = catalogue.Options(question);
            if (answers.Count > 0) {
                foreach (string id in answers) {
                    var rule = catalogue.AnswerEvidence(id);
                    string name = rule == null ? Name(id) : Name(rule.Related);
                    string status = item.Answer == id ? "Recorded" : id == catalogue.RightAnswer(question) ? "Correct" : "Alternative";
                    content.Add(new GameDataDisclosure($"{name} · {status}", Answer(item, question, id, rule)));
                }
            }
            else {
                content.Add(Message("This question has no verified answer choices."));
            }
            if (progress.CanRecord(item, question, null)) {
                content.Add(Message(NoAnswerEffect));
                content.Add(RecordAction(item, question, null, item.Answer == null ? "Close without answer" : "Clear answer and keep case closed"));
            }
            return Object("", content);
        }

        private IGameDataObject Answer(W40KDHInvestigationEntry item, string question, string id, W40KDHCaseCatalogue.AnswerRule rule)
        {
            var content = new List<IGameData> {
                Message(Name(id)), Message(id == catalogue.RightAnswer(question) ? "Correct answer" : "Alternative answer")
            };
            if (rule == null) {
                content.Add(Message("Evidence requirements could not be verified."));
            }
            else {
                bool related = progress.Visible(rule.Related);
                var checks = new List<GameDataCheck> {
                    new(Name(rule.Related), related ? "Present" : "Missing",
                        related ? GameDataCheckState.Complete : GameDataCheckState.Pending, "Required evidence")
                };
                int highest = 0;
                for (int i = 0; i < rule.Degrees.Length; i++) {
                    var items = rule.Degrees[i];
                    bool met = related && (items.Length == 0 || items.Any(progress.Visible));
                    if (met) {
                        highest = i + 1;
                    }
                    checks.Add(new($"Degree {i + 1}", met ? "Met" : "Unmet",
                        met ? GameDataCheckState.Complete : GameDataCheckState.Pending,
                        items.Length == 0 ? "No additional evidence" : "Any of · " + string.Join(" · ", items.Select(Name))));
                }
                content.Add(Checklist(highest == 0 ? "Missing evidence" : $"Highest supported degree · {highest}", checks));
            }
            if (progress.CanRecord(item, question, id)) {
                content.Add(Recommendation(item.Status == "Opened" ? "Close case with this answer" : "Change the recorded result",
                    "Future story checks can use this answer and the visible evidence. This edit skips availability checks and leaves prior dialogue, quest and etude changes in place.",
                    GameDataMessageType.Warning, RecordAction(item, question, id, "Record answer")));
            }
            return Object("", content);
        }

        private IGameDataAction RecordAction(W40KDHInvestigationEntry item, string question, string answer, string label) =>
            GameDataModels.Action(label, () => {
                if (progress.Record(item, question, answer)) {
                    changed();
                }
            }, () => progress.CanRecord(item, question, answer));

        private IGameDataObject Conclusion(W40KDHInvestigationProgress.ConclusionPlan plan, string[] pairs)
        {
            string id = plan.Target;
            var data = new List<IGameData>();
            if (catalogue.Description(id) is string description) {
                data.Add(Message(description));
            }
            foreach (string pair in pairs) {
                data.Add(Message("Visible sources · " + pair));
            }
            if (plan.Blocker != null) {
                data.Add(Message(plan.Blocker, GameDataMessageType.Warning));
            }
            else {
                void Apply()
                {
                    if (progress.Apply(plan)) {
                        changed();
                    }
                }
                if (plan.ChangesOtherConclusions) {
                    var changes = new List<GameDataCheck> {
                        new(Name(id), plan.Make ? "Make" : "Remove", plan.Make ? GameDataCheckState.Pending : GameDataCheckState.Warning)
                    };
                    foreach (string other in plan.Competing) {
                        changes.Add(new(Name(other), "Remove", GameDataCheckState.Warning, "Competing conclusion"));
                    }
                    foreach (string other in plan.Dependent) {
                        changes.Add(new(Name(other), "Remove", GameDataCheckState.Warning, "Depends on a removed conclusion"));
                    }
                    data.Add(Checklist("Proposed changes", changes));
                    string title = plan.Make ? "Replace competing conclusions" : "Remove linked conclusions";
                    data.Add(Recommendation(title, "All listed changes will be applied together. Clues and notes stay unchanged.",
                        GameDataMessageType.Warning, GameDataModels.Action("Review and confirm", Apply, () => progress.CanApply(plan))));
                }
                else {
                    data.Add(GameDataModels.Action(plan.Make ? "Make conclusion" : "Remove conclusion", Apply,
                        () => progress.CanApply(plan), size: GameDataSize.Large));
                }
            }
            data.Add(Message(id));
            return Object("", data);
        }
    }
}
