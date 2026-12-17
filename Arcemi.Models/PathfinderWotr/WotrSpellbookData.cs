using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Arcemi.Models.PathfinderWotr
{
    internal sealed class WotrSpellbookData
    {
        internal const string Deceiver = "587066af76a74f47a904bb017697ba08";
        internal const string Angel = "a5a9fe8f663d701488bd1db8ea40484e";
        internal const string Azata = "9a3b2c63afa79744cbca46bea0da9a16";
        internal const string Lich = "5d501618a28bdc24c80007a5c937dcb7";

        internal static readonly Dictionary<string, string> Paths = new(StringComparer.OrdinalIgnoreCase) {
            [Angel] = "Angel", [Azata] = "Azata", [Lich] = "Lich",
            ["15a85e67b7d69554cab9ed5830d0268e"] = "Aeon",
            ["8e19495ea576a8641964102d177e34b7"] = "Demon",
            ["8df873a8c6e48294abdb78c45834aa0a"] = "Trickster",
            ["daf1235b6217787499c14e4e32142523"] = "Gold Dragon",
            ["211f49705f478b3468db6daa802452a2"] = "Devil",
            ["5295b8e13c2303f4c88bdb3d7760a757"] = "Swarm-That-Walks"
        };

        private static GameResources Resources => GameDefinition.Pathfinder_WrathOfTheRighteous.Resources;
        private readonly Dictionary<string, JObject> _cache = new();
        private GameBlueprintsArchive _archive;

        internal JObject Load(string id)
        {
            var archive = Resources.BlueprintsArchive;
            if (archive == null || string.IsNullOrEmpty(id)) {
                return null;
            }
            if (_archive != archive) {
                _cache.Clear();
                _archive = archive;
            }
            if (!_cache.TryGetValue(id, out var data) && Resources.Blueprints.TryGet(id, out var metadata)) {
                try {
                    data = archive.Load(metadata)?.GetAccessor().UnderlyingObject["Data"] as JObject;
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException) {
                    return null;
                }
                _cache[id] = data;
            }
            return data;
        }

        internal static string Id(JToken value) => ((string)value)?.Replace("!bp_", "");

        internal string Selection(string path, string list)
        {
            foreach (var feature in Resources.Blueprints.GetEntries(WotrBlueprintProvider.FeatureSelectMythicSpellbook)) {
                if (Id(Load(feature.Id)?["m_MythicSpellList"]) == list) {
                    return feature.Id;
                }
            }
            return path switch {
                Angel => "e1fbb0e0e610a3a4d91e5e5284587939",
                Lich => "3f16e9caf7c683c40884c7c455ed26af",
                _ => null
            };
        }

        private JArray Progression(string book) => Load(Id(Load(book)?["m_SpellsPerDay"]))?["Levels"] as JArray;

        internal int EventualMaximum(string book) => Progression(book)?.OfType<JObject>()
            .Select(row => row["Count"] is JArray slots ? slots.Count - 1 : 0).DefaultIfEmpty(0).Max() ?? 0;

        internal int? Maximum(string book, int casterLevel)
        {
            var table = Progression(book);
            if (table is not { Count: > 0 } || table[Math.Clamp(casterLevel, 0, table.Count - 1)]?["Count"] is not JArray slots) {
                return null;
            }
            return Math.Max(0, slots.Count - 1);
        }

        internal SpellbookCompatibility Compatibility(string path, string selection, string target)
        {
            if (Load(selection)?["m_AllowedSpellbooks"] is JArray allowed && allowed.Any(x => Id(x) == target)) {
                return SpellbookCompatibility.Native;
            }
            return target == Deceiver && path is Angel or Azata ? SpellbookCompatibility.Tested : SpellbookCompatibility.Experimental;
        }
    }
}
