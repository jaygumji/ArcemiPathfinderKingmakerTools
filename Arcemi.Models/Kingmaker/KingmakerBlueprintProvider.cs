using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Arcemi.Models.Kingmaker
{
    public class KingmakerBlueprintProvider : PathfinderBlueprintProvider
    {
        private readonly Dictionary<string, BlueprintType> _types;
        private Dictionary<string, KingmakerCatalog.Label> _labels = new();

        public KingmakerBlueprintProvider() : this(new(CommonTypes)) { }

        private KingmakerBlueprintProvider(Dictionary<string, BlueprintType> types) : base(types, CommonIds)
        {
            _types = types;
        }

        internal static string ResolveFolder(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) {
                return null;
            }
            foreach (string folder in new[] { path, Path.Combine(path, "Kingmaker_Data"),
                Path.Combine(path, "Contents", "Resources", "Data") }) {
                if (File.Exists(Path.Combine(folder, "globalgamemanagers.assets"))
                    && File.Exists(Path.Combine(folder, "sharedassets1.assets"))) {
                    return folder;
                }
            }
            return null;
        }

        public string Description(string id) => id == null ? null : _labels.GetValueOrDefault(id)?.Description;

        protected override IReadOnlyList<BlueprintMetadataEntry> ReadCatalog(BlueprintProviderSetupArgs args)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            string path = KingmakerCatalog.CachePath(args);
            _labels = new();
            string folder = ResolveFolder(args.GameFolder);
            if (folder != null) {
                try {
                    var catalog = KingmakerCatalog.Load(folder, args);
                    _labels = catalog.Labels;
                    LocalizationCache = LocalizationCacheInfo.Inspect(path, _labels.Values.Count(l => !string.IsNullOrWhiteSpace(l.Name)),
                        catalog.LoadedFromCache, timer.Elapsed, catalog.Warning);
                    return catalog.Entries;
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException) {
                    Logger.Current.Warning($"Kingmaker assets unavailable. Using bundled catalogue. {ex.Message}");
                }
            }
            LocalizationCache = LocalizationCacheInfo.Inspect(path, null, false, timer.Elapsed,
                folder == null ? null : "Could not read the Kingmaker assets. Using the bundled catalog.");
            return base.ReadCatalog(new BlueprintProviderSetupArgs(args.Game, args.WorkingDirectory, null));
        }

        protected override System.Threading.Tasks.Task OnBeforeSetEntriesAsync(BlueprintProviderSetupArgs args,
            IReadOnlyList<BlueprintMetadataEntry> entries)
        {
            _types.Clear();
            foreach (var pair in CommonTypes) {
                _types.Add(pair.Key, pair.Value);
            }
            foreach (var entry in entries) {
                string fullName = entry.TypeFullName;
                if (_types.ContainsKey(fullName)) {
                    continue;
                }
                string name = fullName[(fullName.LastIndexOf('.') + 1)..];
                var type = new BlueprintType(name.StartsWith("Blueprint", StringComparison.Ordinal) ? name[9..] : name, fullName);
                _types.Add(fullName, type);
            }
            return System.Threading.Tasks.Task.CompletedTask;
        }

        protected override BlueprintName ResolveName(BlueprintMetadataEntry entry)
        {
            BlueprintName name = base.ResolveName(entry);
            if (!_labels.TryGetValue(entry.Guid, out var label) || string.IsNullOrWhiteSpace(label.Name)) {
                return name;
            }
            if (name is BlueprintItemName item) {
                return new BlueprintItemName(item.Type, label.Name, item.Original, item.Parts, item.Enhancement);
            }
            return new BlueprintName(entry.Type, label.Name, entry.Name);
        }
    }
}
