using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    public sealed class W40KDHGameAccessor : IGameAccessor, IComparableSave
    {
        internal W40KDHPlayerDocument Player { get; }
        internal W40KDHPartyDocument OwlParty { get; }

        internal static bool IsOwlSave(SaveGameFile archive, HeaderModel header, bool hasJsonLayout) =>
            archive.Contains(W40KDHPartyDocument.PartyEntry)
            || archive.Contains(W40KDHPlayerDocument.PlayerEntry)
            || (!hasJsonLayout && string.Equals(header.GetAccessor().Value<string>("Format"), "OwlPack", StringComparison.OrdinalIgnoreCase));

        internal static W40KDHGameAccessor Open(SaveGameFile archive, HeaderModel header)
        {
            var party = new W40KDHPartyDocument(archive, header);
            var player = archive.Contains(W40KDHPlayerDocument.PlayerEntry) ? new W40KDHPlayerDocument(archive, party, header) : null;
            return new W40KDHGameAccessor(header, party, player);
        }

        private W40KDHGameAccessor(HeaderModel header, W40KDHPartyDocument party, W40KDHPlayerDocument player)
        {
            Player = player;
            OwlParty = party;
            Snapshot = player == null ? null : W40KDHSaveSnapshot.Create(player.Data, party.Data, Definition.Resources);
            SharedInventory = party.Inventory;
            Management = new W40KDHManagementModel(player, party.Data, Definition.Resources);
            State = new W40KDHGameStateModel(player?.Data, party.Data, Definition.Resources, player?.Flags, player?.Etudes, player?.Roster, player?.Progress);
            SharedStash = player?.Inventory ?? new W40KDHInventoryModel("Shared stash", null, Definition.Resources, writable: false);
            var units = party.Data.Units;
            OperationEvents = new GameOperationEvents(this);
            if (units.Count(x => x.IsMainCharacter) != 1) {
                throw new InvalidDataException("The OWL v3 party does not identify exactly one main character.");
            }

            Party = new W40KDHGamePartyModel(units, player);
            Characters = new GameModelCollection<IGameUnitModel>(
                units.Select(unit => (IGameUnitModel)new W40KDHGameUnitModel(this, unit, party.GetProgression(unit), party.GetAdvancements(unit), party.GetName(unit, header.PlayerCharacterName), party.GetTalents(unit))).ToArray(),
                GameModelCollectionWriter<IGameUnitModel>.ReadOnly);
            MainCharacter = Characters.Single(unit => unit.Type == UnitEntityType.Player);
        }

        public SaveSnapshot Snapshot { get; }
        public GameDefinition Definition => GameDefinition.Warhammer40K_DarkHeresy;
        public string MainCharacterId
        {
            get => MainCharacter.UniqueId;
            set => throw new NotSupportedException();
        }

        public IGamePartyModel Party { get; }
        public IGameUnitModel MainCharacter { get; }
        public IGameModelCollection<IGameUnitModel> Characters { get; }
        public IGameInventoryModel SharedInventory { get; }
        public IGameInventoryModel SharedStash { get; }
        public IGameManagementModel Management { get; }
        public IGameStateModel State { get; }
        public IGameOperationEvents OperationEvents { get; }

        public IGameUnitModel GetOwnerOf(IGameUnitModel unit) => null;
        public void SetMainCharacter(IGameUnitModel unit) => throw new NotSupportedException();
    }

    internal class W40KDHGamePartyModel : IGamePartyModel
    {
        public W40KDHGamePartyModel(IReadOnlyList<W40KDHParsedUnitStats> characters, W40KDHPlayerDocument player)
        {
            IsSupported = true;
            var entries = new List<IGameData> {
                GameDataModels.Integer("Characters", characters, units => player?.Roster?.CharacterCount ?? units.Count(unit => unit.IsMainCharacter || unit.IsCompanion)),
                GameDataModels.Integer("Current squad", characters, units => player?.Roster?.Squad.Count ?? units.Count(unit => unit.IsMainCharacter || unit.IsInParty))
            };
            if (player?.Roster != null) {
                entries.Add(player.Roster.View());
            }
            if (player?.Data.Money is long) {
                entries.Add(GameDataModels.Text("Money", player, value => value.MoneyText,
                    player.CanEditMoney ? (value, text) => value.MoneyText = text : null));
            }
            if (player?.Data is { } data) {
                if (data.Chapter.HasValue) entries.Add(GameDataModels.Integer("Chapter", data, value => value.Chapter.Value));
                if (player.ExperienceRate.HasValue) {
                    entries.Add(GameDataModels.Integer("Experience rate (%)", player, p => p.ExperienceRate.Value,
                        player.CanEditExperienceRate ? (p, value) => p.SetExperienceRate(value) : null, minValue: 0));
                }
                if (player.Difficulty != null) {
                    entries.Add(player.Difficulty.View);
                }
                if (data.Difficulty.HasValue()) {
                    var history = new List<IGameData> {
                        GameDataModels.Text("Minimum difficulty", data, value => value.Difficulty)
                    };
                    if (data.RespecAllowed is bool respec) {
                        history.Add(GameDataModels.Boolean("Respec allowed", respec, value => value));
                    }
                    if (data.OnlyOneSave is bool oneSave) {
                        history.Add(GameDataModels.Boolean("Only one save", oneSave, value => value));
                    }
                    if (data.SkillCheckModifier.HasValue) {
                        history.Add(GameDataModels.Integer("Skill check modifier", data, value => value.SkillCheckModifier.Value));
                    }
                    entries.Add(new GameDataDisclosure("Lowest recorded difficulty", GameDataModels.Object(history)));
                }
            }
            Data = GameDataModels.Object("Party", entries);
        }

        public bool IsSupported { get; }
        public IGameDataObject Data { get; }
    }

    internal sealed class W40KDHGameUnitModel : IGameUnitModel
    {
        private readonly W40KDHParsedUnitStats _unit;

        private readonly W40KDHUnitName _name;
        private readonly W40KDHTalentModel _talents;

        public W40KDHGameUnitModel(W40KDHGameAccessor game, W40KDHParsedUnitStats unit, W40KDHProgressionModel progression,
            IReadOnlyList<W40KDHAdvancementStat> advancements, W40KDHUnitName name, W40KDHTalentModel talents)
        {
            _unit = unit;
            _name = name;
            var blueprintName = unit.UnitBlueprint.HasValue() ? game.Definition.Resources.GetCharacterName(unit.UnitBlueprint) : null;
            DefaultName = blueprintName.OrIfEmpty(unit.IsMainCharacter ? "Main Character" : unit.IsCompanion ? $"Companion {unit.EntityIndex}" : $"Unit {unit.EntityIndex}");
            var appearance = game.OwlParty.GetAppearance(unit);
            Portrait = appearance;
            Companion = new W40KDHCompanionModel(unit, game.Player?.Roster);
            Alignment = new W40KDHUnsupportedAlignmentModel();
            Asks = new W40KDHUnsupportedAsksModel();
            Race = new W40KDHUnsupportedRaceModel();
            Progression = progression;
            Overview = progression.RespecData;
            Stats = new W40KDHGameUnitStatsModel(unit, progression, advancements, game.OwlParty.GetHealth(unit));
            Appearance = new W40KDHUnsupportedAppearanceModel();
            Body = unit.Body;
            SpellCaster = new W40KDHUnsupportedSpellCasterModel();
            var blueprints = game.Definition.Resources.Blueprints;
            _talents = talents;
            Feats = talents.Feats;
            Buffs = new GameModelCollection<IGameUnitBuffEntry>(unit.FactStatuses.Where(fact => fact.Category == "Buffs")
                .Select(fact => (IGameUnitBuffEntry)new W40KDHBuffEntry(
                    blueprints.GetNameOrBlueprint(fact.Blueprint), fact.Blueprint, fact.IsActive, fact.Buff)).ToArray(),
                GameModelCollectionWriter<IGameUnitBuffEntry>.ReadOnly);
            UniqueBuffs = GameModelCollection<IGameUnitBuffEntry>.Empty;
            Sections = appearance.Sections;
        }

        public bool IsSupported => true;
        public string UniqueId => _unit.EntityId.HasValue() ? _unit.EntityId : $"owl-party-{_unit.EntityIndex}";
        public string Blueprint => _unit.UnitBlueprint;
        public string Name => CustomName.OrIfEmpty(DefaultName);
        public string CustomName { get => _name.CustomName; set => _name.Set(value); }
        public bool CanRename => _name.CanRename;
        public string DefaultName { get; }
        public UnitEntityType Type => _unit.IsMainCharacter
            ? UnitEntityType.Player
            : _unit.IsCompanion ? UnitEntityType.Companion : UnitEntityType.Other;
        public UnitEntityModel Ref => null;
        public IGameUnitPortraitModel Portrait { get; }
        public IGameUnitCompanionModel Companion { get; }
        public IGameDataObject Overview { get; }
        public IGameUnitAlignmentModel Alignment { get; }
        public IGameUnitAsksModel Asks { get; }
        public IGameUnitRaceModel Race { get; }
        public IGameUnitProgressionModel Progression { get; }
        public IGameUnitStatsModel Stats { get; }
        public IGameUnitAppearanceModel Appearance { get; }
        public IGameUnitBodyModel Body { get; }
        public IGameUnitSpellCasterModel SpellCaster { get; }
        public IGameModelCollection<IGameUnitFeatEntry> Feats { get; }
        public IGameModelCollection<IGameUnitAbilityEntry> Abilities => _talents.Abilities;
        public IGameModelCollection<IGameUnitBuffEntry> Buffs { get; }
        public IGameModelCollection<IGameUnitBuffEntry> UniqueBuffs { get; }
        public IReadOnlyList<IGameDataObject> Sections { get; }

        public void ReplacePartyMemberWith(IGameUnitModel unit) => throw new NotSupportedException();
        public void AddToRetinue() => throw new NotSupportedException();
    }

    internal sealed class W40KDHCompanionModel : IGameUnitCompanionModel
    {
        private readonly W40KDHParsedUnitStats _unit;

        private readonly W40KDHRoster _roster;
        private string Current => _roster?.State(_unit) ?? _unit.CompanionState;

        public W40KDHCompanionModel(W40KDHParsedUnitStats unit, W40KDHRoster roster = null)
        {
            _unit = unit;
            _roster = roster;
        }

        public bool IsSupported => _unit.CompanionState.HasValue() && !_unit.IsMainCharacter;
        public IReadOnlyList<GameEnumValue> AllStates => [new GameEnumValue(State, State)];
        public string State
        {
            get => Current switch {
                "InParty" => "In party",
                "InPartyDetached" => "Detached from party",
                "Remote" => "Outside party",
                "ExCompanion" when _unit.FormerCompanionState == "InReserve" => "Former companion in reserve",
                "ExCompanion" => "Former companion",
                _ => "Unknown"
            };
            set => throw new NotSupportedException();
        }
        public bool IsReadOnly => true;
        public bool IsDialogEnabled => false;
        public bool IsInParty => Current == "InParty";
        public bool IsExCompanion => Current == "ExCompanion";
    }

    internal sealed class W40KDHUnsupportedAlignmentModel : IGameUnitAlignmentModel
    {
        public bool IsSupported => false;
        public string DisplayName => string.Empty;
        public int X { get => 0; set => throw new NotSupportedException(); }
        public int Y { get => 0; set => throw new NotSupportedException(); }
        public Alignment Direction => Alignment.TrueNeutral;
        public string LockedAlignmentMask { get => string.Empty; set => throw new NotSupportedException(); }
        public bool IsAlignmentMaskSupported => false;
        public IGameModelCollection<IGameUnitAlignmentHistoryEntryModel> History { get; } = GameModelCollection<IGameUnitAlignmentHistoryEntryModel>.Empty;
    }

    internal sealed class W40KDHUnsupportedAsksModel : IGameUnitAsksModel
    {
        public bool IsSupported => false;
        public string Custom { get => string.Empty; set => throw new NotSupportedException(); }
    }

    internal sealed class W40KDHUnsupportedRaceModel : IGameUnitRaceModel
    {
        public bool IsSupported => false;
        public string DisplayName => string.Empty;
    }

    internal sealed class W40KDHGameUnitStatsModel : IGameUnitStatsModel
    {
        public W40KDHGameUnitStatsModel(W40KDHParsedUnitStats unit, W40KDHProgressionModel progression,
            IReadOnlyList<W40KDHAdvancementStat> advancements, W40KDHHealthStat health)
        {
            var general = new List<IGameUnitStatsEntry>();
            if (unit.CharacterLevel.HasValue) {
                general.Add(new ProgressionStat(progression, "Character Level", p => p.CurrentLevel));
            }
            if (unit.Experience.HasValue) {
                general.Add(new ProgressionStat(progression, "Experience", p => p.Experience));
            }
            if (health != null) {
                general.Add(health);
            }

            var groupings = new List<GameStatsGrouping>();
            if (general.Count > 0) groupings.Add(new GameStatsGrouping("General", "Source", general));
            if (unit.Characteristics.Count > 0) {
                var characteristics = unit.Characteristics.Select(pair =>
                    (IGameUnitStatsEntry)new Stat(pair.Key, pair.Value.Value)).ToArray();
                groupings.Add(new GameStatsGrouping("Characteristics", "Source", characteristics));
            }
            var bonuses = advancements.GroupBy(stat => stat.StatName).Select(group => new W40KDHAdvancementBonus(group)).ToArray();
            var characteristicsAdvancements = bonuses.Where(stat => stat.Step == 5).ToArray();
            var skillAdvancements = bonuses.Where(stat => stat.Step == 10).ToArray();
            if (characteristicsAdvancements.Length > 0) {
                groupings.Add(new GameStatsGrouping("Characteristic advancement bonuses", "Total ranks", characteristicsAdvancements));
            }
            if (skillAdvancements.Length > 0) {
                groupings.Add(new GameStatsGrouping("Skill advancement bonuses", "Total ranks", skillAdvancements));
            }
            Groupings = groupings;
        }

        public bool IsSupported => Groupings.Count > 0;
        public IReadOnlyList<GameStatsGrouping> Groupings { get; }

        private sealed record ProgressionStat(W40KDHProgressionModel Progression, string Name, Func<W40KDHProgressionModel, int> Read) : IGameUnitStatsEntry
        {
            public int Value { get => Read(Progression); set => throw new NotSupportedException(); }
            public string Info => "party.owl";
            public bool IsReadOnly => true;
        }

        private sealed record Stat(string Name, int Value) : IGameUnitStatsEntry
        {
            int IGameUnitStatsEntry.Value { get => Value; set => throw new NotSupportedException(); }
            public string Info => "party.owl";
            public bool IsReadOnly => true;
        }
    }

    internal sealed class W40KDHUnsupportedAppearanceModel : IGameUnitAppearanceModel
    {
        public bool IsSupported => false;
        public IReadOnlyList<IGameUnitDollModel> Dolls { get; } = Array.Empty<IGameUnitDollModel>();
        public bool CanRestore => false;
        public bool CanDelete => false;
        public void Restore() => throw new NotSupportedException();
        public void Delete() => throw new NotSupportedException();
    }

    internal sealed class W40KDHUnsupportedSpellCasterModel : IGameUnitSpellCasterModel
    {
        public bool IsSupported => false;
        public IGameUnitSpellCasterBonusSpellModel BonusSpells { get; } = new W40KDHUnsupportedBonusSpellModel();
        public IGameModelCollection<IGameUnitSpellBookEntry> SpellBooks { get; } = GameModelCollection<IGameUnitSpellBookEntry>.Empty;
    }

    internal sealed class W40KDHUnsupportedBonusSpellModel : IGameUnitSpellCasterBonusSpellModel
    {
        public bool IsSupported => false;
        public bool IsUnlocked => false;
        public IEnumerable<SpellIndexAccessor> Accessors => Array.Empty<SpellIndexAccessor>();
        public void Unlock() { }
    }
}
