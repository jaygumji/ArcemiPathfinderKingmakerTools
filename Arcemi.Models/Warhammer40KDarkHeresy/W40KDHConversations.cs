using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Text;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    [JsonObject(MemberSerialization.OptIn)]
    internal sealed class W40KDHConversations
    {
        [JsonProperty(Required = Required.Always)]
        private readonly Dictionary<string, List<(string Group, string Id)>> _links = new();

        public void Read(string id, ReadOnlySpan<byte> data, BlueprintProvider provider)
        {
            for (int i = 25; i + 33 <= data.Length; i++) {
                if (data[i] != 32 || !Guid.TryParseExact(Encoding.ASCII.GetString(data.Slice(i + 1, 32)), "N", out var guid)) {
                    continue;
                }
                string target = guid.ToString("N");
                i += 32;
                if (target == id || !provider.TryGetType(target, out var type)) {
                    continue;
                }
                string group = type?.Split(',')[0] switch {
                    "Kingmaker.DialogSystem.Blueprints.BlueprintCue" => "Cues",
                    "Kingmaker.DialogSystem.Blueprints.BlueprintAnswersList" => "Answer lists",
                    "Kingmaker.DialogSystem.Blueprints.BlueprintAnswer" => "Selected answers",
                    _ => null
                };
                if (group == null) {
                    continue;
                }
                if (!_links.TryGetValue(id, out var links)) {
                    _links[id] = links = new();
                }
                links.Add((group, target));
            }
        }

        public IEnumerable<string> Selected(string dialog, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> groups)
        {
            var visited = new HashSet<string> { dialog };
            var queue = new Queue<string>();
            queue.Enqueue(dialog);
            while (queue.TryDequeue(out string current)) {
                if (!_links.TryGetValue(current, out var links)) {
                    continue;
                }
                foreach (var (group, id) in links) {
                    if (groups.GetValueOrDefault(group)?.ContainsKey(id) != true || !visited.Add(id)) {
                        continue;
                    }
                    if (group == "Selected answers") {
                        yield return id;
                    }
                    queue.Enqueue(id);
                }
            }
        }
    }
}
