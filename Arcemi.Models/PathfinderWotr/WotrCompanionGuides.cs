using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;
using static Arcemi.Models.GameDataCheckState;

namespace Arcemi.Models.PathfinderWotr
{
    public sealed partial class WotrRomanceGuide
    {
        private sealed record Encounter(string Partner, int Chapter, string Title, string Scene, string Dialog, params Choice[] Choices);

        private void CompanionGuide(Route route, List<IGameData> content)
        {
            var encounters = Encounters.Where(e => e.Partner == route.Name);
            content.Add(Checklist("Conversation history", encounters.Select(e => Step(e.Title, Seen(e.Dialog), e.Chapter)).ToArray()));
            content.Add(Message("Recorded means the conversation appeared. Some scenes are optional or mutually exclusive."));
            if (route.Name == "Daeran") {
                GameDataCheck Counter(string label, string id) => new(label, Flag(id)?.Value.ToString() ?? "Not recorded", Neutral);
                content.Add(Checklist("Relationship counters", [
                    Counter("Trust", "7257f5a4c85c3814fb5fb26fe87f2fd4"),
                    Counter("Romance blockers", "07f1d46e5e4d6444988d10f97c68da88"),
                    Counter("Love", "fe31f572525cbb740beb0b4729a3424d")
                ]));
            }
            if (!route.Endings.Any(Playing) || (route.Name == "Lann" && Playing("LannRomance_FinishedTrueEnding"))) {
                CurrentChoices(content, route.Name);
                var tips = new List<IGameData>();
                foreach (var group in encounters.Where(e => e.Chapter > Chapter).GroupBy(e => e.Chapter)) {
                    var advice = group.SelectMany(e => e.Choices.Where(c => c.Effect == Complete).Take(1)
                        .Select(c => $"{e.Title} — {WotrRomanceAnswers.Entries[(e.Scene, c.Number)].Summary}"));
                    tips.Add(Recommendation($"Act {group.Key} · Suggested replies", string.Join(" ", advice)));
                }
                AddTips(content, tips);
            }
        }

        private bool PastEncounter(Encounter encounter)
        {
            if (Seen(encounter.Dialog)) {
                return true;
            }
            // Only infer ordering for linked scenes. Optional events can occur independently.
            string next = encounter.Scene switch {
                "LannWantsTraining_KTC" => "LannSparring",
                "LannAndDateKTC" => "DateWithLann",
                "DateWithLann" => "LannMyLove",
                "LannMyLove" => "ArsinoeWedding",
                "Eskiz_KTC" => "Eskiz",
                "KTC_Portrait_Invitation" => "Portrait",
                "Ulbrig_GardenGods_First" => "Ulbrig_GardenGods_Second",
                "KTC_UlbrigCallsToGarden" => "Ulbrig_GardenGods_Final",
                "KTC_TroublesInTheTavern" => "HavocInTheTavern",
                "TempleAwaits" => "TempleSexWhy",
                _ => null
            };
            return next != null && PastEncounter(Encounters.Single(e => e.Scene == next));
        }

