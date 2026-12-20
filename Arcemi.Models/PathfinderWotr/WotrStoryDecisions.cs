using System;
using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;
using static Arcemi.Models.GameDataCheckState;

namespace Arcemi.Models.PathfinderWotr
{
    public sealed partial class WotrStoryGuide
    {
        private const string Stone = "DrezenCapital_WardstoneInDrezen";
        private const string NoStone = "DrezenCapital_NoWardstoneInDrezen";
        private const string Trickster = "TricksterUnlocked";
        private const string Ally = "NurahRecruitedByTrickster";
        private const string Mother = "LannLovesMama";
        private const string Tribe = "LannLovesMongrels";
        private const string Trusted = "c885b1c80275e8c4e96e4dfc9908808b";
        private const string Friend = "5301ffc448e34dcab1e04daa63e7cc53";
        private const string Freed = "be80d5d50bece784780e4edc57cb2365";

        private sealed record Reply(string Id, string Key, string Summary);
        private static readonly Reply FreePrisoners = new("a4ae4b4dd2fa0b24392ab0d0c8366edb", "8d9e63fa-e04b-4e97-96c5-365b08f8658f", "Offer to free the prisoners with Hilor.");
        private static readonly Reply LeavePrisoners = new("46622f5d718f01341b5ad3516dff0862", "42d87517-5f13-444f-b8fb-831041f1228d", "Order Hilor to retreat without the prisoners.");
        private static readonly Reply Recruit = new("9d8458024dabdd449a6fd678f41a27f6", "0d56b9bd-1456-484b-835e-96fa3a0d802f", "Propose working together against both sides.");
        private static readonly Reply SaveTemple = new("2b16ddf68d3ff0e4aa1d2a4d92b8de8d", "752f2b88-6b68-48a5-81d6-85db8aac6280", "Save the inhabitants of the temple.");
        private static readonly Reply Appeal = new("5e6d28b7c7ac4edf9b33ac9173fedadd", "62a8a7be-26eb-4019-93df-2d9526395a72", "Ask Nurah to give up revenge.");
        private static readonly Reply Trust = new("1ac80670087405e4fab69eab095bc292", "f302b0d4-cd90-4cb2-a46b-29b2b7132b45", "Trust Lann to carry out his plan.");
        private static readonly Reply Refuse = new("81ba36148fd59104abd5fd66381368e3", "4e571002-0cca-448d-bf3f-2b81cb4b413d", "Refuse to let Lann face the danger alone.");
        internal static IEnumerable<string> DialogueKeys =>
            new[] { FreePrisoners, LeavePrisoners, Recruit, SaveTemple, Appeal, Trust, Refuse }.Select(r => r.Key).Concat(AscensionDialogueKeys)
                .Concat(CompanionKeys).Concat(MythicChoices.Select(c => c.Answer.Key));

        private GameDataCheck Choice(Reply reply, string effect, GameDataCheckState state)
        {
            var provider = GameDefinition.Pathfinder_WrathOfTheRighteous.Resources.Blueprints as WotrBlueprintProvider;
            string label = provider?.DialogueText(reply.Key) ?? $"Summary · {reply.Summary}";
            return new(label, Seen(reply.Id) ? "Selected" : effect, state);
        }

        private static IGameDataObject Dialogue(string title, params GameDataCheck[] choices) =>
            Object(title + " · Spoilers", [Checklist("Dialogue choices", choices)], isCollapsable: true);

        private GameDataCheck FlagRecord(string name, string id) =>
            new(name, Flag(id) is { } flag ? $"In save · {flag.Value}" : "Not in save", Neutral, id);

        private static GameDataCheck Check(string title, bool met, string detail = null) =>
            new(title, met ? "Met" : "Not confirmed", met ? Complete : Pending, detail);

        private IGameDataObject Records(string title, params string[] names) =>
            Object($"Advanced · {title} etudes", [Checklist("Saved state", names.Select(n =>
                new GameDataCheck(n, Playing(n) ? "Playing" : State(n) ?? "Absent", Playing(n) ? Complete : Neutral, _ids[n])).ToArray())],
                isCollapsable: true);

        private bool UniqueActive(string name) => Playing(name) && _states[_ids[name]].Count() == 1
            && _facts[_ids[name]].Count() == 1 && !string.IsNullOrEmpty(_facts[_ids[name]].Single().Id);

        private bool Absent(string name) => !_states.Contains(_ids[name]) && !_facts.Contains(_ids[name]);

        // Rebuild the snapshot for confirmation, including any intervening edits on the raw State tabs.
        private void Offer(List<IGameData> content, string parent, string target, string label, string detail,
            Func<WotrStoryGuide, bool> available)
        {
            bool Allowed(WotrStoryGuide guide) => guide.UniqueActive(parent) && guide.Absent(target) && available(guide);
            if (!Allowed(this)) {
                return;
            }
            WotrStoryGuide Refresh() => new(_player, _etudes);
            content.Add(Recommendation(label, detail + " Experimental.",
                GameDataMessageType.Warning, Action(label, () => {
                    var current = Refresh();
                    if (Allowed(current)) {
                        current.Activate(parent, target);
                    }
                }, () => Allowed(Refresh()))));
        }

