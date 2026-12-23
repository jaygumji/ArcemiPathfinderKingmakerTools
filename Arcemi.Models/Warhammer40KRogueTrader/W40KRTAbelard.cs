using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;

namespace Arcemi.Models.Warhammer40KRogueTrader
{
    internal sealed partial class W40KRTStoryGuide
    {
        private const string SeneschalStates = "d63348a72fd04c51b0317667dd8f670f";
        private const string OldWays = "fb8194a2fb67489b86a6cc239f433030";
        private const string NewWays = "f7c4d99c22a74782b7a9a985cfb3141b";

        private void AbelardGuidance(List<IGameData> content, Story story)
        {
            bool old = Playing(OldWays);
            bool current = Playing(NewWays);
            if (current) {
                content.Add(Recommendation("New Ways active", old
                    ? "The family conversation can add New Ways while keeping Old Ways active. Some epilogues still check Old Ways."
                    : "Abelard has accepted a break with tradition. His family’s fate also depends on Blood Ties."));
                return;
            }
            if (!old || _roster[story.UnitId].Contains(CompanionPartState.ExCompanion)) {
                return;
            }

            // Seneschal Answer_26 requires Old Ways. Answer_27 starts New Ways without ending Old Ways.
            content.Add(Recommendation("Old Ways active", "During Blood Ties, ask about returning to his family and grant him leave to return to Dargonus to add New Ways."));
            bool Active(string id) => _etudes.EntriesById[id].Count() == 1 && _etudes.EntriesById[id].Single().Value == EtudeStates.Started
                && _etudes.FactsById[id].Count() == 1 && _etudes.FactsById[id].Single() is { IsActive: true, IsCompleted: false, CompletionInProgress: false };
            bool Allowed() => Active(OldWays) && Active(SeneschalStates)
                && !string.IsNullOrEmpty(_etudes.FactsById[SeneschalStates].Single().UniqueId)
                && !_etudes.EntriesById.Contains(NewWays) && !_etudes.FactsById.Contains(NewWays);
            if (Allowed()) {
                content.Add(Recommendation("Add the family conversation’s route change",
                    "Starts New Ways and keeps Old Ways. Dialogue history and quest objectives stay unchanged.",
                    GameDataMessageType.Warning, Action("Start New Ways", () => {
                        if (!Allowed()) {
                            return;
                        }
                        var entry = _etudes.AddEntry(NewWays, fromGuide: true);
                        EtudeFactItemModel fact = null;
                        try {
                            fact = _etudes.AddFact(NewWays, _etudes.FactsById[SeneschalStates].Single(), fromGuide: true);
                            fact.IsActive = true;
                        }
                        catch {
                            _etudes.Remove(entry, fact, fromGuide: true);
                            throw;
                        }
                    }, Allowed)));
            }
        }
    }
}
