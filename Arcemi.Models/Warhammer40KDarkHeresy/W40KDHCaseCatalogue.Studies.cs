using Newtonsoft.Json;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed partial class W40KDHCaseCatalogue
    {
        internal sealed record Requirement(string Id, bool ActiveCompanion, bool ExcludeHidden, bool Negated);
        internal sealed record StudyRule(string Companion, Requirement[] Requirements, string[] Rewards);
        [JsonProperty(Required = Required.Always)]
        private readonly Dictionary<string, StudyRule> _rules = new();
        internal StudyRule Rule(string id) => _rules.GetValueOrDefault(id);

        // BlueprintClueStudy in the OWL v3 playtest pack. Parse only the known AND conditions.
        // Later linked items are GiveItems, which must never be treated as prerequisites.
        private StudyRule ReadStudy(ReadOnlySpan<byte> data)
        {
            if (data.Length < 92 || data[25] != 0 || data[26] != 32 || data[59] != 32) {
                return null;
            }
            data = data[92..];
            if (!SkipLocalized(ref data) || data.Length < 8 || BinaryPrimitives.ReadInt32LittleEndian(data) != 0) {
                return null;
            }
            int count = BinaryPrimitives.ReadInt32LittleEndian(data[4..]);
            data = data[8..];
            if (count < 0 || count > data.Length / 51) {
                return null;
            }
            var requirements = new Requirement[count];
            for (int i = 0; i < count; i++) {
                if (data.Length < 17 || data.Length < 18 + data[16]) {
                    return null;
                }
                string kind = new Guid(data[..16]).ToString("N") switch {
                    "5f27f28124f64272a46fc2b0804ac06e" => "BlueprintClue",
                    "2f8c2e8af72c402abaa744947b0ca232" => "BlueprintClueAddendum",
                    "e62227e02dad46099d8b4f6fc3db54bb" => "BlueprintConclusion",
                    "d2f424beb5ace314887e9cc946b68dfa" => "Companion",
                    _ => null
                };
                data = data[(17 + data[16])..];
                if (kind == null || data[0] > 1) {
                    return null;
                }
                bool negated = data[0] != 0;
                data = data[1..];
                string id = ReadId(ref data);
                if (id == null || data.IsEmpty || data[0] > 1) {
                    return null;
                }
                if (kind == "Companion") {
                    if (data is not [1, 0, 0, 0, 0, 0, 0, ..] || !_units.Contains(id)) {
                        return null;
                    }
                    requirements[i] = new(id, true, false, negated);
                    data = data[7..];
                }
                else {
                    if (EvidenceType(id) != kind) {
                        return null;
                    }
                    requirements[i] = new(id, false, data[0] == 1, negated);
                    data = data[1..];
                }
            }
            if (data.IsEmpty) {
                return null;
            }
            string companion = null;
            if (data[0] == 0) {
                data = data[1..];
            }
            else {
                companion = ReadId(ref data);
                if (companion == null || !_units.Contains(companion)) {
                    return null;
                }
            }
            if (!SkipLocalized(ref data) || data.Length < 4) {
                return null;
            }
            int rewards = BinaryPrimitives.ReadInt32LittleEndian(data);
            data = data[4..];
            if (rewards < 1 || rewards > data.Length / 33) {
                return null;
            }
            var items = new string[rewards];
            for (int i = 0; i < items.Length; i++) {
                items[i] = ReadId(ref data);
                if (items[i] == null || EvidenceType(items[i]) is not ("BlueprintClue" or "BlueprintClueAddendum")) {
                    return null;
                }
            }
            return new(companion, requirements, items);

            static bool SkipLocalized(ref ReadOnlySpan<byte> source)
            {
                if (source.IsEmpty || source[0] is not (0 or 36) || source.Length <= source[0]) {
                    return false;
                }
                source = source[(source[0] + 1)..];
                return true;
            }

            static string ReadId(ref ReadOnlySpan<byte> source)
            {
                if (source.Length < 33 || source[0] != 32) {
                    return null;
                }
                string value = Encoding.ASCII.GetString(source[1..33]);
                source = source[33..];
                return Guid.TryParseExact(value, "N", out _) ? value : null;
            }
        }
    }
}
