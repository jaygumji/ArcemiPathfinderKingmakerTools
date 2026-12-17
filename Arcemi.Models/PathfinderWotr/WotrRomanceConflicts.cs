using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using static Arcemi.Models.GameDataModels;
using static Arcemi.Models.GameDataMessageType;

namespace Arcemi.Models.PathfinderWotr
{
    public sealed partial class WotrRomanceGuide
    {
        private const string RomanceCount = "5db9ec615236f044083a5c6bd3292432";
        private const string Drezen = "2570015799edf594daf2f076f2f975d8";
        private WotrRomanceGuide Refresh() => new(_player, _etudes, _header);

        private bool UniqueActive(string name) => Playing(name) && _states[_ids[name]].Count() == 1
            && _facts[_ids[name]].Count() == 1;

        private bool IsPending(string name)
        {
            var facts = _facts[_ids[name]];
            return State(name) == EtudeStates.Started && _states[_ids[name]].Count() == 1 && facts.Count() == 1
                && facts.Single() is { IsActive: false, IsCompleted: false, CompletionInProgress: false };
        }

        // KTC_Jealousy checks the counter before starting. Its play trigger then recounts all seven companions.
        private bool CanSetCount(int from, int to) => Chapter is >= 3 and <= 5 && OtherRomances.Length > 1
            && IsPending("KTC_Jealousy") && !Seen("9ce7c9655f7d1e848a25f7eadaa9b48b")
            && _active.All(route => UniqueActive(route.Active))
            && _player.UnlockableFlags?.Items?.Count(f => f.Key == RomanceCount) == 1
            && Flag(RomanceCount).Value == from
            && ((from == OtherRomances.Length && to == 1) || (from == 1 && to == OtherRomances.Length));

        private void CompanionConflict(List<IGameData> overview, KeyValuePairModel<int> count)
        {
            if (OtherRomances.Length < 2 || Chapter > 5 || State("KTC_Jealousy") == EtudeStates.Completed) {
                return;
            }
            int from = count?.Value ?? 0;
            int to = from == 1 ? OtherRomances.Length : 1;
            if (!CanSetCount(from, to)) {
                overview.Add(Recommendation("Companion jealousy", "Multiple companion romances are playing. The confrontation may already have started or the saved counter is inconsistent. Use a save before the event.", Warning));
                return;
            }
            overview.Add(Recommendation(from == 1 ? "Companion jealousy is suppressed" : "Multiple companion romances",
                $"Active companions — {string.Join(", ", OtherRomances)}. " +
                (from == 1 ? $"Restore RomanceCount to {to} to allow the confrontation again."
                    : $"Set RomanceCount from {from} to 1 to prevent the Act 5 confrontation from starting. No romance is removed.") +
                " Experimental. Save a separate copy. Later changes can recalculate the count. Galfrey checks romances separately.",
                Warning, Action(from == 1 ? "Restore companion count" : "Suppress jealousy", () => {
                    var current = Refresh();
                    if (current.CanSetCount(from, to)) {
                        current.Flag(RomanceCount).Value = to;
                    }
                }, () => Refresh().CanSetCount(from, to))));
        }

        // DrezenMain_C5/Galfrey: Cue_0058 is the refusal. Cue_0062 normally starts this child of GalfreyRomance.
        private bool RefusedInDrezen => Chapter == 5 && Seen("f4acc1a428ffbee42965a6f13fe270ac")
            && !Accepted && !Seen("fd8ecb5fa2b447f4092a76a8bf257b3c") && !Seen("aa17f87965c8ae64c952a09244f0e97d")
            && UniqueActive("GalfreyRomance") && UniqueActive("GalfreyRomance_Active")
            && !Reached("GalfreyRomance_Finished") && !Reached("GalfreyRomance_AfterSexWithDevil");

        private EtudeFactItemModel GalfreyParent => _facts[_ids["GalfreyRomance"]].FirstOrDefault();

        private bool CanQueueEvening => RefusedInDrezen && _header?.Area == Drezen && OtherRomances.Any(n => n != "Ulbrig")
            && !string.IsNullOrEmpty(GalfreyParent.Id) && !_states.Contains(_ids["GalfreyDrunk"])
            && !_facts.Contains(_ids["GalfreyDrunk"]);

        private bool CanCancelEvening => RefusedInDrezen && IsPending("GalfreyDrunk")
            && _facts[_ids["GalfreyDrunk"]].Single().GetAccessor().UnderlyingObject["SourceFact"] is JObject source
            && (string)source["$ref"] == GalfreyParent.Id;

        private void GalfreyConflict(List<IGameData> content)
        {
            if (CanCancelEvening) {
                content.Add(Recommendation("Private evening queued", "Loading this save can move the party to the tavern. Cancel before the event starts to remove the pending scene.", Warning,
                    Action("Cancel pending evening", () => {
                        var current = Refresh();
                        if (current.CanCancelEvening) {
                            string id = current._ids["GalfreyDrunk"];
                            _etudes.Remove(current._states[id].Single(), current._facts[id].Single());
                        }
                    }, () => Refresh().CanCancelEvening)));
                return;
            }
            if (Chapter > 5 || Accepted || OtherRomances.Length == 0 || State("GalfreyDrunk") is not null) {
                return;
            }
            if (!CanQueueEvening) {
                if (OtherRomances.Any(n => n != "Ulbrig")) {
                    content.Add(Object("Multiple romances · Spoilers", [Message("In Act 5, ask Galfrey to spend time alone. If she declines because of another romance, finish the dialogue and make a separate save in Drezen. Reopen that save here to check for the private evening option.")], isCollapsable: true));
                }
                return;
            }
            content.Add(Recommendation("Galfrey declined because of another romance",
                "Experimental. Queue the same tavern event as her acceptance without ending other romances. Loading can immediately move the party. Use Save As and keep your pre-event save. Later endings are not guaranteed.", Warning,
                Action("Queue private evening", () => Refresh().QueueEvening(), () => Refresh().CanQueueEvening)));
        }

        private void QueueEvening()
        {
            if (!CanQueueEvening) {
                return;
            }
            string id = _ids["GalfreyDrunk"];
            var entry = _etudes.AddEntry(id);
            EtudeFactItemModel fact = null;
            try {
                fact = _etudes.AddFact(id, GalfreyParent);
                fact.AttachTime = _player.GameTime;
            }
            catch {
                _etudes.Remove(entry, fact);
                throw;
            }
        }
    }
}
