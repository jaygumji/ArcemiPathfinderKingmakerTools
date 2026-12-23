using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;
using static Arcemi.Models.GameDataCheckState;

namespace Arcemi.Models.Warhammer40KRogueTrader
{
    internal sealed partial class W40KRTStoryGuide
    {
        private const string JealousyScene = "a2d433e049274e1fbf0d044b2d444db1";
        private const string JealousyEvent = "cbb219fcb46948fba48a8bed94663e5d";

        public static IReadOnlyList<IGameDataObject> Create(PlayerModel player, IGameStateEtudes etudes,
            IReadOnlyList<IGameUnitModel> characters)
        {
            // Read a fresh snapshot when a tab opens, including edits made in State.
            W40KRTStoryGuide Snapshot() => new(player, etudes, characters);
            return [
                Object("Companions", [Tabs(() => Snapshot().Pages(Companions, false))]),
                Object("Romances", [Tabs(() => Snapshot().Pages(Romances, true))]),
                Object("Secret ending", [Tabs(() => [Snapshot().Nomos(player)])]),
                Object("Decisions", [Tabs(() => [Snapshot().ArgentaDecision(player, Snapshot)])])
            ];
        }

        private readonly IGameStateEtudes _etudes;
        private readonly ILookup<string, KeyValuePairModel<string>> _states;
        private readonly ILookup<string, EtudeFactItemModel> _facts;
        private readonly ILookup<string, int> _flags;
        private readonly int _chapter;
        private readonly ILookup<string, QuestFactItemModel> _quests;
        private readonly HashSet<string> _answers;
        private readonly ILookup<string, string> _roster;

        private W40KRTStoryGuide(PlayerModel player, IGameStateEtudes etudes, IReadOnlyList<IGameUnitModel> characters)
        {
            var comparer = StringComparer.OrdinalIgnoreCase;
            _etudes = etudes;
            _states = etudes.EntriesById;
            _facts = etudes.FactsById;
            _flags = (player.UnlockableFlags?.Items?.AsEnumerable() ?? []).ToLookup(f => f.Key, f => f.Value, comparer);
            _chapter = player.Chapter;
            _quests = player.QuestBook.Facts.Items.OfType<QuestFactItemModel>().ToLookup(q => q.Blueprint, comparer);
            var dialog = player.GetAccessor().UnderlyingObject["m_Dialog"] as JObject;
            _answers = ((dialog?["SelectedAnswers"] as JArray)?.Values<string>() ?? []).ToHashSet(comparer);
            _roster = characters.Where(c => c.Companion?.IsSupported == true)
                .ToLookup(c => c.Blueprint, c => c.Companion.State, comparer);
        }

        private bool Playing(string id) => _states[id].Any(e => e.Value == EtudeStates.Started)
            && _facts[id].Any(f => f.IsActive && !f.IsCompleted && !f.CompletionInProgress);

        private bool Recorded(string id) => Playing(id) || _states[id].Any(e => e.Value == EtudeStates.Completed);

        private IReadOnlyList<IGameDataObject> Pages(Story[] stories, bool romances)
        {
            List<IGameDataObject> pages = [];
            List<GameDataCheck> summary = [];
            foreach (var story in stories) {
                var quests = story.Quests.Select(Quest).ToArray();
                var status = story.Route == null ? CompanionStatus(story, quests) : RomanceStatus(story);
                if (status == null) {
                    continue;
                }
                summary.Add(status);
                List<IGameData> content = [Checklist("Current status", [status])];
                if (story.Name == "Abelard" && !romances) {
                    AbelardGuidance(content, story);
                }
                AddGuidance(content, story, quests);
                if (story.Counters.Length > 0) {
                    content.Add(Checklist("Story counters", story.Counters.Select(Counter).ToArray()));
                }
                var markers = story.Milestones.Concat(story.Route?.Endings ?? []).Concat(story.Route?.Breakups ?? []);
                if (story.Route != null) {
                    markers = markers.Prepend(new Record(story.Route.ActiveId, "Romance route", story.Route.ActiveId));
                }
                content.Add(Object("Story milestones · spoilers", [
                    Checklist("Etudes", markers.Select(m => new GameDataCheck(m.Label,
                        Playing(m.Id) ? "Playing" : _states[m.Id].FirstOrDefault()?.Value ?? "Not recorded",
                        !Recorded(m.Id) ? Neutral : story.Route?.Breakups.Contains(m) == true ? Warning : Complete, m.Key)).ToArray())
                ], isCollapsable: true));
                pages.Add(Object(story.Name, content));
            }
            List<IGameData> overview = [
                Message("Recorded milestones show which choices have taken effect. Later events can still change an ending.")
            ];
            if (romances) {
                overview.Add(Jealousy());
            }
            if (summary.Count > 0) {
                overview.Add(Checklist(romances ? "Romance routes including DLC" : "Companion stories", summary));
            }
            else {
                overview.Add(Message("No tracked companion or personal quest found yet."));
            }
            pages.Insert(0, Object("Overview", overview));
            return pages;
        }

