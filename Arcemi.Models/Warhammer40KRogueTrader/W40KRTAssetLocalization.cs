using AssetsTools.NET;
using AssetsTools.NET.Extra;
using Newtonsoft.Json;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace Arcemi.Models.Warhammer40KRogueTrader
{
    internal static class W40KRTAssetLocalization
    {
        private const int CacheVersion = 7;
        private const string CacheFileName = "cache.asset-localization.json";
        private static readonly string[] NameSuffixes = { "displaynamestring", "displayname", "name" };

        internal sealed record LoadResult(IReadOnlyDictionary<string, string> Names, Dictionary<string, W40KRTBiographyChoice> Choices, bool CacheHit, string Warning);

        internal static string GetCachePath(string workingDirectory) =>
            workingDirectory.HasValue() ? Path.Combine(workingDirectory, CacheFileName) : null;

        public static async Task<LoadResult> LoadAsync(BlueprintProviderSetupArgs args,
            IReadOnlyList<BlueprintMetadataEntry> entries, FileInfo localeFile,
            Func<Dictionary<string, W40KRTLocalizationEntry>> loadLocale,
            Func<bool, Task<W40KRTBlueprintCachedData>> loadModdingData)
        {
            var bundles = Path.Combine(args.GameFolder, "Bundles");
            var assets = new FileInfo(Path.Combine(bundles, "blueprint.assets"));
            var pack = new FileInfo(Path.Combine(bundles, "blueprints-pack.bbp"));
            var metadata = new FileInfo(Path.Combine(bundles, "cheatdata.json"));
            if (!assets.Exists || !pack.Exists || !metadata.Exists || !localeFile.Exists) return null;

            var cachePath = GetCachePath(args.WorkingDirectory);
            var archive = W40KRTModificationTemplateFile.FindArchive(args.GameFolder);
            var managedFolder = Path.Combine(args.GameFolder, "WH40KRT_Data", "Managed");
            var fingerprint = new CacheFingerprint(CacheVersion, Stamp(assets), Stamp(pack), Stamp(metadata), Stamp(localeFile),
                Stamp(archive), Stamp(new FileInfo(Path.Combine(managedFolder, "Code.dll"))),
                Stamp(new FileInfo(Path.Combine(managedFolder, "RogueTrader.GameCore.dll"))),
                Stamp(new FileInfo(Path.Combine(managedFolder, "RogueTrader.SharedTypes.dll"))));
            if (archive is null && args.WorkingDirectory.HasValue()) {
                var oldCache = new FileInfo(Path.Combine(args.WorkingDirectory, W40KRTBlueprintCachedData.FileName));
                fingerprint = fingerprint with { Modding = Stamp(oldCache) };
            }

            var timer = Stopwatch.StartNew();
            string cacheWarning = null;
            if (!args.RebuildLocalizationCache) {
                args.ReportProgress?.Invoke(BlueprintLoadStage.ReadingLocalizationCache);
                var cached = ReadCache(cachePath, out cacheWarning);
                if (cached?.Fingerprint == fingerprint && cached.Names is { Count: > 0 } && cached.Choices is not null) {
                    Logger.Current.Information($"Rogue Trader localized names loaded from cache ({cached.Names.Count:N0} names, {timer.ElapsedMilliseconds} ms)");
                    return new LoadResult(cached.Names, cached.Choices, true, null);
                }
            }

            args.ReportProgress?.Invoke(BlueprintLoadStage.IndexingGameAssets);
            var locale = loadLocale();
            var choices = new Dictionary<string, W40KRTBiographyChoice>(StringComparer.Ordinal);
            var keys = ReadBlueprintKeys(pack.FullName, ReadSharedStrings(assets.FullName), entries, managedFolder, locale, choices,
                out var layoutWarning);
            var warning = JoinWarnings(cacheWarning, layoutWarning);
            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (id, name) in keys) {
                if (locale.TryGetValue(name.Key, out var translation) && translation?.Text.HasValue() == true) {
                    names.Add(id, translation.Text);
                }
            }
            if (names.Count == 0) throw new InvalidDataException("No localized blueprint names could be resolved.");
            Logger.Current.Information($"Rogue Trader localized names read from game assets ({names.Count:N0} names, {timer.ElapsedMilliseconds} ms)");

            // The archive identifies the exact display field when a packed blueprint only yields a candidate.
            args.ReportProgress?.Invoke(BlueprintLoadStage.ReadingModdingData);
            bool requireBiography = choices.Count == 0;
            var fallback = await loadModdingData(requireBiography);
            fallback.CollectBiographyChoices(entries, locale, choices);
            foreach (var entry in entries) {
                if (keys.TryGetValue(entry.Guid, out var name) && name.IsExact && names.ContainsKey(entry.Guid)) continue;
                var text = fallback.FindDisplayName(entry.Guid, locale);
                if (text.HasValue()) names[entry.Guid] = text;
            }
            // Retry the fallback next time if an installed archive could not be imported.
            if (archive is null || fallback.IsValidCache(archive.LastWriteTimeUtc, requireBiography)) {
                args.ReportProgress?.Invoke(BlueprintLoadStage.WritingLocalizationCache);
                var writeWarning = WriteCache(cachePath, new NameCache(fingerprint, names, choices));
                return new LoadResult(names, choices, false, JoinWarnings(warning, writeWarning));
            }
            return new LoadResult(names, choices, false, JoinWarnings(warning,
                "The installed modding package could not be imported. The game asset names are in use."));
        }

        private static FileFingerprint Stamp(FileInfo file) =>
            file?.Exists == true ? new FileFingerprint(file.FullName, file.Length, file.LastWriteTimeUtc) : null;

        private static Dictionary<int, SharedString> ReadSharedStrings(string path)
        {
            // A rejected bundle can fail before AssetsManager registers it for UnloadAll.
            using var stream = File.OpenRead(path);
            var manager = new AssetsManager();
            try {
                var bundle = manager.LoadBundleFile(stream, true);
                var file = manager.LoadAssetsFileFromBundle(bundle, 0, false);
                var container = manager.GetBaseField(file, file.file.GetAssetsOfType(AssetClassID.AssetBundle).Single())
                    ["m_Container"]["Array"].Children;
                var referenceList = container.Select(field => field[1]["asset"])
                    .Where(pointer => pointer["m_FileID"].AsInt == 0)
                    .Select(pointer => manager.GetBaseField(file, file.file.GetAssetInfo(pointer["m_PathID"].AsLong)))
                    .Single(field => field["m_Name"].AsString == "BlueprintReferencedAssets");
                var references = referenceList["m_Entries"]["Array"].Children;
                var localAssets = new List<(int Index, AssetFileInfo Info)>();
                for (var index = 0; index < references.Count; index++) {
                    var pointer = references[index]["Asset"];
                    if (pointer["m_FileID"].AsInt != 0) continue;
                    var info = file.file.GetAssetInfo(pointer["m_PathID"].AsLong);
                    if (info?.GetTypeId(file.file) == (int)AssetClassID.MonoBehaviour) localAssets.Add((index, info));
                }

                var result = new Dictionary<int, SharedString>();
                // Read in file order to reuse the bundle's decompressed blocks.
                foreach (var (index, info) in localAssets.OrderBy(asset => asset.Info.ByteOffset)) {
                    var field = manager.GetBaseField(file, info);
                    var localized = field["String"];
                    if (localized.IsDummy) continue;
                    var key = localized["m_Key"];
                    if (key.IsDummy || !key.AsString.HasValue()) continue;
                    result.Add(index, new SharedString(key.AsString, DisplayNameStem(field["m_Name"].AsString)));
                }
                if (result.Count == 0) throw new InvalidDataException("No shared localization strings were found in blueprint.assets.");
                return result;
            }
            finally {
                manager.UnloadAll();
            }
        }

        private static Dictionary<string, NameReference> ReadBlueprintKeys(string path, Dictionary<int, SharedString> strings,
            IReadOnlyList<BlueprintMetadataEntry> entries, string managedFolder, IReadOnlyDictionary<string, W40KRTLocalizationEntry> locale,
            Dictionary<string, W40KRTBiographyChoice> choices, out string warning)
        {
            using var nameReader = TryCreateNameReader(managedFolder, out warning);
            var data = File.ReadAllBytes(path);
            var index = ReadPackIndex(data);
            var named = strings.Where(pair => pair.Value.NameStem.HasValue()).ToLookup(pair => pair.Value.NameStem);
            var result = new Dictionary<string, NameReference>(StringComparer.Ordinal);
            Span<byte> reference = stackalloc byte[5]; // Empty inline key and a 32-bit shared asset index.
            reference[0] = 0;
            Span<byte> expectedGuid = stackalloc byte[32];
            foreach (var entry in entries) {
                if (!Guid.TryParseExact(entry.Guid, "N", out var id) || !index.TryGetValue(id, out var range)) continue;
                ReadOnlySpan<byte> record = data.AsSpan(range.Offset, range.Length);
                Encoding.ASCII.GetBytes(entry.Guid.AsSpan(), expectedGuid);
                record = FindRecordEnd(record, expectedGuid, entry.Name);
                if (record.IsEmpty) continue;

                if (W40KRTBiographyChoice.IsSource(entry) && nameReader?.ReadSoulMarkShift(record[..^33]) is { } shift) {
                    var descriptionKey = strings.GetValueOrDefault(shift.SharedIndex)?.Key ?? shift.InlineKey;
                    if (W40KRTBiographyChoice.Resolve(shift.Direction, shift.Points, descriptionKey, locale) is { } choice) {
                        choices.TryAdd(entry.Guid, choice);
                    }
                }

                var field = nameReader?.ReadDisplayName(record[..^33]);
                var key = field is { } display
                    ? strings.GetValueOrDefault(display.SharedIndex)?.Key ?? display.InlineKey
                    : ReadComponentlessName(entry.TypeFullName, record, strings);
                var isExact = key.HasValue() && locale.TryGetValue(key, out var translation) && translation?.Text.HasValue() == true;
                if (!isExact) {
                    key = null;
                    var candidates = named[NormalizeName(entry.Name)];
                    foreach (var candidate in candidates) {
                        BinaryPrimitives.WriteInt32LittleEndian(reference[1..], candidate.Key);
                        if (record[16..^33].IndexOf(reference) < 0) continue;
                        if (key is not null && key != candidate.Value.Key) {
                            key = null;
                            break;
                        }
                        key = candidate.Value.Key;
                    }
                }
                if (key.HasValue()) result.TryAdd(entry.Guid, new NameReference(key, isExact));
            }
            return result;
        }

        private static ReadOnlySpan<byte> FindRecordEnd(ReadOnlySpan<byte> record, scoped ReadOnlySpan<byte> guid, string name)
        {
            if (record[^33] == 32 && record.EndsWith(guid)) return record;
            if (!name.HasValue()) return default;

            // Gaps in the pack can contain unindexed bytes after a valid record's name and GUID.
            var encodedName = Encoding.UTF8.GetBytes(name);
            int next = 16;
            while (next < record.Length) {
                var offset = record[next..].IndexOf(guid);
                if (offset < 0) break;

                int position = next + offset;
                if (record[position - 1] == 32 && record[..(position - 1)].EndsWith(encodedName)) {
                    return record[..(position + guid.Length)];
                }
                next = position + 1;
            }
            return default;
        }

        private static W40KRTBlueprintNameReader TryCreateNameReader(string managedFolder, out string warning)
        {
            warning = null;
            if (!Directory.Exists(managedFolder)) {
                warning = "The game assembly folder was unavailable. Some names may require the modding fallback.";
                return null;
            }

            try {
                return new W40KRTBlueprintNameReader(managedFolder);
            }
            catch (Exception ex) when (ex is IOException or BadImageFormatException or ReflectionTypeLoadException
                or TypeLoadException or ArgumentException or UnauthorizedAccessException) {
                Logger.Current.Warning("Could not read the Rogue Trader blueprint field layouts.", ex);
                warning = "Could not read the game’s blueprint field layouts. " + ex.Message;
                return null;
            }
        }

        private static string ReadComponentlessName(string type, ReadOnlySpan<byte> record, Dictionary<int, SharedString> strings)
        {
            // Mechanic entity fact blueprints serialize the display name after the common blueprint fields.
            if (type is null || !(type.StartsWith("Kingmaker.Blueprints.Items.", StringComparison.Ordinal)
                || type.StartsWith("Kingmaker.UnitLogic.Progression.Features.BlueprintFeature,", StringComparison.Ordinal)
                || type.StartsWith("Kingmaker.UnitLogic.Abilities.Blueprints.BlueprintAbility,", StringComparison.Ordinal)
                || type.StartsWith("Kingmaker.UnitLogic.Buffs.Blueprints.BlueprintBuff,", StringComparison.Ordinal))) return null;

            var fields = record[16..^33];
            if (!ReadString(ref fields, out _) || fields.Length < 4) return null; // Prototype ID
            var overrides = BinaryPrimitives.ReadInt32LittleEndian(fields);
            fields = fields[4..];
            if (overrides < 0 || overrides > fields.Length) return null;
            for (var i = 0; i < overrides; i++) {
                if (!ReadString(ref fields, out _)) return null;
            }
            if (fields.Length < 4 || BinaryPrimitives.ReadInt32LittleEndian(fields) != 0) return null;
            fields = fields[4..]; // Components
            if (!ReadString(ref fields, out _) || !ReadString(ref fields, out var inlineKey) || fields.Length < 4) return null;
            if (inlineKey.Length > 0) {
                return Guid.TryParse(Encoding.UTF8.GetString(inlineKey), out _) ? Encoding.UTF8.GetString(inlineKey) : null;
            }
            var value = strings.GetValueOrDefault(BinaryPrimitives.ReadInt32LittleEndian(fields));
            return value?.NameStem.HasValue() == true ? value.Key : null;
        }

        private static bool ReadString(ref ReadOnlySpan<byte> fields, out ReadOnlySpan<byte> value)
        {
            value = default;
            var size = 0;
            for (var i = 0; i < 5 && i < fields.Length; i++) {
                var next = fields[i];
                if (i == 4 && next > 7) return false;
                size |= (next & 127) << (7 * i);
                if (next >= 128) continue;
                if (size > fields.Length - i - 1) return false;
                value = fields.Slice(i + 1, size);
                fields = fields[(i + 1 + size)..];
                return true;
            }
            return false;
        }

        private static Dictionary<Guid, (int Offset, int Length)> ReadPackIndex(ReadOnlySpan<byte> data)
        {
            if (data.Length < 4) throw new InvalidDataException("The blueprint pack is missing its index.");
            var count = BinaryPrimitives.ReadInt32LittleEndian(data);
            if (count <= 0 || count > (data.Length - 4) / 20) throw new InvalidDataException("Invalid blueprint pack index size.");
            var endOfIndex = 4 + 20 * count;
            var entries = new List<(Guid Id, int Offset)>(count);
            for (var index = 4; index < endOfIndex; index += 20) {
                var offset = BinaryPrimitives.ReadInt32LittleEndian(data[(index + 16)..]);
                if (offset == 0) continue;
                if (offset < endOfIndex || offset >= data.Length) throw new InvalidDataException("Invalid blueprint offset.");
                entries.Add((new Guid(data.Slice(index, 16)), offset));
            }
            var offsets = entries.Select(entry => entry.Offset).Distinct().Order().Append(data.Length).ToArray();
            var ranges = new Dictionary<Guid, (int Offset, int Length)>(entries.Count);
            foreach (var (id, offset) in entries) {
                var length = offsets[Array.BinarySearch(offsets, offset) + 1] - offset;
                if (length >= 50) ranges.Add(id, (offset, length));
            }
            return ranges;
        }

        private static string DisplayNameStem(string assetName)
        {
            var normalized = NormalizeName(assetName);
            foreach (var suffix in NameSuffixes) {
                if (normalized.EndsWith(suffix, StringComparison.Ordinal)) return normalized[..^suffix.Length];
            }
            return null;
        }

        private static string NormalizeName(string name) =>
            new string((name ?? string.Empty).Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

        private static string JoinWarnings(string first, string second) =>
            first is null ? second : second is null ? first : first + " " + second;

        private static NameCache ReadCache(string path, out string warning)
        {
            warning = null;
            if (!File.Exists(path)) return null;
            try {
                var cache = JsonConvert.DeserializeObject<NameCache>(File.ReadAllText(path));
                if (cache?.Fingerprint is null || cache.Names is not { Count: > 0 }) {
                    warning = "The previous localization cache was incomplete.";
                }
                return cache;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) {
                warning = "The previous localization cache could not be read. " + ex.Message;
                return null;
            }
        }

        private static string WriteCache(string path, NameCache cache)
        {
            if (path is null) return null;
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
                File.WriteAllText(temporary, JsonConvert.SerializeObject(cache));
                File.Move(temporary, path, overwrite: true);
                return null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                Logger.Current.Warning("Could not save the Rogue Trader asset localization index.", ex);
                try { File.Delete(temporary); }
                catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
                return "The rebuilt localization cache could not be saved. " + ex.Message;
            }
        }

        private sealed record SharedString(string Key, string NameStem);
        private readonly record struct NameReference(string Key, bool IsExact);
        private sealed record FileFingerprint(string Path, long Size, DateTime Timestamp);
        private sealed record CacheFingerprint(int Version, FileFingerprint Assets, FileFingerprint Pack, FileFingerprint Metadata,
            FileFingerprint Locale, FileFingerprint Modding, FileFingerprint Code, FileFingerprint GameCore, FileFingerprint SharedTypes);
        private sealed record NameCache(CacheFingerprint Fingerprint, Dictionary<string, string> Names,
            Dictionary<string, W40KRTBiographyChoice> Choices);
    }
}
