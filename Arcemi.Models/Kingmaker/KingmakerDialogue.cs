using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;

namespace Arcemi.Models.Kingmaker
{
    internal sealed class KingmakerDialogue(ModelDataAccessor dialog, BlueprintProvider provider)
    {
        private const string Missing = "Not recorded";
        private const string Namespace = "Kingmaker.DialogSystem.Blueprints.Blueprint";
        private readonly ListValueAccessor<string> _answers = HistoryList(dialog, "SelectedAnswers");
        private readonly ListValueAccessor<string> _cues = HistoryList(dialog, "ShownCues");

        private static ListValueAccessor<string> HistoryList(ModelDataAccessor source, string key) =>
            source.UnderlyingObject[key] is JArray ? source.ListValue<string>(key) : null;

        private readonly ListValueAccessor<string> _dialogs = HistoryList(dialog, "ShownDialogs");

        internal bool ConversationSeen(string id) => _dialogs?.Contains(id, StringComparer.OrdinalIgnoreCase) == true;
        internal bool HasStoryHistory => _answers != null && _cues != null;
        internal bool Selected(string id) => _answers.Contains(id, StringComparer.OrdinalIgnoreCase);
        internal bool Seen(string id) => _cues.Contains(id, StringComparer.OrdinalIgnoreCase);

        internal void MarkSeen(string id)
        {
            if (!Seen(id)) {
                _cues.Add(id);
            }
        }

        internal IGameDataObject Create() => Object("Dialogue", [
            Message("History affects later dialogue checks. Changing a record does not run its actions or change the current conversation."),
            Tabs(Pages)
        ]);

        private IReadOnlyList<IGameDataObject> Pages()
        {
            var pages = new List<IGameDataObject>();
            Add("Selected answers", _answers, "Selected", "Answer");
            Add("Shown cues", _cues, "Seen", "Cue", "BookPage", "CueSequence", "Check");
            Add("Conversations", _dialogs, "Seen", "Dialog");
            Add("Answer lists", HistoryList(dialog, "ShownAnswerLists"), "Seen", "AnswersList");
            if (dialog.UnderlyingObject["AnswerChecks"] is JArray
                && dialog.List<KeyValuePairModel<string>>("AnswerChecks", a => new KeyValuePairModel<string>(a)) is { } checks) {
                pages.Add(Object("Answer checks", [Checks(checks)]));
            }
            return pages;

            void Add(string name, ListValueAccessor<string> values, string recorded, params string[] types)
            {
                if (values != null) {
                    pages.Add(Object(name, [History(values, recorded, types)]));
                }
            }
        }

        private GameDataTable History(ListValueAccessor<string> values, string recorded, string[] types)
        {
            var rows = new List<string[]>();
            var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var duplicates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string id in values) {
                if (string.IsNullOrEmpty(id)) {
                    continue;
                }
                if (!known.Add(id)) {
                    duplicates.Add(id);
                    continue;
                }
                rows.Add([provider.GetNameOrBlueprint(id) ?? id, recorded, id]);
            }
            foreach (string type in types) {
                foreach (var entry in provider.GetEntries(Namespace + type)) {
                    if (known.Add(entry.Id)) {
                        rows.Add([entry.DisplayName, Missing, entry.Id]);
                    }
                }
            }

            return new GameDataTable(["Name", "History", "Blueprint"], rows) {
                CompactColumns = [1, 2],
                IsRecorded = row => row[1] == recorded,
                OptionsCell = (row, column) => column != 1 || duplicates.Contains(row[2]) ? null :
                    Options($"History for {row[0]}", new[] { recorded, Missing }, row, r => r[1], (r, value) => {
                        if (value == r[1]) {
                            return;
                        }
                        if (value == recorded && !values.Contains(r[2], StringComparer.OrdinalIgnoreCase)) {
                            values.Add(r[2]);
                        }
                        else if (value == Missing && r[1] == recorded) {
                            values.Remove(r[2]);
                        }
                        else {
                            return;
                        }
                        r[1] = value;
                    })
            };
        }

        private GameDataTable Checks(ListAccessor<KeyValuePairModel<string>> checks)
        {
            var rows = new List<string[]>();
            var records = new Dictionary<string[], KeyValuePairModel<string>>();
            foreach (var check in checks) {
                if (check?.Key == null) {
                    continue;
                }
                string[] row = [provider.GetNameOrBlueprint(check.Key), check.Value, check.Key];
                rows.Add(row);
                records.Add(row, check);
            }
            return new GameDataTable(["Answer", "Check", "Blueprint"], rows) {
                Description = "A failed check can hide an answer. Changing the result leaves the selected answers unchanged.",
                CompactColumns = [1, 2],
                OptionsCell = (row, column) => column != 1 || row[1] is not ("Passed" or "Failed") ? null :
                    Options($"Check for {row[0]}", new[] { "Passed", "Failed" }, row, r => r[1], (r, value) => {
                        if (value is "Passed" or "Failed") {
                            records[r].Value = value;
                            r[1] = value;
                        }
                    })
            };
        }
    }
}
