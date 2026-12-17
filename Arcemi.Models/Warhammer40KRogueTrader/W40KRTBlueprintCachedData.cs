using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Arcemi.Models.Warhammer40KRogueTrader
{
    internal class W40KRTBlueprintCachedData
    {
        public W40KRTBlueprintCachedData()
        {
        }

        internal const int CurrentBlueprintDataVersion = 3;

        public int BlueprintDataVersion { get; set; }
        public DateTime? TimestampUtc { get; set; }
        public Dictionary<string, W40KRTLocalization> DisplayNames { get; set; } = new Dictionary<string, W40KRTLocalization>();
        public Dictionary<string, W40KRTLocalization> Descriptions { get; set; } = new Dictionary<string, W40KRTLocalization>();
        public Dictionary<string, W40KRTBlueprintAsset> BlueprintAssets { get; set; } = new Dictionary<string, W40KRTBlueprintAsset>();

        public bool IsValidCache(DateTime timestampUtc, bool requireBiography = true)
        {
            // Version 2 already contains all data needed outside Biography.
            return TimestampUtc == timestampUtc && (BlueprintDataVersion == CurrentBlueprintDataVersion
                || (!requireBiography && BlueprintDataVersion == 2));
        }

        internal void CollectBiographyChoices(IEnumerable<BlueprintMetadataEntry> entries,
            IReadOnlyDictionary<string, W40KRTLocalizationEntry> locale, Dictionary<string, W40KRTBiographyChoice> choices)
        {
            foreach (var entry in entries) {
                if (!W40KRTBiographyChoice.IsSource(entry) || choices.ContainsKey(entry.Guid)
                    || BlueprintAssets?.TryGetValue(entry.Guid, out var asset) != true
                    || asset?.Data?.SoulMarkShift is not { Value: > 0 } shift) {
                    continue;
                }
                var key = (shift.Description?.Shared?.StringKey).OrIfEmpty(shift.Description?.Key);
                if (W40KRTBiographyChoice.Resolve(shift.Direction, shift.Value, key, locale) is { } choice) {
                    choices.TryAdd(entry.Guid, choice);
                }
            }
        }

        internal string FindDisplayName(string id, IReadOnlyDictionary<string, W40KRTLocalizationEntry> locale)
        {
            if (BlueprintAssets?.TryGetValue(id, out var asset) == true) {
                var shared = asset?.Data?.DisplayName?.Shared;
                if (shared?.StringKey.HasValue() == true && locale?.TryGetValue(shared.StringKey, out var translation) == true
                    && translation?.Text.HasValue() == true) {
                    return translation.Text;
                }
                if (shared?.AssetGuid.HasValue() == true) id = shared.AssetGuid;
            }
            return DisplayNames?.TryGetValue(id, out var localization) == true
                ? localization?.Languages?.FirstOrDefault(language => language.Locale.IEq("enGB"))?.Text
                : null;
        }

        internal const string FileName = "cache.blueprints.json";
        internal static async Task<W40KRTBlueprintCachedData> LoadAsync(string workingDirectory)
        {
            try {
                if (workingDirectory.HasValue()) {
                    var path = Path.Combine(workingDirectory, FileName);
                    if (File.Exists(path)) {
                        using (var fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                        using (var streamReader = new StreamReader(fileStream)) {
                            var json = await streamReader.ReadToEndAsync();
                            var cacheData = JsonConvert.DeserializeObject<W40KRTBlueprintCachedData>(json);
                            if (cacheData is object) {
                                return cacheData;
                            }
                            Logger.Current.Warning("Detected corrupt cache (null value), reseted cache");
                        }
                    }
                }
            }
            catch (Exception ex) {
                Logger.Current.Warning("Detected corrupt cache, reseted cache", ex);
            }
            return new W40KRTBlueprintCachedData();
        }

        public async Task SaveAsync(string workingDirectory)
        {
            if (!workingDirectory.HasValue()) return;
            try {
                if (!Directory.Exists(workingDirectory)) {
                    Directory.CreateDirectory(workingDirectory);
                }
                var path = Path.Combine(workingDirectory, FileName);
                var backupPath = Path.Combine(workingDirectory, FileName + ".bck");
                if (File.Exists(path)) {
                    if (File.Exists(backupPath)) {
                        File.Delete(backupPath);
                    }
                    File.Move(path, backupPath);
                }
                try {
                    using (var fileStream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Write))
                    using (var streamWriter = new StreamWriter(fileStream)) {
                        var json = JsonConvert.SerializeObject(this);
                        await streamWriter.WriteAsync(json);
                    }
                }
                catch (Exception ex) {
                    Logger.Current.Error("Could not save cache info file", ex);
                    if (File.Exists(backupPath)) {
                        File.Move(backupPath, path);
                    }
                    throw;
                }
            }
            catch (Exception ex) {
                Logger.Current.Warning("Unable to write cache, using memory cache only", ex);
            }
        }
    }
}