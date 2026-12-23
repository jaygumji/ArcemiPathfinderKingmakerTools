using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Arcemi.Models.Kingmaker
{
    internal static class KingmakerCatalogCache
    {
        private record Row(string Id, string Name, string Type, string Label, string Description);
        private record Snapshot(string Stamp, Row[] Rows);

        internal static string Stamp(string folder, IEnumerable<FileInfo> localization)
        {
            var input = new StringBuilder("Kingmaker-enGB-v3").AppendLine(Path.GetFullPath(folder));
            foreach (var file in localization.Prepend(new FileInfo(Path.Combine(folder, "sharedassets1.assets")))
                .Prepend(new FileInfo(Path.Combine(folder, "globalgamemanagers.assets")))) {
                input.Append(file.Name).Append('|').Append(file.Length).Append('|').AppendLine(file.LastWriteTimeUtc.Ticks.ToString());
            }
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input.ToString())));
        }

        internal static KingmakerCatalog Read(string path, string stamp)
        {
            if (!File.Exists(path)) {
                return null;
            }
            try {
                using var file = File.OpenRead(path);
                var snapshot = JsonSerializer.Deserialize<Snapshot>(file);
                if (snapshot?.Stamp != stamp || snapshot.Rows is not { Length: > 0 }) {
                    return null;
                }
                var catalog = new KingmakerCatalog();
                var seen = new HashSet<string>();
                foreach (var row in snapshot.Rows) {
                    if (row == null || !Guid.TryParseExact(row.Id, "N", out _) || !seen.Add(row.Id)
                        || string.IsNullOrEmpty(row.Name) || string.IsNullOrEmpty(row.Type)) {
                        return null;
                    }
                    catalog.Entries.Add(new BlueprintMetadataEntry { Guid = row.Id, Name = row.Name, TypeFullName = row.Type });
                    if (row.Label != null || row.Description != null) {
                        catalog.Labels[row.Id] = new KingmakerCatalog.Label(row.Label, row.Description);
                    }
                }
                return catalog;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) {
                Logger.Current.Warning($"Ignoring unreadable Kingmaker cache. {ex.Message}");
                return null;
            }
        }

        internal static bool Write(string path, string stamp, KingmakerCatalog catalog)
        {
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var rows = catalog.Entries.Select(entry => {
                    var label = catalog.Labels.GetValueOrDefault(entry.Guid);
                    return new Row(entry.Guid, entry.Name, entry.TypeFullName, label?.Name, label?.Description);
                }).ToArray();
                try {
                    using (var file = File.Create(temporary)) {
                        JsonSerializer.Serialize(file, new Snapshot(stamp, rows));
                    }
                    File.Move(temporary, path, true);
                }
                finally {
                    File.Delete(temporary);
                }
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                Logger.Current.Warning($"Could not cache Kingmaker catalogue. {ex.Message}");
                return false;
            }
        }
    }
}
