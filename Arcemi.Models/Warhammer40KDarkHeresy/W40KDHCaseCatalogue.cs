using Newtonsoft.Json;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    [JsonObject(MemberSerialization.OptIn)]
    internal sealed partial class W40KDHCaseCatalogue
    {
        internal const string Prefix = "Kingmaker.Framework.DetectiveSystem.";
        [JsonProperty(Required = Required.Always)]
        private readonly HashSet<string> _units = new();
        [JsonProperty(Required = Required.Always)]
        private readonly Dictionary<string, string> _types = new();
        [JsonProperty(Required = Required.Always)]
        private readonly Dictionary<string, string[]> _links = new();
        [JsonProperty(Required = Required.Always)]
        private readonly Dictionary<string, (string Case, string Clue, string Companion)> _studies = new();
        [JsonProperty(Required = Required.Always)]
        private readonly Dictionary<string, (string First, string Second)[]> _pairs = new();
        [JsonProperty(Required = Required.Always)]
        private readonly Dictionary<string, string> _answers = new();
        [JsonProperty(Required = Required.Always)]
        private readonly Dictionary<string, string> _sources = new();
        [JsonProperty(Required = Required.Always)]
        private readonly Dictionary<string, string> _descriptions = new();

        [JsonConstructor]
        private W40KDHCaseCatalogue() { }

        public W40KDHCaseCatalogue(IEnumerable<BlueprintMetadataEntry> entries)
        {
            foreach (var entry in entries) {
                var type = W40KDHBlueprintProvider.GetRuntimeType(entry);
                if (type?.StartsWith(Prefix, StringComparison.Ordinal) == true) {
                    _types[entry.Guid] = type[Prefix.Length..];
                }
                else if (type == "Kingmaker.Blueprints.BlueprintUnit") {
                    _units.Add(entry.Guid);
                }
            }
        }

        public IEnumerable<(string Id, string Clue, string Companion)> Studies(string caseId) =>
            _studies.Where(pair => pair.Value.Case == caseId)
                .Select(pair => (pair.Key, pair.Value.Clue, pair.Value.Companion));

        internal IEnumerable<string> EvidenceIds => _links.Keys.Where(id => EvidenceType(id) is "BlueprintClue" or "BlueprintClueAddendum");
        public IEnumerable<string> Cases => _links.Keys.Where(id => _types[id] == "BlueprintCase");
        public void ReadSource(string id, string text)
        {
            if (!string.IsNullOrWhiteSpace(text) && text != "hidden") {
                text = Regex.Replace(text, @"\{mf\|([^{}|]*)\|([^{}|]*)\}", "$1/$2");
                _sources[id] = Regex.Replace(text, @"\{(?:g\|[^{}]+|/g)\}", string.Empty);
            }
        }

        public string Source(string id) => id == null ? null : _sources.GetValueOrDefault(id);
        public string Description(string id) => _descriptions.GetValueOrDefault(id);
        public string RightAnswer(string question) => _answers.GetValueOrDefault(question);
        public IEnumerable<string> Links(string id, string type) =>
            (_links.GetValueOrDefault(id) ?? []).Where(link => _types[link] == type);

        public void Read(string id, ReadOnlySpan<byte> data, string description)
        {
            if (description.HasValue() && description != "hidden") {
                _descriptions[id] = description;
            }
            _answers.Remove(id);
            var payload = data;
            if (_types[id] is "BlueprintConclusion" or "BlueprintClue" or "BlueprintClueAddendum") {
                _dependencies[id] = ReadDependencies(ref payload);
                if (_types[id] == "BlueprintConclusion") {
                    _pairs[id] = _dependencies[id] == null ? [] : ReadPairs(payload);
                }
            }
            // Pack references are length-prefixed ASCII IDs. Only link known detective blueprints.
            var links = new List<string>();
            bool study = _types[id] == "BlueprintClueStudy";
            string companion = null;
            for (int i = 25; i + 33 <= data.Length; i++) {
                if (data[i] != 32) {
                    continue;
                }
                string target = Encoding.ASCII.GetString(data.Slice(i + 1, 32));
                if (study && companion == null && W40KDHCompanionGuide.NameFor(target) != null) {
                    companion = target;
                }
                if (target == id || !_types.TryGetValue(target, out var type)) {
                    continue;
                }
                links.Add(target);
                if (_types[id] == "BlueprintCaseQuestion" && type == "BlueprintCaseAnswer"
                    && IsRightAnswer(data[(i + 33)..])) {
                    _answers[id] = target;
                }
                i += 32;
            }
            // The first two study references identify the owning case and clue.
            // Further references can be requirements or results for other clues.
            if (study && links.Count >= 2 && _types[links[0]] == "BlueprintCase" && _types[links[1]] == "BlueprintClue") {
                var rule = ReadStudy(data);
                if (rule != null) {
                    _rules[id] = rule;
                    companion = rule.Companion;
                }
                else {
                    _rules.Remove(id);
                }
                _studies[id] = (links[0], links[1], companion);
            }
            _links[id] = links.Distinct().ToArray();
            ReadCaseOptions(id, data);
        }

        // BlueprintCaseQuestion stores RightAnswer followed by the counted WrongAnswers array.
        // Require an explicit set of alternatives. Placeholder questions may have none.
        private bool IsRightAnswer(ReadOnlySpan<byte> tail)
        {
            if (tail.Length < 4) {
                return false;
            }
            int count = BinaryPrimitives.ReadInt32LittleEndian(tail);
            if (count < 1 || count > (tail.Length - 4) / 33) {
                return false;
            }
            for (int i = 4; count > 0; count--, i += 33) {
                if (tail[i] != 32 || _types.GetValueOrDefault(Encoding.ASCII.GetString(tail.Slice(i + 1, 32))) != "BlueprintCaseAnswer") {
                    return false;
                }
            }
            return true;
        }

        public IReadOnlyList<(string First, string Second)> Pairs(string id) => _pairs.GetValueOrDefault(id) ?? [];
        public string EvidenceType(string id) => _types.GetValueOrDefault(id);

        // BlueprintClueAddendum.ParentClue precedes any extra LinkedClues in the playtest pack.
        public string ParentClue(string id) => EvidenceType(id) == "BlueprintClueAddendum"
            ? Links(id, "BlueprintClue").FirstOrDefault() : null;

        [JsonProperty(Required = Required.Always)]
        private readonly Dictionary<string, string[]> _dependencies = new();
        public IReadOnlyList<string> PossibleConclusions(string id) => _dependencies.GetValueOrDefault(id);

        // OWL v3 BlueprintCaseItem header. Keep unknown layouts distinct from an empty list.
        private string[] ReadDependencies(ref ReadOnlySpan<byte> data)
        {
            if (data.Length < 59 || data[25] != 0 || data[26] != 32
                || EvidenceType(Encoding.ASCII.GetString(data.Slice(27, 32))) != "BlueprintCase") {
                return null;
            }
            data = data[59..];
            for (int i = 0; i < 2; i++) {
                if (data.IsEmpty || data[0] is not (0 or 36) || data.Length <= data[0]) {
                    return null;
                }
                data = data[(1 + data[0])..];
            }
            if (data.Length < 8) {
                return null;
            }
            int downstream = BinaryPrimitives.ReadInt32LittleEndian(data[4..]);
            data = data[8..];
            if (downstream < 0 || downstream > data.Length / 33) {
                return null;
            }
            var ids = new string[downstream];
            for (int i = 0; i < downstream; i++) {
                ids[i] = Encoding.ASCII.GetString(data.Slice(1, 32));
                if (data[0] != 32 || EvidenceType(ids[i]) != "BlueprintConclusion") {
                    return null;
                }
                data = data[33..];
            }
            return ids;
        }

        private (string, string)[] ReadPairs(ReadOnlySpan<byte> data)
        {
            if (data.IsEmpty || data[0] is not (0 or 32) || data.Length < 5 + data[0]) {
                return [];
            }
            data = data[(1 + data[0])..];
            int count = BinaryPrimitives.ReadInt32LittleEndian(data);
            data = data[4..];
            if (count < 1 || count > (data.Length - 4) / 66) {
                return [];
            }
            var pairs = new (string, string)[count];
            for (int i = 0; i < count; i++) {
                string first = Encoding.ASCII.GetString(data.Slice(1, 32));
                string second = Encoding.ASCII.GetString(data.Slice(34, 32));
                if (data[0] != 32 || data[33] != 32 || !IsEvidence(first) || !IsEvidence(second)) {
                    return [];
                }
                pairs[i] = (first, second);
                data = data[66..];
            }
            return pairs;

            bool IsEvidence(string key) => EvidenceType(key) is "BlueprintClue" or "BlueprintClueAddendum" or "BlueprintConclusion";
        }

        public IEnumerable<string> Evidence(string conclusion)
        {
            foreach (string link in _links.GetValueOrDefault(conclusion) ?? []) {
                if (_types[link] == "BlueprintClue") {
                    yield return link;
                }
                else if (ParentClue(link) is string parent) {
                    yield return parent;
                }
            }
        }
    }
}
