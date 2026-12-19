using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using static Arcemi.Models.GameDataModels;
using static Arcemi.Models.GameDataCheckState;

namespace Arcemi.Models.PathfinderWotr
{
    public sealed partial class WotrStoryGuide
    {
        private const string AeonFailure = "MythicAeonFailed_BeforeStart";
        private const string RejectedAzata = "AzataRejectedInBE";
        private const string LichLock = "a58f792aa21a99740b0ff774109027b6";
        private const string LegendClass = "3d420403f3e7340499931324640efe96";

        private sealed record MythicPath(string Name, string Selected, string Unlock, string Conditions,
            string Parent = null, string Conflict = null, bool Late = false);

        private static readonly MythicPath[] Paths = [
            new("Angel", "PlayerIsAngel", "AngelUnlocked", "Angel is a standard choice at Drezen. You can choose it regardless of your first two mythic abilities."),
            new("Demon", "PlayerIsDemon", "DemonUnlocked", "Demon is a standard choice at Drezen. Earlier dialogue choices do not commit you to it."),
            new("Trickster", "PlayerIsTrickster", Trickster,
                "The Blackwing Library unlock depends on identifying the impostors with Lore (Religion) or Perception and acting on the strange instinct. The reply varies with the fire. In Act 2 this unlock can also help recruit Nurah. See Important decisions in Story guides.", "TricksterStates"),
            new("Aeon", "PlayerIsAeon", "PlayerAcceptedAeonEyes",
                "Aeon requires keeping the power at Market Square and returning the celestials to their plane with the crystal dagger at the Gray Garrison. Destroying the stone with the angels inside loses Aeon.", "AeonStates", AeonFailure),
            new("Azata", "PlayerIsAzata", "AzataAcceptedInBE",
                "The Azata unlock depends on helping the Desnan adepts, singing at Desna’s temple and accepting the invitation in Elysium. Attacking Ramien can close this path.", "AzataStates", RejectedAzata),
            new("Lich", "PlayerIsLich", "LichAccepted",
                "The Lich path requires returning the wand from Leper’s Smile to Zacharius in the Lost Chapel. Attacking him or refusing his request locks the path.", "LichStates"),
            new("Gold Dragon", "PlayerIsDragon", "DragonUnlocked",
                "Showing Terendelev’s scales and claw to the Storyteller leads to her lair. Sparing the cultist at Hal’s request affects the unlock.", Late: true),
            new("Swarm-That-Walks", "PlayerIsLocust", "LocustUnlocked",
                "The path depends on the Queen’s absence from the crusade, use of the vescavor slime from Leper’s Smile at Drezen, the young queen’s survival, Xanthir’s research and the Act 5 encounter with the queen.", Late: true),
            new("Legend", "PlayerIsLegend", "LegendUnlocked",
                "Choosing Legend in Act 5 and completing the quest to remove that power are separate steps.", Late: true),
            new("Devil", "PlayerIsDevil", "DevilUnlocked",
                "The devil’s offer is available on the Aeon and Azata paths. Your earlier dealings with the advisor affect the route.", Late: true)
        ];

        public static IGameDataObject CreateMythicPaths(PlayerModel player, IGameStateEtudes etudes,
            Func<IReadOnlyList<ClassModel>> classes) =>
            Object("Mythic Paths", [Tabs(() => new WotrStoryGuide(player, etudes ?? new JsonGameStateEtudes(player.EtudesSystem))
                .MythicPages(classes))]);

        private bool HasChosenPath(IReadOnlyList<ClassModel> classes) =>
            Paths.Any(p => Playing(p.Selected)) || Reached("Legend_QuestComplete")
            || classes.Any(c => c.Level > 0 && c.CharacterClass != null
                && (RequiredLevels.ContainsKey(c.CharacterClass) || c.CharacterClass == LegendClass));

        private bool BeforeChoice(IReadOnlyList<ClassModel> classes) =>
            _player.Chapter is 1 or 2 && !HasChosenPath(classes)
            && !Playing("DLC1_Megaepic") && !Playing("DLC3_Standalone")
            && !classes.Any(c => c.IsMythicChampion && c.Level > 2);

        private bool LichStoryFailed => Reached("ZachariusIsDead") || Reached("ZachariusEnemy") || Reached("MythicLich_EventLineFailed");

        private GameDataCheck PathStatus(MythicPath path, bool chosen)
        {
            if (Playing(path.Selected)) {
                return new(path.Name, "Selected", Complete);
            }
            if (!path.Late && chosen) {
                return new(path.Name, "Choice passed", Neutral);
            }
            if ((path.Name == "Lich" && (LichStoryFailed || Flag(LichLock) != null))
                || (path.Conflict != null && Playing(path.Conflict))) {
                return new(path.Name, "Blocked", Failed);
            }
            if (Playing(path.Unlock)) {
                return new(path.Name, path.Late ? "Unlock recorded" : "Unlocked", Complete);
            }
            if (path.Name is "Angel" or "Demon") {
                return new(path.Name, "Standard path", Neutral);
            }
            return new(path.Name, State(path.Unlock) == EtudeStates.Started ? "Inactive" : "No active unlock", Pending);
        }

