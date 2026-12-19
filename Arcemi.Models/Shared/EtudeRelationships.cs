using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;

namespace Arcemi.Models
{
    public sealed record EtudeLink(string Relation, string Id, bool StartsParent = false, bool CompletesParent = false);

    // Per catalog. Keep only direct edges and group membership, without expanding groups into pairs.
    public sealed partial class EtudeRelationships
    {
        internal const string EtudeType = "Kingmaker.AreaLogic.Etudes.BlueprintEtude";
        private readonly Dictionary<string, HashSet<EtudeLink>> _links = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, HashSet<string>> _members = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _read = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string[]> _campaigns = new(StringComparer.OrdinalIgnoreCase);
        internal IReadOnlyList<string> Campaigns(string id) => _campaigns.GetValueOrDefault(id) ?? [];
        public int Count => _read.Count;
        public int Total { get; private set; }
        public bool IsIndexed(string id) => _read.Contains(id);

        public IEnumerable<EtudeLink> Links(string id) =>
            _links.TryGetValue(id, out var links) ? links : [];

        public IEnumerable<string> Members(string group) =>
            _members.TryGetValue(group, out var members) ? members : [];

        internal void Add(string id, string parent, bool startsParent, bool completesParent,
            IEnumerable<string> together, IEnumerable<string> after, IEnumerable<string> synchronized,
            IEnumerable<string> conflicts, IEnumerable<string> exclusions, IEnumerable<string> campaigns = null)
        {
            if ((completesParent && parent == null) || !_read.Add(id)) {
                return;
            }
            if (campaigns?.ToArray() is { Length: > 0 } linked) {
                _campaigns[id] = linked;
            }
            if (parent != null) {
                Pair(parent, "Parent", "Children", startsParent, completesParent);
            }
            foreach (string target in together) {
                Pair(target, "Starts with this etude", "Started by");
            }
            foreach (string target in after) {
                Pair(target, "Starts on completion", "Started on completion of");
            }
            foreach (string target in synchronized) {
                Pair(target, "Synchronized with", "Synchronized with");
            }
            Groups(conflicts, "Conflict group");
            Groups(exclusions, "Exclusion group");

            void Pair(string target, string forward, string reverse, bool start = false, bool complete = false)
            {
                Edges(id).Add(new(forward, target, start, complete));
                if (!target.Equals(id, StringComparison.OrdinalIgnoreCase)) {
                    Edges(target).Add(new(reverse, id, start, complete));
                }
            }

            void Groups(IEnumerable<string> groups, string kind)
            {
                foreach (string group in groups) {
                    if (!_members.TryGetValue(group, out var members)) {
                        _members[group] = members = new(StringComparer.OrdinalIgnoreCase);
                    }
                    members.Add(id);
                    Edges(id).Add(new(kind, group));
                }
            }
        }

        private HashSet<EtudeLink> Edges(string id)
        {
            if (!_links.TryGetValue(id, out var links)) {
                _links[id] = links = [];
            }
            return links;
        }

        internal static EtudeRelationships Load(string folder, GameDefinition game, IReadOnlyList<BlueprintMetadataEntry> entries)
        {
            var graph = new EtudeRelationships();
            if (string.IsNullOrEmpty(folder)) {
                return graph;
            }
            var etudes = entries.Where(e => !e.IsLegacy && (e.TypeFullName == EtudeType
                || e.TypeFullName?.StartsWith(EtudeType + ",", StringComparison.Ordinal) == true))
                .DistinctBy(e => e.Guid, StringComparer.OrdinalIgnoreCase).ToArray();
            graph.IndexStoryTypes(entries);
            graph.Total = etudes.Length;
            if (game == GameDefinition.Pathfinder_WrathOfTheRighteous) {
                string path = Path.Combine(folder, "blueprints.zip");
                if (!File.Exists(path)) {
                    path = Path.Combine(folder, "Blueprints.zip");
                }
                if (File.Exists(path)) {
                    graph.ReadArchive(path, etudes);
                }
            }
            else if (game == GameDefinition.Warhammer40K_RogueTrader || game == GameDefinition.Warhammer40K_DarkHeresy) {
                string path = Path.Combine(folder, "Bundles", "blueprints-pack.bbp");
                if (File.Exists(path)) {
                    PackedEtudeReader.Read(path, entries, etudes, game == GameDefinition.Warhammer40K_DarkHeresy, graph);
                }
            }
            return graph;
        }

        private void ReadArchive(string path, BlueprintMetadataEntry[] etudes)
        {
            var paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var etude in etudes) {
                string name = etude.Path?.Replace('\\', '/');
                if (!string.IsNullOrEmpty(name)) {
                    paths.TryAdd(name.StartsWith("Blueprints/", StringComparison.OrdinalIgnoreCase) ? name[11..] : name, etude.Guid);
                }
            }
            using var archive = ZipFile.OpenRead(path);
            foreach (var entry in archive.Entries) {
                if (!paths.TryGetValue(entry.FullName, out string id) || entry.Length > 4_194_304) {
                    continue;
                }
                try {
                    using var stream = entry.Open();
                    using var document = JsonDocument.Parse(stream);
                    var root = document.RootElement;
                    if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("AssetId", out var asset)
                        || asset.ValueKind != JsonValueKind.String || !asset.ValueEquals(id) || !root.TryGetProperty("Data", out var data) || data.ValueKind != JsonValueKind.Object) {
                        continue;
                    }
                    ReadStoryReferences(id, data);
                    Add(id, data.TryGetProperty("m_Parent", out var parent) ? Reference(parent) : null,
                        Enabled("m_StartsParent"), Enabled("m_CompletesParent"), List("m_StartsWith"),
                        List("m_StartsOnComplete"), List("m_Synchronized"), List("m_ConflictingGroups"), [], List("m_LinkedCampaigns"));

                    bool Enabled(string key) => data.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.True;
                    IEnumerable<string> List(string key) =>
                        data.TryGetProperty(key, out var list) && list.ValueKind == JsonValueKind.Array
                            ? list.EnumerateArray().Select(Reference).Where(x => x != null) : [];
                }
                catch (JsonException) {
                    // Individual blueprints may use a newer schema.
                }
            }
        }

        private static string Reference(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.String && element.GetString() is string text
                && text.StartsWith("!bp_", StringComparison.Ordinal) && Guid.TryParseExact(text.AsSpan(4), "N", out var id)) {
                return id.ToString("N");
            }
            return null;
        }
    }
}
