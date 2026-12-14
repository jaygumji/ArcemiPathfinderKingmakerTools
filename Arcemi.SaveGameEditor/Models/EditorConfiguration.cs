using Arcemi.Models;
using Arcemi.Models.Warhammer40KRogueTrader;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Arcemi.SaveGameEditor.Models
{
    public class EditorConfigurationGameView
    {
        private readonly EditorGameConfiguration game;
        private readonly Action save;

        public GameDefinition Definition { get; }

        public EditorConfigurationGameView(EditorGameConfiguration game, Action save)
        {
            this.game = game;
            this.save = save;
            Definition = game.GetDefinition();
        }

        public string AppDataFolder { get => game.AppDataFolder; set { game.AppDataFolder = value; save(); } }
        public string GameFolder { get => game.GameFolder; set { game.GameFolder = GameFolderDiscovery.ResolveGameFolder(value, Definition) ?? value; save(); } }

        public bool IsValidAppDataFolder => game.ValidateAppDataFolder();
        public bool IsValidGameFolder => game.ValidateGameFolder();
        public bool HasMissingFolders => string.IsNullOrWhiteSpace(AppDataFolder)
            || (Definition.IsReadingGameFolder && string.IsNullOrWhiteSpace(GameFolder));

        public void DetectMissingFolders()
        {
            var previous = (game.AppDataFolder, game.GameFolder);
            game.DetectMissingFolders(GameFolderDiscovery.ForCurrentUser());
            if (previous != (game.AppDataFolder, game.GameFolder)) save();
        }
    }
    public enum GameCatalogStatus
    {
        Loading,
        Ready,
        Failed
    }

    public class EditorConfiguration
    {
        private readonly EditorErrorReports _reports;
        private readonly object _initializationLock = new();
        private Task _initialization;
        private readonly object _catalogLock = new();
        private CatalogRequest _rogueTraderRequest;
        private Task<Exception> _rogueTraderCatalog;
        private BlueprintLoadStage _rogueTraderStage;

        public event Action CatalogStatusChanged;

        public EditorConfiguration(EditorErrorReports reports)
        {
            _reports = reports;
        }

        public string ConfigPath { get; set; }
        public AppUserConfiguration Instance { get; private set; }

        public string DefaultBackupFolder => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify),
            "Arcemi Save Game Editor", "Backups");

        public SaveBackupStorage Backups => new(DefaultBackupFolder, Instance?.BackupFolder, Instance?.AllowSaveFolderBackupFallback == true);

        public void SaveBackupSettings() => QueueSave(reloadResources: false);

        public async Task InitializeAsync()
        {
            Task initialization;
            lock (_initializationLock) {
                initialization = _initialization ??= InitializeCoreAsync();
            }

            try {
                await initialization;
            }
            catch {
                lock (_initializationLock) {
                    if (_initialization == initialization) {
                        _initialization = null;
                    }
                }
                throw;
            }
        }

        private async Task InitializeCoreAsync()
        {
            ConfigPath = await AppUserConfiguration.GetAppUserConfigFilename();
            try {
                Logger.Current.Information("Loading configuration from " + ConfigPath);
                Instance = await AppUserConfiguration.LoadAsync(ConfigPath)
                    ?? throw new InvalidDataException("The settings file is empty.");
            }
            catch (Exception ex) {
                Instance = new AppUserConfiguration();

                _reports.Report("Load settings", ex);
            }
            Instance.DetectMissingFolders();
            await LoadConfigResourcesAsync();
        }

        public IReadOnlyList<EditorConfigurationGameView> GetGamesView()
        {
            return Instance.Games.Select(g => new EditorConfigurationGameView(g, Save)).ToArray();
        }

        private async Task LoadConfigResourcesAsync()
        {
            var workingDirectory = Path.GetDirectoryName(ConfigPath);
            Instance.EnsureDefaults();
            var rogueTrader = Instance.GetGame(GameDefinition.Warhammer40K_RogueTrader);
            QueueRogueTraderCatalog(rogueTrader, workingDirectory);

            foreach (var game in Instance.Games) {
                if (game.GetDefinition() == GameDefinition.Warhammer40K_RogueTrader) continue;
                await LoadGameResourcesAsync(CreateRequest(game, workingDirectory));
            }
        }

        public GameCatalogStatus GetCatalogStatus(GameDefinition game)
        {
            if (game != GameDefinition.Warhammer40K_RogueTrader) return GameCatalogStatus.Ready;

            lock (_catalogLock) {
                if (_rogueTraderCatalog?.IsCompletedSuccessfully != true) return GameCatalogStatus.Loading;
                return _rogueTraderCatalog.Result is null ? GameCatalogStatus.Ready : GameCatalogStatus.Failed;
            }
        }

        public async Task WaitForCatalogAsync(GameDefinition game)
        {
            if (game != GameDefinition.Warhammer40K_RogueTrader) return;

            while (true) {
                Task<Exception> load;
                lock (_catalogLock) load = _rogueTraderCatalog;
                if (load is null) return;

                var error = await load;
                lock (_catalogLock) {
                    if (load != _rogueTraderCatalog) continue;
                    if (error is not null) throw new InvalidOperationException("The Rogue Trader catalog could not be loaded.", error);
                    return;
                }
            }
        }

        public W40KRTLocalizationCacheInfo RogueTraderLocalizationCache =>
            ((W40KRTBlueprintProvider)GameDefinition.Warhammer40K_RogueTrader.Resources.Blueprints).LocalizationCache;

        public Exception RogueTraderCatalogError
        {
            get {
                lock (_catalogLock) return _rogueTraderCatalog?.IsCompletedSuccessfully == true ? _rogueTraderCatalog.Result : null;
            }
        }

        public BlueprintLoadStage RogueTraderCatalogStage
        {
            get {
                lock (_catalogLock) return _rogueTraderStage;
            }
        }

        public void RebuildRogueTraderCatalog() =>
            QueueRogueTraderCatalog(Instance.GetGame(GameDefinition.Warhammer40K_RogueTrader),
                Path.GetDirectoryName(ConfigPath), rebuild: true);

        private void QueueRogueTraderCatalog(EditorGameConfiguration game, string workingDirectory, bool rebuild = false)
        {
            var request = CreateRequest(game, workingDirectory);
            Task<Exception> load;
            lock (_catalogLock) {
                var previous = _rogueTraderCatalog;
                if (request == _rogueTraderRequest && previous is not null
                    && (!previous.IsCompleted || (!rebuild && previous.IsCompletedSuccessfully && previous.Result is null))) return;

                _rogueTraderRequest = request;
                _rogueTraderStage = BlueprintLoadStage.ReadingCatalog;
                load = _rogueTraderCatalog = Task.Run(async () => {
                    if (previous is not null) await previous;
                    try {
                        await LoadGameResourcesAsync(request, rebuild, stage => UpdateCatalogStage(request, stage));
                        return (Exception)null;
                    }
                    catch (Exception ex) {
                        Logger.Current.Error("Could not load the Rogue Trader catalog.", ex);
                        return ex;
                    }
                });
            }

            CatalogStatusChanged?.Invoke();
            _ = NotifyCatalogCompletedAsync(load);
        }

        private void UpdateCatalogStage(CatalogRequest request, BlueprintLoadStage stage)
        {
            lock (_catalogLock) {
                if (!ReferenceEquals(request, _rogueTraderRequest) || _rogueTraderStage == stage) return;
                _rogueTraderStage = stage;
            }
            CatalogStatusChanged?.Invoke();
        }

        private async Task NotifyCatalogCompletedAsync(Task<Exception> load)
        {
            await load;
            CatalogStatusChanged?.Invoke();
        }

        private CatalogRequest CreateRequest(EditorGameConfiguration game, string workingDirectory) =>
            new(game.GetDefinition(), workingDirectory, game.GameFolder, game.AppDataFolder, Instance.Development?.IsEnabled ?? false);

        private static async Task LoadGameResourcesAsync(CatalogRequest request, bool rebuildLocalizationCache = false,
            Action<BlueprintLoadStage> reportProgress = null)
        {
            var resources = request.Definition.Resources;
            resources.SetDevelopmentMode(request.IsDevelopmentMode);
            await resources.LoadGameFolderAsync(Path.Combine(request.WorkingDirectory, request.Definition.Id), request.GameFolder,
                rebuildLocalizationCache, reportProgress);
            resources.LoadFeatTemplates();
            resources.LoadAppDataWwwRoot(request.AppDataFolder);
        }

        private sealed record CatalogRequest(GameDefinition Definition, string WorkingDirectory, string GameFolder,
            string AppDataFolder, bool IsDevelopmentMode);

        public string SaveMessage { get; private set; }
        private readonly object _saveLock = new();
        private bool _isSaving;
        private bool _savePending;
        private bool _reloadResources;

        public void Save() => QueueSave(reloadResources: true);

        public void RememberGame(GameDefinition game)
        {
            if (Instance.LastGameDefinitionId.Eq(game.Id)) return;
            Instance.LastGameDefinitionId = game.Id;
            QueueSave(reloadResources: false);
        }

        private void QueueSave(bool reloadResources)
        {
            lock (_saveLock) {
                _savePending = true;
                _reloadResources |= reloadResources;
                if (_isSaving) return;
                _isSaving = true;
                SaveMessage = null;
            }
            _ = Task.Run(SavePendingAsync);
        }

        private async Task SavePendingAsync()
        {
            while (true) {
                bool reloadResources;
                lock (_saveLock) {
                    if (!_savePending) {
                        _isSaving = false;
                        return;
                    }
                    _savePending = false;
                    reloadResources = _reloadResources;
                    _reloadResources = false;
                }

                try {
                    await Instance.SaveAsync(ConfigPath);
                    if (reloadResources) await LoadConfigResourcesAsync();
                }
                catch (Exception ex) {
                    SaveMessage = "Error when saving: " + ex.Message;
                    _reports.Report("Save settings", ex);
                }
            }
        }

    }
}