using Newtonsoft.Json;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using static Arcemi.Models.GameDataModels;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    [JsonObject(MemberSerialization.OptIn)]
    internal sealed class W40KDHDecisions
    {
        [JsonProperty(Required = Required.Always)]
        private readonly Dictionary<string, string[]> _lists = new();
        [JsonProperty(Required = Required.Always)]
        private readonly Dictionary<string, string> _effects = new();

        public void ReadList(string id, ReadOnlySpan<byte> data, BlueprintProvider provider)
        {
            // In a componentless BlueprintAnswersList the comment follows the common header.
            if (data.Length < 33 || data[16..25].IndexOfAnyExcept((byte)0) >= 0 || data[25] >= 128) {
                return;
            }
            int offset = 29 + data[25];
            if (offset + 4 > data.Length) {
                return;
            }
            int count = BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
            offset += 4;
            if (count < 2 || count > (data.Length - offset) / 33) {
                return;
            }
            var answers = new string[count];
            for (int i = 0; i < count; i++, offset += 33) {
                string key = Encoding.ASCII.GetString(data.Slice(offset + 1, 32));
                if (data[offset] != 32 || !provider.TryGetType(key, out var answer)
                    || answer?.Split(',')[0] != "Kingmaker.DialogSystem.Blueprints.BlueprintAnswer") {
                    return;
                }
                answers[i] = key;
            }
            _lists[id] = answers;
        }

        public void ReadAnswer(string id, ReadOnlySpan<byte> data)
        {
            // Conditional branches can have opposing effects. Only display direct actions.
            if (data.IndexOf("$Conditional$"u8) >= 0) {
                return;
            }
            var effects = new List<string>();
            for (int i = 1; i < data.Length; i++) {
                if (data[i] != '$') {
                    continue;
                }
                if (Action(data, i, "$AddAlignmentRank$"u8, out int target)
                    && Action(data, target + 17, "$PlayerCharacter$"u8, out int shift) && shift + 8 <= data.Length) {
                    string axis = Number(data, shift) switch {
                        1 => "Xenophilia", 2 => "Xanthite", 4 => "Monodominance", 8 => "Torian", _ => null
                    };
                    if (axis != null) {
                        effects.Add($"{axis} {Number(data, shift + 4):+0;-0;0}");
                    }
                }
                if (Action(data, i, "$AddReputation$"u8, out int faction)
                    && Action(data, faction + 8 + 17, "$IntConstant$"u8, out int amount) && amount + 4 <= data.Length) {
                    string name = Number(data, faction) switch {
                        4 => "Astra Militarum", 5 => "Adeptus Mechanicus", 6 => "Ruling Council of Nobles",
                        7 => "Ministorum and Redemptionists", _ => null
                    };
                    string kind = Number(data, faction + 4) switch { 0 => "Respect", 1 => "Fear", _ => null };
                    if (name != null && kind != null) {
                        effects.Add($"{name} · {kind} {Number(data, amount):+0;-0;0}");
                    }
                }
            }
            if (effects.Count != 0) {
                _effects[id] = string.Join(" · ", effects);
            }
        }

        private static int Number(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);

        // Each action has a 16-byte type ID and a length-prefixed name ending in a GUID.
        private static bool Action(ReadOnlySpan<byte> data, int offset, ReadOnlySpan<byte> prefix, out int end)
        {
            end = 0;
            if (offset >= data.Length || !data[offset..].StartsWith(prefix)) {
                return false;
            }
            end = offset + data[offset - 1];
            int length = end - offset - prefix.Length;
            return length is 32 or 36 && end <= data.Length
                && Guid.TryParseExact(Encoding.ASCII.GetString(data.Slice(offset + prefix.Length, length)), length == 32 ? "N" : "D", out _);
        }

        internal const string ReturnAnswer = "d7d4d2fa5a984b2fa956129dee1244a1";
        internal const string ReturnEtude = "9f54221a2c6940c18804e3052dc69846";
        internal const string ReturnChoice = "After the ritual, choose “The ritual is done. We should probably leave the company of your kin... your former kin.”";

        internal IGameDataObject Outcomes(IReadOnlyList<W40KDHStateGroup> story, BlueprintProvider provider, EtudeIndex etudes)
        {
            var answers = story.FirstOrDefault(g => g.Name == "Selected answers")?.Values;
            var effects = Create(story, provider);
            IGameDataObject Goal(string name, string id, string choice, string answer, string consequence)
            {
                string state = etudes?.State(id);
                bool selected = answer != null && answers?.ContainsKey(answer) == true;
                var checks = new List<GameDataCheck>();
                if (answer != null) {
                    checks.Add(new("Dialogue answer", answers == null ? "Unavailable" : selected ? "Selected" : "Not recorded",
                        selected ? GameDataCheckState.Complete : GameDataCheckState.Neutral, choice));
                }
                checks.Add(new("Story record", state ?? (etudes == null ? "Unavailable" : "Not recorded"),
                    state is "Started" or "Completed" ? GameDataCheckState.Complete : GameDataCheckState.Neutral, id));
                return Object(name, [
                    Checklist(name, checks),
                    Message(answer == null ? choice : "A missing answer does not establish that the choice is still available."),
                    Message(consequence)
                ]);
            }
            return Object("Decisions", [Tabs(() => [
                Goal("Spare the recolliger", "d1e35c219b3e489da4b1ca95ef48112b",
                    "After questioning him, choose “I've learned what I needed to know. You are free to go.”",
                    "d639b6535ff646599577d133e0d7b238",
                    "The conversation starts the spared record checked in the Lower City. Editing answer history alone cannot trigger that scene."),
                Goal("Save Grakk’tar", "f52732346dcc4bd2b2cc153f804baedc",
                    "Use the cage lever in the Kroot village to free Grakk’tar.",
                    null, "Later dialogue checks this rescue. Changing the record alone cannot bring a dead character back."),
                Goal("Return with Raakhti", ReturnEtude, ReturnChoice, ReturnAnswer,
                    "This answer starts the return and travel records. A return record alone cannot confirm current party membership."),
                Object("Dialogue effects", effects.Properties)
            ])]);
        }

        public IGameDataObject Create(IReadOnlyList<W40KDHStateGroup> story, BlueprintProvider provider)
        {
            var selected = story.FirstOrDefault(g => g.Name == "Selected answers")?.Values;
            var shown = story.FirstOrDefault(g => g.Name == "Answer lists")?.Values;
            var sections = new List<IGameData>();
            if (selected == null) {
                return Object("Decisions", [Message("Selected answers could not be read.", GameDataMessageType.Warning)]);
            }

            var recorded = selected.Keys.Where(_effects.ContainsKey).ToArray();
            if (recorded.Length == 0) {
                sections.Add(Message(_effects.Count == 0
                    ? "Load the Dark Heresy game folder to resolve dialogue effects."
                    : "No selected answers with recognised alignment or reputation effects."));
            }
            else {
                sections.Add(Message("Direct effects listed on selected answers. Check Alignment for actual recorded shifts. Other conditions and later events can change the outcome."));
                sections.Add(Checklist("Your decisions", recorded.Select(id => new GameDataCheck(
                    provider.GetNameOrBlueprint(id), "Selected", GameDataCheckState.Complete, _effects[id])).ToArray()));
            }

            var comparisons = new List<IGameData>();
            foreach (var (list, answers) in _lists) {
                if (shown?.ContainsKey(list) != true || !answers.Any(selected.ContainsKey) || !answers.Any(_effects.ContainsKey)) {
                    continue;
                }
                var rows = answers.Select(id => new GameDataCheck(provider.GetNameOrBlueprint(id),
                    selected.ContainsKey(id) ? "Selected" : "Alternative",
                    selected.ContainsKey(id) ? GameDataCheckState.Complete : GameDataCheckState.Neutral,
                    _effects.GetValueOrDefault(id, "No direct effect identified."))).ToArray();
                comparisons.Add(Checklist($"Choice group {comparisons.Count + 1}", rows));
            }
            if (comparisons.Count > 0) {
                sections.Add(new GameDataDisclosure("Reveal alternative answers · Some options may have been locked", Object(comparisons)));
            }
            return Object("Decisions", sections);
        }
    }
}
