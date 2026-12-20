using System;
using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHCaseGuide(W40KDHInvestigations saved, W40KDHBlueprintProvider provider, W40KDHCaseCatalogue catalogue,
        IReadOnlySet<string> roster = null, IReadOnlySet<string> met = null,
        IReadOnlyList<W40KDHQuest> quests = null)
    {
        private const string ParentMissing = "Note found · parent clue unavailable";

        private string Name(string id) => provider.GetNameOrBlueprint(id);

        public IGameDataObject Create()
        {
            var progress = new List<GameDataBrowserEntry>();
            var full = new List<GameDataBrowserEntry>();
            var dashboard = new List<string[]>();
            foreach (string id in catalogue.Cases.OrderBy(Name)) {
                var current = saved.Cases?.FirstOrDefault(c => c.Blueprint == id);
                if (current == null && provider.Get(id).Name.Original == "TestCase") {
                    continue;
                }
                var clues = catalogue.Links(id, "BlueprintClue").ToArray();
                var conclusions = catalogue.Links(id, "BlueprintConclusion").ToArray();
                var found = clues.Where(VisibleClue).ToArray();
                var made = conclusions.Where(VisibleConclusion).ToArray();
                var notes = (saved.Addendums ?? [])
                    .Where(note => note.Hidden == false && note.Status == "Found" && note.Blueprint.HasValue())
                    .DistinctBy(note => note.Blueprint)
                    .Where(note => catalogue.Links(note.Blueprint, "BlueprintCase").FirstOrDefault() == id
                        || clues.Contains(catalogue.ParentClue(note.Blueprint)))
                    .ToLookup(note => catalogue.ParentClue(note.Blueprint));
                int noteCount = notes.Sum(group => group.Count());
                if (current != null || found.Length > 0 || made.Length > 0 || noteCount > 0) {
                    var studies = catalogue.Studies(id).Where(s => found.Contains(s.Clue)).ToArray();
                    string Count(bool known, int value) => known ? value.ToString() : "—";
                    dashboard.Add([Name(id), saved.CaseStatus(current) ?? "—", Count(saved.Clues != null, found.Length), Count(saved.Addendums != null, noteCount),
                        Count(saved.Studies != null, studies.Count(s => saved.Studies?.Contains(s.Id) == true)),
                        Count(saved.Conclusions != null, made.Length),
                        Count(saved.Studies != null && saved.UnlockedStudies != null,
                            studies.Count(s => saved.StudyStatus(s.Id) == "Condition met"))]);
                    progress.Add(Entry(id, current, found, made, notes, false));
                }
                full.Add(Entry(id, current, clues, conclusions, notes, true));
            }

            var content = new List<IGameData>();
            if (saved.Cases == null || saved.Clues == null || saved.Conclusions == null) {
                content.Add(Message("Some investigation records could not be read. Progress may be incomplete.", GameDataMessageType.Warning));
            }
            if (progress.Count > 0) {
                content.Add(Separator("Investigation progress", GameDataSeparatorType.Header));
                content.Add(new GameDataTable(["Case", "Status", "Clues found", "Notes", "Studies recorded", "Conclusions", "Unlocked analyses"], dashboard) { CompactColumns = [1, 2, 3, 4, 5, 6] });
                content.Add(new GameDataBrowser(() => progress, []));
            }
            else {
                content.Add(Message("No case progress matched the installed game data. You can still browse the case catalogue below."));
            }
            content.Add(new GameDataDisclosure("Reveal spoilers · All cases, evidence and possible solutions",
                new GameDataBrowser(() => full, [])));
            return Object("Case guide", content);
        }

        private W40KDHInvestigationEntry Clue(string id) => saved.Clues?.FirstOrDefault(c => c.Blueprint == id);
        private W40KDHInvestigationEntry Conclusion(string id) => saved.Conclusions?.FirstOrDefault(c => c.Blueprint == id);
        private bool VisibleClue(string id) => Clue(id) is { Hidden: not true, Status: "Found" or "Observed" };
        private bool VisibleConclusion(string id) => Conclusion(id) is { Hidden: not true, Status: "Made" };

        private List<string[]> Connections(IEnumerable<string> clues)
        {
            // Only compare discoveries in this case, even in the full catalogue.
            var found = clues.Select(Clue)
                .Where(c => c is { Hidden: false, Status: "Found" or "Observed" })
                .Select(c => (Clue: c, References: catalogue.Links(c.Blueprint, "BlueprintClue").ToHashSet()))
                .ToArray();
            var rows = new List<string[]>();
            for (int i = 0; i < found.Length; i++) {
                var (first, references) = found[i];
                for (int j = i + 1; j < found.Length; j++) {
                    var (second, reverse) = found[j];
                    bool linked = references.Contains(second.Blueprint) || reverse.Contains(first.Blueprint);
                    bool shared = first.Source.HasValue() && first.Source == second.Source;
                    if (!linked && !shared) {
                        continue;
                    }
                    string reason = linked && shared ? "Clue reference and shared source"
                        : linked ? "Clue reference" : "Shared source";
                    rows.Add([Name(first.Blueprint), Name(second.Blueprint), reason]);
                }
            }
            return rows;
        }

        private string EvidenceLabel(string id)
        {
            if (catalogue.EvidenceType(id) == "BlueprintClueAddendum") {
                string parent = catalogue.ParentClue(id);
                return (parent == null ? "Note" : Name(parent)) + " · " + Name(id);
            }
            return Name(id);
        }

        private string EvidenceStatus(string id)
        {
            bool conclusion = catalogue.EvidenceType(id) == "BlueprintConclusion";
            var entries = catalogue.EvidenceType(id) switch {
                "BlueprintClueAddendum" => saved.Addendums,
                "BlueprintConclusion" => saved.Conclusions,
                _ => saved.Clues
            };
            if (entries == null) {
                return "Unknown";
            }
            var record = entries.FirstOrDefault(e => e.Blueprint == id);
            if (record?.Hidden == true) {
                return "Hidden";
            }
            if (record != null && (record.Hidden == null || record.Status == null)) {
                return "Unknown";
            }
            if (conclusion) {
                return record?.Status == "Made" ? "Made" : "Not made";
            }
            if (record?.Status is not ("Found" or "Observed")) {
                return "Missing";
            }
            if (catalogue.EvidenceType(id) == "BlueprintClueAddendum") {
                if (catalogue.ParentClue(id) is not string parent || saved.Clues == null) {
                    return "Unknown";
                }
                if (Clue(parent) is not { Hidden: false, Status: "Found" or "Observed" }) {
                    return ParentMissing;
                }
            }
            return "Found";
        }

        private GameDataTable MissingSources(string caseId)
        {
            bool Present(string id) => EvidenceStatus(id) is "Found" or "Made";
            var rows = new List<string[]>();
            foreach (string id in catalogue.Links(caseId, "BlueprintConclusion").Distinct()) {
                var pairs = catalogue.Pairs(id);
                if (EvidenceStatus(id) != "Not made" || pairs.Any(p => Present(p.First) && Present(p.Second))) {
                    continue;
                }
                foreach (var (first, second) in pairs.Distinct()) {
                    bool haveFirst = Present(first);
                    if (haveFirst == Present(second)) {
                        continue;
                    }
                    string missing = haveFirst ? second : first;
                    string status = EvidenceStatus(missing);
                    if (status != "Unknown") {
                        string required = status == ParentMissing ? Name(catalogue.ParentClue(missing)) : EvidenceLabel(missing);
                        rows.Add([Name(id), EvidenceLabel(haveFirst ? first : second), required, status]);
                    }
                }
            }
            return new GameDataTable(["Conclusion", "Already have", "Still needed", "Status"], rows);
        }

        private GameDataTable EvidenceTable(string[] conclusions)
        {
            var rows = new List<string[]>();
            foreach (string key in conclusions) {
                var pairs = catalogue.Pairs(key);
                for (int i = 0; i < pairs.Count; i++) {
                    var (first, second) = pairs[i];
                    rows.Add([Name(key), $"Pair {i + 1}", EvidenceLabel(first), EvidenceStatus(first),
                        EvidenceLabel(second), EvidenceStatus(second)]);
                }
                if (pairs.Count == 0) {
                    foreach (string clue in catalogue.Evidence(key).Distinct()) {
                        rows.Add([Name(key), "Related only", Name(clue), EvidenceStatus(clue), "—", "—"]);
                    }
                }
            }
            return new GameDataTable(["Conclusion", "Link", "First source", "Status", "Second source", "Status"], rows) { CompactColumns = [1] };
        }

        private void AddNextSteps(List<IGameData> sections, string id, W40KDHInvestigationEntry current)
        {
            if (current?.Status == "Closed") {
                if (saved.CaseStatus(current) == "Closed · Failed") {
                    sections.Add(Recommendation("Closed without an answer",
                        "Story checks treat this as a failed case. Open Case progress to review the question and possible answers or reopen the case.",
                        GameDataMessageType.Warning));
                }
                return;
            }
            if (current?.Status != "Opened") {
                return;
            }

            // The quest blueprints reference these cases. Their localized titles can differ.
            string questId = id switch {
                "bab41c6d675f45988cf9ea2526c0e0fd" => "b1de65cde032453fbfc3448690d6567d", // Missing Persons
                "2bde48fbd15540abaa6ff2b29d9b0ff0" => "04b059c880b948a7a2aabc86d634d4c0", // On the Trail
                _ => null
            };
            if (questId != null && W40KDHGuideProgress.QuestStep(quests?.FirstOrDefault(q => q.Blueprint == questId), provider) is { } step) {
                sections.Add(step);
            }

            // GetAvailableConclusions checks one complete pair. Keep the resulting deduction out of the guide.
            bool Present(string key) => EvidenceStatus(key) is "Found" or "Made";
            var pairs = catalogue.Links(id, "BlueprintConclusion").Where(c => EvidenceStatus(c) == "Not made")
                .SelectMany(c => catalogue.Pairs(c)).Where(p => Present(p.First) && Present(p.Second))
                .Distinct().Select(p => new GameDataCheck(EvidenceLabel(p.First) + " + " + EvidenceLabel(p.Second),
                    "Pair found", GameDataCheckState.Pending)).ToArray();
            if (pairs.Length > 0) {
                sections.Add(Recommendation("Compare evidence", "Both sources are visible. Check Case progress for the resulting conclusions and any conflicting deductions."));
                sections.Add(Checklist("Evidence pairs to compare", pairs));
            }

            var studies = W40KDHGuideProgress.PendingStudies(saved, catalogue, id)
                .Where(s => s.Companion == null || roster?.Contains(s.Companion) == true)
                .GroupBy(s => s.Companion)
                .Select(group => new GameDataCheck(group.Key == null ? "Independent analysis" : W40KDHCompanionGuide.NameFor(group.Key) ?? Name(group.Key),
                    "Review", GameDataCheckState.Pending, string.Join(" · ", group.Select(s => Name(s.Clue)).Distinct()))).ToArray();
            if (studies.Length > 0) {
                sections.Add(Recommendation("Review pending analyses", "These clues have a recorded analysis trigger. Open Studies to check current requirements and squad membership."));
                sections.Add(Checklist("Clues to study", studies));
            }
        }

        private GameDataBrowserEntry Entry(string id, W40KDHInvestigationEntry current, string[] clues,
            string[] conclusions, ILookup<string, W40KDHInvestigationEntry> notes, bool reveal)
        {
            var sections = new List<IGameData>();
            var search = new List<string> { id };
            if (catalogue.Description(id) is string description) {
                sections.Add(Message(description));
                search.Add(description);
            }
            if (current?.Correct is int correct && correct > 0) {
                sections.Add(Message($"Legacy correct conclusions · {correct}"));
            }
            var questions = new List<GameDataCheck>();
            foreach (string question in catalogue.Links(id, "BlueprintCaseQuestion")) {
                bool active = current?.Question == question;
                if (!reveal && !active) {
                    continue;
                }
                string answer = active ? current.Answer : null;
                string right = reveal ? catalogue.RightAnswer(question) : null;
                string selected = answer == null ? null : $"Selected · {Name(answer)}";
                string solution = right == null ? null : $"Correct answer · {Name(right)}";
                string detail = string.Join("\n", new[] { selected, solution }.Where(s => s != null));
                string status = answer == null ? "No recorded answer" : right == null ? "Answered"
                    : answer == right ? "Correct" : "Incorrect";
                questions.Add(new GameDataCheck(Name(question), status, status switch {
                    "Correct" => GameDataCheckState.Complete,
                    "Incorrect" => GameDataCheckState.Warning,
                    _ => GameDataCheckState.Neutral
                }, detail));
                search.AddRange([Name(question), detail]);
            }
            if (questions.Count > 0) {
                sections.Add(Checklist("Questions", questions));
            }

            var sources = new Dictionary<(string Place, string Source), List<string>>();
            void AddSource(string label, W40KDHInvestigationEntry record)
            {
                if (record is not { Hidden: false, Status: "Found" or "Observed" }) {
                    return;
                }
                string place = catalogue.Source(record.PlaceOfIssue);
                string dialogue = catalogue.Source(record.Source);
                if (place != null || dialogue != null) {
                    var key = (record.PlaceOfIssue, record.Source);
                    if (!sources.TryGetValue(key, out var labels)) {
                        sources[key] = labels = new List<string>();
                        search.AddRange([place, dialogue]);
                    }
                    labels.Add(label);
                }
            }

            var evidence = clues.Select(key => {
                var details = new List<string>();
                if (catalogue.Description(key) is string descriptionText) {
                    details.Add(descriptionText);
                }
                var clue = Clue(key);
                AddSource(Name(key), clue);
                foreach (var note in notes[key]) {
                    details.Add("Note · " + Name(note.Blueprint));
                    if (VisibleClue(key)) {
                        bool shared = note.Source == clue.Source && note.PlaceOfIssue == clue.PlaceOfIssue;
                        string prefix = shared ? "Note" : Name(key) + " · Note";
                        AddSource(prefix + " · " + Name(note.Blueprint), note);
                    }
                }
                string detail = string.Join(" · ", details);
                search.AddRange([Name(key), detail]);
                return new GameDataCheck(Name(key), clue?.Status ?? "Not recorded",
                    VisibleClue(key) ? GameDataCheckState.Complete : GameDataCheckState.Pending, detail);
            }).ToArray();
            var deductions = conclusions.Select(key => {
                var related = catalogue.Evidence(key).Distinct().Where(c => reveal || VisibleClue(c)).Select(Name).ToArray();
                string detail = related.Length == 0 ? null : "Related evidence · " + string.Join(" · ", related);
                search.AddRange([Name(key), detail]);
                return new GameDataCheck(Name(key), Conclusion(key)?.Status ?? "Not recorded",
                    VisibleConclusion(key) ? GameDataCheckState.Complete : GameDataCheckState.Pending, detail);
            }).ToArray();

            var pages = new List<IGameDataObject>();
            if (evidence.Length > 0) {
                pages.Add(Object($"Clues ({evidence.Length})", [Checklist($"{clues.Count(VisibleClue)} found", evidence)]));
            }
            var looseNotes = notes.Where(group => !clues.Contains(group.Key)).SelectMany(group => group).ToArray();
            if (looseNotes.Length > 0) {
                var items = looseNotes.Select(note => {
                    string label = Name(note.Blueprint);
                    search.Add(label);
                    AddSource("Note · " + label, note);
                    return new GameDataCheck(label, "Found", GameDataCheckState.Complete);
                }).ToArray();
                pages.Add(Object($"Other notes ({items.Length})", [Checklist("Notes without a visible clue", items)]));
            }
            var connections = Connections(clues);
            if (connections.Count > 0) {
                pages.Add(Object($"Connections ({connections.Count})", [
                    Message("A clue reference means one clue mentions the other in the game data. A shared source means both came from the same dialogue entry or event."),
                    new GameDataTable(["Clue", "Related clue", "Reason"], connections)
                ]));
                search.AddRange(connections.Select(row => row[2]));
            }
            var analyses = new List<string[]>();
            foreach (var study in catalogue.Studies(id)) {
                string status = saved.StudyStatus(study.Id);
                if (!reveal && (status == null || !VisibleClue(study.Clue) || Clue(study.Clue)?.Hidden != false)) {
                    continue;
                }
                string companion = "—";
                bool recruited = roster?.Contains(study.Companion) == true;
                bool known = met?.Contains(study.Companion) == true;
                string person = study.Companion == null ? null : W40KDHCompanionGuide.NameFor(study.Companion) ?? Name(study.Companion);
                if (study.Companion != null) {
                    companion = recruited ? person : reveal || known ? $"{person} · Outside roster" : "Outside roster";
                }
                string analysis = study.Companion != null ? "Companion assessment" : Name(study.Id);
                string[] row = [Name(study.Clue), analysis, companion, status ?? "Not recorded"];
                analyses.Add(row);
                search.AddRange(row);
            }
            if (analyses.Count > 0) {
                pages.Add(Object($"Analysis ({analyses.Count})", [
                    Message("“Condition met” means the game recorded a trigger for this analysis. “Outside roster” indicates that the companion is missing from your current roster."),
                    new GameDataTable(["Clue", "Analysis", "Companion", "Progress"], analyses) { CompactColumns = [3] }
                ]));
            }
            if (sources.Count > 0) {
                var rows = sources.Select(pair => new[] {
                    string.Join(" · ", pair.Value), catalogue.Source(pair.Key.Place) ?? "—", catalogue.Source(pair.Key.Source) ?? "—"
                }).ToArray();
                pages.Add(Object($"Sources ({sources.Count})", [
                    new GameDataTable(["Evidence", "Location", "Dialogue"], rows)
                ]));
            }
            if (reveal && conclusions.Length > 0) {
                var table = EvidenceTable(conclusions);
                if (table.Rows.Count > 0) {
                    pages.Add(Object("Evidence checklist", [
                        Message("Each numbered pair is a source combination listed by the game. A note must be found separately from its clue. Other conditions or refutations can affect the result. Related only marks an unverified association."),
                        table
                    ]));
                }
            }
            if (deductions.Length > 0) {
                pages.Add(Object($"Conclusions ({deductions.Length})", [Checklist($"{conclusions.Count(VisibleConclusion)} made", deductions)]));
            }
            if (pages.Count > 0) {
                sections.Add(Tabs(() => pages));
            }
            else {
                sections.Add(Message("No visible evidence or conclusions recorded."));
            }
            if (!reveal && saved.Conclusions != null) {
                var sourcesNeeded = MissingSources(id);
                if (sourcesNeeded.Rows.Count > 0) {
                    sections.Add(new GameDataDisclosure("Reveal conclusions missing one source", Object([
                        Message("Each row shows one possible pair. A note must be discovered separately from its clue. Other case conditions may still apply."),
                        sourcesNeeded
                    ])));
                }
            }
            if (!reveal && saved.Clues != null) {
                var missing = catalogue.Links(id, "BlueprintClue").Distinct().Except(clues).ToArray();
                if (missing.Length > 0) {
                    var possible = catalogue.Links(id, "BlueprintConclusion").Distinct()
                        .SelectMany(c => catalogue.Evidence(c).Distinct().Select(key => (key, c)))
                        .ToLookup(pair => pair.key, pair => Name(pair.c));
                    sections.Add(new GameDataDisclosure($"Reveal undiscovered clues ({missing.Length})", Object([
                        Message("These clues have no visible discovery in this case. Some may belong to alternative solutions."),
                        new GameDataTable(["Clue", "Related conclusions"], missing.OrderBy(Name)
                            .Select(key => new[] { Name(key), string.Join(" · ", possible[key]) }).ToArray())
                    ])));
                }
            }
            IGameData Details(string _)
            {
                if (reveal) {
                    return Object(sections);
                }
                var steps = new List<IGameData>();
                AddNextSteps(steps, id, current);
                steps.AddRange(sections);
                return Object(steps);
            }
            return new GameDataBrowserEntry(Name(id), null, saved.CaseStatus(current) ?? "Not recorded",
                string.Join("\n", search), Details);
        }
    }
}
