using Newtonsoft.Json;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    [JsonObject(MemberSerialization.OptIn)]
    internal sealed class W40KDHCreationCatalogue
    {
        public const string CareerType = "Kingmaker.UnitLogic.Progression.Paths.BlueprintCareerPath";
        [JsonProperty]
        private string _careerSelection;
        [JsonProperty]
        private string _origin;
        [JsonProperty(Required = Required.Always)]
        private readonly Dictionary<string, CareerRank[]> _careers = new();
        internal sealed record CareerRank(string[] Features, string[] Selections);
        internal CareerRank[] Career(string id) => _careers.GetValueOrDefault(id);
        internal IEnumerable<string> PlayerCareers => Options(_careerSelection, _origin, []);

        internal void RegisterOrigin(BlueprintMetadataEntry entry)
        {
            if (entry.Name == "Player_CharGen_CareerSelection") {
                _careerSelection = entry.Guid;
            }
            if (entry.Name == "Player_CharGen_CareerPath") {
                _origin = entry.Guid;
            }
        }

        // This build stores 25 pairs of feature and selection arrays after a variable
        // component header. Reject incomplete arrays and ambiguous table offsets.
        internal void ReadCareer(string id, ReadOnlySpan<byte> data)
        {
            CareerRank[] match = null;
            while (data.Length >= 4) {
                int offset = data.IndexOf("\x19\0\0\0"u8);
                if (offset < 0) {
                    break;
                }
                data = data[(offset + 4)..];
                var remaining = data;
                var ranks = new CareerRank[25];
                for (int i = 0; i < ranks.Length; i++) {
                    if (!ReadIds(ref remaining, out var features) || !ReadIds(ref remaining, out var selections)) {
                        break;
                    }
                    ranks[i] = new(features, selections);
                }
                if (ranks[^1] != null && ranks[0].Features.Length > 0 && ranks[0].Selections.Length == 0) {
                    if (match != null) {
                        return;
                    }
                    match = ranks;
                }
            }
            if (match != null) {
                _careers[id] = match;
            }
        }

        private static bool ReadIds(ref ReadOnlySpan<byte> data, out string[] ids)
        {
            ids = null;
            if (data.Length < 4) {
                return false;
            }
            int count = BinaryPrimitives.ReadInt32LittleEndian(data);
            data = data[4..];
            if (count < 0 || count > data.Length / 33) {
                return false;
            }
            ids = new string[count];
            for (int i = 0; i < count; i++) {
                if (data[0] != 32 || !Guid.TryParseExact(Encoding.ASCII.GetString(data[1..33]), "N", out var guid)) {
                    return false;
                }
                ids[i] = guid.ToString("N");
                data = data[33..];
            }
            return true;
        }

        public const string SelectionType = "Kingmaker.UnitLogic.Levelup.Selections.Feature.BlueprintSelectionFeature";
        public const string OriginType = "Kingmaker.UnitLogic.Progression.Paths.BlueprintOriginPath";
        [JsonProperty(Required = Required.Always)]
        private readonly Dictionary<string, string> _prerequisites = new();
        public string Prerequisite(string selection) => selection == null ? null : _prerequisites.GetValueOrDefault(selection);
        [JsonProperty(Required = Required.Always)]
        private readonly Dictionary<string, int> _groups = new();
        private readonly Dictionary<(string Owner, int Group), List<string>> _pools = new();

        // JSON object keys cannot represent the composite owner/group key.
        private sealed record Pool(string Owner, int Group, List<string> Features);

        [JsonProperty(Required = Required.Always)]
        private Pool[] Pools
        {
            get => _pools.Select(pair => new Pool(pair.Key.Owner, pair.Key.Group, pair.Value)).ToArray();
            set {
                foreach (var pool in value) {
                    if (pool?.Owner == null || pool.Features == null || !_pools.TryAdd((pool.Owner, pool.Group), pool.Features)) {
                        throw new JsonSerializationException("Invalid Dark Heresy selection pool.");
                    }
                }
            }
        }


        public void Read(string id, string type, ReadOnlySpan<byte> data)
        {
            if (type == SelectionType) {
                // Componentless selection, phase, two localization keys and phase description.
                if (data.Length >= 145 && data[16..26].IndexOfAnyExcept((byte)0) < 0
                    && data[30] == 36 && data[67] == 36 && data[104] == 32
                    && BinaryPrimitives.ReadInt32LittleEndian(data[141..]) == 1) {
                    _groups[id] = BinaryPrimitives.ReadInt32LittleEndian(data[137..]);
                    // One positive PrerequisiteFact on the creation selection.
                    if (data.Length >= 254 && data[145..153] is [0, 0, 0, 0, 1, 0, 0, 0]
                        && data[170..].StartsWith("$PrerequisiteFact$"u8) && data[220..222] is [0, 32]
                        && Guid.TryParseExact(Encoding.ASCII.GetString(data[222..254]), "N", out var parent)) {
                        _prerequisites[id] = parent.ToString("N");
                    }
                }
                return;
            }
            // AddFeaturesToLevelUp components on the origin path or granted features.
            ReadOnlySpan<byte> marker = "$AddFeaturesToLevelUp$"u8;
            while (data.Length >= 73) {
                int start = data.IndexOf(marker);
                if (start < 0 || data.Length - start < 72) {
                    break;
                }
                var component = data[start..];
                bool known = start >= 17 && new Guid(data.Slice(start - 17, 16)) == ComponentId;
                data = component[marker.Length..];
                if (!known
                    || !Guid.TryParseExact(Encoding.ASCII.GetString(component.Slice(22, 36)), "D", out _)
                    || component[58..64].IndexOfAnyExcept((byte)0) >= 0) {
                    continue;
                }
                int group = BinaryPrimitives.ReadInt32LittleEndian(component[64..]);
                int count = BinaryPrimitives.ReadInt32LittleEndian(component[68..]);
                if (count < 1 || count > (component.Length - 72) / 33) {
                    continue;
                }
                var ids = new List<string>(count);
                for (int i = 0; i < count; i++) {
                    var item = component.Slice(72 + i * 33, 33);
                    if (item[0] != 32 || !Guid.TryParseExact(Encoding.ASCII.GetString(item[1..]), "N", out var guid)) {
                        break;
                    }
                    ids.Add(guid.ToString("N"));
                }
                if (ids.Count == count) {
                    if (!_pools.TryGetValue((id, group), out var pool)) {
                        _pools.Add((id, group), pool = new());
                    }
                    pool.AddRange(ids);
                }
            }
        }

        private static readonly Guid ComponentId = new("00cc9fe0-a3f8-4bc1-8117-64509b4282aa");

        public bool Grants(string owner, string selection, string feature) =>
            owner != null && selection != null && _groups.TryGetValue(selection, out int group)
                && _pools.TryGetValue((owner, group), out var pool) && pool.Contains(feature);

        public IEnumerable<string> Options(string selection, string path, IEnumerable<string> features)
        {
            if (selection == null || path == null || !_groups.TryGetValue(selection, out int group)) {
                return [];
            }
            return features.Prepend(path).SelectMany(id => _pools.GetValueOrDefault((id, group)) ?? []).Distinct();
        }
    }
}
