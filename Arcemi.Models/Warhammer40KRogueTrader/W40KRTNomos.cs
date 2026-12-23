using Newtonsoft.Json.Linq;
using System.Collections.Generic;
using System.Linq;
using static Arcemi.Models.GameDataModels;
using static Arcemi.Models.GameDataCheckState;

namespace Arcemi.Models.Warhammer40KRogueTrader
{
    internal sealed partial class W40KRTStoryGuide
    {
        private IGameDataObject Nomos(PlayerModel player)
        {
            const string dargonus = "b75f80f6b17f4288a1dcc2ab82456ad1";
            const string kiava = "827807ce9fcd44b0bf48a5d21e871924";
            const string friendly = "6130990ad2264984b7e2d768fa2bd204";
            const string asclepius = "66b4b4aff7524d3eb179e43a18683dc2";
            const string engine = "1437b441e1e34b9eada49e29808e6bee";
            bool hostile = Playing("e49e71f7393f4458a4437d1dcb2b3c0d");
            bool taken = Playing("0469e4ec1c4143c6acf6122c3f7e164c");
            bool humanVessel = Playing("fc003f40fdac44619ba3e79fa11fe122");
            bool engineVessel = Playing("390844addc1242019301d29fb586f5b1");
            bool route = Playing("d9769fcc0b4f46aa88f3262ba8ac573e");

            // Epitaphia/LastChoice checks global dialogue history. NomosTrueEnding starts at
            // the vessel conversation, before the player has made the final choice.
            var dialog = player.GetAccessor().UnderlyingObject["m_Dialog"] as JObject;
            var cues = dialog?["ShownCues"] as JArray;
            bool met = cues?.Values<string>().Any(id => id is "f17535fcc6254c0ba35b1aa0f24b7a4a"
                or "4a7846eb51bf4832b5f3d280ab0e556d") == true;
            bool called = _answers.Contains("ed0f0d4607a246c9a6bf3a2ab6c18af1");
            bool attacked = _answers.Contains("207e27ce4b5c4a4f94c85b146ecc13c1");
            bool chosen = _answers.Contains("e677530065394b9e95525cd18a70a4b8");
            string[] alignments = new Record[] {
                new("8164fe444cfb44089f64149833e0e6cf", "Faith", "NomosAlignment_Ch5_Faith_Final"),
                new("4696eb150795403dba6b1794d48b7447", "Hope", "NomosAlignment_Ch5_Hope_Final"),
                new("eac48d204b3543e7b9dc53804307e659", "Corruption", "NomosAlignment_Ch5_Corruption_Final")
            }.Where(a => Playing(a.Id)).Select(a => a.Label).ToArray();
            var caches = Quest(new("a9494fc249194e859eb2b328c5dc4bdf", "Classified Information", "TheodoraCaches_quest"));
            var incident = Quest(new("2c5f6d84a42540fdbd0577cd1d0e1320", "The Incident", "FindingRoots_quest"));

            IGameDataRecommendation Next()
            {
                if (chosen) {
                    return Recommendation("Final answer recorded", "You asked Nomos to act. The save records the choice, even if the ending scenes have yet to play.");
                }
                if (attacked || taken || hostile) {
                    return Recommendation("Route blocked", attacked ? "You attacked Nomos at the Inquisitor’s request. This hides the final answer."
                        : taken ? "Trazyn took Nomos. This blocks both calls to Nomos in the final conversation."
                        : "Nomos is hostile. The true ending etude cannot activate while NomosEnemy is playing.", GameDataMessageType.Warning);
                }
                if (called || met) {
                    return Recommendation("Final confrontation", called ? "Face Nomos and choose “Act now, my child.”"
                        : "Choose “Nomos...” and decline to attack. Then face Nomos and ask it to act.");
                }
                if (humanVessel || engineVessel) {
                    return Recommendation("Final confrontation", "Wait for Nomos to appear, then choose “Nomos...”");
                }
                if (route) {
                    return Recommendation("Check the vessel", "The route is active but neither vessel is playing. Review the Chapter 5 records.", GameDataMessageType.Warning);
                }
                if (incident.State == Failed) {
                    return Recommendation("The Incident failed", "Review the quest objectives and the earlier conversations with Nomos and Pasqal.", GameDataMessageType.Warning);
                }
                if (Recorded(asclepius)) {
                    return Recommendation("Choose a vessel", "When Nomos asks for a body, allow it to take Asclepius or the Daemon Engine if offered.");
                }
                bool executed = Recorded("8985c977940946da9b4c262220ef74bd") || Recorded("0ed90b22ca0741a4864503ebefaacf96");
                if (_chapter >= 5 || executed) {
                    return Recommendation(executed ? "Asclepius was executed" : "No link to Asclepius recorded", Playing(engine)
                        ? "The Daemon Engine is aboard. Look for the alternative vessel reply when Nomos asks for a body."
                        : "No Daemon Engine is recorded aboard either. Review the Chapter 4 interrogation.", GameDataMessageType.Warning);
                }
                if (_chapter == 4) {
                    return Recommendation("Spare Asclepius", "During the interrogation, tell him his actions caused no harm and allow him to stay aboard.");
                }
                if (incident.State == Complete) {
                    return Recommendation("The Incident completed", "The next tracked decision is the interrogation of Asclepius in Chapter 4.");
                }
                if ((Recorded(kiava) && Recorded(dargonus)) || caches.State == Complete || incident.State == Pending) {
                    return Recommendation("The Incident", Recorded(friendly)
                        ? "Ask the ship’s officers about Nomos’s origins and report your findings to Nomos."
                        : "Let Pasqal investigate the entity. Tell him Nomos may stay on the ship while he investigates.");
                }
                return Recommendation("Investigate Theodora’s caches", "Recover the data on Kiava Gamma and Dargonus and take it to the ship’s cogitator. When Pasqal encounters Nomos, let him investigate and allow Nomos to stay.");
            }

            GameDataCheck Marker(string label, string id) => new(label, Playing(id) ? "Active" : Completed(id) ? "Completed" : "Not recorded",
                Recorded(id) ? Complete : Neutral);
            GameDataCheck Answer(string label, bool selected) => new(label, selected ? "Selected" : "Not recorded", selected ? Complete : Neutral);

            List<IGameData> content = [Next()];
            List<IGameData> later = [];
            void Stage(int chapter, string title, params GameDataCheck[] checks)
            {
                var target = _chapter < chapter && !chosen && !called && !met && !attacked && !route ? later : content;
                target.Add(Checklist(title, checks));
            }
            Stage(2, "Chapter 2 · Theodora’s caches", caches, Marker("Kiava Gamma", kiava), Marker("Dargonus", dargonus));
            Stage(2, "The Incident · Speak to the officers and report back to Nomos", incident,
                Answer("Ask Pasqal to investigate and let Nomos remain aboard", _answers.Contains("d32b86668d3d4e418bd8b70bddf96e85")),
                Marker("Nomos is friendly", friendly));
            Stage(4, "Chapter 4 · Asclepius",
                Answer("Spare Asclepius and allow him to stay", _answers.Contains("984750deb5a7403b93adc1e7721a071c")),
                Marker("Asclepius joined Nomos", asclepius), Marker("Daemon Engine aboard", engine));
            Stage(5, "Chapter 5 · Give Nomos a vessel",
                Answer("“You can take Asclepius’s body.”", _answers.Contains("bca9ab4084bd4f36ae5f71a0d64e7380")),
                Answer("“Take the Daemon Engine’s body, Nomos.”", _answers.Contains("1a5a93f351ab4bf1b257b70427862ca2")),
                new("Final alignment", alignments.Length == 0 ? "Not recorded" : string.Join(" / ", alignments),
                    alignments.Length > 1 ? Warning : Neutral),
                new("Active vessel", humanVessel && engineVessel ? "Both recorded" : humanVessel ? "Asclepius" : engineVessel ? "Daemon Engine" : "None",
                    humanVessel && engineVessel ? Warning : humanVessel || engineVessel ? Complete : Pending),
                new("Secret ending route", route ? "Active" : "Inactive", route ? Complete : Neutral, "NomosTrueEnding"));
            Stage(5, "Final confrontation",
                new("Nomos appeared", met ? "Seen" : "Not recorded", met ? Complete : Pending),
                Answer("“Nomos...”", called),
                new("Attack Nomos", attacked ? "Selected" : "Not recorded", attacked ? Warning : Neutral, "Choosing to attack hides the final reply."),
                Answer("Face Nomos · “Act now, my child.”", chosen));
            AddGuideSpoilers(content, "Later chapters", later);
            content.Add(Object("Nomos’ education", [
                Checklist("Learning counters", new Record[] {
                    new("6bcf88ce42d14592b235a326d32b612d", "Faith", "NomosLearning_Faith"),
                    new("7c180edd0c624659b4284d8b5a2e83a6", "Hope", "NomosLearning_Hope"),
                    new("52966de94ce5452eaf716a82b1783356", "Reason", "NomosLearning_Reason"),
                    new("add502942b8a43a6941d4e88105b86da", "Corruption", "NomosLearning_Corruption")
                }.Select(Counter).ToArray())
            ], isCollapsable: true));
            return Object("Nomos", content);
        }
    }
}
