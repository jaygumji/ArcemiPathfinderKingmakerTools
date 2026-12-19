using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Arcemi.Models.GameDataModels;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHDifficulty
    {
        private static readonly SaveEntry<byte[]> Entry = new("settings.json", SaveGameFile.ReadBytes);
        private const string Prefix = "settings.difficulty.";
        private const string Preset = Prefix + "game-difficulty";
        private static readonly string[] Presets = ["Story", "Casual", "Normal", "Daring", "Core", "Hard", "Unfair", "Custom"];
        private static readonly string[] EnemyOptions = ["Story", "Normal", "Daring", "Hard", "Unfair"];
        // Steam playtest 23665898, sharedassets0.assets DifficultyPresetAsset values.
        // SetValues leaves OnlyOneSave alone. Both enemy options use the same tier in these assets.
        private sealed record Values(bool Respec, string Capacity, string Enemy, int Skill = 0, int Movement = 0,
            int Dodge = 0, int EnemySkill = 0, int PartyGain = 0, int PartyLoss = 0, int EnemyGain = 0, int EnemyLoss = 0);

        private static readonly Dictionary<string, Values> Templates = new() {
            ["Story"] = new(true, "Reduced", "Story", Skill: 30, Dodge: -15, EnemySkill: -30,
                PartyGain: 1, PartyLoss: 1, EnemyGain: -2, EnemyLoss: -1),
            ["Casual"] = new(true, "Reduced", "Story"),
            ["Normal"] = new(true, "Standard", "Normal", Skill: 10, EnemySkill: -15, PartyLoss: 1, EnemyGain: -1),
            ["Daring"] = new(false, "Standard", "Daring"),
            ["Core"] = new(false, "Enlarged", "Daring"),
            ["Hard"] = new(false, "Enlarged", "Hard", Skill: -10, Dodge: 10, EnemySkill: 15,
                PartyGain: -1, PartyLoss: -1, EnemyGain: 1, EnemyLoss: 1),
            ["Unfair"] = new(false, "Enlarged", "Unfair", Movement: 3)
        };

        private readonly byte[] _original;
        private readonly JsonObject _root;
        private readonly JsonObject _settings;
        private readonly Dictionary<string, JsonNode> _overrides = new();
        private readonly Dictionary<string, JsonNode> _baseline = new();
        private string _selected;
        private byte[] _saved;
        private byte[] _staged;

        internal static W40KDHDifficulty Read(SaveGameFile archive) =>
            archive.Contains(Entry) ? Parse(archive.Read(Entry)) : null;

        internal static W40KDHDifficulty Parse(byte[] bytes)
        {
            try {
                var json = bytes.AsSpan();
                if (json.StartsWith(System.Text.Encoding.UTF8.Preamble)) {
                    json = json[3..];
                }
                var options = new JsonDocumentOptions { AllowDuplicateProperties = false };
                if (JsonNode.Parse(json, documentOptions: options) is JsonObject root && root["List"] is JsonObject list
                    && list[Preset] is JsonValue preset && preset.TryGetValue<string>(out string name) && Presets.Contains(name)) {
                    return new W40KDHDifficulty(bytes, root, list, name);
                }
            }
            catch (JsonException) {
                // Optional settings must not prevent opening the rest of the save.
            }
            return null;
        }

        private W40KDHDifficulty(byte[] bytes, JsonObject root, JsonObject settings, string preset)
        {
            _saved = _original = bytes;
            _root = root;
            _settings = settings;
            var fields = new List<IGameData>();
            if (settings[Prefix + "only-one-save"] is JsonValue mode && mode.TryGetValue<bool>(out bool single)) {
                fields.Add(Boolean("Only one save", single, value => value, size: GameDataSize.Medium));
            }
            if (settings[Prefix + "respec-allowed"] is JsonValue flag && flag.TryGetValue<bool>(out _)) {
                fields.Add(Boolean("Respec allowed", Prefix + "respec-allowed", Get<bool>, (key, value) => Set(key, value), GameDataSize.Medium, refreshOnChange: true));
            }
            AddOptions("combat-encounters-capacity", "Encounter size", ["Reduced", "Standard", "Enlarged"]);
            AddOptions("enemy-durability", "Enemy durability", EnemyOptions);
            AddOptions("enemy-damage", "Enemy damage", EnemyOptions);
            AddInteger("skill-check-modifier", "Skill check modifier");
            AddInteger("enemy-movement-points", "Enemy movement points");
            AddInteger("enemy-skill-modifier", "Enemy skill modifier");
            AddInteger("enemy-damage-modifier", "Enemy damage modifier");
            AddInteger("party-damage-modifier", "Party damage modifier");
            AddInteger("enemy-dodge-modifier", "Enemy dodge modifier");
            AddInteger("party-positive-morale-change-modifier", "Party morale gain modifier");
            AddInteger("party-negative-morale-change-modifier", "Party morale loss modifier");
            AddInteger("party-resolve-modifier", "Party resolve modifier");
            AddInteger("enemy-positive-morale-change-modifier", "Enemy morale gain modifier");
            AddInteger("enemy-negative-morale-change-modifier", "Enemy morale loss modifier");
            if (fields.OfType<IGameDataValue>().Count(f => !f.IsReadOnly) == 15) {
                var options = Presets.Select(name => new DataOption(name, name == "Core" ? "Core (saves as Custom)" : name)).ToArray();
                fields.Insert(0, Options("Difficulty preset", options, this, d => d.CurrentPreset,
                    (d, value) => d.Apply(value), GameDataSize.Medium, refreshOnChange: true));
                fields.Insert(0, Message($"Original preset · {preset}. Selecting a preset replaces the settings below. Individual changes select Custom. The lowest recorded difficulty stays unchanged."));
            }
            else {
                fields.Insert(0, Message($"Original preset · {preset}. Some settings are missing or unsupported. Individual changes select Custom."));
            }
            View = new GameDataDisclosure("Difficulty settings", GameDataModels.Object(fields));

            void AddInteger(string suffix, string label)
            {
                string key = Prefix + suffix;
                if (settings[key] is JsonValue number && number.TryGetValue<int>(out _)) {
                    fields.Add(Integer(label, key, Get<int>, (k, value) => Set(k, value), int.MinValue, int.MaxValue, refreshOnChange: true));
                }
            }

            void AddOptions(string suffix, string label, string[] options)
            {
                string key = Prefix + suffix;
                if (settings[key] is JsonValue option && option.TryGetValue<string>(out string current) && options.Contains(current)) {
                    fields.Add(Options(label, options, key, Get<string>, (k, value) => {
                        if (options.Contains(value)) {
                            Set(k, value);
                        }
                    }, GameDataSize.Medium, refreshOnChange: true));
                }
            }
        }

        public GameDataDisclosure View { get; }

        private string CurrentPreset => _overrides.Count == 0 ? _selected ?? _settings[Preset].GetValue<string>() : "Custom";

        private void Apply(string name)
        {
            if (name == "Custom") {
                _selected = name;
                return;
            }
            if (name == null || !Templates.TryGetValue(name, out var values)) {
                return;
            }
            // ApplyCurrentDifficultyPreset converts Core to Custom before applying named presets.
            _selected = name == "Core" ? "Custom" : name;
            _overrides.Clear();
            _baseline[Prefix + "respec-allowed"] = values.Respec;
            _baseline[Prefix + "combat-encounters-capacity"] = values.Capacity;
            _baseline[Prefix + "enemy-durability"] = values.Enemy;
            _baseline[Prefix + "enemy-damage"] = values.Enemy;
            _baseline[Prefix + "skill-check-modifier"] = values.Skill;
            _baseline[Prefix + "enemy-movement-points"] = values.Movement;
            _baseline[Prefix + "enemy-dodge-modifier"] = values.Dodge;
            _baseline[Prefix + "enemy-skill-modifier"] = values.EnemySkill;
            _baseline[Prefix + "party-positive-morale-change-modifier"] = values.PartyGain;
            _baseline[Prefix + "party-negative-morale-change-modifier"] = values.PartyLoss;
            _baseline[Prefix + "enemy-positive-morale-change-modifier"] = values.EnemyGain;
            _baseline[Prefix + "enemy-negative-morale-change-modifier"] = values.EnemyLoss;
            _baseline[Prefix + "enemy-damage-modifier"] = 0;
            _baseline[Prefix + "party-damage-modifier"] = 0;
            _baseline[Prefix + "party-resolve-modifier"] = 0;
        }

        private JsonNode Baseline(string key) => _baseline.GetValueOrDefault(key) ?? _settings[key];
        private T Get<T>(string key) => (_overrides.GetValueOrDefault(key) ?? Baseline(key)).GetValue<T>();

        private void Set(string key, JsonNode value)
        {
            if (JsonNode.DeepEquals(Baseline(key), value)) {
                _overrides.Remove(key);
            }
            else {
                _overrides[key] = value;
            }
        }

        private byte[] Serialize()
        {
            if (_overrides.Count == 0 && CurrentPreset == _settings[Preset].GetValue<string>()
                && _baseline.All(pair => JsonNode.DeepEquals(pair.Value, _settings[pair.Key]))) {
                return _original;
            }
            var copy = _root.DeepClone();
            var list = copy["List"];
            list[Preset] = CurrentPreset;
            foreach (var (key, value) in _baseline) {
                list[key] = value.DeepClone();
            }
            foreach (var (key, value) in _overrides) {
                list[key] = value.DeepClone();
            }
            return JsonSerializer.SerializeToUtf8Bytes(copy);
        }

        public void StageChanges(Dictionary<string, byte[]> changes)
        {
            _staged = Serialize();
            if (!_saved.AsSpan().SequenceEqual(_staged)) {
                changes.Add(Entry.Name, _staged);
            }
        }

        public void AcceptChanges() => _saved = _staged;
    }
}
