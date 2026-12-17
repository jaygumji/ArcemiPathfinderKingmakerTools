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
                Object("Romances", [Tabs(() => Snapshot().Pages(Romances, true))])
            ];
        }

        private readonly ILookup<string, string> _states;
        private readonly HashSet<string> _playing;
        private readonly ILookup<string, int> _flags;
        private readonly ILookup<string, string> _quests;
        private readonly HashSet<string> _answers;
        private readonly ILookup<string, string> _roster;

        private W40KRTStoryGuide(PlayerModel player, IGameStateEtudes etudes, IReadOnlyList<IGameUnitModel> characters)
        {
            var comparer = StringComparer.OrdinalIgnoreCase;
            _states = etudes.Entries.ToLookup(e => e.Key, e => e.Value, comparer);
            _playing = etudes.Facts.Where(f => f.IsActive && !f.IsCompleted && !f.CompletionInProgress
                && _states[f.Blueprint].Contains(EtudeStates.Started)).Select(f => f.Blueprint).ToHashSet(comparer);
            _flags = (player.UnlockableFlags?.Items?.AsEnumerable() ?? []).ToLookup(f => f.Key, f => f.Value, comparer);
            _quests = player.QuestBook.Facts.Items.OfType<QuestFactItemModel>().ToLookup(q => q.Blueprint, q => q.State, comparer);
            var dialog = player.GetAccessor().UnderlyingObject["m_Dialog"] as JObject;
            _answers = ((dialog?["SelectedAnswers"] as JArray)?.Values<string>() ?? []).ToHashSet(comparer);
            _roster = characters.Where(c => c.Companion?.IsSupported == true)
                .ToLookup(c => c.Blueprint, c => c.Companion.State, comparer);
        }

        private bool Recorded(string id) => _playing.Contains(id) || _states[id].Contains(EtudeStates.Completed);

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
                if (quests.Length > 0) {
                    content.Add(Checklist("Related quests", quests));
                }
                if (story.Counters.Length > 0) {
                    content.Add(Checklist("Story counters", story.Counters.Select(Counter).ToArray()));
                }
                if (story.Choices.Length > 0) {
                    content.Add(Object("Dialogue choices · spoilers", [
                        Message("Examples from the game scripts. A choice without a saved answer may be unavailable or already past."),
                        Checklist("Choices and effects", story.Choices.Select(c => new GameDataCheck(c.Summary, c.Effect,
                            c.Effect is "Failure" or "End" ? Warning : Neutral,
                            _answers.Contains(c.Id) ? "Selected in this save" : null)).ToArray())
                    ], isCollapsable: true));
                }
                var markers = story.Milestones.Concat(story.Route?.Endings ?? []).Concat(story.Route?.Breakups ?? []);
                if (story.Route != null) {
                    markers = markers.Prepend(new Record(story.Route.ActiveId, "Romance route", story.Route.ActiveId));
                }
                content.Add(Object("Story milestones · spoilers", [
                    Checklist("Etudes", markers.Select(m => new GameDataCheck(m.Label,
                        _playing.Contains(m.Id) ? "Playing" : _states[m.Id].FirstOrDefault() ?? "Not recorded",
                        !Recorded(m.Id) ? Neutral : story.Route?.Breakups.Contains(m) == true ? Warning : Complete, m.Key)).ToArray())
                ], isCollapsable: true));
                pages.Add(Object(story.Name, content));
            }
            List<IGameData> overview = [
                Message("These read-only guides show saved progress. Counters reflect individual decisions and cannot guarantee an ending.")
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
            if (status == null && !story.Quests.Any(q => _quests.Contains(q.Id)) && !story.Milestones.Any(m => Recorded(m.Id))) {
                return null;
            }
            bool failed = quests.Any(q => q.State == Failed);
            string detail = quests.Length == 0 ? null : $"{quests.Count(q => q.State == Complete)} of {quests.Length} tracked quests completed";
            return new(story.Name, status ?? "Story recorded", failed ? Warning : Neutral,
                failed ? detail + " · Quest failed" : detail);
        }

        private GameDataCheck RomanceStatus(Story story)
        {
            var route = story.Route;
            var breakup = route.Breakups.FirstOrDefault(b => Recorded(b.Id));
            var ending = route.Endings.FirstOrDefault(e => Recorded(e.Id));
            bool active = _playing.Contains(route.ActiveId);
            if (breakup != null) {
                return new(story.Name, active || ending != null ? "Conflicting records" : "Ended", Warning, breakup.Label);
            }
            if (ending != null) {
                return new(story.Name, ending.Label, Complete, active ? "Route still active" : null);
            }
            if (active) {
                return new(story.Name, "Active", Complete);
            }
            return _states[route.ActiveId].FirstOrDefault() switch {
                EtudeStates.Completed or EtudeStates.PreCompleted => new(story.Name, "Closed", Neutral, "The route may have closed without starting."),
                EtudeStates.Started or EtudeStates.PreStarted => new(story.Name, "Inactive", Neutral, "No playing romance fact"),
                _ => new(story.Name, "No start recorded", Neutral, "Availability depends on story choices and installed content")
            };
        }

        private IGameDataRecommendation Jealousy()
        {
            // Chapter IV's Jealousy_preparation counts these eight route etudes.
            // RomanceCount_flag can be absent or stale outside that event.
            int active = Romances.Count(s => _playing.Contains(s.Route.ActiveId));
            string title = active == 1 ? "1 active romance" : $"{active} active romances";
            if (Recorded(JealousyScene)) {
                return Recommendation(title, _playing.Contains(JealousyScene)
                    ? "The jealousy conversation is active." : "The jealousy conversation is recorded as completed.");
            }
            if (Recorded(JealousyEvent)) {
                return Recommendation(title, "The jealousy event has triggered. The conversation has no completion record.");
            }
            return Recommendation(title, active >= 2
                ? "Chapter IV checks for two or more romances. Keep a separate save before the jealousy conversation, where choosing one partner can end other routes."
                : "The Chapter IV jealousy event checks for at least two active romances.");
        }

        private GameDataCheck Counter(Record counter) => new(counter.Label,
            _flags.Contains(counter.Id) ? _flags[counter.Id].First().ToString() : "Not recorded", Neutral, counter.Key);

        private GameDataCheck Quest(Record quest)
        {
            var provider = GameDefinition.Warhammer40K_RogueTrader.Resources.Blueprints;
            string label = provider.TryGetName(quest.Id, out var name) && !string.IsNullOrWhiteSpace(name)
                && name != quest.Key && name != quest.Key.AsDisplayable() && name != quest.Id ? name : quest.Label;
            string state = _quests[quest.Id].FirstOrDefault();
            return new(label, state ?? "Not recorded", state switch {
                "Completed" => Complete,
                "Failed" => Failed,
                "Started" => Pending,
                _ => Neutral
            });
        }
    }
}
