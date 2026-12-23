using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    // Only game-file data belongs here. Save-specific selections and edits stay in the accessors.
    internal sealed record W40KDHCatalogCache(
        Dictionary<string, string> Names,
        Dictionary<string, W40KDHItemRules> Items,
        W40KDHCreationCatalogue Creation,
        W40KDHCompanionPresets Presets,
        W40KDHCaseCatalogue Cases,
        W40KDHDecisions Decisions,
        W40KDHConversations Conversations,
        int[] Thresholds,
        IReadOnlyList<W40KDHMarkReward> Rewards,
        Dictionary<string, string> Descriptions)
    {
        private sealed record Source(string Path, long Length, long Modified);
        private sealed record Snapshot(int Version, Source[] Sources, W40KDHCatalogCache Data);
        private const int Version = 1;

        internal sealed class Storage
        {
            private readonly Source[] _sources;
            public string FilePath { get; }

            public Storage(BlueprintProviderSetupArgs args, string pack, string locale)
            {
                if (string.IsNullOrWhiteSpace(args.WorkingDirectory)) {
                    return;
                }
                var files = new[] { new FileInfo(Path.Combine(args.GameFolder, "Bundles", "cheatdata.json")),
                    new FileInfo(pack), new FileInfo(locale) };
                if (files.All(file => file.Exists)) {
                    FilePath = Path.Combine(args.WorkingDirectory, "cache.dark-heresy.json.gz");
                    _sources = files.Select(file => new Source(file.FullName, file.Length, file.LastWriteTimeUtc.Ticks)).ToArray();
                }
            }

            public W40KDHCatalogCache Read()
            {
                try {
                    using var stream = new GZipStream(File.OpenRead(FilePath), CompressionMode.Decompress);
                    using var reader = new StreamReader(stream);
                    using var json = new JsonTextReader(reader) { DateParseHandling = DateParseHandling.None };
                    var snapshot = new JsonSerializer { CheckAdditionalContent = true }.Deserialize<Snapshot>(json);
                    if (snapshot?.Version != Version || snapshot.Sources == null || !_sources.SequenceEqual(snapshot.Sources)) {
                        return null;
                    }
                    var data = snapshot.Data;
                    if (data is not { Names.Count: > 0, Items: not null, Creation: not null, Presets: not null,
                        Cases: not null, Decisions: not null, Conversations: not null, Rewards: not null, Descriptions: not null }
                        || data.Names.Values.Any(string.IsNullOrWhiteSpace) || data.Items.ContainsValue(null)) {
                        throw new InvalidDataException("Incomplete Dark Heresy catalog.");
                    }
                    return data;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or OverflowException) {
                    Logger.Current.Warning($"Rebuilding unreadable Dark Heresy cache. {ex.Message}");
                    return null;
                }
            }

            public string Write(W40KDHCatalogCache data)
            {
                string temporary = $"{FilePath}.{Guid.NewGuid():N}.tmp";
                try {
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(FilePath)));
                    try {
                        using (var stream = new GZipStream(File.Create(temporary), CompressionLevel.Fastest))
                        using (var writer = new StreamWriter(stream))
                        using (var json = new JsonTextWriter(writer)) {
                            new JsonSerializer().Serialize(json, new Snapshot(Version, _sources, data));
                        }
                        File.Move(temporary, FilePath, overwrite: true);
                    }
                    finally {
                        File.Delete(temporary);
                    }
                    return null;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) {
                    Logger.Current.Warning($"Could not write Dark Heresy cache. {ex.Message}");
                    return "Dark Heresy data loaded, but the cache could not be saved.";
                }
            }
        }
    }
}
