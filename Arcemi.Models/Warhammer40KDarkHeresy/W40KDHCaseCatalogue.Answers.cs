using Newtonsoft.Json;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed partial class W40KDHCaseCatalogue
    {
        internal sealed record AnswerRule(string Related, string[][] Degrees);
        [JsonProperty(Required = Required.Always)]
        private readonly Dictionary<string, string[]> _options = new();
        [JsonProperty(Required = Required.Always)]
        private readonly Dictionary<string, AnswerRule> _answerRules = new();
        internal IReadOnlyList<string> Options(string id) => _options.GetValueOrDefault(id) ?? [];
        internal AnswerRule AnswerEvidence(string id) => _answerRules.GetValueOrDefault(id);

        // Only offer the counted Questions and WrongAnswers lists. Other references can come from scripts.
        private void ReadCaseOptions(string id, ReadOnlySpan<byte> data)
        {
            _options.Remove(id);
            if (_types[id] == "BlueprintCaseAnswer") {
                _answerRules.Remove(id);
                if (ReadAnswer(data) is { } rule) {
                    _answerRules[id] = rule;
                }
                return;
            }
            bool question = _types[id] == "BlueprintCaseQuestion";
            if (!question && _types[id] != "BlueprintCase") {
                return;
            }
            string type = question ? "BlueprintCaseAnswer" : "BlueprintCaseQuestion";
            var ids = Links(id, type).ToArray();
            if (ids.Length == 0 || ids.Any(key => !Guid.TryParseExact(key, "N", out _))) {
                return;
            }
            int start = data.IndexOf(Encoding.ASCII.GetBytes(ids[0])) - 1;
            if (start < 29 || data[start] != 32) {
                return;
            }
            if (question) {
                if (data[start - 1] != 0) {
                    return;
                }
                start += 33;
            }
            else {
                start -= 4;
            }
            var fields = data[start..];
            if (ReadItems(ref fields, type) is not { } items || !items.SequenceEqual(ids.Skip(question ? 1 : 0))) {
                return;
            }
            _options[id] = ids;
            if (question) {
                _answers[id] = ids[0];
            }
        }

        private AnswerRule ReadAnswer(ReadOnlySpan<byte> data)
        {
            if (data.Length < 27) {
                return null;
            }
            int components = BinaryPrimitives.ReadInt32LittleEndian(data[21..]);
            data = data[25..];
            // Default answers carry a CaseAnswerUISettings component before the description.
            if (components == 1 && data.Length >= 81 && new Guid(data[..16]) == Guid.Parse("32c97c4161bc486a94cac122045e42d2")
                && data[16] == 58 && data[17..].StartsWith("$CaseAnswerUISettings$"u8)) {
                data = data[81..];
                if (!SkipText(ref data) || data.Length < 2 || data[0] > 1) {
                    return null;
                }
                data = data[1..];
            }
            else if (components != 0) {
                return null;
            }
            if (data[0] != 0) {
                return null;
            }
            data = data[1..];
            if (!SkipText(ref data) || ReadItem(ref data, null) is not string related || data.Length < 4) {
                return null;
            }
            int count = BinaryPrimitives.ReadInt32LittleEndian(data);
            data = data[4..];
            if (count < 1 || count > data.Length / 5) {
                return null;
            }
            var degrees = new string[count][];
            for (int i = 0; i < count; i++) {
                if (!SkipText(ref data) || ReadItems(ref data, null) is not { } items) {
                    return null;
                }
                degrees[i] = items;
            }
            return new(related, degrees);

            static bool SkipText(ref ReadOnlySpan<byte> data)
            {
                if (data.IsEmpty || data[0] is not (0 or 36) || data.Length <= data[0]) {
                    return false;
                }
                data = data[(1 + data[0])..];
                return true;
            }
        }

        private string[] ReadItems(ref ReadOnlySpan<byte> data, string type)
        {
            if (data.Length < 4) {
                return null;
            }
            int count = BinaryPrimitives.ReadInt32LittleEndian(data);
            data = data[4..];
            if (count < 0 || count > data.Length / 33) {
                return null;
            }
            var result = new string[count];
            for (int i = 0; i < count; i++) {
                if (ReadItem(ref data, type) is not string item) {
                    return null;
                }
                result[i] = item;
            }
            return result;
        }

        private string ReadItem(ref ReadOnlySpan<byte> data, string type)
        {
            if (data.Length < 33 || data[0] != 32) {
                return null;
            }
            string id = Encoding.ASCII.GetString(data[1..33]);
            data = data[33..];
            string kind = EvidenceType(id);
            return (type == null ? kind is "BlueprintClue" or "BlueprintClueAddendum" or "BlueprintConclusion" : kind == type)
                ? id : null;
        }
    }
}