        private void Activate(string parent, string target)
        {
            var entry = _etudes.AddEntry(_ids[target], fromGuide: true);
            EtudeFactItemModel fact = null;
            try {
                fact = _etudes.AddFact(_ids[target], _facts[_ids[parent]].Single(), fromGuide: true);
                fact.AttachTime = _player.GameTime;
                fact.IsActive = true;
                if (target == Stone) {
                    // Both children stay Started. Only one member of the WardstoneInDrezen group plays.
                    _etudes.SetFact(_ids[NoStone], nameof(EtudeFactItemModel.IsActive), false, fromGuide: true);
                }
            }
            catch {
                _etudes.Remove(entry, fact, fromGuide: true);
                throw;
            }
        }

        private IGameDataObject Decisions(Func<IReadOnlyList<ClassModel>> classes)
        {
            var content = new List<IGameData>();
            Nurah(content, classes);
            Drezen(content);
            Pulura(content);
            return Object("Important decisions", content);
        }

        // DresenPartisans and DrezenResistance use separate blueprints for the same two objectives.
        private string Objective(params string[] ids) => _player.QuestBook?.Facts?.Items?.OfType<QuestFactItemModel>()
            .SelectMany(q => q.PersistentObjectives).FirstOrDefault(o => ids.Contains(o.Blueprint))?.State;
        private string Tavern => Objective("c5f337bfd0498dc4c96e8ab4618f805b", "25a4ce7bd565df54aa3429a48bfedfe8");
        private string Prison => Objective("8a2958dd31ec83144a1b1343e4971856", "7bb567c76a2f361409c941ea127c6314");
        private bool LostHilor => Reached("HilorIsDead") || Reached("HilorIsDead_Drezen");
        private bool LostVendors => Playing("Vendor_Tiefling_NotInCapital") || Playing("Fye_Bartender_NotInCapital");
        private bool BeforeReturn => _player.Chapter == 4 && UniqueActive(NoStone)
            && Absent("ReturnToDrezen") && Absent("Wardstone") && Absent("NoWardstone")
            && Absent("TavernLate") && Absent("PrisonLate") && !LostHilor && !LostVendors
            && Tavern == null && Prison == null;

        private static GameDataCheck Rescue(string name, string objective, bool late, bool loss)
        {
            if (loss || objective == "Failed") {
                return new(name, loss ? "Loss recorded" : "Failed", Failed);
            }
            if (objective == "Completed") {
                return new(name, "Objective completed", Complete);
            }
            return late ? new(name, "Late arrival", Warning) : new(name, objective ?? "Not recorded", Pending);
        }

        private void Drezen(List<IGameData> content)
        {
            bool stone = Playing(Stone) && !Playing(NoStone);
            bool protectedReturn = stone && !Playing("NoWardstone");
            var tavern = Rescue("One-Eyed Devil and the tavern", Tavern, Reached("TavernLate"), LostVendors);
            var prison = Rescue("Hilor at the prison", Prison, Reached("PrisonLate"), LostHilor);
            content.Add(Checklist("Act 5 · Return to Drezen", [
                Check("Wardstone in Drezen", stone),
                Milestone("Return from the Abyss", "ReturnToDrezen"),
                tavern, prison, Milestone("Prisoners freed", "PlayerFreedPrisoners")
            ]));
            if (tavern.State is Failed or Warning || prison.State is Failed or Warning) {
                content.Add(Recommendation("Check an earlier save", "A late arrival or loss is recorded. Removing an etude cannot reliably restore NPCs killed in the area. Check a save before returning to Drezen.", GameDataMessageType.Warning));
            }
            else if (tavern.State == Complete && prison.State == Complete) {
                content.Add(Message("Both rescue objectives are complete."));
            }
            else if (State("ReturnToDrezen") == EtudeStates.Completed || _player.Chapter > 5) {
                content.Add(Message("The siege is over. The available records do not confirm both rescues."));
            }
            else {
                content.Add(Recommendation(protectedReturn ? "Both rescues should be possible" : "The Wardstone can protect both groups",
                    "Both rescue objectives are checked during the Storyteller conversation. Without protection, entering the prison fight can cost the tavern, and finishing the tavern conversation can cost Hilor."));
                if (prison.State == Pending && !Seen(FreePrisoners.Id) && !Seen(LeavePrisoners.Id)) {
                    content.Add(Dialogue("Hilor at the prison", Choice(FreePrisoners, "Help free prisoners", Complete),
                        Choice(LeavePrisoners, "Abandon prisoners", Warning)));
                }
                Offer(content, "ChangeableArt", Stone, "Activate the Wardstone in Drezen",
                    "Switch the capital to its protected state before leaving the Abyss. This also changes how the game treats the Wardstone outside the rescue.", g => g.BeforeReturn);
            }
            content.Add(Records("Drezen", Stone, NoStone, "ReturnToDrezen", "Wardstone", "NoWardstone", "TavernLate", "PrisonLate",
                "HilorIsDead", "HilorIsDead_Drezen", "Vendor_Tiefling_NotInCapital", "Fye_Bartender_NotInCapital", "PlayerFreedPrisoners"));
        }

