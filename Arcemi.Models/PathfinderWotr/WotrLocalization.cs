using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.IO.MemoryMappedFiles;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Arcemi.Models.PathfinderWotr
{
    internal static class WotrLocalization
    {
        private sealed record Source(string Path, long Size, long Modified);
        private sealed record Fingerprint(int Version, Source Archive, Source Locale);
        private sealed record Cache(Fingerprint Source, Dictionary<string, string> Labels);
        private sealed record Locale([property: System.Text.Json.Serialization.JsonPropertyName("strings")] Dictionary<string, string> Strings);

        private static readonly Regex Markup = new(
            @"\{(?:g\|[^}]*|/?[ng])\}|</?(?:b|i|u|color|size)(?:=[^>]*)?>",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static Dictionary<string, string> Load(BlueprintProviderSetupArgs args, out LocalizationCacheInfo info)
        {
            info = null;
            if (string.IsNullOrWhiteSpace(args.GameFolder)) {
                return new();
            }
            var timer = Stopwatch.StartNew();
            var archive = new FileInfo(Path.Combine(args.GameFolder, "blueprints.zip"));
            if (!archive.Exists) {
                archive = new FileInfo(Path.Combine(args.GameFolder, "Blueprints.zip"));
            }
            var locale = new FileInfo(Path.Combine(args.GameFolder, "Wrath_Data", "StreamingAssets", "Localization", "enGB.json"));
            string path = string.IsNullOrWhiteSpace(args.WorkingDirectory) ? null
                : Path.Combine(args.WorkingDirectory, "cache.wotr-localization.json.gz");
            string warning = null;
            Dictionary<string, string> labels = null;
            bool hit = false;
            if (!archive.Exists || archive.Length == 0 || !locale.Exists) {
                warning = "Wrath blueprints.zip or enGB.json is missing. Using blueprint names.";
            }
            else {
                var source = new Fingerprint(1, Identify(archive), Identify(locale));
                if (!args.RebuildLocalizationCache && File.Exists(path)) {
                    args.ReportProgress?.Invoke(BlueprintLoadStage.ReadingLocalizationCache);
                    try {
                        using var stream = new GZipStream(File.OpenRead(path), CompressionMode.Decompress);
                        Cache cache = JsonSerializer.Deserialize<Cache>(stream);
                        if (cache?.Source == source && cache.Labels is { Count: > 0 } && !cache.Labels.ContainsValue(null)) {
                            labels = cache.Labels;
                            hit = true;
                        }
                    }
                    catch (Exception ex) when (IsReadError(ex)) {
                        Logger.Current.Warning("Rebuilding unreadable Wrath localization cache.", ex);
                    }
                }
                if (!hit) {
                    args.ReportProgress?.Invoke(BlueprintLoadStage.IndexingGameAssets);
                    try {
                        labels = Index(archive, locale, out int skipped);
                        if (labels.Count == 0) {
                            warning = "No Wrath localized names found. Using blueprint names.";
                        }
                        else if (skipped > 0) {
                            warning = $"Could not read {skipped} Wrath blueprints. Using fallback names for those records.";
                        }
                    }
                    catch (Exception ex) when (IsReadError(ex)) {
                        warning = "Could not read Wrath localization. Using blueprint names.";
                        Logger.Current.Warning(warning, ex);
                    }
                    if (path != null && warning == null) {
                        args.ReportProgress?.Invoke(BlueprintLoadStage.WritingLocalizationCache);
                        try {
                            WriteCache(path, new Cache(source, labels));
                        }
                        catch (Exception ex) when (IsReadError(ex)) {
                            warning = "Localized names loaded, but the Wrath cache could not be saved.";
                            Logger.Current.Warning(warning, ex);
                        }
                    }
                }
            }

            info = LocalizationCacheInfo.Inspect(path, labels?.Count, hit, timer.Elapsed, warning);
            return labels ?? new();
        }

        private static Source Identify(FileInfo file) => new(file.FullName, file.Length, file.LastWriteTimeUtc.Ticks);
        private static bool IsReadError(Exception ex) => ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException;

        private static void WriteCache(string path, Cache cache)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string temp = $"{path}.{Guid.NewGuid():N}.tmp";
            try {
                using (var stream = new GZipStream(File.Create(temp), CompressionLevel.Fastest)) {
                    JsonSerializer.Serialize(stream, cache);
                }
                File.Move(temp, path, overwrite: true);
            }
            finally {
                File.Delete(temp);
            }
        }

        private static Dictionary<string, string> Index(FileInfo archive, FileInfo locale, out int skipped)
        {
            skipped = 0;
            using var input = locale.OpenRead();
            var strings = JsonSerializer.Deserialize<Locale>(input)?.Strings ?? throw new InvalidDataException("Missing Wrath strings.");
            var labels = new Dictionary<string, string>(StringComparer.Ordinal);
            // ZipArchive seeks for every record. Map the archive to avoid repeated small disk reads.
            using var mapping = MemoryMappedFile.CreateFromFile(archive.FullName, FileMode.Open, null, 0, MemoryMappedFileAccess.Read);
            using var file = mapping.CreateViewStream(0, 0, MemoryMappedFileAccess.Read);
            using var zip = new ZipArchive(file, ZipArchiveMode.Read);
            byte[] buffer = new byte[65536];
            foreach (var entry in zip.Entries) {
                if (!entry.FullName.EndsWith(".jbp", StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }
                try {
                    if (entry.Length > 16 * 1024 * 1024) {
                        throw new InvalidDataException("Oversized Wrath blueprint.");
                    }
                    int length = (int)entry.Length;
                    if (length > buffer.Length) {
                        buffer = new byte[length];
                    }
                    using var stream = entry.Open();
                    stream.ReadExactly(buffer.AsSpan(0, length));
                    int start = buffer.AsSpan(0, length).StartsWith("\uFEFF"u8) ? 3 : 0;
                    using var json = JsonDocument.Parse(buffer.AsMemory(start, length - start));
                    var root = json.RootElement;
                    if (Text(root, "AssetId") is string id && root.TryGetProperty("Data", out var data)
                        && data.ValueKind == JsonValueKind.Object && Label(data, strings) is string label) {
                        labels[id] = label;
                    }
                }
                catch (Exception ex) when (ex is JsonException or InvalidDataException or EndOfStreamException) {
                    skipped++;
                }
            }
            return labels;
        }

        private static string Text(JsonElement obj, string field) =>
            obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(field, out var value)
                && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

        private static string Label(JsonElement data, Dictionary<string, string> strings)
        {
            foreach (var field in data.EnumerateObject()) {
                if (field.Value.ValueKind != JsonValueKind.Object) {
                    continue;
                }
                if (field.NameEquals("Text")) {
                    string type = Text(data, "$type");
                    if (type?.EndsWith("BlueprintAnswer", StringComparison.Ordinal) != true
                        && type?.EndsWith("BlueprintCue", StringComparison.Ordinal) != true) {
                        continue;
                    }
                }
                else if (field.Name is not ("m_DisplayNameText" or "m_DisplayName" or "m_EnchantName" or "LocalizedName"
                    or "Title" or "Name" or "DisplayName" or "AreaName" or "AreaLocalName" or "m_TypeNameText"
                    or "m_LeaderName" or "m_DefaultSettlementName" or "m_SpellName")) {
                    continue;
                }
                string key = field.Value.TryGetProperty("Shared", out var shared) ? Text(shared, "stringkey") : null;
                if (string.IsNullOrEmpty(key)) {
                    key = Text(field.Value, "m_Key");
                }
                if (!string.IsNullOrEmpty(key) && strings.TryGetValue(key, out string value) && !string.IsNullOrWhiteSpace(value)) {
                    string label = Markup.Replace(value, "").Trim();
                    if (label.Length > 0) {
                        return label;
                    }
                }
            }
            return null;
        }
    }
}
