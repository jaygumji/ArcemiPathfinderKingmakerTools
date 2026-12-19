using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace Arcemi.Models
{
    public sealed record EtudeStoryReference(string Id, string Kind, string Context);

    public sealed partial class EtudeRelationships
    {
        private readonly Dictionary<string, string> _storyTypes = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, HashSet<EtudeStoryReference>> _story = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, HashSet<string>> _referencing = new(StringComparer.OrdinalIgnoreCase);

        public IEnumerable<EtudeStoryReference> Story(string etude) => _story.TryGetValue(etude, out var links) ? links : [];
        public IEnumerable<string> Referencing(string id) => _referencing.TryGetValue(id, out var ids) ? ids : [];

        internal void IndexStoryTypes(IEnumerable<BlueprintMetadataEntry> entries)
        {
            foreach (var e in entries) {
                if (e.IsLegacy || e.Guid == null || e.TypeFullName == null) {
                    continue;
                }
                var type = e.TypeFullName.AsSpan();
                int comma = type.IndexOf(',');
                if (comma >= 0) {
                    type = type[..comma];
                }
                string kind = type[(type.LastIndexOf('.') + 1)..] switch {
                    "BlueprintUnlockableFlag" => "Flag",
                    "BlueprintQuest" or "BlueprintQuestContract" => "Quest",
                    "BlueprintQuestObjective" => "Objective",
                    _ => null
                };
                if (kind != null) {
                    _storyTypes.TryAdd(e.Guid, kind);
                }
            }
        }

        private void AddStory(string etude, string id, string context)
        {
            if (!_storyTypes.TryGetValue(id, out string kind)) {
                return;
            }
            if (!_story.TryGetValue(etude, out var links)) {
                _story[etude] = links = [];
            }
            links.Add(new(id, kind, context));
            if (!_referencing.TryGetValue(id, out var ids)) {
                _referencing[id] = ids = new(StringComparer.OrdinalIgnoreCase);
            }
            ids.Add(etude);
        }

        private void ReadStoryReferences(string etude, JsonElement value, string context = null)
        {
            switch (value.ValueKind) {
                case JsonValueKind.Object:
                    foreach (var property in value.EnumerateObject()) {
                        ReadStoryReferences(etude, property.Value, context ?? property.Name);
                    }
                    break;
                case JsonValueKind.Array:
                    foreach (var item in value.EnumerateArray()) {
                        ReadStoryReferences(etude, item, context);
                    }
                    break;
                case JsonValueKind.String:
                    if (Reference(value) is string id) {
                        AddStory(etude, id, context);
                    }
                    break;
            }
        }

        // A catalog match in a serialized component identifies a reference, never its direction of effect.
        internal void ReadPackedStory(string etude, ReadOnlySpan<byte> prefix)
        {
            while (prefix.Length >= 33) {
                int i = prefix.IndexOf((byte)32);
                if (i < 0 || prefix.Length - i < 33) {
                    break;
                }
                prefix = prefix[(i + 1)..];
                if (!prefix[..32].ContainsAnyExcept("0123456789abcdefABCDEF"u8)) {
                    AddStory(etude, Encoding.ASCII.GetString(prefix[..32]), "Packed reference");
                    prefix = prefix[32..];
                }
            }
        }
    }
}