        private bool NurahDead => Reached("NurahKilledAfterDrezen") || Reached("NurahKilledByCamellia")
            || Reached("NurahKilledInDrezen") || Flag("28003e06f10e15b40ae0b8449f27ea84") != null;
        private bool NurahJailed => Playing("NuraInPrisonAfterDrezen") || Playing("NurahInPrisonCapitalMechanic");
        private bool Confronted => Reached("NurahDisclosed") || Seen(Recruit.Id) || Reached(Ally);

        private void Nurah(List<IGameData> content, Func<IReadOnlyList<ClassModel>> classes)
        {
            content.Add(Checklist("Act 2 · Recruiting Nurah", [
                Check("Trickster dialogue unlocked", Playing(Trickster)),
                Check("Ready to confront Nurah", Playing("NurahReadyForCatch") || Confronted),
                Check("Nurah confronted", Confronted),
                Check("Trickster recruitment active", Playing(Ally))
            ]));
            if (_player.Chapter <= 2 && !Confronted && !NurahDead) {
                content.Add(Message("The Trickster alliance reply depends on the evidence and the camp confrontation after the Lost Chapel."));
                content.Add(Dialogue("Camp confrontation", Choice(Recruit, "Requires Trickster unlock", Playing(Trickster) ? Complete : Pending)));
                Offer(content, "TricksterStates", Trickster, "Unlock Trickster dialogue",
                    "Enable TricksterUnlocked for dialogue and other path prerequisites. Your current mythic class stays unchanged.",
                    g => g._player.Chapter == 2 && g.BeforeChoice(classes()) && !g.Confronted && !g.NurahDead && !g.NurahJailed && g.Playing("NurahReadyForCatch"));
            }
            content.Add(Records("Recruitment", Trickster, "NurahReadyForCatch", "NurahDisclosed", Ally, "NuraRanOffAfterDrezen", "NuraInPrisonAfterDrezen"));
        }

        private bool Intervention => Seen("59f0bbfc8b1243c41b355c0e9d6260d0") || Seen("50daa2e5203f43c4a677bbd5449613c4");
        private bool PuluraPast => Intervention || Seen("f689c83b3a5e3c043a91981e092e68c1")
            || Seen(SaveTemple.Id) || Seen(Appeal.Id) || Seen("79511f0fbf1bedf4fa4ed2dd46baec0c")
            || Reached("Pulura_CaptivesDied") || Reached("Pulura_Chapter05_MutasafenFight") || _player.Chapter > 5;

        private void Pulura(List<IGameData> content)
        {
            content.Add(Checklist("Act 5 · Pulura’s Fall", [
                Check("Nurah recruited by Trickster", Playing(Ally), "The earlier friendship flag alone does not satisfy this check."),
                Check("Nurah intervened", Intervention),
                new("Captives", Reached("Pulura_CaptivesDied") ? "Deaths recorded" : "No deaths recorded",
                    Reached("Pulura_CaptivesDied") ? Failed : Neutral)
            ]));
            if (PuluraPast) {
                content.Add(Message("The encounter has progressed. Changing recruitment now cannot replay Mutasafen’s conversation."));
            }
            else if (NurahDead || NurahJailed) {
                content.Add(Message("Nurah is recorded as dead or imprisoned. Check an earlier save before relying on her intervention."));
            }
            else {
                content.Add(Recommendation(Playing(Ally) ? "Nurah’s intervention" : "Nurah’s intervention is uncertain", Playing(Ally)
                    ? "When the inhabitants are saved, Nurah’s recruitment satisfies the check for her to stop Mutasafen."
                    : "Saving the inhabitants alone may let Mutasafen escape. Gold Dragon also has an appeal if Nurah appears."));
                var choices = new List<GameDataCheck> {
                    Choice(SaveTemple, Playing(Ally) ? "Nurah intervenes" : "Escape risk", Playing(Ally) ? Complete : Warning)
                };
                if (Playing("PlayerIsDragon")) {
                    choices.Add(Choice(Appeal, "Requires Nurah present", Complete));
                }
                content.Add(Dialogue("Mutasafen at Pulura’s Fall", choices.ToArray()));
                Offer(content, "Nurah", Ally, "Record Nurah’s recruitment",
                    "Add the recruitment etude used by the intervention. This can affect other Nurah scenes and will not replay the camp conversation.",
                    g => g._player.Chapter is >= 3 and <= 5 && !g.PuluraPast && !g.NurahDead && !g.NurahJailed
                        && g.Reached("NurahDisclosed") && (g.Flag(Freed) != null || g.Reached("NuraRanOffAfterDrezen") || g.Flag(Friend) != null));
            }
            content.Add(Object("Advanced · Nurah’s flags", [Checklist("Saved flags", [
                FlagRecord("NurahIsOurFriendNow", Friend), FlagRecord("NuraFreed", Freed)
            ])], isCollapsable: true));
            content.Add(Records("Pulura", Ally, "NurahRedeemed", "Pulura_Chapter05_MutasafenFight", "Pulura_CaptivesDied"));
        }
    }
}
