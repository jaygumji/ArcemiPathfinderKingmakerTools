using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal static class W40KDHGuideProgress
    {
        // The playtest records a chapter of zero across multiple investigations.
        // Match the started journal steps, including edits made since the save was opened.
        public static IGameDataRecommendation QuestStep(W40KDHQuest quest, BlueprintProvider provider)
        {
            if (quest?.State != "Started") {
                return null;
            }
            var steps = quest.Objectives.Where(o => o.Visible && o.State == "Started")
                .Select(o => provider.TryGet(o.Blueprint, out var entry) && entry.DisplayName != entry.Name.Original.AsDisplayable()
                    ? entry.DisplayName : null)
                .Where(text => !string.IsNullOrWhiteSpace(text)).Distinct().ToArray();
            return steps.Length == 0 ? null : Recommendation(quest.Name, string.Join(" · ", steps));
        }

        // DetectiveSystem.IsAvailableForStudy rechecks conditions and party membership in game.
        // The saved unlock set alone only tells us which studies to review.
        public static IEnumerable<(string Id, string Clue, string Companion)> PendingStudies(
            W40KDHInvestigations saved, W40KDHCaseCatalogue catalogue, string caseId)
        {
            if (saved?.Clues == null || saved.Studies == null || saved.UnlockedStudies == null
                || saved.Cases?.Any(c => c.Blueprint == caseId && c.Status == "Opened") != true) {
                yield break;
            }
            foreach (var study in catalogue.Studies(caseId)) {
                if (saved.UnlockedStudies.Contains(study.Id) && !saved.Studies.Contains(study.Id)
                    && saved.Clues.Any(c => c.Blueprint == study.Clue && c.Hidden == false && c.Status is "Found" or "Observed")) {
                    yield return study;
                }
            }
        }
    }
}