        private static readonly Encounter[] Encounters = [
            new("Camellia", 3, "Balcony invitation", "BalconyAwaits", "1502f9e852ead9448885301deca676e1",
                new Choice(17, Complete),
                new Choice(29, Complete),
                new Choice(16, Failed),
                new Choice(30, Failed)),
            new("Camellia", 4, "A surprise", "WhatsThisAbout", "8c1616d2f17b27443973ff24e3d4faf1",
                new Choice(25, Complete),
                new Choice(24, Failed)),
            new("Camellia", 5, "Reconciliation", "ImNotNormal", "7dae73c3143f51548a92b2d96c6c6e09",
                new Choice(45, Complete),
                new Choice(7, Failed),
                new Choice(9, Failed),
                new Choice(16, Failed),
                new Choice(21, Failed)),
            new("Camellia", 5, "The temple", "TempleAwaits", "b07fe1d17a9e4cb42b0efa87558ff00a",
                new Choice(11, Complete),
                new Choice(12, Failed)),
            new("Camellia", 5, "After the temple", "TempleSexWhy", "dced53decea5ba140b2f797ad37ef989",
                new Choice(54, Complete, "True ending."),
                new Choice(42, Complete, "Other ending."),
                new Choice(17, Failed)),
            new("Daeran", 3, "A million roses", "Event1_MillionRedRoses", "09ecd26772ad9da48bef92ec58f7bfc7",
                new Choice(6, Complete),
                new Choice(16, Complete),
                new Choice(1, Failed),
                new Choice(9, Failed),
                new Choice(18, Warning, "Raises the romance blocker counter.")),
            new("Daeran", 4, "A moment alone", "Event2_LetsHide", "2054db199e0c17e4ebbb53b3435867c2",
                new Choice(20, Complete),
                new Choice(28, Complete),
                new Choice(13, Complete)),
            new("Daeran", 5, "A future together", "Event3_TeachMeHowToBreathe", "b5249f0b0ba393745a909dc19bbb2b37",
                new Choice(11, Complete, "Love counter."),
                new Choice(12, Complete, "Love counter."),
                new Choice(13, Complete, "Love counter."),
                new Choice(14, Complete, "Love counter."),
                new Choice(32, Complete, "Love counter."),
                new Choice(55, Complete, "True love ending."),
                new Choice(6, Complete, "Other ending."),
                new Choice(7, Complete, "Other ending.")),
            new("Lann", 3, "Training invitation", "LannWantsTraining_KTC", "35b041f08b4144e42932da5fef7c6501",
                new Choice(5, Complete),
                new Choice(6, Failed)),
            new("Lann", 3, "Sparring", "LannSparring", "5916c5de71f0b3d48bbf5c64d5b0148a",
                new Choice(10, Complete),
                new Choice(12, Complete),
                new Choice(9, Warning, "Records Lann’s shyness."),
                new Choice(11, Warning, "Records Lann’s shyness.")),
            new("Lann", 4, "Outside the tavern", "LannVasted", "3d0da615f64c0d04e8fc1eeb1a9ac916",
                new Choice(11, Complete),
                new Choice(12, Failed)),
            new("Lann", 5, "A date on the wall", "LannAndDateKTC", "9c36ecc9719c30340850e9a3911c1122",
                new Choice(4, Complete),
                new Choice(5, Failed)),
            new("Lann", 5, "On the date", "DateWithLann", "6955dcd299992f84ab2b47894c006059",
                new Choice(14, Complete),
                new Choice(21, Complete),
                new Choice(6, Failed),
                new Choice(31, Failed),
                new Choice(32, Failed),
                new Choice(36, Failed)),
            new("Lann", 5, "A declaration", "LannMyLove", "28371d6270eefb249acbe387babd4160",
                new Choice(11, Complete, "True ending."),
                new Choice(7, Complete, "Other ending."),
                new Choice(9, Failed),
                new Choice(14, Failed)),
            new("Lann", 5, "Wedding ceremony", "ArsinoeWedding", "cd16c391d4260a64fbfe7ce35a53ce7f",
                new Choice(7, Complete),
                new Choice(8, Failed)),
            new("Sosiel", 3, "Invitation to the sketch", "Eskiz_KTC", "b7c99a6002c14e541ab8de6aba7dba15",
                new Choice(3, Complete),
                new Choice(13, Failed)),
            new("Sosiel", 3, "The sketch", "Eskiz", "ce7fe4040431ee743b1e2186a13adeda",
                new Choice(6, Complete),
                new Choice(8, Complete),
                new Choice(19, Failed),
                new Choice(20, Failed)),
            new("Sosiel", 4, "A study", "Sosiel_Romance_Etyud", "7c8dabedf78f0374f8bf9b5b38855d9e",
                new Choice(10, Complete),
                new Choice(27, Complete),
                new Choice(28, Failed)),
            new("Sosiel", 5, "Portrait invitation", "KTC_Portrait_Invitation", "5bc2ce93d21fbe3429e008d6a5fa5414",
                new Choice(5, Complete)),
            new("Sosiel", 5, "The portrait", "Portrait", "39ebd944dbf0c6241bffce9a9b29b2d9",
                new Choice(41, Complete),
                new Choice(43, Complete),
                new Choice(74, Complete)),
            new("Sosiel", 5, "A difficult parting (path dependent)", "KTC_DatingMonster", "364bd2b570a8a044582832b8fcb45196",
                new Choice(19, Failed),
                new Choice(22, Failed),
                new Choice(33, Failed, "This still ends the romance.")),
            new("Ulbrig", 3, "Garden of the Gods", "Ulbrig_GardenGods_First", "f2143114c59e4813a8711b232f23463d",
                new Choice(12, Complete)),
            new("Ulbrig", 3, "Return to the garden", "Ulbrig_GardenGods_Second", "026b4062a0b4452c8c5bd9b8264819c2",
                new Choice(3, Complete),
                new Choice(7, Failed, "Triggers failure on leaving the garden.")),
            new("Ulbrig", 4, "Flight from the Nexus", "Nexus_UlbrigFly", "5130688d3d9b424ca3f7e7de1d53303f",
                new Choice(4, Complete)),
            new("Ulbrig", 5, "Garden invitation", "KTC_UlbrigCallsToGarden", "0ead0eb940184e278768b95e87a23634",
                new Choice(3, Complete)),
            new("Ulbrig", 5, "The final visit", "Ulbrig_GardenGods_Final", "6c707eaf1e03497aa2165e38044fd8a2",
                new Choice(4, Complete),
                new Choice(14, Complete),
                new Choice(15, Warning, "Declines marriage only."),
                new Choice(16, Warning, "He can ask again later.")),
            new("Wenduag", 3, "The knife", "CantUnderstand", "8d02ec62a4654a649adb8c98d2989b10",
                new Choice(38, Complete),
                new Choice(37, Complete),
                new Choice(23, Failed)),
            new("Wenduag", 3, "Trouble in the tavern", "KTC_TroublesInTheTavern", "4ad5ad6d0db53f54fb6ca1df463fe449",
                new Choice(7, Complete),
                new Choice(5, Failed),
                new Choice(6, Failed)),
            new("Wenduag", 3, "At the tavern", "HavocInTheTavern", "39b7b199253b9e546a4d1940908bc955",
                new Choice(37, Complete)),
            new("Wenduag", 4, "At the Nexus", "TooMuchStress", "aaee81f65f0990d4c89b99b0d1487522",
                new Choice(81, Complete, "Records a true romance milestone."),
                new Choice(15, Failed),
                new Choice(25, Failed),
                new Choice(35, Failed),
                new Choice(49, Failed),
                new Choice(59, Failed),
                new Choice(71, Failed)),
            new("Wenduag", 5, "A final test", "ThatIsFinal", "7c798639edba52f48b21785c7e478d3d",
                new Choice(24, Complete),
                new Choice(25, Failed),
                new Choice(55, Complete)),
        ];
    }
}
