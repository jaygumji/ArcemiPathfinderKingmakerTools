using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHBlueprintProvider : BlueprintProvider
    {
        public W40KDHBlueprintProvider() : base(new Dictionary<string, BlueprintType>(), new Dictionary<BlueprintTypeId, BlueprintType>()) { }

        internal IReadOnlyList<BlueprintMetadataEntry> AddableFeats { get; private set; } = Array.Empty<BlueprintMetadataEntry>();
        internal IReadOnlyList<BlueprintMetadataEntry> AddableItems { get; private set; } = Array.Empty<BlueprintMetadataEntry>();

        protected override Task OnBeforeSetupAsync(BlueprintProviderSetupArgs args)
        {
            SetEntries(Array.Empty<BlueprintMetadataEntry>());
            AddableFeats = AddableItems = Array.Empty<BlueprintMetadataEntry>();
            return Task.CompletedTask;
        }

        protected override Task OnAfterSetupAsync(BlueprintProviderSetupArgs args)
        {
            var entries = Entries.OfType<BlueprintMetadataEntry>()
                .Where(entry => !entry.IsLegacy && Guid.TryParseExact(entry.Guid, "N", out _))
                .DistinctBy(entry => entry.Guid, StringComparer.OrdinalIgnoreCase).ToArray();
            AddableFeats = entries.Where(entry => GetRuntimeType(entry) == W40KDHOwlFeatureWriter.FeatureBlueprintType).ToArray();
            AddableItems = entries.Where(entry => W40KDHOwlItemWriter.GetItemType(GetRuntimeType(entry)) is not null).ToArray();

            if (string.IsNullOrEmpty(args.GameFolder)) return Task.CompletedTask;
            var packPath = Path.Combine(args.GameFolder, "Bundles", "blueprints-pack.bbp");
            var localizationPath = Path.Combine(args.GameFolder, "WH40KDH_Data", "StreamingAssets", "Localization", "enGB.json");
            if (!File.Exists(packPath) || !File.Exists(localizationPath)) return Task.CompletedTask;

            try {
                var localization = ReadLocalization(localizationPath);
                using var stream = File.OpenRead(packPath);
                using var reader = new BinaryReader(stream);
                var count = reader.ReadInt32();
                if (count <= 0 || count > 250_000 || 4L + 20L * count > stream.Length) return Task.CompletedTask;

                var index = new Dictionary<Guid, uint>();
                for (var i = 0; i < count; i++) {
                    var id = new Guid(reader.ReadBytes(16));
                    var offset = reader.ReadUInt32();
                    if (offset >= 4L + 20L * count && offset < stream.Length) index.TryAdd(id, offset);
                }
                var offsets = index.Values.Distinct().Order().Select(offset => (long)offset).Append(stream.Length).ToArray();
                var investigations = entries.Where(entry => GetRuntimeType(entry) is
                    "Kingmaker.Framework.DetectiveSystem.BlueprintCase" or "Kingmaker.Framework.DetectiveSystem.BlueprintCaseQuestion"
                    or "Kingmaker.Framework.DetectiveSystem.BlueprintClue" or "Kingmaker.Framework.DetectiveSystem.BlueprintConclusion");
                var candidates = AddableFeats.Concat(AddableItems).Concat(investigations)
                    .Select(entry => (Entry: entry, Offset: index.GetValueOrDefault(Guid.ParseExact(entry.Guid, "N"))))
                    .Where(candidate => candidate.Offset != 0).OrderBy(candidate => candidate.Offset);
                foreach (var (entry, offset) in candidates) {
                    var end = offsets[Array.BinarySearch(offsets, (long)offset) + 1];
                    if (end - offset is < 25 or > 65_536) continue;
                    stream.Position = offset;
                    var data = reader.ReadBytes((int)(end - offset)).AsSpan();
                    if (data.Length < 25 || !data.EndsWith(Encoding.ASCII.GetBytes(entry.Guid))) continue;

                    var name = GetRuntimeType(entry) switch {
                        "Kingmaker.Framework.DetectiveSystem.BlueprintConclusion" when data.Length > 60 => ReadLocalizedString(data[60..], localization),
                        "Kingmaker.Framework.DetectiveSystem.BlueprintClue" when data.Length > 59 => ReadLocalizedString(data[59..], localization),
                        _ => IsComponentless(data) ? ReadComponentlessName(data, localization) : null
                    };
                    SetName(entry, name ?? ReadLocalizedName(data[25..], localization));
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException) {
                Logger.Current.Warning($"Could not read the Dark Heresy blueprint pack: {exception.Message}");
            }

            return Task.CompletedTask;
        }

        internal static string GetRuntimeType(BlueprintMetadataEntry entry) => entry.TypeFullName?.Split(',', 2)[0];

        private static bool IsComponentless(ReadOnlySpan<byte> data) =>
            // Empty prototype, overrides and component list.
            data[16..25].IndexOfAnyExcept((byte)0) < 0;

        private static Localization ReadLocalization(string path)
        {
            using var stream = File.OpenText(path);
            using var json = new JsonTextReader(stream);
            return new JsonSerializer().Deserialize<Localization>(json) ?? new Localization();
        }

        private static string ReadComponentlessName(ReadOnlySpan<byte> data, Localization localization)
        {
            // The empty Comment is followed by the m_DisplayName localization key.
            return data.Length > 62 && data[25] == 0
                ? ReadLocalizedString(data[26..], localization) : null;
        }

        private static string ReadLocalizedName(ReadOnlySpan<byte> data, Localization localization)
        {
            // The display name and description are adjacent localized strings in BlueprintMechanicEntityFact.
            string name = null;
            for (var i = 0; i + 74 <= data.Length; i++) {
                if (ReadLocalizedString(data[i..], localization) is not { } candidate
                    || ReadLocalizedString(data[(i + 37)..], localization) is null) continue;
                if (name is not null) return null;
                name = candidate;
            }
            return name;
        }

        private static string ReadLocalizedString(ReadOnlySpan<byte> data, Localization localization)
        {
            if (data.Length < 37 || data[0] != 36 || data[9] != '-' || data[14] != '-'
                || data[19] != '-' || data[24] != '-') return null;
            return localization.Strings?.GetValueOrDefault(Encoding.ASCII.GetString(data[1..37]))?.Text;
        }

        private static void SetName(BlueprintMetadataEntry entry, string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name == "hidden") return;
            var setup = (IBlueprintMetadataEntrySetup)entry;
            setup.Name = new BlueprintName(entry.Type, name, entry.Name);
        }

        private sealed class Localization
        {
            public Dictionary<string, LocalizedText> Strings { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        }

        private sealed class LocalizedText
        {
            public string Text { get; set; }
        }
    }
}