        private IReadOnlyList<IGameDataObject> MythicPages(Func<IReadOnlyList<ClassModel>> classes)
        {
            var levels = classes();
            bool chosen = HasChosenPath(levels);
            bool before = BeforeChoice(levels);
            var pages = new List<IGameDataObject> {
                Object("Overview", [
                    Message(before ? "The first path selection occurs at mythic rank 3 in Drezen. Unlocks can also affect earlier dialogue."
                        : "Initial path edits are closed. To change the first choice, load a main campaign save before selecting mythic rank 3 at Drezen."),
                    Checklist("Initial paths", Paths.Where(p => !p.Late).Select(p => PathStatus(p, chosen)).ToArray()),
                    Checklist("Later paths", Paths.Where(p => p.Late).Select(p => PathStatus(p, chosen)).ToArray()),
                    Message("Later paths are read-only. Their unlocks are story milestones. Rank, quests and previous choices can still affect availability.")
                ])
            };
            foreach (var path in Paths) {
                var rows = new List<GameDataCheck> { PathStatus(path, chosen) };
                var content = new List<IGameData>();
                var records = new List<string> { path.Selected, path.Unlock };
                if (path.Parent != null) {
                    records.Add(path.Parent);
                }
                if (path.Conflict != null) {
                    records.Add(path.Conflict);
                }
                switch (path.Name) {
                    case "Aeon":
                        rows.Add(Check("Aeon’s power active", Playing(path.Unlock)));
                        rows.Add(Milestone("Wardstone repaired", "Wardstone_Fixed"));
                        rows.Add(Milestone("Wardstone destroyed", "Wardstone_Destroyed"));
                        if (Playing(AeonFailure)) {
                            content.Add(Message("The Gray Garrison failure overrides the Aeon unlock, even when the power is still recorded."));
                        }
                        break;
                    case "Trickster":
                        rows.Add(Milestone("Caleb fooled", "CalebFooled"));
                        rows.Add(Check("Trickster dialogue for Nurah", Playing(Trickster)));
                        break;
                    case "Azata":
                        rows.Add(Milestone("Invitation accepted", path.Unlock));
                        if (Playing(RejectedAzata)) {
                            content.Add(Message("The invitation in Elysium was declined."));
                        }
                        break;
                    case "Lich":
                        rows.Add(FlagRecord("LichMythicLocked", LichLock));
                        foreach (var (marker, title) in new[] {
                            ("ZachariusEnemy", "Zacharius became hostile"), ("ZachariusIsDead", "Zacharius died"),
                            ("MythicLich_EventLineFailed", "Lich quest line failed")
                        }) {
                            records.Add(marker);
                            rows.Add(new(title, Reached(marker) ? "Recorded" : "Not recorded", Reached(marker) ? Failed : Neutral));
                        }
                        if (LichStoryFailed) {
                            content.Add(Message("Zacharius is hostile or dead, or the Lich story has failed. Load a save before the confrontation. Unlocking the class cannot restore the mentor or his quests."));
                        }
                        break;
                    case "Gold Dragon":
                        rows.Add(Milestone("Terendelev’s claw collected", "TerendelevClawCollected"));
                        rows.Add(Milestone("Mercy shown to the cultist", "HalCultistMercy"));
                        break;
                    case "Swarm-That-Walks":
                        rows.Add(Milestone("Queen’s pheromones collected", "PlayerTakedVescavorQueenPheromones"));
                        rows.Add(Milestone("Pheromones used at Drezen", "UseVescavorQueenPheromonesInDrezen"));
                        rows.Add(Check("Xanthir’s experiments complete", Playing("XanthirExperimentsCompleated")));
                        break;
                    case "Legend":
                        rows.Add(Milestone("Legend quest complete", "Legend_QuestComplete"));
                        break;
                    case "Devil":
                        rows.Add(Milestone("Devil’s offer", "DevilsOffer_KTC"));
                        rows.Add(Check("Aeon or Azata active", Playing("PlayerIsAeon") || Playing("PlayerIsAzata")));
                        break;
                }
                content.Insert(0, Checklist("Path status", rows));
                content.Add(Message(path.Conditions));
                foreach (var scene in MythicChoices.Where(c => c.Path == path.Name).GroupBy(c => c.Dialog)) {
                    bool past = Seen(scene.Key) || scene.Any(c => Seen(c.Answer.Id)) || chosen || _player.Chapter > (path.Name == "Lich" ? 2 : 1);
                    var choices = scene.Where(c => !past || Seen(c.Answer.Id))
                        .Select(c => Choice(c.Answer, c.Effect, c.State) with { Detail = past ? c.Effect : null }).ToArray();
                    if (choices.Length > 0) {
                        content.Add(Dialogue(scene.First().Scene + (past ? " · Your choices" : " · Opportunities"), choices));
                    }
                }
                if (before && path.Parent != null && !Playing(path.Unlock)) {
                    OfferUnlock(content, path, classes);
                }
                content.Add(Records(path.Name, records.ToArray()));
                pages.Add(Object(path.Name, content));
            }
            return pages;
        }

