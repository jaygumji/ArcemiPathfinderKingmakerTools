using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static Arcemi.Models.Kingmaker.KingmakerAssetFile;

namespace Arcemi.Models.Kingmaker
{
    internal sealed class KingmakerCatalog
    {
        internal record Label(string Name, string Description, string Prefix = null, string Suffix = null);
        internal List<BlueprintMetadataEntry> Entries { get; } = new();
        internal Dictionary<string, Label> Labels { get; } = new();

        private readonly Dictionary<long, string> _shared = new();
        private readonly Dictionary<long, string> _ids = new();
        private readonly Dictionary<long, (Asset Asset, string Type)> _objects = new();
        private readonly Dictionary<string, string> _strings;
        private readonly string[] _items = new string[7];

        internal KingmakerCatalog(Dictionary<string, string> strings = null) => _strings = strings;

        internal bool LoadedFromCache { get; private set; }
        internal string Warning { get; private set; }

        internal static string CachePath(BlueprintProviderSetupArgs args) =>
            string.IsNullOrWhiteSpace(args.WorkingDirectory) ? null : Path.Combine(args.WorkingDirectory, "KingmakerCatalog.json");

        internal static KingmakerCatalog Load(string folder, BlueprintProviderSetupArgs args)
        {
            var directory = new DirectoryInfo(Path.Combine(folder, "StreamingAssets", "Localization"));
            var files = directory.Exists
                ? directory.GetFiles("enGB*.json").OrderBy(file => file.Name, StringComparer.Ordinal).ToArray()
                : Array.Empty<FileInfo>();
            string cache = CachePath(args);
            string stamp = cache == null ? null : KingmakerCatalogCache.Stamp(folder, files);
            if (cache != null && !args.RebuildLocalizationCache) {
                args.ReportProgress?.Invoke(BlueprintLoadStage.ReadingLocalizationCache);
                var cached = KingmakerCatalogCache.Read(cache, stamp);
                if (cached != null) {
                    cached.LoadedFromCache = true;
                    if (files.Length == 0) {
                        cached.Warning = "English localization files are missing. Using available names.";
                    }
                    return cached;
                }
            }
            var catalog = new KingmakerCatalog(KingmakerLocalization.Load(files, out bool complete));
            args.ReportProgress?.Invoke(BlueprintLoadStage.IndexingGameAssets);
            using var scripts = new KingmakerAssetFile(Path.Combine(folder, "globalgamemanagers.assets"));
            using var data = new KingmakerAssetFile(Path.Combine(folder, "sharedassets1.assets"));
            catalog.ReadLibrary(data, ReadScripts(scripts));
            if (complete && cache != null) {
                args.ReportProgress?.Invoke(BlueprintLoadStage.WritingLocalizationCache);
                if (!KingmakerCatalogCache.Write(cache, stamp, catalog)) {
                    catalog.Warning = "Kingmaker names loaded, but the catalog could not be cached.";
                }
            }
            if (!complete || files.Length == 0) {
                catalog.Warning = "Some English localization files are missing or unreadable. Using available names.";
            }
            return catalog;
        }

        private static Dictionary<long, string> ReadScripts(KingmakerAssetFile file)
        {
            var result = new Dictionary<long, string>();
            foreach (var asset in file.Objects(115)) {
                var fields = new Fields(file.Read(asset));
                fields.Text();
                fields.Skip(20);
                string name = fields.Text();
                result[asset.Id] = fields.Text() + "." + name;
            }
            return result;
        }

        private void ReadLibrary(KingmakerAssetFile file, Dictionary<long, string> scripts)
        {
            var library = new HashSet<long>();
            foreach (var asset in file.Objects(114)) {
                var fields = new Fields(file.Read(asset));
                fields.Skip(16);
                if (!scripts.TryGetValue(fields.Reference(1), out string type) || fields.Text().Length == 0) {
                    continue;
                }
                switch (type) {
                    case "Kingmaker.Blueprints.LibraryScriptableObject":
                        int count = fields.Count(12);
                        for (int i = 0; i < count; i++) {
                            library.Add(fields.Reference());
                        }
                        break;
                    case "Kingmaker.Localization.SharedStringAsset":
                        _shared[asset.Id] = fields.Text();
                        break;
                    case "Kingmaker.Blueprints.Root.Strings.ItemsStrings":
                        for (int i = 0; i < _items.Length; i++) {
                            _items[i] = Localized(ref fields);
                        }
                        break;
                    default:
                        _objects[asset.Id] = (asset, type);
                        break;
                }
            }

            var seen = new HashSet<string>();
            var equipment = new List<(long Id, int Offset)>();
            foreach (var (id, (asset, type)) in _objects) {
                if (!library.Remove(id)) {
                    continue;
                }
                var fields = new Fields(file.Read(asset));
                fields.Skip(28);
                string name = fields.Text();
                fields.Skip(12);
                fields.Skip(12 * fields.Count(12));
                string guid = fields.Text();
                if (guid.Length == 0) {
                    continue;
                }
                if (!Guid.TryParseExact(guid, "N", out _)) {
                    throw new InvalidDataException("Invalid Kingmaker blueprint identifier.");
                }
                _ids[id] = guid;
                if (!seen.Add(guid)) {
                    continue;
                }
                Entries.Add(new BlueprintMetadataEntry { Name = name, Guid = guid, TypeFullName = type });
                string kind = type[(type.LastIndexOf('.') + 1)..];
                if (kind is "BlueprintItemArmor" or "BlueprintItemShield" or "BlueprintItemWeapon" or "BlueprintItemEquipmentUsable") {
                    equipment.Add((id, asset.Size - fields.Remaining.Length));
                }
                Label label = ReadLabel(kind, fields);
                if (label != null) {
                    Labels[guid] = label;
                }
            }
            if (Entries.Count == 0 || library.Count != 0) {
                throw new InvalidDataException("Incomplete Kingmaker blueprint library.");
            }
            foreach (var (id, offset) in equipment.OrderBy(item => _objects[item.Id].Type.EndsWith(".BlueprintItemShield", StringComparison.Ordinal))) {
                var (asset, type) = _objects[id];
                ResolveEquipment(_ids[id], type, file.Read(asset)[offset..]);
            }
        }

