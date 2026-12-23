using Newtonsoft.Json;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed record W40KDHCompanionPreset(string Component, string[] Grants, string Career, int Ranks)
    {
        private static readonly Guid AddFacts = new("d79ad4ed064aa4f43ace0e9c238fb9b9");
        private static readonly Guid ApplyCareer = new("e85c079c48fe4978beddcb7b61475362");

        // Only accept the two-component layout. A derived feature can repeat the component
        // name after a prototype reference, as in Cogg's level-three feature list.
        public static W40KDHCompanionPreset Read(ReadOnlySpan<byte> data)
        {
            if (data.Length < 25) {
                return null;
            }
            data = data[16..];
            if (!ReadId(ref data, out string prototype, optional: true) || !Int(ref data, out int overrides)
                || overrides < 0 || overrides > data.Length) {
                return null;
            }
            for (int i = 0; i < overrides; i++) {
                if (data.IsEmpty || data.Length <= data[0]) {
                    return null;
                }
                data = data[(1 + data[0])..];
            }
            if (!Int(ref data, out int components) || components != 2
                || !ComponentHeader(ref data, AddFacts, "$AddFacts$", prototype, out string component)
                || !Int(ref data, out int count) || count < 1 || count > data.Length / 33) {
                return null;
            }
            var grants = new string[count];
            for (int i = 0; i < count; i++) {
                if (!ReadId(ref data, out grants[i])) {
                    return null;
                }
            }
            // No dummy, restoration opt-out or difficulty restrictions.
            if (data.Length < 8 || data[..8].IndexOfAnyExcept((byte)0) >= 0) {
                return null;
            }
            data = data[8..];
            if (!ComponentHeader(ref data, ApplyCareer, "$ApplyCareerPath$", prototype, out _)
                || !ReadId(ref data, out string career) || !Int(ref data, out int ranks) || ranks < 1) {
                return null;
            }
            return new(component, grants, career, ranks);
        }

        private static bool Int(ref ReadOnlySpan<byte> data, out int value)
        {
            value = 0;
            if (data.Length < 4) {
                return false;
            }
            value = BinaryPrimitives.ReadInt32LittleEndian(data);
            data = data[4..];
            return true;
        }

        private static bool ReadId(ref ReadOnlySpan<byte> data, out string id, bool optional = false)
        {
            id = null;
            if (optional && !data.IsEmpty && data[0] == 0) {
                data = data[1..];
                return true;
            }
            if (data.Length < 33 || data[0] != 32 || !Guid.TryParseExact(Encoding.ASCII.GetString(data[1..33]), "N", out var guid)) {
                return false;
            }
            id = guid.ToString("N");
            data = data[33..];
            return true;
        }

        private static bool ComponentHeader(ref ReadOnlySpan<byte> data, Guid type, string prefix, string prototype, out string name)
        {
            name = null;
            int length = prefix.Length + 36;
            if (data.Length < 22 + length || new Guid(data[..16]) != type || data[16] != length) {
                return false;
            }
            name = Encoding.ASCII.GetString(data.Slice(17, length));
            data = data[(17 + length)..];
            if (!name.StartsWith(prefix, StringComparison.Ordinal) || !Guid.TryParseExact(name[prefix.Length..], "D", out _)
                || !Int(ref data, out int flags) || flags != 0 || !ReadId(ref data, out string source, optional: true)) {
                return false;
            }
            if (source != null) {
                if (source != prototype || data.Length <= length || data[0] != length || Encoding.ASCII.GetString(data.Slice(1, length)) != name) {
                    return false;
                }
                data = data[(1 + length)..];
            }
            else {
                if (data.IsEmpty || data[0] != 0) {
                    return false;
                }
                data = data[1..];
            }
            return true;
        }
    }

    internal sealed record W40KDHPresetGrant(string Name, string[] Options);
    internal sealed record W40KDHMatchedPreset(W40KDHParsedProgressionSelection Parent, W40KDHCompanionPreset Layout)
    {
        public bool Active { get; set; } = Parent.ActiveFlag.Value.Value;
        public bool Changed => Active != Parent.ActiveFlag.Value.Value;
    }

    [JsonObject(MemberSerialization.OptIn)]
    internal sealed class W40KDHCompanionPresets
    {
        [JsonProperty(Required = Required.Always)]
        private readonly Dictionary<string, W40KDHCompanionPreset> _presets = new();
        [JsonProperty(Required = Required.Always)]
        private readonly Dictionary<string, HashSet<string>> _options = new();

        public void Read(BlueprintMetadataEntry entry, ReadOnlySpan<byte> data)
        {
            string name = entry.Name;
            if (name == null) {
                return;
            }
            if (name.Contains("FeatureList", StringComparison.Ordinal) && W40KDHCompanionPreset.Read(data) is { } preset) {
                _presets[entry.Guid] = preset;
            }
            string group = name.EndsWith("Companion_Occupation_Feature", StringComparison.Ordinal) ? "Occupation" : name switch {
                "Pyromancy_Base_Feature" or "Telekinesis_Base_Feature" or "Sanctic_Base_Feature" => "Discipline",
                "AstraMilitarum_Occupation_Feature" or "Noble_Occupation_Feature" or "SanctionedPsyker_Occupation"
                    or "Criminal_Occupation_Feature" => "Occupation",
                _ => null
            };
            if (group != null) {
                if (!_options.TryGetValue(group, out var options)) {
                    _options.Add(group, options = new());
                }
                options.Add(entry.Guid);
            }
        }

        public void Match(W40KDHParsedUnitStats unit)
        {
            if (!unit.IsCompanion || unit.IsMainCharacter) {
                return;
            }
            var facts = unit.ProgressionSelections.Where(f => f.IsFeatureFact).ToArray();
            var parents = facts.Where(f => f.FeatureBlueprint != null && _presets.ContainsKey(f.FeatureBlueprint)).ToArray();
            if (parents is not [{ ActiveFlag: not null, Rank: 1 } parent] || !parent.FactId.HasValue()
                || facts.Count(f => f.FactId == parent.FactId) != 1) {
                return;
            }
            var layout = _presets[parent.FeatureBlueprint];
            // Replacements retain the original source, even when their blueprint has changed.
            var grants = facts.Where(f => f.ParentFactId == parent.FactId && f.GrantComponent == layout.Component)
                .GroupBy(f => Choices(f.FeatureBlueprint).Name);
            foreach (var group in grants) {
                if (group.Key == null || group.Count() != layout.Grants.Count(id => Choices(id).Name == group.Key)) {
                    continue;
                }
                foreach (var fact in group) {
                    if (fact.SingleSource && fact.ActiveFactRankOffset.HasValue) {
                        fact.PresetGrant = new(group.Key, Choices(fact.FeatureBlueprint).Options);
                    }
                }
            }
            if (facts.Any(f => f.PresetGrant != null)) {
                unit.Preset = new(parent, layout);
            }
        }

        private (string Name, string[] Options) Choices(string id)
        {
            foreach (var (group, options) in _options) {
                if (options.Contains(id)) {
                    return (group, options.ToArray());
                }
            }
            return (null, []);
        }
    }
}
