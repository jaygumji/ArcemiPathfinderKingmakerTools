using Arcemi.Models.Warhammer40KDarkHeresy;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace Arcemi.Models
{
    public sealed class SaveGameDocument : IDisposable
    {
        internal static readonly SaveEntry<JsonPartSaveGameFile> HeaderEntry = new("header.json", SaveGameFile.ReadJson);
        private static readonly SaveEntry<JsonPartSaveGameFile> PartyEntry = new("party.json", SaveGameFile.ReadJson);
        private static readonly SaveEntry<JsonPartSaveGameFile> PlayerEntry = new("player.json", SaveGameFile.ReadJson);

        private readonly SaveGameFile _archive;
        private readonly W40KDHPlayerDocument _owlPlayer;
        private readonly W40KDHPartyDocument _owlParty;
        private readonly Dictionary<string, JsonPartSaveGameFile> _editableEntries = new(StringComparer.OrdinalIgnoreCase);

        public SaveGameDocument(string path) : this(Read(path)) { }

        // Accessors resolve inventory and story data during construction, including when
        // the file dialog bypasses the save list's loading indicator.
        public static async Task<SaveGameDocument> OpenAsync(string path, Func<GameDefinition, Task> waitForCatalog)
        {
            var pending = Read(path);
            try {
                await waitForCatalog(pending.Definition);
            }
            catch {
                pending.Archive.Dispose();
                throw;
            }
            return new SaveGameDocument(pending);
        }

        private sealed record PendingSave(SaveGameFile Archive, JsonPartSaveGameFile HeaderPart, HeaderModel Header,
            GameDefinition Definition, Func<IGameAccessor> Create, IGameEditFile Json = null,
            JsonPartSaveGameFile Player = null, JsonPartSaveGameFile Party = null);

        private static PendingSave Read(string path)
        {
            var archive = SaveGameFile.Snapshot(path);
            try {
                var headerPart = archive.Read(HeaderEntry);
                var header = headerPart.GetRoot<HeaderModel>();
                if (W40KDHGameAccessor.IsOwlSave(archive, header, archive.Contains(PlayerEntry) && archive.Contains(PartyEntry))) {
                    return new PendingSave(archive, headerPart, header, GameDefinition.Warhammer40K_DarkHeresy,
                        () => W40KDHGameAccessor.Open(archive, header));
                }

                var player = archive.Read(PlayerEntry);
                var party = archive.Read(PartyEntry);
                var json = new JsonGameEditFile(header, player.GetRoot<PlayerModel>(), party.GetRoot<PartyModel>());
                var game = SupportedGames.Identify(json);
                if (game.Definition == GameDefinition.NotSet) {
                    throw new InvalidDataException("The game for this save could not be identified.");
                }
                return new PendingSave(archive, headerPart, header, game.Definition, game.Create, json, player, party);
            }
            catch {
                archive.Dispose();
                throw;
            }
        }

        private SaveGameDocument(PendingSave pending)
        {
            _archive = pending.Archive;
            try {
                Header = pending.Header;
                Json = pending.Json;
                _editableEntries.Add(HeaderEntry.Name, pending.HeaderPart);
                Game = pending.Create();
                if (Game is W40KDHGameAccessor owl) {
                    _owlPlayer = owl.Player;
                    _owlParty = owl.OwlParty;
                    if (owl.State.EtudeIndex is { } owlEtudes) {
                        owlEtudes.Campaign = (string)Header.GetAccessor().UnderlyingObject.SelectToken("m_CampaignReference.guid");
                    }
                    return;
                }
                if (Game.State?.EtudeIndex is { } etudes) {
                    var header = Header.GetAccessor().UnderlyingObject;
                    etudes.Campaign = header["Campaign"]?.Type == Newtonsoft.Json.Linq.JTokenType.String ? (string)header["Campaign"] : (string)header.SelectToken("m_CampaignReference.guid");
                }
                _editableEntries.Add(PlayerEntry.Name, pending.Player);
                _editableEntries.Add(PartyEntry.Name, pending.Party);
            }
            catch {
                _archive.Dispose();
                throw;
            }
        }

        public HeaderModel Header { get; }
        public IGameEditFile Json { get; }
        public IGameAccessor Game { get; }
        public bool CanSave => Json is not null || _owlPlayer?.CanEdit == true || _owlParty?.CanEdit == true;

        public void Save(string destination, string backupPath, string fallbackBackupPath = null)
        {
            if (!CanSave) throw new InvalidOperationException("This save is open in read-only mode.");

            if (_owlParty?.MainCharacterName is not { HasChanged: true } name) {
                SaveEntries(destination, backupPath, fallbackBackupPath);
                return;
            }

            var previousName = Header.PlayerCharacterName;
            try {
                Header.PlayerCharacterName = name.CustomName;
                SaveEntries(destination, backupPath, fallbackBackupPath);
            }
            catch {
                Header.PlayerCharacterName = previousName;
                throw;
            }
        }

        private void SaveEntries(string destination, string backupPath, string fallbackBackupPath)
        {
            if (Game is IGameSavePreparation preparation) preparation.BeforeSave();
            var changes = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, part) in _editableEntries) {
                if (part.HasChanges) changes.Add(name, part.ToBytes());
            }
            _owlPlayer?.StageChanges(changes);
            if (_owlParty is not null) {
                _owlParty.StageChanges(changes);
                W40KDHOwlChecksums.StageChanges(_archive, changes);
            }
            _archive.Save(destination, backupPath, fallbackBackupPath, changes);
            foreach (var (name, part) in _editableEntries) {
                if (changes.ContainsKey(name)) part.AcceptChanges();
            }
            _owlPlayer?.AcceptChanges();
            _owlParty?.AcceptChanges();
        }

        public void Dispose() => _archive.Dispose();

        private sealed record JsonGameEditFile(HeaderModel Header, PlayerModel Player, PartyModel Party) : IGameEditFile;
    }
}