        private string Localized(ref Fields fields)
        {
            string key = fields.Text();
            long shared = fields.Reference();
            if (shared != 0 && _shared.TryGetValue(shared, out string reference)) {
                key = reference;
            }
            return _strings.GetValueOrDefault(key);
        }

        // Offsets are relative to the end of BlueprintScriptableObject.AssetGuid.
        private Label ReadLabel(string kind, Fields fields)
        {
            switch (kind) {
                case "BlueprintAnswer":
                    fields.Skip(16);
                    return new Label(Localized(ref fields), null);
                case "BlueprintCue":
                    fields.Skip(24);
                    fields.Skip(12 * fields.Count(12));
                    return new Label(Localized(ref fields), null);
                case "BlueprintCharacterClass":
                    break;
                case "BlueprintUnit":
                    fields.Skip(8);
                    return new Label(Localized(ref fields), null);
                case "BlueprintQuestObjective":
                    fields.Skip(12 * fields.Count(12));
                    fields.Skip(12 * fields.Count(12));
                    string title = Localized(ref fields);
                    fields.Skip(12 * fields.Count(12));
                    return new Label(title, Localized(ref fields));
                case "BlueprintWeaponType":
                case "BlueprintArmorType":
                case "BlueprintShieldType":
                    if (kind == "BlueprintWeaponType") {
                        fields.Skip(4);
                    }
                    string category = Localized(ref fields);
                    return new Label(Localized(ref fields) ?? category, Localized(ref fields));
                case "BlueprintWeaponEnchantment":
                case "BlueprintArmorEnchantment":
                    fields.Skip(4);
                    return new Label(Localized(ref fields), Localized(ref fields), Localized(ref fields), Localized(ref fields));
                case "BlueprintFeature" or "BlueprintFeatureSelection" or "BlueprintAbility" or "BlueprintBuff"
                    or "BlueprintActivatableAbility" or "BlueprintKingdomProject" or "BlueprintRace":
                    fields.Skip(4);
                    break;
                case "BlueprintQuest":
                    string description = Localized(ref fields);
                    return new Label(Localized(ref fields), description);
                case "BlueprintIngredient":
                    break;
                default:
                    if (!kind.StartsWith("BlueprintItem", StringComparison.Ordinal)) {
                        return null;
                    }
                    break;
            }
            return new Label(Localized(ref fields), Localized(ref fields));
        }

        // Only accept local PPtrs to library records of the expected class. The
        // variable-length sound and equipment fields differ between subclasses.
        private void ResolveEquipment(string guid, string type, ReadOnlySpan<byte> data)
        {
            Label current = Labels[guid];
            if (current.Name != null && current.Description != null) {
                return;
            }
            bool usable = type.EndsWith(".BlueprintItemEquipmentUsable", StringComparison.Ordinal);
            Label basis = null;
            var prefixes = new List<string>();
            var suffixes = new List<string>();
            for (int i = 80; i <= data.Length - 12; i += 4) {
                var fields = new Fields(data[i..]);
                long target = fields.Reference();
                if (target == 0 || !_ids.TryGetValue(target, out string key) || !Labels.TryGetValue(key, out Label label)) {
                    continue;
                }
                string linked = _objects[target].Type;
                string kind = linked[(linked.LastIndexOf('.') + 1)..];
                if (usable && kind == "BlueprintAbility" && fields.Remaining.Length >= 60 && label.Name != null) {
                    fields.Skip(56);
                    int prefix = fields.Int() switch { 1 => 6, 2 => 5, 3 => 3, _ => 0 };
                    if (prefix != 0 && _items[prefix] != null) {
                        Labels[guid] = new Label(current.Name ?? _items[prefix] + " " + label.Name, current.Description ?? label.Description);
                    }
                    return;
                }
                if (kind is "BlueprintArmorType" or "BlueprintShieldType" or "BlueprintWeaponType" or "BlueprintItemArmor") {
                    basis ??= label;
                }
                if (kind == "BlueprintWeaponEnchantment") {
                    if (label.Prefix != null) {
                        prefixes.Add(label.Prefix);
                    }
                    if (label.Suffix != null) {
                        suffixes.Add(label.Suffix);
                    }
                }
            }
            if (basis?.Name != null) {
                prefixes.Add(basis.Name);
                Labels[guid] = new Label(current.Name ?? string.Join(" ", prefixes.Concat(suffixes)), current.Description ?? basis.Description);
            }
        }
    }
}