        private GameDataCheck CompanionStatus(Story story, GameDataCheck[] quests)
        {
            var roster = _roster[story.UnitId];
            string status = roster.Contains(CompanionPartState.InParty) ? "In party"
                : roster.Contains(CompanionPartState.Remote) ? "Remote"
                : roster.Contains(CompanionPartState.ExCompanion) ? "Former companion"
                : null;
            if (status == null && !story.Counters.Any(c => _flags.Contains(c.Id))
                && !story.Choices.Any(c => _answers.Contains(c.Id)) && !story.Quests.Any(q => _quests.Contains(q.Id)) && !story.Milestones.Any(m => Recorded(m.Id))) {
                return null;
            }
            bool failed = quests.Any(q => q.State == Failed);
            string detail = quests.Length == 0 ? null : $"{quests.Count(q => q.State == Complete)} of {quests.Length} tracked quests completed";
            var records = story.Milestones.Where(m => Recorded(m.Id)).Select(m => m.Label).ToArray();
            if (records.Length > 0) {
                detail = string.Join(" · ", records);
            }
            else if (story.Name == "Cassia" && story.Counters.All(c => _flags.Contains(c.Id))) {
                // Cassia_States breaks ties in favour of Freedom, then Not me, then Hatred.
                int Score(string key) => _flags[story.Counters.Single(c => c.Key == key).Id].First();
                int freedom = Score("Cassi_Freedom");
                int hatred = Score("Cassi_Hatred");
                int notMe = Score("Cassi_NotMe");
                string direction = freedom >= Math.Max(hatred, notMe) ? "Freedom" : notMe >= hatred ? "Not me" : "Hatred";
                detail = $"Current direction · {direction}";
            }
            else if (story.Name == "Argenta") {
                detail = ArgentaDirection(story);
            }
            return new(story.Name, status ?? "Story recorded", failed ? Warning : Neutral,
                failed ? detail + " · Quest failed" : detail);
        }

        // The three Argenta_CountSum etudes each require two strict GreaterThan checks.
        private string ArgentaDirection(Story story)
        {
            if (story.Counters.Any(c => _flags[c.Id].Count() > 1)) {
                return "Conflicting counter records";
            }
            if (!story.Counters.Any(c => _flags.Contains(c.Id))) {
                return "No direction recorded";
            }
            int highest = story.Counters.Max(c => _flags[c.Id].FirstOrDefault());
            var leaders = story.Counters.Where(c => _flags[c.Id].FirstOrDefault() == highest).ToArray();
            return leaders.Length == 1 ? $"{leaders[0].Label} leads ({highest})" : $"Tied at {highest}";
        }

