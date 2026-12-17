using System;
using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;
using static Arcemi.Models.GameDataCheckState;

namespace Arcemi.Models.PathfinderWotr
{
    public sealed partial class WotrRomanceGuide : WotrGuideState
    {
        // Names from Jealousy_recount and Galfrey/Cue_0058. IDs also support saves opened without cheatdata.json.
        private sealed record Route(string Name, string Active, params string[] Endings);
        private static readonly Route[] Routes = [
            new("Arueshalae", "ArueshalaeRomance_Active", "ArueshalaeRomance_FinishedTrueEnding", "ArueshalaeRomance_Finished"),
            new("Camellia", "CamelliaRomance_Start", "CamelliaRomance_CamRomTrue", "CamelliaRomance_CamRomDefault"),
            new("Daeran", "DaeranRomance_Active", "DaeranRomance_Finished_TrueLove", "DaeranRomance_Finished_Nice", "DaeranRomance_Finished_Bitch"),
            new("Galfrey", "GalfreyRomance_Active", "GalfreyRomance_Finished"),
            new("Lann", "LannRomance_Active", "LannRomance_FinishedTrueEnding", "LannRomance_Finished"),
            new("Sosiel", "SosielRomance_Active", "SosielRomance_FinishedTrueEnding", "SosielRomance_Finished", "SosielRomance_Finished_Tenshi_Akuma"),
            new("Ulbrig", "UlbrigRomance_Active", "UlbrigRomance_FinishedTrueEnding", "UlbrigRomance_Finished"),
            new("Wenduag", "WenduagRomance_Active", "WenduagRomance_FinishedTrueEnding", "WenduagRomance_Finished")
        ];

        private readonly HeaderModel _header;
        private readonly Route[] _active;
        private int Chapter => _player.Chapter;
        private const string WarningMarker = "ArueshalaeRomance_Fail";

        public static IGameDataObject Create(PlayerModel player, IGameStateEtudes etudes = null, HeaderModel header = null)
        {
            etudes ??= new JsonGameStateEtudes(player.EtudesSystem);
            return Object("Romances", [Tabs(() => new WotrRomanceGuide(player, etudes, header).Pages())]);
        }

        private WotrRomanceGuide(PlayerModel player, IGameStateEtudes etudes, HeaderModel header) : base(player, etudes)
        {
            _header = header;
            _active = Routes.Where(r => Playing(r.Active)).ToArray();
        }

        private bool AtRisk => Playing(WarningMarker) && Chapter is 3 or 4 && !DreamStarted && !Seen("90ef4c55cea452047b2f5776773559e1");
        private bool DreamStarted => Reached("ArueshalaeRomance_Dream") || Seen("5a4409293595ba6469d479694d9c61e0");
        private bool Accepted => Seen("23e9fde5f0600e84d99bf44267fced13") || Reached("GalfreyRomance_AfterSex");
        private string[] OtherRomances => _active.Where(r => r.Name != "Galfrey").Select(r => r.Name).ToArray();

        private GameDataCheck Status(Route route)
        {
            string ending = route.Endings.FirstOrDefault(Playing);
            if (ending is not null) {
                bool special = ending.EndsWith("TrueEnding", StringComparison.Ordinal) || ending.EndsWith("_TrueLove", StringComparison.Ordinal) || ending == "CamelliaRomance_CamRomTrue";
                return new(route.Name, special ? "True ending" : "Concluded", Complete);
            }
            if (Playing(route.Active)) {
                if (route.Name == "Arueshalae" && AtRisk) {
                    return new(route.Name, "At risk", Warning, "A mistake is recorded. Check the guide before the next dream.");
                }
                if (route.Name == "Galfrey" && Chapter <= 5 && !Accepted && OtherRomances.Length > 0) {
                    return new(route.Name, "Active", Warning, "Another romance may block a later conversation.");
                }
                return new(route.Name, "Active", Complete);
            }
            return State(route.Active) switch {
                EtudeStates.Completed or EtudeStates.PreCompleted => new(route.Name, "Closed", Neutral),
                EtudeStates.Started => new(route.Name, "Not playing", Pending),
                EtudeStates.PreStarted => new(route.Name, "Pending", Pending),
                _ => new(route.Name, "No active record", Neutral)
            };
        }

        private IReadOnlyList<IGameDataObject> Pages()
        {
            var pages = new List<IGameDataObject>();
            var overview = new List<IGameData> {
                Checklist($"Chapter {Chapter} · {_active.Length} active", Routes.OrderByDescending(r => Playing(r.Active)).Select(Status).ToArray())
            };
            var count = Flag(RomanceCount);
            CompanionConflict(overview, count);
            overview.Add(Object("Advanced · Jealousy", [Checklist("Game records", [
                new("RomanceCount", count?.Value.ToString() ?? "Locked or absent", Neutral, "Galfrey is excluded from the companion recount."),
                Record("KTC_Jealousy")
            ])], isCollapsable: true));
            pages.Add(Object("Overview", overview));
            foreach (var route in _active) {
                var content = new List<IGameData> { Checklist($"Chapter {Chapter}", [Status(route)]) };
                var records = new List<string> { route.Active };
                if (route.Name == "Arueshalae") {
                    Arueshalae(content, records);
                }
                else if (route.Name == "Galfrey") {
                    Galfrey(content, records);
                }
                else {
                    CompanionGuide(route, content);
                }
                records.AddRange(route.Endings);
                content.Add(Object("Advanced · Etudes", [Checklist("Saved state", records.Select(Record).ToArray())], isCollapsable: true));
                pages.Add(Object(route.Name, content));
            }
            return pages;
        }

        private GameDataCheck Record(string name) =>
            new(name, Playing(name) ? "Playing" : State(name) ?? "Absent", Playing(name) ? Complete : Neutral, _ids[name]);

        private GameDataCheck Step(string label, bool reached, int chapter) => reached
            ? new(label, "Recorded", Complete)
            : Chapter > chapter ? new(label, "Not recorded", Missed) : new(label, $"Chapter {chapter}", Pending);
    }
}