        // A completed etude has a state entry but no fact. A suppressed etude keeps its inactive fact.
        private bool CanRestore(MythicPath path)
        {
            if (!UniqueActive(path.Parent) || Playing(path.Unlock)) {
                return false;
            }
            if (path.Conflict != null && !Absent(path.Conflict) && !UniqueActive(path.Conflict)) {
                return false;
            }
            if (path.Name == "Lich" && (LichStoryFailed || _player.Chapter != 2
                || _player.UnlockableFlags?.GetAccessor().UnderlyingObject["m_UnlockedFlags"] is not JArray
                || _player.UnlockableFlags.Items.Count(f => f.Key == LichLock) > 1
                || !MythicChoices.Any(c => c.Path == path.Name && c.State == Complete && Seen(c.Answer.Id)))) {
                return false;
            }
            if (_player.Chapter == 1 && !MythicChoices.Any(c => c.Path == path.Name && (Seen(c.Dialog) || Seen(c.Answer.Id)))
                && (path.Conflict == null || !Playing(path.Conflict))) {
                return false;
            }
            string id = _ids[path.Unlock];
            if (Absent(path.Unlock)) {
                return true;
            }
            if (_states[id].Count() != 1) {
                return false;
            }
            return State(path.Unlock) switch {
                EtudeStates.Completed or EtudeStates.PreCompleted => !_facts.Contains(id),
                EtudeStates.Started => _facts[id].Count() == 1
                    && _facts[id].Single() is { IsActive: false, IsCompleted: false, CompletionInProgress: false },
                _ => false
            };
        }

        private void OfferUnlock(List<IGameData> content, MythicPath path, Func<IReadOnlyList<ClassModel>> classes)
        {
            if (!CanRestore(path)) {
                if (path.Name == "Lich" && !LichStoryFailed) {
                    content.Add(Message("A repair requires a recorded wand handover in Act 2 and an intact quest line."));
                }
                else if (_player.Chapter == 2 && path.Name != "Lich") {
                    content.Add(Message("The saved etude records do not match a supported repair. Check the advanced details below."));
                }
                return;
            }
            string originalState = State(path.Unlock);
            bool removeConflict = path.Conflict != null && Playing(path.Conflict);
            bool removeLock = path.Name == "Lich" && Flag(LichLock) != null;
            string detail = $"Enable {path.Unlock}. ";
            if (removeConflict) {
                detail += $"Remove {path.Conflict}. ";
            }
            if (removeLock) {
                detail += "Remove the LichMythicLocked flag. ";
            }
            if (path.Name == "Aeon") {
                detail += "The Wardstone and crystal dagger stay as saved. ";
            }
            bool Allowed(WotrStoryGuide g) => g.BeforeChoice(classes()) && g.CanRestore(path)
                && originalState == g.State(path.Unlock)
                && removeConflict == (path.Conflict != null && g.Playing(path.Conflict))
                && removeLock == (path.Name == "Lich" && g.Flag(LichLock) != null);
            WotrStoryGuide Refresh() => new(_player, _etudes);
            string label = $"Unlock {path.Name}";
            content.Add(Recommendation(label, detail + "This can affect dialogue. It leaves earlier quests, NPCs and your class unchanged. Experimental.",
                GameDataMessageType.Warning, Action(label, () => {
                    var current = Refresh();
                    if (!Allowed(current)) {
                        return;
                    }
                    current.RestoreUnlock(path);
                    if (removeConflict) {
                        string id = current._ids[path.Conflict];
                        _etudes.Remove(current._states[id].Single(), current._facts[id].Single(), fromGuide: true);
                    }
                    if (removeLock) {
                        _player.UnlockableFlags.Items.Remove(current.Flag(LichLock));
                    }
                }, () => Allowed(Refresh()))));
        }

        private void RestoreUnlock(MythicPath path)
        {
            string id = _ids[path.Unlock];
            if (Absent(path.Unlock)) {
                Activate(path.Parent, path.Unlock);
            }
            else if (_facts.Contains(id)) {
                _etudes.SetFact(id, nameof(EtudeFactItemModel.IsActive), true, fromGuide: true);
            }
            else {
                var fact = _etudes.AddFact(id, _facts[_ids[path.Parent]].Single(), fromGuide: true);
                fact.AttachTime = _player.GameTime;
                fact.IsActive = true;
                _states[id].Single().Value = EtudeStates.Started;
            }
        }
    }
}