        private IGameDataObject ArgentaDecision(PlayerModel player, Func<W40KRTStoryGuide> snapshot)
        {
            var story = Companions.Single(c => c.Name == "Argenta");
            var milestones = story.Milestones.Where(m => Recorded(m.Id)).Select(m => m.Label).ToArray();
            var content = new List<IGameData> {
                Message(milestones.Length > 0 ? "Recorded alignment · " + string.Join(" · ", milestones) : ArgentaDirection(story)),
                Message("For Argenta’s alignment in Driven, a counter must beat both others to pass its comparison. A tie passes none of the tied comparisons."),
                Checklist("Choices that influence Argenta", story.Choices.Select(c => new GameDataCheck(c.Summary, c.Effect,
                    _answers.Contains(c.Id) ? Complete : Neutral, _answers.Contains(c.Id) ? "Selected in this save" : "Selection unconfirmed")).ToArray()),
                Checklist("Current counters", story.Counters.Select(Counter).ToArray())
            };
            bool Closed(W40KRTStoryGuide g) => g._quests[story.Quests[^1].Id].Any(q => q.State is "Failed" or "Completed")
                || story.Milestones.Any(m => g._states.Contains(m.Id) || g._facts.Contains(m.Id))
                // CountSum records start together before Driven. Only the final group closes the comparison.
                || g._states.Contains("eefaffe5dfa94722b18fbffa332f628b");
            if (Closed(this)) {
                content.Add(Message("Driven has ended or the alignment evaluation already has saved records. Changing counters alone may no longer affect it."));
            }
            else if (story.Counters.Any(c => _flags.Contains(c.Id)) && story.Counters.All(c => _flags[c.Id].Count() <= 1)
                && player.UnlockableFlags?.GetAccessor().UnderlyingObject["m_UnlockedFlags"] is JArray) {
                foreach (var counter in story.Counters) {
                    int highestOther = story.Counters.Where(c => c != counter).Max(c => _flags[c.Id].FirstOrDefault());
                    if (highestOther == int.MaxValue || _flags[counter.Id].FirstOrDefault() > highestOther) {
                        continue;
                    }
                    int target = highestOther + 1;
                    string previous = _flags.Contains(counter.Id) ? _flags[counter.Id].Single().ToString() : "absent";
                    bool Allowed()
                    {
                        var current = snapshot();
                        return !Closed(current) && story.Counters.All(c => _flags[c.Id].SequenceEqual(current._flags[c.Id]));
                    }
                    content.Add(Recommendation($"Give {counter.Label} the lead",
                        $"Change {counter.Label} from {previous} to {target}. Other counters and dialogue history stay unchanged. Later choices can change the lead.",
                        GameDataMessageType.Warning, Action($"Set {counter.Label} to {target}", () => {
                            if (!Allowed()) {
                                return;
                            }
                            var items = player.UnlockableFlags.Items;
                            var flag = items.FirstOrDefault(f => string.Equals(f.Key, counter.Id, StringComparison.OrdinalIgnoreCase));
                            if (flag == null) {
                                flag = items.Add();
                                flag.Key = counter.Id;
                            }
                            flag.Value = target;
                        }, Allowed)));
                }
            }
            return Object("Argenta · Driven", content);
        }

        private GameDataCheck RomanceStatus(Story story)
        {
            var route = story.Route;
            var breakup = route.Breakups.FirstOrDefault(b => Recorded(b.Id));
            var ending = route.Endings.FirstOrDefault(e => Recorded(e.Id));
            bool active = Playing(route.ActiveId);
            if (breakup != null) {
                return new(story.Name, active || ending != null ? "Conflicting records" : "Ended", Warning, breakup.Label);
            }
            if (ending != null) {
                return new(story.Name, ending.Label, Complete, active ? "Route still active" : null);
            }
            if (active) {
                return new(story.Name, "Active", Complete);
            }
            return _states[route.ActiveId].FirstOrDefault()?.Value switch {
                EtudeStates.Completed or EtudeStates.PreCompleted => new(story.Name, "Closed", Neutral, "The route may have closed without starting."),
                EtudeStates.Started or EtudeStates.PreStarted => new(story.Name, "Inactive", Neutral, "No playing romance fact"),
                _ => new(story.Name, "No start recorded", Neutral, "Availability depends on story choices and installed content")
            };
        }

        private IGameDataRecommendation Jealousy()
        {
            // Chapter IV's Jealousy_preparation counts these eight route etudes.
            // RomanceCount_flag can be absent or stale outside that event.
            int active = Romances.Count(s => Playing(s.Route.ActiveId));
            string title = active == 1 ? "1 active romance" : $"{active} active romances";
            if (Recorded(JealousyScene)) {
                return Recommendation(title, Playing(JealousyScene)
                    ? "The jealousy conversation is active." : "The jealousy conversation is recorded as completed.");
            }
            if (Recorded(JealousyEvent)) {
                return Recommendation(title, "The jealousy event has triggered. The conversation has no completion record.");
            }
            return Recommendation(title, active >= 2
                ? "Chapter IV checks for two or more romances. Choosing one partner during the jealousy conversation can end other routes."
                : "The Chapter IV jealousy event checks for at least two active romances.");
        }

        private GameDataCheck Counter(Record counter) => new(counter.Label,
            _flags.Contains(counter.Id) ? _flags[counter.Id].First().ToString() : "Not recorded", Neutral, counter.Key);

        private GameDataCheck Quest(Record quest)
        {
            var provider = GameDefinition.Warhammer40K_RogueTrader.Resources.Blueprints;
            string label = provider.TryGetName(quest.Id, out var name) && !string.IsNullOrWhiteSpace(name)
                && name != quest.Key && name != quest.Key.AsDisplayable() && name != quest.Id ? name : quest.Label;
            string state = _quests[quest.Id].FirstOrDefault()?.State;
            return new(label, state ?? "Not recorded", state switch {
                "Completed" => Complete,
                "Failed" => Failed,
                "Started" => Pending,
                _ => Neutral
            });
        }
    }
}
