using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHPlayerDocument
    {
        internal static readonly SaveEntry<byte[]> PlayerEntry = new("player.owl", SaveGameFile.ReadBytes);
    
        private readonly byte[] _player;
        private long? _savedMoney;
        private int? _savedExperienceRate;
        private readonly W40KDHQuestState[] _quests;

        public W40KDHPlayerDocument(SaveGameFile archive, W40KDHPartyDocument party, HeaderModel header)
        {
            _player = archive.Read(PlayerEntry);
            Difficulty = W40KDHDifficulty.Read(archive);
            Data = W40KDHOwlTraversal.ReadPlayer(_player);
            _savedMoney = Data.Money;
            _savedExperienceRate = ExperienceRate = Data.ExperienceRate;
            MoneyText = _savedMoney?.ToString(CultureInfo.InvariantCulture);
            var writable = W40KDHOwlChecksums.CanUpdate(archive, PlayerEntry.Name, _player);
            _quests = W40KDHQuestState.All(Data.Quests).ToArray();
            if (writable && party.IsWritable) {
                Roster = party.Roster = W40KDHRoster.Create(this, party, header, _player);
            }
            if (writable) {
                foreach (var record in _quests) {
                    record.EnableEditing();
                }
                if (Data.Investigations is { } investigations) {
                    var provider = GameDefinition.Warhammer40K_DarkHeresy.Resources.Blueprints as W40KDHBlueprintProvider;
                    if (provider?.Cases is { } catalogue && investigations is { Cases: not null, Conclusions: not null,
                        ConclusionsVerified: true, Layout.Dictionary: not null }) {
                        Progress = new W40KDHInvestigationProgress(investigations, catalogue);
                    }
                    foreach (var entry in (investigations.Clues ?? []).Concat(investigations.Addendums ?? [])) {
                        if (entry.Evidence is { } evidence) {
                            evidence.CheckDependencies(investigations, provider?.Cases, entry.Blueprint);
                            _evidence.Add(evidence);
                        }
                    }
                }
                foreach (var group in Data.Story) {
                    if (group.Etudes != null) {
                        Etudes = group.Etudes;
                    }
                    if (group.Name == "Flags" && group.Scalars != null && (group.Scalars.Count > 0 || group.FlagLayout != null)) {
                        Flags = new W40KDHFlags(group.Scalars, group.FlagLayout);
                    }
                }
            }
            CanEditReputation = writable && Data.Reputation is not null;
            CanEditExperienceRate = writable && Data.ExperienceRateOffset.HasValue && ExperienceRate >= 0;
            CanEditMoney = _savedMoney.HasValue && Data.MoneyOffset.HasValue && writable;
            Inventory = new W40KDHInventoryModel("Shared stash", Data.Stash, GameDefinition.Warhammer40K_DarkHeresy.Resources, writable);
        }

        public W40KDHPlayerData Data { get; }
        public W40KDHInventoryModel Inventory { get; }
        public W40KDHFlags Flags { get; }
        public W40KDHEtudes Etudes { get; }
        private readonly HashSet<W40KDHEvidence> _evidence = new();
        public bool CanEditEvidence(W40KDHEvidence evidence) => _evidence.Contains(evidence);
        public W40KDHInvestigationProgress Progress { get; }
        public W40KDHDifficulty Difficulty { get; }
        internal W40KDHRoster Roster { get; }
        public bool CanEdit => Roster != null || Difficulty != null || _quests.Any(q => !q.IsReadOnly) || Progress != null || _evidence.Count > 0 || Etudes != null || Flags != null || CanEditMoney || CanEditExperienceRate || Inventory.CanEdit || CanEditReputation;
        public bool CanEditReputation { get; }
        public bool CanEditMoney { get; }
        public bool CanEditExperienceRate { get; }
        public int? ExperienceRate { get; private set; }

        public void SetExperienceRate(int value)
        {
            if (CanEditExperienceRate && value >= 0) {
                ExperienceRate = value;
            }
        }

        public string MoneyText { get; set; }

        public void StageChanges(Dictionary<string, byte[]> changes)
        {
            Difficulty?.StageChanges(changes);
            long? money = CanEditMoney ? ReadMoneyValue() : null;
            if (ExperienceRate == _savedExperienceRate && Roster?.HasChanges != true && !_quests.Any(q => q.HasChanges) && Progress?.HasChanges != true && !_evidence.Any(e => e.HasChanges) && Etudes?.HasChanges != true && Flags?.HasChanges != true && Data.Reputation?.HasChanges != true && !Inventory.HasChanges && (!money.HasValue || money == _savedMoney)) return;

            var player = (byte[])_player.Clone();
            foreach (var evidence in _evidence) {
                evidence.WriteTo(player);
            }
            if (CanEditExperienceRate && ExperienceRate != Data.ExperienceRate) {
                var field = player.AsSpan(Data.ExperienceRateOffset.Value, sizeof(int));
                if (BinaryPrimitives.ReadInt32LittleEndian(field) != Data.ExperienceRate) {
                    throw new InvalidDataException("The OWL experience rate differs from the value originally read.");
                }
                BinaryPrimitives.WriteInt32LittleEndian(field, ExperienceRate.Value);
            }
            Inventory.WriteTo(player);
            Flags?.WriteTo(player);
            if (money.HasValue) {
                var field = player.AsSpan(Data.MoneyOffset.Value, sizeof(long));
                if (BinaryPrimitives.ReadInt64LittleEndian(field) != Data.Money.Value) {
                    throw new InvalidDataException("The OWL money field differs from the value originally read.");
                }
                BinaryPrimitives.WriteInt64LittleEndian(field, money.Value);
            }

            // All staged edits use original offsets and share the scene length prefix.
            var edits = new List<(int Start, int End, byte[] Value)>();
            var writer = new W40KDHPlayerWriter(player, Data.Library, Data.TypeCount, edits);
            int growth = CanEditReputation ? Data.Reputation.StageEdits(player, writer) : 0;
            growth = checked(growth + W40KDHQuestState.Stage(player, _quests, edits));
            growth = checked(growth + (Progress?.StageEdits(player, writer) ?? 0));
            if (Roster != null) {
                growth = checked(growth + Data.Squad.Stage(player, writer, Roster.Squad, edits));
            }
            writer.StageLibrary();
            growth = checked(growth + (Etudes?.StageEdits(player, edits) ?? 0));
            growth = checked(growth + (Flags?.StageEdits(player, edits) ?? 0));
            if (growth != 0) {
                var scene = Data.Scene;
                edits.Add((scene.LengthOffset, scene.PayloadOffset, W40KDHOwlWriter.Length(checked(scene.Length + growth))));
            }
            var updated = edits.Count == 0 ? player : W40KDHOwlWriter.ApplyEdits(player, edits);
            if (_quests.Any(q => q.State != q.OriginalState || q.HasChanges)) {
                var reopened = W40KDHQuestState.All(W40KDHOwlTraversal.ReadPlayer(updated).Quests).ToArray();
                if (reopened.Length != _quests.Length || !_quests.Zip(reopened, (q, r) => q.Matches(r)).All(match => match)) {
                    throw new InvalidDataException("A quest or objective did not round-trip.");
                }
            }
            if (Roster != null && !Data.Squad.Ids.SequenceEqual(Roster.Squad)
                && W40KDHOwlTraversal.ReadPlayer(updated).Squad?.Ids.SequenceEqual(Roster.Squad) != true) {
                throw new InvalidDataException("The saved squad list did not round-trip.");
            }
            if (Progress is { HasDiscoveries: true } or { DecisionsChanged: true }) {
                var saved = W40KDHOwlTraversal.ReadPlayer(updated).Investigations;
                if (!Progress.MatchesDecisions(saved) || !Progress.MatchesDiscoveries(saved)) {
                    throw new InvalidDataException("The investigation cases, evidence or studies did not round-trip.");
                }
            }
            changes.Add(PlayerEntry.Name, updated);
        }

        public void AcceptChanges()
        {
            Difficulty?.AcceptChanges();
            Roster?.AcceptChanges();
            foreach (var evidence in _evidence) {
                evidence.AcceptChanges();
            }
            foreach (var quest in _quests) {
                quest.AcceptChanges();
            }
            Progress?.AcceptChanges();
            Inventory.AcceptChanges();
            Flags?.AcceptChanges();
            Etudes?.AcceptChanges();
            Data.Reputation?.AcceptChanges();
            _savedExperienceRate = ExperienceRate;
            if (CanEditMoney) _savedMoney = ReadMoneyValue();
        }

        private long ReadMoneyValue()
        {
            if (!long.TryParse(MoneyText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var money) || money < 0) {
                throw new InvalidDataException("Money must be a nonnegative whole number within the 64-bit integer range.");
            }
            return money;
        }
    }
}
