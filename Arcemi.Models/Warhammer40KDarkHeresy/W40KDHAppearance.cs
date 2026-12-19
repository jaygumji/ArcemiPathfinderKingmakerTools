using Newtonsoft.Json.Linq;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using static Arcemi.Models.GameDataModels;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHAppearance : IGameUnitPortraitModel
    {
        internal const string PortraitType = "Kingmaker.Blueprints.BlueprintPortrait";
        internal const string BodyType = "Kingmaker.UnitLogic.Levelup.CharGen.BlueprintRaceVisualPreset";
        internal const string VoiceType = "Kingmaker.Visual.Sound.BlueprintUnitAsksList";
        private const string PortraitKey = "m_Portrait";
        private const string VoiceKey = "CustomAsks";
        private const string BodyKey = "RacePreset";
        private const string ModelGenderKey = "Gender";
        private const string GenderKey = "CustomGender";
        private static readonly (string Key, string Label)[] Visibility = [
            ("m_ShowHelmet", "Show helmet"), ("m_ShowArmor", "Show armour"), ("m_ShowBackpack", "Show backpack"),
            ("m_ShowCloak", "Show cloak"), ("m_ShowGloves", "Show gloves"), ("m_ShowBoots", "Show boots"),
            ("m_ShowHelmAboveAll", "Show helmet above other headwear")
        ];

        private readonly IGameResourcesProvider _resources;
        private readonly string _originalPortrait;
        private JValue _headerPortrait;
        private readonly HashSet<string> _portraits;
        private readonly Dictionary<string, string> _edits = new();
        private int _revision;
        private int _saved;

        internal W40KDHAppearance(W40KDHParsedUnitStats unit, IGameResourcesProvider resources, HeaderModel header,
            byte[] bytes, IReadOnlyDictionary<string, OwlWritableType> types, Dictionary<uint, List<int>> references)
        {
            _resources = resources;
            _originalPortrait = unit.PortraitBlueprint;
            if (!_originalPortrait.HasValue() && unit.UnitBlueprint.HasValue()
                && resources.Mappings.Characters.TryGetValue(unit.UnitBlueprint, out var mapping)) {
                _originalPortrait = mapping.Portrait;
            }
            if (references == null) {
                return;
            }

            var fields = new List<IGameData>();
            if (resources.Blueprints is W40KDHBlueprintProvider provider) {
                if (_originalPortrait.HasValue() && Payload("m_CustomPortrait") is [0]
                    && types?.ContainsKey(PortraitType) == true
                    && (Payload(PortraitKey) is [0] || ReadBlueprint(PortraitKey, PortraitType) == _originalPortrait)) {
                    if ((unit.IsMainCharacter || unit.IsInParty) && header.GetAccessor().UnderlyingObject["PartyPortraits"] is JArray portraits) {
                        var matches = portraits.OfType<JObject>().Where(p => p["m_IsMainCharacter"]?.Type == JTokenType.Boolean
                            && (bool)p["m_IsMainCharacter"] == unit.IsMainCharacter && p["m_Data"]?.Type == JTokenType.Null
                            && p["m_Blueprint"]?.Type == JTokenType.String && (string)p["m_Blueprint"] == _originalPortrait).ToArray();
                        if (matches.Length == 1) {
                            _headerPortrait = (JValue)matches[0]["m_Blueprint"];
                        }
                    }
                    if (_headerPortrait != null || (!unit.IsMainCharacter && !unit.IsInParty)) {
                        _portraits = provider.Portraits;
                    }
                }
                if (unit.IsMainCharacter && Payload("OverrideAsks") is [0]) {
                    AddBlueprint("Voice", VoiceKey, VoiceType, provider.Voices);
                }
                AddBlueprint("Body preset", BodyKey, BodyType, provider.BodyPresets);
            }

            AddGender(GenderKey, "Gender", unit.CustomGender);
            if (unit.ModelGender.HasValue()) {
                AddGender(ModelGenderKey, "3D model gender", unit.ModelGender);
                fields.Add(Message("Description, model and voice are independent. Hair and equipment may fit differently on another model."));
            }

            void AddGender(string key, string label, string gender)
            {
                if (gender is "Female" or "Male" && Payload(key).SequenceEqual(EncodeGender(key, gender))) {
                    fields.Add(Options(label, new[] { "Female", "Male" }, this, a => a.Get(key, gender),
                        (a, value) => {
                            if (value is "Female" or "Male") {
                                a.Change(key, gender, value);
                            }
                        }));
                }
                else if (gender.HasValue()) {
                    fields.Add(Text(label, unit, _ => gender));
                }
            }

            foreach (var (key, label) in Visibility) {
                if (Payload(key) is [11, 0, byte flag] && flag <= 1) {
                    var initial = flag == 1 ? "1" : "0";
                    fields.Add(Boolean(label, this, a => a.Get(key, initial) == "1",
                        (a, value) => a.Change(key, initial, value ? "1" : "0"), GameDataSize.Medium));
                }
            }
            if (fields.Count > 0) {
                Sections = [GameDataModels.Object("Appearance", fields)];
            }

            void AddBlueprint(string label, string key, string type, DataOption[] options)
            {
                if (ReadBlueprint(key, type) is string current && options.Any(v => v.Id == current)) {
                    fields.Add(Options(label, options, this, a => a.Get(key, current),
                        (a, value) => {
                            if (options.Any(v => v.Id == value)) {
                                a.Change(key, current, value);
                            }
                        }));
                }
            }

            ReadOnlySpan<byte> Payload(string key) => unit.AppearanceFields.TryGetValue(key, out var location)
                ? bytes.AsSpan(location.Field.PayloadOffset, location.Field.Length) : default;

            string ReadBlueprint(string key, string type)
            {
                var field = Payload(key);
                if (types == null || !types.TryGetValue(type, out var schema) || field.Length != 45 || field[0] != 2
                    || BinaryPrimitives.ReadUInt16LittleEndian(field[5..]) != schema.Id || field[7] != schema.FieldIds[0]
                    || field[8..13] is not [36, 12, 0, 1, 32]
                    || references.ContainsKey(BinaryPrimitives.ReadUInt32LittleEndian(field[1..]))) {
                    return null;
                }
                string id = Encoding.ASCII.GetString(field[13..]);
                return Guid.TryParseExact(id, "N", out _) ? id : null;
            }
        }

        public IReadOnlyList<IGameDataObject> Sections { get; } = [];
        public bool IsSupported => Blueprint.HasValue();
        public bool CanSet => _portraits is { Count: > 0 };
        public string Blueprint => Get(PortraitKey, _originalPortrait);
        public string Path => _resources.AppData is null ? null : _resources.GetPortraitsUri(Blueprint);
        public bool CanSelect(Portrait portrait) => CanSet && portrait is { IsCustom: false } && _portraits.Contains(portrait.Key);

        internal void AttachPortrait(JValue portrait) => _headerPortrait = portrait;

        public void Set(Portrait portrait)
        {
            if (!CanSelect(portrait)) {
                throw new NotSupportedException("Select a built-in Dark Heresy portrait.");
            }
            Change(PortraitKey, _originalPortrait, portrait.Key);
            if (_headerPortrait != null) {
                _headerPortrait.Value = Blueprint;
            }
        }

        private string Get(string key, string original) => _edits.GetValueOrDefault(key, original);

        private void Change(string key, string original, string value)
        {
            if (value == Get(key, original)) {
                return;
            }
            if (value == original) {
                _edits.Remove(key);
            }
            else {
                _edits[key] = value;
            }
            _revision++;
        }

        internal void Restore()
        {
            if (_edits.Count == 0) {
                return;
            }
            _edits.Clear();
            if (_headerPortrait != null) {
                _headerPortrait.Value = _originalPortrait;
            }
            _revision++;
        }

        internal bool HasChanged => _saved != _revision;
        internal void AcceptChanges() => _saved = _revision;

        // OWL v3 nullable enum, named encoding, present value, UTF-8 length and name.
        private static byte[] EncodeGender(string key, string value) => key == ModelGenderKey
            ? [13, 0, 0, (byte)value.Length, .. Encoding.UTF8.GetBytes(value)]
            : [13, 128, 0, 1, (byte)value.Length, .. Encoding.UTF8.GetBytes(value)];

        internal static byte[] Apply(byte[] bytes, Dictionary<W40KDHParsedUnitStats, W40KDHAppearance> appearances)
        {
            var pending = appearances.Where(pair => pair.Value._edits.Count > 0).ToArray();
            if (pending.Length == 0) {
                return bytes;
            }
            // Names, equipment and progression edits may have moved the unit parts.
            var party = W40KDHOwlTraversal.ReadParty(bytes);
            W40KDHOwlObjectWriter writer = null;
            var changes = new List<(OwlPartField Field, byte[] Value)>();
            var expected = new List<(string Unit, string Key, byte[] Value)>();
            foreach (var (unit, appearance) in pending) {
                var current = party.Units.Single(u => u.EntityId == unit.EntityId);
                foreach (var (key, value) in appearance._edits) {
                    var location = current.AppearanceFields[key];
                    byte[] payload;
                    if (key is PortraitKey or VoiceKey or BodyKey) {
                        if (location.Field.Length == 45) {
                            // Keep the existing object ID and type when changing a direct blueprint.
                            payload = bytes.AsSpan(location.Field.PayloadOffset, location.Field.Length).ToArray();
                            Encoding.ASCII.GetBytes(value, payload.AsSpan(13));
                        }
                        else if (key == PortraitKey && location.Field.Length == 1 && bytes[location.Field.PayloadOffset] == 0) {
                            writer ??= new W40KDHOwlObjectWriter(party.WritableFeatureTypes, bytes);
                            payload = writer.Object(PortraitType, W40KDHOwlWriter.EncodeString(value));
                        }
                        else {
                            throw new InvalidDataException("Unexpected appearance blueprint layout.");
                        }
                    }
                    else {
                        payload = key is GenderKey or ModelGenderKey ? EncodeGender(key, value) : [11, 0, (byte)(value == "1" ? 1 : 0)];
                    }
                    changes.Add((location, payload));
                    expected.Add((unit.EntityId, key, payload));
                }
            }
            var result = W40KDHOwlNameWriter.WriteFields(bytes, party.Scene, changes);
            var reopened = W40KDHOwlTraversal.ReadParty(result);
            foreach (var (id, key, value) in expected) {
                var unit = reopened.Units.Single(u => u.EntityId == id);
                var field = unit.AppearanceFields[key].Field;
                var edits = pending.Single(pair => pair.Key.EntityId == id).Value._edits;
                if (!result.AsSpan(field.PayloadOffset, field.Length).SequenceEqual(value)
                    || key == PortraitKey && unit.PortraitBlueprint != edits[key]
                    || key == VoiceKey && unit.CustomVoice != edits[key]
                    || key == BodyKey && unit.BodyPreset != edits[key]
                    || key == ModelGenderKey && unit.ModelGender != edits[key]
                    || key == GenderKey && unit.CustomGender != edits[key]) {
                    throw new InvalidDataException("Character appearance did not round-trip.");
                }
            }
            return result;
        }
    }
}
