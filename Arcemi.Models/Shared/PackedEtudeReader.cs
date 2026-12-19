using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Arcemi.Models
{
    internal static class PackedEtudeReader
    {
        internal static void Read(string path, IReadOnlyList<BlueprintMetadataEntry> entries, BlueprintMetadataEntry[] etudes,
            bool exclusions, EtudeRelationships graph)
        {
            var types = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in entries) {
                if (e.TypeFullName != null && e.Guid != null) {
                    var type = e.TypeFullName.AsSpan();
                    int comma = type.IndexOf(',');
                    if (comma >= 0) {
                        type = type[..comma];
                    }
                    type = type[(type.LastIndexOf('.') + 1)..];
                    if (type is "BlueprintEtude" or "BlueprintEtudeConflictingGroup" or "BlueprintEtudeExclusionGroup"
                        or "BlueprintArea" or "BlueprintAreaPart" or "BlueprintStarSystemMap" or "BlueprintProcessionalMap"
                        or "BlueprintSectorMapArea" or "BlueprintSpaceCombatArea" or "BlueprintAreaMechanics" or "BlueprintCampaign") {
                        types.TryAdd(e.Guid, type.ToString());
                    }
                }
            }

            var wanted = etudes.Where(e => Guid.TryParseExact(e.Guid, "N", out _)).ToDictionary(e => Guid.Parse(e.Guid));
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536);
            using var reader = new BinaryReader(stream);
            int count = reader.ReadInt32();
            if (count is <= 0 or > 500_000 || 4L + count * 20L > stream.Length) {
                return;
            }
            var offsets = new (uint Offset, BlueprintMetadataEntry Entry)[count];
            Span<byte> key = stackalloc byte[16];
            for (int i = 0; i < count; i++) {
                stream.ReadExactly(key);
                offsets[i] = (reader.ReadUInt32(), wanted.GetValueOrDefault(new Guid(key)));
            }
            Array.Sort(offsets, (a, b) => a.Offset.CompareTo(b.Offset));
            for (int i = 0; i < count; i++) {
                var (offset, entry) = offsets[i];
                if (entry == null || offset < 4L + 20L * count) {
                    continue;
                }
                long end = i + 1 < count ? offsets[i + 1].Offset : stream.Length;
                if (end > stream.Length || end - offset is < 80 or > 4_194_304) {
                    continue;
                }
                stream.Position = offset;
                ReadEntry(reader.ReadBytes((int)(end - offset)), entry, types, exclusions, graph);
            }
        }

        // The component and condition blocks are variable length. Anchor the typed relationship
        // fields to the trailing name and asset ID, never to incidental GUIDs in script actions.
        internal static void ReadEntry(ReadOnlySpan<byte> data, BlueprintMetadataEntry entry,
            Dictionary<string, string> types, bool exclusions, EtudeRelationships graph)
        {
            ReadOnlySpan<byte> typeId = [0x4b, 0x6b, 0x1b, 0xde, 0x9b, 0xab, 0x34, 0x22, 0x78, 0xa7, 0xbc, 0x88, 0x35, 0xca, 0x81, 0xd7];
            if (!data.StartsWith(typeId) || entry.Name == null || entry.Guid.Length != 32) {
                return;
            }
            byte[] name = Encoding.UTF8.GetBytes(entry.Name);
            int end = data.Length - 34 - name.Length;
            if (name.Length > 127 || end < 25 || data[end] != name.Length || !data.Slice(end + 1, name.Length).SequenceEqual(name)
                || data[^33] != 32 || !data[^32..].SequenceEqual(Encoding.ASCII.GetBytes(entry.Guid))) {
                return;
            }
            data = data[..end];
            // Some lists have empty references. Prefer the strict layout and reject ambiguous matches.
            int start = FindFields(data, types, exclusions, false);
            bool allowEmpty = start == -1;
            if (allowEmpty) {
                start = FindFields(data, types, exclusions, true);
            }
            if (start < 0) {
                return;
            }
            graph.ReadPackedStory(entry.Guid, data[25..start]);
            string parent = Parent(data[25..start], types);
            var fields = new Fields(data[start..], types, allowEmpty);
            fields.Read(exclusions, graph, entry.Guid, parent);
        }

        private static int FindFields(ReadOnlySpan<byte> data, Dictionary<string, string> types, bool exclusions, bool allowEmpty)
        {
            int start = -1;
            for (int i = data.Length - (exclusions ? 36 : 32); i >= 25; i--) {
                if (data[i + 3] != 0 || data[i + 2] != 0) {
                    continue;
                }
                var candidate = new Fields(data[i..], types, allowEmpty);
                if (candidate.Read(exclusions, null, null, null)) {
                    if (start >= 0) {
                        return -2;
                    }
                    start = i;
                }
            }
            return start;
        }

        private static string Parent(ReadOnlySpan<byte> prefix, Dictionary<string, string> types)
        {
            string parent = null;
            while (prefix.Length >= 49) {
                int i = prefix.IndexOf((byte)32);
                if (i < 0 || prefix.Length - i < 49) {
                    break;
                }
                prefix = prefix[(i + 1)..];
                if (!ConditionHeader(prefix[32..])) {
                    continue;
                }
                string id = Encoding.ASCII.GetString(prefix[..32]);
                if (types.GetValueOrDefault(id) == "BlueprintEtude") {
                    if (parent != null) {
                        return null;
                    }
                    parent = id;
                }
            }
            return parent;
        }

        private static bool ConditionHeader(ReadOnlySpan<byte> data)
        {
            // Activation and completion checkers each start with the operation and condition count.
            for (int i = 0; i < 2; i++) {
                int operation = BinaryPrimitives.ReadInt32LittleEndian(data);
                int count = BinaryPrimitives.ReadInt32LittleEndian(data[4..]);
                if (operation is < 0 or > 1 || count is < 0 or > 255) {
                    return false;
                }
                data = data[8..];
                if (count > 0) {
                    return data.Length > 17 && data[16] > 0 && data[16] <= data.Length - 17 && data[17] == '$';
                }
            }
            return data.IsEmpty;
        }

        private ref struct Fields(ReadOnlySpan<byte> data, Dictionary<string, string> types, bool allowEmpty)
        {
            private ReadOnlySpan<byte> _rest = data;

            private bool Reference(out string type, out string id)
            {
                type = id = null;
                if (_rest.Length < 33 || _rest[0] != 32) {
                    return false;
                }
                id = Encoding.ASCII.GetString(_rest.Slice(1, 32));
                _rest = _rest[33..];
                return types.TryGetValue(id, out type);
            }

            private bool List(string expected, List<string> ids = null)
            {
                if (_rest.Length < 4) {
                    return false;
                }
                int count = BinaryPrimitives.ReadInt32LittleEndian(_rest);
                _rest = _rest[4..];
                if (count < 0 || count > 4096 || count > _rest.Length / (allowEmpty ? 1 : 33)) {
                    return false;
                }
                for (int i = 0; i < count; i++) {
                    if (allowEmpty && !_rest.IsEmpty && _rest[0] == 0) {
                        _rest = _rest[1..];
                        continue;
                    }
                    if (!Reference(out string type, out string id) || type != expected) {
                        return false;
                    }
                    ids?.Add(id);
                }
                return true;
            }

            public bool Read(bool exclusions, EtudeRelationships graph, string id, string parent)
            {
                List<string> sync = graph == null ? null : [];
                List<string> together = graph == null ? null : [];
                List<string> after = graph == null ? null : [];
                List<string> conflicts = graph == null ? null : [];
                List<string> excluded = graph == null ? null : [];
                if (!List("BlueprintEtude", sync) || _rest.IsEmpty) {
                    return false;
                }
                if (_rest[0] == 0) {
                    _rest = _rest[1..];
                }
                else if (!Reference(out string area, out _) || area is not ("BlueprintArea" or "BlueprintAreaPart"
                    or "BlueprintStarSystemMap" or "BlueprintProcessionalMap" or "BlueprintSectorMapArea" or "BlueprintSpaceCombatArea")) {
                    return false;
                }
                List<string> campaigns = graph == null ? null : [];
                if (!List("BlueprintCampaign", campaigns) || _rest.IsEmpty || _rest[0] > 1) {
                    return false;
                }
                _rest = _rest[1..]; // Include area parts
                if (!List("BlueprintAreaMechanics") || !List("BlueprintEtude", together) || !List("BlueprintEtude", after)
                    || _rest.Length < 2 || _rest[0] > 1 || _rest[1] > 1) {
                    return false;
                }
                bool starts = _rest[0] == 1;
                bool completes = _rest[1] == 1;
                _rest = _rest[2..];
                if (!List("BlueprintEtudeConflictingGroup", conflicts) || _rest.Length < 4) {
                    return false;
                }
                _rest = _rest[4..]; // Priority
                if ((exclusions && !List("BlueprintEtudeExclusionGroup", excluded)) || !_rest.IsEmpty) {
                    return false;
                }
                graph?.Add(id, parent, starts, completes, together, after, sync, conflicts, excluded, campaigns);
                return true;
            }
        }
    }
}
