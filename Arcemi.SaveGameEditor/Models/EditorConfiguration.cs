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
            || (Definition != GameDefinition.Pathfinder_Kingmaker && Definition.IsReadingGameFolder && string.IsNullOrWhiteSpace(GameFolder));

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
        private sealed class CatalogLoad
        {
            public CatalogRequest Request;
            public Task<Exception> Task;
            public BlueprintLoadStage Stage;
        }

        private readonly CatalogLoad _rogueTrader = new();
        private readonly CatalogLoad _kingmaker = new();

        private CatalogLoad BackgroundCatalog(GameDefinition game)
        {
            if (game == GameDefinition.Pathfinder_Kingmaker) {
                return _kingmaker;
            }
            return game == GameDefinition.Warhammer40K_RogueTrader ? _rogueTrader : null;
        }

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
            foreach (var game in Instance.Games) {
                var catalog = BackgroundCatalog(game.GetDefinition());
                if (catalog != null) {
                    QueueCatalog(catalog, game, workingDirectory);
                    continue;
                }
                await LoadGameResourcesAsync(CreateRequest(game, workingDirectory));
            }
        }

        public GameCatalogStatus GetCatalogStatus(GameDefinition game)
        {
            var catalog = BackgroundCatalog(game);
            if (catalog == null) {
                return GameCatalogStatus.Ready;
            }

            lock (_catalogLock) {
                if (catalog.Task?.IsCompletedSuccessfully != true) return GameCatalogStatus.Loading;
                return catalog.Task.Result is null ? GameCatalogStatus.Ready : GameCatalogStatus.Failed;
            }
        }

        public async Task WaitForCatalogAsync(GameDefinition game)
        {
            var catalog = BackgroundCatalog(game);
            if (catalog == null) {
                return;
            }

            while (true) {
                Task<Exception> load;
                lock (_catalogLock) load = catalog.Task;
                if (load is null) return;

                var error = await load;
                lock (_catalogLock) {
                    if (load != catalog.Task) continue;
                    if (error is not null) throw new InvalidOperationException($"The {game.Name} catalog could not be loaded.", error);
                    return;
                }
            }
        }

        public W40KRTLocalizationCacheInfo RogueTraderLocalizationCache =>
            ((W40KRTBlueprintProvider)GameDefinition.Warhammer40K_RogueTrader.Resources.Blueprints).LocalizationCache;

        public Exception RogueTraderCatalogError
        {
            get {
                lock (_catalogLock) return _rogueTrader.Task?.IsCompletedSuccessfully == true ? _rogueTrader.Task.Result : null;
            }
        }

        public BlueprintLoadStage RogueTraderCatalogStage
        {
            get {
                lock (_catalogLock) return _rogueTrader.Stage;
            }
        }

        public void RebuildRogueTraderCatalog() =>
            QueueCatalog(_rogueTrader, Instance.GetGame(GameDefinition.Warhammer40K_RogueTrader),
                Path.GetDirectoryName(ConfigPath), rebuild: true);

        private void QueueCatalog(CatalogLoad catalog, EditorGameConfiguration game, string workingDirectory, bool rebuild = false)
        {
            var request = CreateRequest(game, workingDirectory);
            Task<Exception> load;
            lock (_catalogLock) {
                var previous = catalog.Task;
                if (request == catalog.Request && previous is not null
                    && (!previous.IsCompleted || (!rebuild && previous.IsCompletedSuccessfully && previous.Result is null))) return;

                catalog.Request = request;
                catalog.Stage = BlueprintLoadStage.ReadingCatalog;
                load = catalog.Task = Task.Run(async () => {
                    if (previous is not null) await previous;
                    try {
                        await LoadGameResourcesAsync(request, rebuild, stage => UpdateCatalogStage(catalog, request, stage));
                        return (Exception)null;
                    }
                    catch (Exception ex) {
                        Logger.Current.Error($"Could not load the {request.Definition.Name} catalog.", ex);
                        return ex;
                    }
                });
            }

            CatalogStatusChanged?.Invoke();
            _ = NotifyCatalogCompletedAsync(load);
        }

        private void UpdateCatalogStage(CatalogLoad catalog, CatalogRequest request, BlueprintLoadStage stage)
        {
            lock (_catalogLock) {
                if (!ReferenceEquals(request, catalog.Request) || catalog.Stage == stage) return;
                catalog.Stage = stage;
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