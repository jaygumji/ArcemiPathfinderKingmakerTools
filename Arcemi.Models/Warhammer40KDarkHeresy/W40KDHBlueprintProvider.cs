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
        private static readonly Dictionary<BlueprintTypeId, BlueprintType> StoryTypes = new() {
            [BlueprintTypeId.UnlockableFlag] = new("Flag", W40KDHOwlTraversal.FlagBlueprint),
            [BlueprintTypeId.Etude] = new("Etude", EtudeRelationships.EtudeType)
        };

        public W40KDHBlueprintProvider() : base(StoryTypes.Values.ToDictionary(t => t.FullName), StoryTypes) { }

        public override BlueprintType GetType(string fullName)
        {
            // The installed catalog qualifies types with the assembly version.
            if (fullName?.StartsWith(W40KDHOwlTraversal.FlagBlueprint, StringComparison.Ordinal) == true
                || fullName?.StartsWith(EtudeRelationships.EtudeType, StringComparison.Ordinal) == true) {
                return base.GetType(fullName.Split(',', 2)[0]);
            }
            return base.GetType(fullName);
        }

        internal W40KDHConversations Conversations { get; private set; } = new();
        internal W40KDHDecisions Decisions { get; private set; } = new();
        private readonly Dictionary<string, string> _markDescriptions = new();
        internal string MarkDescription(string id) => _markDescriptions.GetValueOrDefault(id);
        internal IReadOnlyList<W40KDHMarkReward> MarkRewards { get; private set; } = [];
        internal int[] AlignmentThresholds { get; private set; }
        internal W40KDHCompanionPresets Presets { get; private set; } = new();
        internal W40KDHCreationCatalogue Creation { get; private set; } = new();
        internal W40KDHCaseCatalogue Cases { get; private set; }
        internal IReadOnlyList<BlueprintMetadataEntry> AddableFeats { get; private set; } = Array.Empty<BlueprintMetadataEntry>();
        internal HashSet<string> Portraits { get; private set; } = new();
        internal DataOption[] BodyPresets { get; private set; } = [];
        internal DataOption[] Voices { get; private set; } = [];
        private readonly Dictionary<string, W40KDHItemRules> _itemRules = new(StringComparer.OrdinalIgnoreCase);
        internal W40KDHItemRules ItemRules(string id) => id == null ? null : _itemRules.GetValueOrDefault(id);
        internal IReadOnlyList<BlueprintMetadataEntry> AddableItems { get; private set; } = Array.Empty<BlueprintMetadataEntry>();

        protected override Task OnBeforeSetupAsync(BlueprintProviderSetupArgs args)
        {
            Presets = new();
            Portraits = new();
            BodyPresets = [];
            Voices = [];
            Creation = new();
            Cases = null;
            Conversations = new W40KDHConversations();
            AlignmentThresholds = null;
            MarkRewards = [];
            _markDescriptions.Clear();
            _itemRules.Clear();
            Decisions = new W40KDHDecisions();
            SetEntries(Array.Empty<BlueprintMetadataEntry>());
            AddableFeats = AddableItems = Array.Empty<BlueprintMetadataEntry>();
            return Task.CompletedTask;
        }

        protected override Task OnAfterSetupAsync(BlueprintProviderSetupArgs args)
        {
            var entries = Entries.OfType<BlueprintMetadataEntry>()
                .Where(entry => !entry.IsLegacy && Guid.TryParseExact(entry.Guid, "N", out _))
                .DistinctBy(entry => entry.Guid, StringComparer.OrdinalIgnoreCase).ToArray();
            Portraits = entries.Where(entry => GetRuntimeType(entry) == W40KDHAppearance.PortraitType)
                .Select(entry => entry.Guid).ToHashSet(StringComparer.OrdinalIgnoreCase);
            BodyPresets = entries.Where(entry => GetRuntimeType(entry) == W40KDHAppearance.BodyType
                    && entry.Name?.Split('_') is ["HM", "Default" or "Thin" or "Fat", "Short" or "Medium" or "Tall", "Body"])
                .Select(entry => {
                    var parts = entry.Name.Split('_');
                    return new DataOption(entry.Guid, $"{parts[1]} · {parts[2]}");
                }).ToArray();
            Voices = entries.Where(entry => GetRuntimeType(entry) == W40KDHAppearance.VoiceType
                    && entry.Name?.Split('_') is ["pc", { Length: > 0 }, "m" or "f", "asks"])
                .Select(entry => {
                    var parts = entry.Name.Split('_');
                    var style = char.ToUpperInvariant(parts[1][0]) + parts[1][1..];
                    return new DataOption(entry.Guid, $"{style} ({(parts[2] == "f" ? "Female" : "Male")})");
                }).OrderBy(option => option.Name).ToArray();
            AddableFeats = entries.Where(entry => GetRuntimeType(entry) == W40KDHOwlFeatureWriter.FeatureBlueprintType).ToArray();
            AddableItems = entries.Where(entry => W40KDHOwlItemWriter.GetItemType(GetRuntimeType(entry)) is not null).ToArray();

            var timer = System.Diagnostics.Stopwatch.StartNew();
            LocalizationCache = null;
            if (string.IsNullOrEmpty(args.GameFolder)) return Task.CompletedTask;
            var packPath = Path.Combine(args.GameFolder, "Bundles", "blueprints-pack.bbp");
            var localizationPath = Path.Combine(args.GameFolder, "WH40KDH_Data", "StreamingAssets", "Localization", "enGB.json");
            if (!File.Exists(packPath) || !File.Exists(localizationPath)) {
                LocalizationCache = LocalizationCacheInfo.Inspect(null, null, false, timer.Elapsed,
                    "Dark Heresy blueprint pack or English localization is missing.");
                return Task.CompletedTask;
            }
            try {
                var storage = new W40KDHCatalogCache.Storage(args, packPath, localizationPath);
                if (!args.RebuildLocalizationCache && File.Exists(storage.FilePath)) {
                    args.ReportProgress?.Invoke(BlueprintLoadStage.ReadingLocalizationCache);
                    if (storage.Read() is { } cached) {
                        ApplyCache(entries, cached);
                        LocalizationCache = LocalizationCacheInfo.Inspect(storage.FilePath, cached.Names.Count, true, timer.Elapsed, null);
                        return Task.CompletedTask;
                    }
                }

                args.ReportProgress?.Invoke(BlueprintLoadStage.IndexingGameAssets);
                var names = IndexPack(entries, packPath, localizationPath);
                string warning = null;
                if (names.Count == 0) {
                    warning = "No Dark Heresy localized names were found. Using blueprint names.";
                }
                else if (storage.FilePath != null) {
                    args.ReportProgress?.Invoke(BlueprintLoadStage.WritingLocalizationCache);
                    warning = storage.Write(new W40KDHCatalogCache(names, _itemRules, Creation, Presets, Cases,
                        Decisions, Conversations, AlignmentThresholds, MarkRewards, _markDescriptions));
                }
                LocalizationCache = LocalizationCacheInfo.Inspect(storage.FilePath, names.Count, false, timer.Elapsed, warning);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidDataException) {
                LocalizationCache = LocalizationCacheInfo.Inspect(null, null, false, timer.Elapsed,
                    "Could not read Dark Heresy localization. Using available names.");
                Logger.Current.Warning($"Could not read the Dark Heresy blueprint pack: {exception.Message}");
            }
            return Task.CompletedTask;
        }

        private void ApplyCache(BlueprintMetadataEntry[] entries, W40KDHCatalogCache cache)
        {
            foreach (var entry in entries) {
                if (cache.Names.TryGetValue(entry.Guid, out string name)) {
                    SetName(entry, name);
                }
            }
            foreach (var (id, rules) in cache.Items) {
                _itemRules[id] = rules;
            }
            foreach (var (id, description) in cache.Descriptions) {
                _markDescriptions[id] = description;
            }
            Creation = cache.Creation;
            Presets = cache.Presets;
            Cases = cache.Cases;
            Conversations = cache.Conversations;
            Decisions = cache.Decisions;
            AlignmentThresholds = cache.Thresholds;
            MarkRewards = cache.Rewards;
        }

        private Dictionary<string, string> IndexPack(BlueprintMetadataEntry[] entries, string packPath, string localizationPath)
        {
            var names = new Dictionary<string, string>();
            void RecordName(BlueprintMetadataEntry entry, string name)
            {
                if (!string.IsNullOrWhiteSpace(name) && name != "hidden") {
                    names[entry.Guid] = name;
                    SetName(entry, name);
                }
            }

            var localization = ReadLocalization(localizationPath);
            using var stream = File.OpenRead(packPath);
            using var reader = new BinaryReader(stream);
            var count = reader.ReadInt32();
            if (count <= 0 || count > 250_000 || 4L + 20L * count > stream.Length) {
                throw new InvalidDataException("Invalid Dark Heresy blueprint index.");
            }

            var index = new Dictionary<Guid, uint>();
            for (var i = 0; i < count; i++) {
                var id = new Guid(reader.ReadBytes(16));
                var offset = reader.ReadUInt32();
                if (offset >= 4L + 20L * count && offset < stream.Length) index.TryAdd(id, offset);
            }
            var offsets = index.Values.Distinct().Order().Select(offset => (long)offset).Append(stream.Length).ToArray();
            var cases = new W40KDHCaseCatalogue(entries);
            var decisions = new W40KDHDecisions();
            var conversations = new W40KDHConversations();
            var story = entries.Where(entry => GetRuntimeType(entry) is
                "Kingmaker.Framework.DetectiveSystem.BlueprintCase" or "Kingmaker.Framework.DetectiveSystem.BlueprintCaseQuestion"
                or "Kingmaker.Framework.DetectiveSystem.BlueprintClue" or "Kingmaker.Framework.DetectiveSystem.BlueprintConclusion"
                or "Kingmaker.Framework.DetectiveSystem.BlueprintClueStudy"
                or "Kingmaker.Framework.DetectiveSystem.BlueprintClueAddendum" or "Kingmaker.Framework.DetectiveSystem.BlueprintCaseAnswer"
                or "Kingmaker.Blueprints.Area.BlueprintArea"
                or W40KDHCreationCatalogue.OriginType or W40KDHCreationCatalogue.SelectionType or W40KDHCreationCatalogue.CareerType
                or "Kingmaker.Blueprints.Quests.BlueprintQuest" or "Kingmaker.Blueprints.Quests.BlueprintQuestObjective"
                or W40KDHAlignment.RootType
                or "Kingmaker.DialogSystem.Blueprints.BlueprintDialog"
                or "Kingmaker.DialogSystem.Blueprints.BlueprintAnswersList"
                or "Kingmaker.DialogSystem.Blueprints.BlueprintAnswer" or "Kingmaker.DialogSystem.Blueprints.BlueprintCue");
            var candidates = AddableFeats.Concat(AddableItems).Concat(story)
                .Select(entry => (Entry: entry, Offset: index.GetValueOrDefault(Guid.ParseExact(entry.Guid, "N"))))
                .Where(candidate => candidate.Offset != 0).OrderBy(candidate => candidate.Offset);
            foreach (var (entry, offset) in candidates) {
                var end = offsets[Array.BinarySearch(offsets, (long)offset) + 1];
                if (end - offset is < 25 or > 65_536) continue;
                stream.Position = offset;
                var data = reader.ReadBytes((int)(end - offset)).AsSpan();
                if (data.Length < 25 || !data.EndsWith(Encoding.ASCII.GetBytes(entry.Guid))) continue;

                var type = GetRuntimeType(entry);
                if (W40KDHOwlItemWriter.GetItemType(type) != null && W40KDHItemRules.Read(data, type, this) is { } rules) {
                    _itemRules[entry.Guid] = rules;
                }
                if (type == W40KDHCreationCatalogue.CareerType) {
                    Creation.ReadCareer(entry.Guid, data);
                    continue;
                }
                if (type is W40KDHCreationCatalogue.OriginType or W40KDHCreationCatalogue.SelectionType or W40KDHOwlFeatureWriter.FeatureBlueprintType) {
                    Creation.Read(entry.Guid, type, data);
                    Creation.RegisterOrigin(entry);
                    if (type != W40KDHOwlFeatureWriter.FeatureBlueprintType) {
                        continue;
                    }
                }
                if (type is "Kingmaker.Blueprints.Quests.BlueprintQuest" or "Kingmaker.Blueprints.Quests.BlueprintQuestObjective") {
                    bool objective = type == "Kingmaker.Blueprints.Quests.BlueprintQuestObjective";
                    RecordName(entry, QuestTitle(data, localization, objective));
                    continue;
                }
                if (type == W40KDHAlignment.RootType) {
                    AlignmentThresholds = W40KDHAlignment.ReadThresholds(data, out var rewards);
                    MarkRewards = rewards;
                    continue;
                }
                if (type.StartsWith(W40KDHCaseCatalogue.Prefix, StringComparison.Ordinal)) {
                    var text = LocalizedFields(data, localization, skipEmpty: type == W40KDHCaseCatalogue.Prefix + "BlueprintClue");
                    RecordName(entry, text.FirstOrDefault());
                    cases.Read(entry.Guid, data, type is W40KDHCaseCatalogue.Prefix + "BlueprintCase"
                        or W40KDHCaseCatalogue.Prefix + "BlueprintClue" ? text.ElementAtOrDefault(1) : null);
                    continue;
                }
                if (type.StartsWith("Kingmaker.DialogSystem.Blueprints.", StringComparison.Ordinal)) {
                    conversations.Read(entry.Guid, data, this);
                }
                if (type == "Kingmaker.DialogSystem.Blueprints.BlueprintDialog") {
                    continue;
                }
                if (type == "Kingmaker.DialogSystem.Blueprints.BlueprintAnswersList") {
                    decisions.ReadList(entry.Guid, data, this);
                    continue;
                }
                if (type == "Kingmaker.DialogSystem.Blueprints.BlueprintAnswer") {
                    decisions.ReadAnswer(entry.Guid, data);
                }
                if (type is "Kingmaker.DialogSystem.Blueprints.BlueprintAnswer" or "Kingmaker.DialogSystem.Blueprints.BlueprintCue"
                    or "Kingmaker.Blueprints.Area.BlueprintArea") {
                    string label = LocalizedFields(data, localization).FirstOrDefault();
                    RecordName(entry, label);
                    cases.ReadSource(entry.Guid, label);
                    continue;
                }
                if (type == W40KDHOwlFeatureWriter.FeatureBlueprintType) {
                    Presets.Read(entry, data);
                    if (entry.Name?.StartsWith("AlignmentMarks_", StringComparison.Ordinal) == true) {
                        var text = LocalizedFields(data, localization, skipEmpty: true);
                        RecordName(entry, text.FirstOrDefault());
                        if (text.Count == 2) {
                            _markDescriptions[entry.Guid] = W40KDHMarkReward.Describe(text[1]);
                        }
                        continue;
                    }
                }
                var name = IsComponentless(data) ? ReadComponentlessName(data, localization) : null;
                // Sanctic includes a separate name and description for its granted shield.
                if (entry.Name == "Sanctic_Base_Feature") {
                    name = "Sanctic";
                }
                RecordName(entry, name ?? ReadLocalizedName(data[25..], localization));
            }
            Cases = cases;
            Decisions = decisions;
            Conversations = conversations;
            return names;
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

        private static string QuestTitle(ReadOnlySpan<byte> data, Localization localization, bool objective)
        {
            if (objective) {
                // Prerequisite references precede the objective title.
                if (!IsComponentless(data) || data.Length < 35 || data[25] != 0) {
                    return null;
                }
                int count = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(data[26..]);
                if (count < 0 || count > (data.Length - 35) / 33) {
                    return null;
                }
                for (int i = 0; i < count; i++) {
                    if (data[30 + i * 33] != 32) {
                        return null;
                    }
                }
                return ReadLocalizedString(data[(34 + count * 33)..], localization);
            }

            // Quest components vary. The adjacent description and title keys
            // follow the component list, in that order.
            for (int i = 26; i + 74 <= data.Length; i++) {
                if (data[i - 1] == 0 && data[i] == 36 && data[i + 37] == 36
                    && ReadLocalizedString(data[i..], localization) != null) {
                    return ReadLocalizedString(data[(i + 37)..], localization);
                }
            }
            return null;
        }

        private static string ReadComponentlessName(ReadOnlySpan<byte> data, Localization localization)
        {
            // The empty Comment is followed by the m_DisplayName localization key.
            return data.Length > 62 && data[25] == 0
                ? ReadLocalizedString(data[26..], localization) : null;
        }

        private static List<string> LocalizedFields(ReadOnlySpan<byte> data, Localization localization, bool skipEmpty = false)
        {
            var fields = new List<string>();
            for (int i = 25; i + 37 <= data.Length && fields.Count < 2; i++) {
                if (data[i] == 36 && data[i + 9] == '-' && data[i + 14] == '-'
                    && data[i + 19] == '-' && data[i + 24] == '-') {
                    string text = ReadLocalizedString(data[i..], localization);
                    text = text?.Replace("{n}", "").Replace("{/n}", "").Trim();
                    if (!skipEmpty || text.HasValue()) {
                        fields.Add(text);
                    }
                    i += 36;
                }
            }
            return fields;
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
