using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using static Arcemi.Models.GameDataModels;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHRoster
    {
        private readonly W40KDHPartyList _original;
        private readonly List<string> _squad;
        private readonly Dictionary<string, W40KDHParsedUnitStats> _members;
        private readonly HashSet<string> _fixed = new();
        private readonly HashSet<string> _recruited = new();
        private readonly Dictionary<string, JObject> _portraits = new();
        private readonly JArray _header;
        private readonly W40KDHPartyDocument _party;
        private readonly bool _spawn;
        private int _nextHeaderId;
        private int _revision;
        private int _saved;

        internal static W40KDHRoster Create(W40KDHPlayerDocument player, W40KDHPartyDocument party,
            HeaderModel header, byte[] bytes)
        {
            if (player.Data.Squad is not { } list || header.GetAccessor().UnderlyingObject["PartyPortraits"] is not JArray portraits
                || portraits.Count != list.Ids.Length || portraits.Any(p => p is not JObject)) {
                return null;
            }
            var units = party.Data.Units.Where(u => u.IsMainCharacter || u.IsCompanion || u.CompanionState == "ExCompanion").ToArray();
            if (units.Any(u => !Guid.TryParseExact(u.EntityId, "N", out _)) || units.DistinctBy(u => u.EntityId).Count() != units.Length
                || !units.Any(u => u.IsMainCharacter && u.EntityId == list.Ids[0])
                || !units.Where(u => u.IsInParty).Select(u => u.EntityId).ToHashSet().SetEquals(list.Ids)) {
                return null;
            }
            var members = units.ToDictionary(u => u.EntityId);
            for (int i = 0; i < list.Ids.Length; i++) {
                var unit = members[list.Ids[i]];
                var row = portraits[i];
                if (row["m_IsMainCharacter"]?.Type != JTokenType.Boolean || (bool)row["m_IsMainCharacter"] != unit.IsMainCharacter
                    || row["m_Data"]?.Type != JTokenType.Null || row["m_Blueprint"]?.Type != JTokenType.String
                    || (string)row["m_Blueprint"] != party.GetAppearance(unit).Blueprint) {
                    return null;
                }
            }
            var references = W40KDHOwlWriter.IndexReferences(bytes, player.Data.Scene);
            var roster = new W40KDHRoster(list, members, portraits, party);
            string playerFaction = members[list.Ids[0]].Faction;
            foreach (var unit in units) {
                if (unit.IsMainCharacter || unit.PartyLocked || unit.CompanionField == null || unit.InGame == null
                    || unit.CompanionState == "InPartyDetached"
                    || unit.CompanionState == "ExCompanion" && (unit.FormerCompanionState != "InReserve"
                        || !playerFaction.HasValue() || unit.Faction != playerFaction)
                    || list.IsReferenced(bytes, unit.EntityId, references)) {
                    roster._fixed.Add(unit.EntityId);
                }
            }
            return roster;
        }

        private W40KDHRoster(W40KDHPartyList list, Dictionary<string, W40KDHParsedUnitStats> members, JArray portraits,
            W40KDHPartyDocument party)
        {
            _party = party;
            _original = list;
            _squad = list.Ids.ToList();
            _members = members;
            _header = portraits;
            _nextHeaderId = ((JContainer)portraits.Root).DescendantsAndSelf().OfType<JProperty>()
                .Where(property => property.Name == "$id")
                .Select(property => int.TryParse((string)property.Value, out int id) ? id : 0)
                .DefaultIfEmpty().Max();
            _spawn = _squad.Skip(1).Any(id => members[id].InGame?.Value == true);
            for (int i = 0; i < list.Ids.Length; i++) {
                _portraits.Add(list.Ids[i], (JObject)portraits[i]);
            }
        }

        internal bool HasChanges => _revision != _saved;
        internal void AcceptChanges() => _saved = _revision;
        internal IReadOnlyList<string> Squad => _squad;
        internal int CharacterCount => _members.Values.Count(u => State(u) != "ExCompanion");

        internal string State(W40KDHParsedUnitStats unit)
        {
            if (_squad.Contains(unit.EntityId)) {
                return "InParty";
            }
            return unit.IsInParty || _recruited.Contains(unit.EntityId) ? "Remote" : unit.CompanionState;
        }

        private string Name(W40KDHParsedUnitStats unit)
        {
            var name = _party.GetName(unit, null).CustomName;
            if (name.HasValue()) {
                return name;
            }
            var resources = GameDefinition.Warhammer40K_DarkHeresy.Resources;
            return unit.UnitBlueprint.HasValue() ? resources.GetCharacterName(unit.UnitBlueprint).OrIfEmpty(unit.UnitBlueprint) : unit.EntityId;
        }

        private IReadOnlyList<DataOption> OptionsFor(W40KDHParsedUnitStats unit)
        {
            string id = unit.EntityId;
            var options = new List<DataOption>();
            if (_fixed.Contains(id)) {
                string reason = unit.PartyLocked ? "Party locked" : unit.CompanionState == "InPartyDetached" ? "Detached"
                    : unit.CompanionState == "ExCompanion" ? $"Former · {unit.FormerCompanionState}" : "Read-only";
                return [new(State(unit), reason)];
            }
            if (unit.CompanionState == "ExCompanion") {
                options.Add(new("ExCompanion", "Former · in reserve"));
            }
            options.Add(new("Remote", "Recruited · reserve"));
            if (_squad.Contains(id)) {
                options.Add(new("InParty", "Active squad"));
            }
            else if (_party.GetAppearance(unit).Blueprint.HasValue()) {
                if (_squad.Count < Math.Max(6, _original.Ids.Length)) {
                    options.Add(new("InParty", "Join squad"));
                }
                foreach (string target in _squad.Where(other => !_fixed.Contains(other))) {
                    options.Add(new("swap:" + target, "Replace " + Name(_members[target])));
                }
            }
            return options;
        }

        internal event Action Changed;

        private void Change(W40KDHParsedUnitStats unit, string value)
        {
            if (value == State(unit) || !OptionsFor(unit).Any(option => option.Id == value)) {
                return;
            }
            string id = unit.EntityId;
            if (value.StartsWith("swap:", StringComparison.Ordinal)) {
                _squad[_squad.IndexOf(value[5..])] = id;
            }
            else if (value == "InParty") {
                _squad.Add(id);
            }
            else {
                _squad.Remove(id);
            }
            if (unit.CompanionState == "ExCompanion") {
                if (value == "ExCompanion") {
                    _recruited.Remove(id);
                }
                else {
                    _recruited.Add(id);
                }
            }
            UpdateHeader();
            Changed?.Invoke();
        }

        private void UpdateHeader()
        {
            // Reuse the original JSON objects so portrait edits still target the right character after a swap.
            _header.RemoveAll();
            foreach (string id in _squad) {
                if (!_portraits.TryGetValue(id, out var row)) {
                    row = new JObject {
                        ["$id"] = (++_nextHeaderId).ToString(CultureInfo.InvariantCulture),
                        ["m_Blueprint"] = _party.GetAppearance(_members[id]).Blueprint,
                        ["m_Data"] = null,
                        ["m_IsMainCharacter"] = false
                    };
                    _portraits.Add(id, row);
                    _party.GetAppearance(_members[id]).AttachPortrait((JValue)row["m_Blueprint"]);
                }
                _header.Add(row);
            }
            _revision++;
        }

        private string Slot(W40KDHParsedUnitStats unit)
        {
            int index = _squad.IndexOf(unit.EntityId);
            return index < 0 ? "—" : (index + 1).ToString(CultureInfo.InvariantCulture);
        }

        public GameDataDisclosure View()
        {
            var rows = _members.Values.Where(u => !u.IsMainCharacter)
                .OrderBy(u => u.IsInParty ? _squad.IndexOf(u.EntityId) : int.MaxValue)
                .Select(unit => GameDataModels.Object(Name(unit), [
                    Text("Slot", unit, Slot,
                        size: GameDataSize.Small),
                    new RosterChoice(this, unit)
                ]));
            return new GameDataDisclosure("Companion roster", GameDataModels.Object([
                Message("The player stays in slot 1. Replacing a companion moves them to the recruited reserve. The default squad limit is six. Story events can change that limit."),
                Message("Experimental. Recruitment events, quest choices, XP and positions stay unchanged. Former companions may be missing story state or appear in an unexpected location. Save and reopen to refresh character editors.", GameDataMessageType.Warning),
                RowList(new GameModelCollection<IGameDataObject>(rows))
            ]));
        }

        private sealed class RosterChoice(W40KDHRoster roster, W40KDHParsedUnitStats unit) : IGameDataOptions
        {
            public string Label => "Membership";
            public GameDataSize Size => GameDataSize.Large;
            public bool IsReadOnly => roster._fixed.Contains(unit.EntityId);
            public bool RefreshOnChange => true;
            public IReadOnlyList<DataOption> Options => roster.OptionsFor(unit);
            public string Value { get => roster.State(unit); set => roster.Change(unit, value); }
        }

        public byte[] Apply(byte[] bytes)
        {
            var changed = _members.Values.Where(u => u.CompanionState != State(u)).ToArray();
            if (changed.Length == 0) {
                return bytes;
            }
            var party = W40KDHOwlTraversal.ReadParty(bytes);
            var replacements = new List<(OwlPartField Field, byte[] Value)>();
            foreach (var unit in changed) {
                var current = party.Units.Single(u => u.EntityId == unit.EntityId);
                if (current.CompanionField == null || current.PartyLocked || current.CompanionState != unit.CompanionState
                    || current.InGame is not { } active) {
                    throw new InvalidDataException("A saved companion changed before the roster could be written.");
                }
                bytes[active.Offset] = (byte)(State(unit) == "InParty" && _spawn ? 1 : 0);
                replacements.Add((current.CompanionField, W40KDHPartyList.EncodeState(State(unit))));
            }
            var result = W40KDHOwlNameWriter.WriteFields(bytes, party.Scene, replacements);
            var verified = W40KDHOwlTraversal.ReadParty(result);
            foreach (var unit in _members.Values) {
                var current = verified.Units.Single(u => u.EntityId == unit.EntityId);
                bool? active = unit.CompanionState == State(unit) ? unit.InGame?.Value : State(unit) == "InParty" && _spawn;
                if (current.CompanionState != State(unit) || current.FormerCompanionState != unit.FormerCompanionState
                    || current.InGame?.Value != active) {
                    throw new InvalidDataException("Companion membership did not round-trip.");
                }
            }
            return result;
        }
    }
}
