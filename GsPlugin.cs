using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using GsPlugin.Services;
using GsPlugin.View;
using Playnite;
using Sentry;

namespace GsPlugin {
    /// <summary>
    /// Static plugin identity referenced by the generated Localization.cs.
    /// The plugin ID must match extension.toml.
    /// </summary>
    public static class GsPluginPlugin {
        public const string Id = "GameScrobbler.GsPlugin";
    }

    public class GsPlugin : Plugin {
        private static readonly ILogger _logger = LogManager.GetLogger<GsPlugin>();

        // Playnite 11 loads each extension into its own AssemblyLoadContext and the project
        // targets .NET 10, so the AppDomain.AssemblyResolve shim the Playnite 10 build needed
        // for binding redirects is neither necessary nor effective here and has been removed.

        /// <summary>
        /// The static Playnite API instance, set during InitializeAsync.
        /// Used by services that need the API after construction.
        /// </summary>
        public static IPlayniteApi PlayniteApi { get; private set; } = null!;

        private GsPluginSettingsViewModel _settings;

        /// <summary>
        /// Private WebView2 profile directory, kept inside the plugin's own data folder. The default
        /// profile is derived from the host process and is therefore shared by every Playnite
        /// extension that hosts a WebView2 - including the dashboard's authenticated cookies and the
        /// URL history holding its access_token.
        /// </summary>
        private static string WebViewUserDataFolder => Path.Combine(PlayniteApi.UserDataDir, "WebView2");

        /// <summary>App view ID of the dashboard; also the target of "Open Dashboard".</summary>
        private const string DashboardViewId = "gs-dashboard";

        /// <summary>Key of this plugin's data in a theme's GameData and GameDataExists objects.</summary>
        internal const string ThemeDataId = "GameScrobbler";

        /// <summary>Null when the plugin data could not be read, so no native item is offered.</summary>
        private GsNativeUi? _nativeUi;
        private GsApiClient _apiClient;
        private GsAccountLinkingService _linkingService;
        private GsUriHandler _uriHandler;
        private GsScrobblingService _scrobblingService;
        private GsUpdateChecker _updateChecker;
        private GsNotificationService _notificationService;
        private bool _disposed;

        /// <summary>
        /// Set when <see cref="GsDataManager.Initialize"/> could not read the data file. Every
        /// entry point below returns early on it, because the services it would use were never
        /// constructed. Checked before <see cref="GsDataManager.IsOptedOut"/>, which reports false
        /// when data is unavailable and so cannot stand in for this.
        /// </summary>
        private bool _dataUnavailable;
        private int _syncInFlight;

        /// <summary>
        /// Set when a sync was asked for but not (fully) done: another one was running, or the
        /// achievements had to wait. The five-minute timer then tries again.
        /// </summary>
        private volatile bool _syncOwed;
        private Timer _pendingFlushTimer;

        /// <summary>
        /// How long achievements must stay unchanged before they are synced. Playnite imports them
        /// game by game after a library update, so this makes one sync out of many changes.
        /// </summary>
        private static readonly TimeSpan _achievementSyncDelay = TimeSpan.FromSeconds(30);
        private Timer? _achievementSyncTimer;

        /// <summary>
        /// Synchronizes the creation of both timers (_pendingFlushTimer in startup, after several
        /// awaits) with their disposal (Dispose()) so a shutdown racing startup can't leave
        /// an orphaned timer created after _disposed was already set.
        /// </summary>
        private readonly object _timerLock = new object();

        /// <summary>
        /// Serializes the install-token registration flow so startup (EnsureInstallTokenAsync)
        /// and on-demand callers (EnsureInstallTokenReadyAsync, e.g. the "Delete My Data"
        /// button) cannot register concurrently and double-register the install.
        /// </summary>
        private readonly SemaphoreSlim _installTokenGate = new SemaphoreSlim(1, 1);

        // No-arg constructor required by P11.
        public GsPlugin() {
            // The name themes bind to (GameData.GameScrobbler). Playnite never asks a plugin
            // without one for GetPluginGameDataPresenter.
            XamlId = ThemeDataId;
        }

        public override async Task InitializeAsync(InitializeArgs args) {
            PlayniteApi = args.Api;
            Loc.Api = args.Api;

            // Initialize GsDataManager with the plugin-specific data directory
            try {
                GsDataManager.Initialize(args.Api.UserDataDir, null);
            }
            catch (Exception ex) {
                // Initialize deliberately refuses to invent a fresh install over a file it could
                // not read: consent lives in that file, and a new identity would silently re-enable
                // telemetry for someone who had opted out. Preserving it is right. Letting the
                // throw escape was not: the extension then failed to load at all, so settings,
                // "Delete My Data" and opt-out were unreachable and the only remedy was deleting
                // the file by hand.
                //
                // Stay loaded and completely inert instead: no services, no sync, no scrobbling,
                // no telemetry (nothing is sent, so consent is still honoured), and tell the user
                // where the file is so they can move or repair it.
                _dataUnavailable = true;
                _logger.Error(ex, "Plugin data could not be read; starting in a disabled state.");
                try {
                    args.Api.Notifications.Add(new NotificationMessage(
                        "gs-data-unreadable",
                        Loc.data_unreadable(Path.Combine(args.Api.UserDataDir, "gs_data.json")),
                        NotificationSeverity.Error));
                }
                catch (Exception notifyEx) {
                    _logger.Error(notifyEx, "Could not surface the unreadable-data notification");
                }

                return;
            }

            // Initialize the per-item hash index used for diff-based sync
            GsSyncHashIndex.Initialize(args.Api.UserDataDir);

            // Initialize Sentry for error tracking
            GsSentry.Initialize();

            // Initialize PostHog for product analytics
            GsPostHog.Initialize();

            // Initialize API client
            _apiClient = new GsApiClient();

            // Initialize centralized account linking service
            _linkingService = new GsAccountLinkingService(_apiClient, args.Api);

            // Initialize settings view model
            // Create settings with the linking service dependency.
            _settings = new GsPluginSettingsViewModel(
                args.Api.UserDataDir, _linkingService, _apiClient, this) {
                HistoryImporter = new GsPlayHistoryImporter(
                    _apiClient,
                    () => args.Api.Library.Games,
                    () => args.Api.Library.GameSessions,
                    (sourceId) => args.Api.Library.Sources.Get(sourceId)?.Name)
            };

            // Load saved privacy preferences before starting either telemetry SDK.
            GsSentry.ApplyPreferences();
            GsPostHog.ApplyPreferences();

            // Initialize scrobbling service
            var integrationAccountReader = new GsIntegrationAccountReader(args.Api);
            _scrobblingService = new GsScrobblingService(_apiClient, integrationAccountReader, args.Api.Library,
                new GsAchievementReader(() => args.Api.Library.GameAchievements));

            // Initialize and register URI handler for automatic account linking
            _uriHandler = new GsUriHandler(args.Api, _linkingService);
            _uriHandler.RegisterUriHandler();

            // Initialize update checker
            _updateChecker = new GsUpdateChecker(args.Api);

            // Initialize server notification service
            _notificationService = new GsNotificationService(args.Api, _apiClient, GsPluginPlugin.Id);

            _nativeUi = new GsNativeUi(
                () => PlayniteApi.MainView.SwitchToViewAsync(DashboardViewId),
                QueueLibrarySync,
                () => PlayniteApi.MainView.OpenPluginSettingsAsync(GsPluginPlugin.Id),
                async (gameId) => await _apiClient.GetGameData(gameId),
                (message) => PlayniteApi.Dialogs.ShowMessageAsync(message, "Game Scrobbler"));

            GsAccountLinkingService.LinkingStatusChanged += OnLinkingStatusChanged;

            // Run startup sequence asynchronously (non-blocking)
            _ = RunStartupAsync();
        }

        /// <summary>
        /// Shared wrapper for the Playnite event-handler overrides. Skips <paramref name="body"/>
        /// when tracking is paused, and turns any unhandled exception into a log entry plus a
        /// Sentry report so a fault in one handler cannot take Playnite down with it.
        /// </summary>
        /// <param name="name">Handler name used in the log and Sentry messages.</param>
        /// <param name="body">Handler work, run only when tracking is not paused.</param>
        private static async Task GuardedAsync(string name, Func<Task> body) {
            if (GsDataManager.IsTrackingPaused) {
                return;
            }

            try {
                await body();
            }
            catch (Exception ex) {
                _logger.Error(ex, $"Unhandled exception in {name}");
                GsSentry.CaptureException(ex, $"Unhandled exception in {name}");
            }
        }

        private async Task RunStartupAsync() {
            if (GsDataManager.IsTrackingPaused) return;

            // Detect first run before any async work: no prior sync and no token yet.
            bool isFirstRun = GsDataManager.Data.LastSyncAt == null
                && string.IsNullOrEmpty(GsDataManager.Data.InstallToken);
            try {
                // Sends nothing while the telemetry question is unanswered.
                GsPostHog.CapturePluginStarted(isFirstRun);

                // Not awaited: neither our own sync nor the link offer may wait for the answer.
                _ = AskAboutTelemetryAsync(isFirstRun).LogFaults("Telemetry question failed");

                if (isFirstRun) {
                    PrepareLinkOffer();
                    PlayniteApi.Notifications.Add(new NotificationMessage(
                        "gs-first-run-setup",
                        "Game Scrobbler: Setting up for the first time\u2026",
                        NotificationSeverity.Info));
                }

                // Start install-token registration immediately, in parallel with the independent
                // startup work below. v4 sync is token-authenticated, so the task is joined just
                // before the first sync rather than sending an unauthenticated begin request.
                var tokenTask = EnsureInstallTokenAsync();
                _ = FetchNotificationsAfterTokenAsync(tokenTask);

                // Re-check after token registration (opt-out or opt-back-in can land during startup)
                if (GsDataManager.IsTrackingPaused) return;

                var refreshTask = GsAllowedPlugins.RefreshAsync(_apiClient)
                    .LogFaults("Plugin refresh failed, continuing with cached/hardcoded list");
                var updateTask = _updateChecker.CheckForUpdateAsync()
                    .LogFaults("Update check failed");
                try {
                    await Task.WhenAll(refreshTask, updateTask);
                }
                catch (Exception) {
                    // Both tasks are best-effort and LogFaults already logged the failure.
                    // Swallow here so a failed refresh or update check cannot abort the
                    // startup work below.
                }

                // Re-check after async steps (opt-out or opt-back-in can land during startup)
                if (GsDataManager.IsTrackingPaused) return;

                // Flush pending scrobbles fire-and-forget so library sync starts immediately.
                // The periodic timer below catches any items not flushed by the time it fires.
                _ = _apiClient.FlushPendingScrobblesAsync().LogFaults("Startup flush failed");

                // Start periodic flush timer — every 5 minutes, retry any remaining queued scrobbles.
                // Guarded by _timerLock so a Dispose() racing this (e.g. plugin unloaded or
                // Playnite closed shortly after startup) can't create a timer after shutdown
                // already ran, which would otherwise leak an un-disposed Timer for the life
                // of the process.
                lock (_timerLock) {
                    if (!_disposed) {
                        _pendingFlushTimer = new Timer(_ => {
                            if (_disposed) return;
                            var api = _apiClient;
                            if (api == null || GsDataManager.IsTrackingPaused) return;
                            try {
                                _ = api.FlushPendingScrobblesAsync().LogFaults("Periodic pending flush failed");
                                if (_syncOwed) {
                                    _ = SyncLibraryAndAchievementsAsync().LogFaults("Periodic sync retry failed");
                                }
                            }
                            catch (ObjectDisposedException) {
                                // Timer fired after Dispose() — safe to ignore
                            }
                        }, null, (int)TimeSpan.FromMinutes(5).TotalMilliseconds, (int)TimeSpan.FromMinutes(5).TotalMilliseconds);
                    }
                }

                await tokenTask;
                if (GsDataManager.IsTrackingPaused) {
                    _logger.Info("Startup tracking work skipped: waiting for Playnite restart.");
                    return;
                }

                var startupSyncResult = (await SyncLibraryAndAchievementsAsync()).library;
                if (startupSyncResult == SyncLibraryResult.Cooldown) {
                    _logger.Info("Startup library sync skipped: sync cooldown is still active.");
                }

                if (isFirstRun) {
                    PlayniteApi.Notifications.Remove("gs-first-run-setup");
                    if (startupSyncResult == SyncLibraryResult.Success) {
                        PlayniteApi.Notifications.Add(new NotificationMessage(
                            "gs-first-run-done",
                            "Game Scrobbler: Setup complete \u2014 your library has been synced.",
                            NotificationSeverity.Info));
                    }
                    else if (startupSyncResult == SyncLibraryResult.Error) {
                        PlayniteApi.Notifications.Add(new NotificationMessage(
                            "gs-first-run-error",
                            "Game Scrobbler: First-time sync failed. It will retry automatically on next launch.",
                            NotificationSeverity.Error));
                    }
                }

                SyncDeviceLabel();

                GsPostHog.Capture("startup_completed", new Dictionary<string, object> {
                    { "sync_result", startupSyncResult.ToString() }
                });
            }
            catch (Exception ex) {
                _logger.Error(ex, "Unhandled exception in RunStartupAsync");
                GsSentry.CaptureException(ex, "Unhandled exception in RunStartupAsync");
            }
            finally {
                if (isFirstRun) {
                    PlayniteApi.Notifications.Remove("gs-first-run-setup");
                }

                // Nobody would see it while Playnite closes. The next start makes the offer then.
                if (!_disposed) {
                    OfferLinkingOnce(PlayniteApi.Notifications);
                }
            }
        }

        internal const string LinkPromptId = "gs-first-run-link";

        /// <summary>Remembers the offer from the start of a first run, which can end before it is made.</summary>
        internal static void PrepareLinkOffer() {
            if (!GsDataManager.Data.LinkPromptShown) {
                GsDataManager.MutateAndSave(d => d.LinkPromptPending = true);
            }
        }

        /// <summary>
        /// Asks once Playnite's window is on screen. That can be much later, when Playnite starts
        /// in the tray.
        /// </summary>
        private async Task AskAboutTelemetryAsync(bool isFirstRun) {
            bool isReady;
            do {
                // First of all a pause: Playnite is still waiting for its plugins to load here.
                await Task.Delay(1000);
                if (_disposed || GsDataManager.Data.TelemetryChoiceMade) {
                    return;
                }

                isReady = UIDispatcher.Invoke(
                    () => Application.Current?.MainWindow is { IsLoaded: true, IsVisible: true });
            } while (!isReady);

            await UIDispatcher.InvokeAsync(() => {
                _ = GsTelemetryQuestion.Ask(
                    () => GsTelemetryQuestion.ShowWindow(
                        PlayniteApi.CreateWindow,
                        Application.Current.MainWindow,
                        _settings.OfferedTelemetry,
                        PlayniteApi.AppInfo.Mode == AppMode.Fullscreen),
                    () => _disposed || _settings.IsEditing,
                    _settings.SaveTelemetryChoice,
                    isFirstRun);
            });
        }

        public override Task OnGamepadButtonStateChangedAsync(OnGamepadButtonStateChangedArgs args) {
            UIDispatcher.Invoke(() => GsTelemetryQuestion.OnControllerButton(args.Button, args.State));
            return Task.CompletedTask;
        }

        /// <summary>
        /// Tells a new user once that this PC can be linked to an account. Remembered before it is
        /// shown, so that neither dismissing it nor a restart brings it back.
        /// </summary>
        internal static void OfferLinkingOnce(INotificationsAPI notifications) {
            if (GsDataManager.IsTrackingPaused || !GsDataManager.Data.LinkPromptPending) {
                return;
            }

            try {
                GsDataManager.MutateAndSave(d => {
                    d.LinkPromptPending = false;
                    d.LinkPromptShown = true;
                });
                if (GsDataManager.IsAccountLinked) {
                    return;
                }

                Action open = () => {
                    notifications.Remove(LinkPromptId);
                    _ = GsHubShell.Link().Run(CancellationToken.None).LogFaults("Opening the linking page failed");
                };
                notifications.Add(new NotificationMessage(
                    LinkPromptId, Loc.first_run_link_prompt(), NotificationSeverity.Info, open));

                // Linking can finish on another thread just before the notification is there.
                if (GsDataManager.IsAccountLinked) {
                    notifications.Remove(LinkPromptId);
                }
            }
            catch (Exception ex) {
                _logger.Warn(ex, "Could not offer to link an account");
            }
        }

        private void OnLinkingStatusChanged(object? sender, EventArgs e) {
            if (!GsDataManager.IsAccountLinked) {
                return;
            }

            try {
                UIDispatcher.Invoke(() => PlayniteApi.Notifications.Remove(LinkPromptId));
            }
            catch (Exception ex) {
                _logger.Warn(ex, "Could not remove the linking notification");
            }

            SyncDeviceLabel();
        }

        /// <summary>Makes up for a name that could not be sent when the settings were saved.</summary>
        private void SyncDeviceLabel() {
            if (_apiClient is { } api) {
                _ = GsPluginSettingsViewModel.SyncDeviceLabelAsync(api).LogFaults("Failed to update the device name");
            }
        }

        /// <summary>
        /// Fired before a game launches. Playnite 11 alpha exposes the real game lifecycle
        /// callbacks, so the SessionIds-diffing workaround this branch used while the API was
        /// missing is gone, and stops are reported again rather than being inferred at exit.
        /// </summary>
        public override async Task OnGameStartingAsync(OnGameStartingEventArgs args) {
            if (_dataUnavailable) return;
            await GuardedAsync("OnGameStartingAsync", async () => {
                GsPostHog.Capture("game_session_started", new Dictionary<string, object> {
                    { "platform_id", args.Game?.LibraryId ?? "unknown" }
                });
                await _scrobblingService.OnGameStartAsync(args.Game);
            });
        }

        /// <summary>
        /// Fired when the game process exits. OnGameStoppedEventArgs carries no Game of its own;
        /// it nests the starting args that opened the session.
        /// </summary>
        public override async Task OnGameStoppedAsync(OnGameStoppedEventArgs args) {
            if (_dataUnavailable) return;
            await GuardedAsync("OnGameStoppedAsync", async () => {
                GsPostHog.Capture("game_session_ended", new Dictionary<string, object> {
                    { "elapsed_seconds", args.StoppedArgs?.SessionLength ?? 0 },
                    { "platform_id", args.StartingArgs?.Game?.LibraryId ?? "unknown" }
                });
                await _scrobblingService.OnGameStoppedAsync(args.StartingArgs?.Game);
            });
        }

        public override async Task OnApplicationShutdownAsync(OnApplicationShutdownArgs args) {
            if (_dataUnavailable) return;
            await GuardedAsync("OnApplicationShutdownAsync", async () => {
                GsPostHog.Capture("plugin_stopped");
                await _scrobblingService.OnApplicationStoppedAsync();
            });
        }

        /// <summary>
        /// Runs after a library plugin finishes importing, which is when new games appear.
        /// </summary>
        public override async Task OnLibraryUpdateFinishedAsync(OnLibraryUpdateFinishedArgs args) {
            if (_dataUnavailable) return;
            await GuardedAsync("OnLibraryUpdateFinishedAsync", async () => {
                GsPostHog.Capture("library_synced", new Dictionary<string, object> {
                    { "game_count", PlayniteApi.Library.Games?.Count ?? 0 }
                });
                var librarySyncResult = (await SyncLibraryAndAchievementsAsync()).library;
                if (librarySyncResult == SyncLibraryResult.Cooldown) {
                    _logger.Info("Library updated sync skipped: sync cooldown is still active.");
                }
            });
        }

        /// <summary>
        /// Called when the game collection changes; starts a library sync when games are added.
        /// </summary>
        public override async Task OnGameCollectionChange(DataCollectionChangeArgs<Game> args) {
            if (_dataUnavailable) return;
            await GuardedAsync("OnGameCollectionChange", async () => {
                // AddedItems is declared non-nullable, but alpha 11.0.11.0 passes null for some
                // changes: a Steam import threw here five times in a minute before this guard.
                if (args.AddedItems?.Count > 0) {
                    _ = SyncLibraryAndAchievementsAsync().LogFaults("Library sync after game add failed");
                }

                await Task.CompletedTask;
            });
        }

        /// <summary>
        /// Called when stored achievements change. Playnite imports them in an operation of its own
        /// that starts after <see cref="OnLibraryUpdateFinishedAsync"/> and again after a game
        /// exits, so the library callbacks alone would always miss the newest unlocks.
        /// </summary>
        public override async Task OnGameAchievementCollectionChange(DataCollectionChangeArgs<GameAchievement> args) {
            if (_dataUnavailable) return;
            await GuardedAsync("OnGameAchievementCollectionChange", () => {
                if (GsDataManager.Data.SyncAchievements) ScheduleAchievementSync();
                return Task.CompletedTask;
            });
        }

        /// <summary>Syncs once achievements have stopped changing; each call restarts the wait.</summary>
        private void ScheduleAchievementSync() {
            lock (_timerLock) {
                if (_disposed) return;
                _achievementSyncTimer ??= new Timer(_ => {
                    if (_disposed) return;

                    // The library goes first because its games carry the achievement counts.
                    _ = SyncLibraryAndAchievementsAsync().LogFaults("Sync after achievement change failed");
                });
                _achievementSyncTimer.Change(_achievementSyncDelay, Timeout.InfiniteTimeSpan);
            }
        }

        public override ICollection<AppViewItemDescriptor>? GetAppViewItemDescriptors(GetAppViewItemDescriptorsArgs args) {
            // Opted-out installs keep the entry; it opens the native opted-out panel.
            if (_dataUnavailable) return null;

            string? iconPath = null;
            try {
                var candidate = Path.Combine(Path.GetDirectoryName(GetType().Assembly.Location) ?? string.Empty, "icon.png");
                if (File.Exists(candidate)) iconPath = candidate;
            }
            catch (Exception ex) {
                _logger.Warn(ex, "Failed to locate sidebar icon");
            }

            return new[] {
                new AppViewItemDescriptor(
                    DashboardViewId,
                    "Game Scrobbler",
                    iconPath != null ? (_) => UIIcon.FromBitmapFile(iconPath) : (_) => UIIcon.FromFontIcon("f11b", Fonts.NerdFont),
                    iconPath != null ? (_) => UIIcon.FromBitmapFile(iconPath) : (_) => UIIcon.FromFontIcon("f11b", Fonts.NerdFont))
            };
        }

        public override AppViewItem? GetAppViewItem(GetAppViewItemsArgs args) {
            if (_dataUnavailable) return null;
            if (args.ViewId == DashboardViewId) {
                return new GsDashboardView(CreateDashboardSurface);
            }

            return null;
        }

        /// <summary>
        /// Supplies this install's Game Scrobbler data for a single game so themes can
        /// bind to it (see <see cref="GsGameDataPresenter"/> for the binding shape).
        /// This is the Playnite 11 replacement for the Playnite 10 custom-element and
        /// PluginSettings-binding surfaces, which no longer exist in the v11 SDK.
        ///
        /// Returns null while tracking is paused, or for games we would never have synced, so
        /// themes get no presenter at all rather than one that is permanently empty.
        /// </summary>
        public override PluginGameDataPresenter? GetPluginGameDataPresenter(GetPluginGameDataPresenterArgs args) {
            if (_dataUnavailable || GsDataManager.IsTrackingPaused) return null;

            var game = args.Game;
            if (game == null || string.IsNullOrEmpty(game.Id)) return null;

            // The same predicate sync uses. A direct AllowedPluginIds lookup matches no Playnite 11
            // library once the list has been fetched.
            if (!GsAllowedPlugins.IsAllowed(game)) {
                return null;
            }

            return new GsGameDataPresenter(_apiClient, game.Id);
        }

        public override async Task<PluginSettingsHandler?> GetSettingsHandlerAsync(GetSettingsHandlerArgs args) {
            return new GsPluginSettingsHandler(_settings);
        }

        public override ICollection<MenuItemDescriptor>? GetAppMenuItemDescriptors(GetAppMenuItemDescriptorsArgs args)
            => _nativeUi == null ? null : GsNativeUi.GetAppMenuItemDescriptors();

        public override ICollection<MenuItemImpl>? GetAppMenuItems(GetAppMenuItemsArgs args)
            => _nativeUi?.GetAppMenuItems(args.ItemId);

        public override ICollection<MenuItemDescriptor> GetGameMenuItemDescriptors(GetGameMenuItemDescriptorsArgs args)
            => _nativeUi == null ? [] : GsNativeUi.GetGameMenuItemDescriptors();

        public override ICollection<MenuItemImpl>? GetGameMenuItems(GetGameMenuItemsArgs args)
            => _nativeUi?.GetGameMenuItems(args.ItemId, args.Games);

        public override ICollection<SidebarItemDescriptor>? GetSidebarItemDescriptors(GetSidebarItemDescriptorsArgs args)
            => _nativeUi == null ? null : GsNativeUi.GetSidebarItemDescriptors();

        public override ICollection<SidebarItem>? GetSidebarItems(GetSidebarItemsArgs args)
            => _nativeUi?.GetSidebarItems(args.Id, UIIcon.FromFontIcon("f11b", Fonts.NerdFont));

        public override ICollection<SearchItem>? GetGlobalSearchItems(GetGlobalSearchItemsArgs args)
            => _nativeUi?.GetSearchItems();

        /// <summary>Queues a sync the user asked for as a Playnite background operation.</summary>
        private void QueueLibrarySync() {
            PlayniteApi.AddBackgroundOperation(new GsLibrarySyncOperation(
                async () => {
                    var (library, achievements) = await SyncLibraryAndAchievementsAsync();
                    return GsLibrarySyncOperation.Combine(library, achievements);
                },
                (message) => PlayniteApi.Notifications.Add(new NotificationMessage(
                    "gs-manual-sync", $"Game Scrobbler: {message}", NotificationSeverity.Info))));
        }

        /// <summary>
        /// Builds the content of the dashboard app view, which <see cref="GsDashboardView"/> asks
        /// for again whenever a different dashboard has to be shown.
        /// </summary>
        private System.Windows.Controls.Control CreateDashboardSurface(GsDashboardKind kind) {
            void OpenSettings() => _ = PlayniteApi.MainView.OpenPluginSettingsAsync(GsPluginPlugin.Id)
                .LogFaults("Opening settings from the dashboard failed");

            return kind switch {
                GsDashboardKind.OptedOut => new OptedOutView(_apiClient, OpenSettings),
                GsDashboardKind.Native => new GsNativeDashboardView(
                    new GsHubClient(GetDashboardTokenAsync),
                    (tab) => new MySidebarView(_apiClient, WebViewUserDataFolder, OpenSettings, tab, hidesSiteMenu: true),
                    QueueLibrarySync,
                    OpenSettings,
                    new GsLocalCovers(() => PlayniteApi.Library.Games, PlayniteApi.Library.GetFullFilePath).Find,
                    new GsLocalGames(new GsPlaynite(PlayniteApi), GetGameIdsAsync)),
                _ => new MySidebarView(_apiClient, WebViewUserDataFolder, OpenSettings)
            };
        }

        /// <summary>
        /// The dashboard can be opened before startup has registered the install, or after that
        /// failed, and requesting a dashboard token needs the install token.
        /// </summary>
        private async Task<string?> GetDashboardTokenAsync() {
            await EnsureInstallTokenReadyAsync();
            return await _apiClient.GetDashboardToken();
        }

        private async Task<GameIdsRes?> GetGameIdsAsync() {
            await EnsureInstallTokenReadyAsync();
            return await _apiClient.GetGameIds();
        }

        /// <summary>
        /// Registers an install token on demand from a user-initiated action (e.g. the
        /// "Delete My Data" button). Startup token registration can fail on a transient
        /// network error and does not retry until the next Playnite restart, which would
        /// otherwise leave a token-authenticated action failing for the whole session.
        /// Reuses the same gated registration + rotation-recovery logic as startup.
        /// </summary>
        internal Task EnsureInstallTokenReadyAsync() => EnsureInstallTokenAsync();

        /// <summary>
        /// Ensures the install has an auth token stored in GsData.
        /// Starts in parallel with other startup work and is awaited before the first v4 sync.
        ///
        /// Flow:
        ///   - If a token is already stored → nothing to do.
        ///   - If no token → register. On success store the token.
        ///   - If the local token was lost → rotate to a new InstallID and register that one.
        ///   - Persisting the token is guarded against a concurrent opt-out.
        /// </summary>
        private async Task EnsureInstallTokenAsync() {
            if (!string.IsNullOrEmpty(GsDataManager.Data.InstallToken)) {
                return;
            }

            // Serialize the entire registration + conflict-recovery sequence. Startup and
            // on-demand callers can otherwise enter concurrently with an empty token and both
            // register, producing a 409 and a RotateInstallId() that races the in-flight
            // registration. The gate is held across registration, token storage, rotation, and retry.
            await _installTokenGate.WaitAsync();
            try {
                // Re-check under the gate: a concurrent caller may have stored a token while we
                // waited, making our registration redundant.
                if (!string.IsNullOrEmpty(GsDataManager.Data.InstallToken)) {
                    return;
                }

                await EnsureInstallTokenCoreAsync();
            }
            finally {
                _installTokenGate.Release();
            }
        }

        /// <summary>
        /// Performs the actual token registration and 409 rotation-recovery. Always invoked
        /// under <see cref="_installTokenGate"/> by <see cref="EnsureInstallTokenAsync"/>, so
        /// concurrent startup and on-demand callers run one at a time.
        /// </summary>
        private async Task EnsureInstallTokenCoreAsync() {
            var installId = GsDataManager.Data.InstallID;
            if (string.IsNullOrEmpty(installId)) {
                _logger.Warn("EnsureInstallTokenAsync: no InstallID available, skipping registration");
                return;
            }

            try {
                _logger.Info("Registering install token with server");

                RegisterInstallTokenRes result = null;
                for (int attempt = 0; attempt < 3; attempt++) {
                    if (attempt > 0) {
                        await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt)));
                    }

                    result = await _apiClient.RegisterInstallToken(installId);
                    if (result != null) break;
                    _logger.Warn($"EnsureInstallTokenAsync: attempt {attempt + 1}/3 returned null");
                }

                if (result == null) {
                    _logger.Warn("EnsureInstallTokenAsync: all registration attempts failed; will retry on next startup");
                    return;
                }

                if (result.success && !string.IsNullOrEmpty(result.token)) {
                    if (GsDataManager.SetInstallTokenIfActive(result.token)) {
                        _logger.Info("Install token registered and stored successfully");
                    }
                    else {
                        _logger.Warn("EnsureInstallTokenAsync: opt-out occurred during registration; token discarded");
                    }

                    return;
                }

                if (result.error_code == "PLAYNITE_TOKEN_ALREADY_REGISTERED") {
                    _logger.Warn("EnsureInstallTokenAsync: lost-token conflict — rotating InstallID and re-registering");
                    var newInstallId = GsDataManager.RotateInstallId();
                    var retryResult = await _apiClient.RegisterInstallToken(newInstallId);
                    if (retryResult != null && retryResult.success && !string.IsNullOrEmpty(retryResult.token)) {
                        if (GsDataManager.SetInstallTokenIfActive(retryResult.token)) {
                            _logger.Info("Install token recovered via InstallID rotation");
                        }
                        else {
                            _logger.Warn("EnsureInstallTokenAsync: opt-out during retry registration; token discarded");
                        }
                    }
                    else {
                        _logger.Warn("EnsureInstallTokenAsync: re-registration after rotation failed; will retry on next startup");
                    }

                    return;
                }

                _logger.Warn($"EnsureInstallTokenAsync: unexpected registration result — " +
                    $"success={result.success}, error_code={result.error_code ?? "(none)"}, " +
                    $"error={result.error ?? "(none)"}");
            }
            catch (Exception ex) {
                _logger.Error(ex, "EnsureInstallTokenAsync failed");
                GsSentry.CaptureException(ex, "EnsureInstallTokenAsync failed");
            }
        }

        private async Task FetchNotificationsAfterTokenAsync(Task tokenTask) {
            try {
                await tokenTask.ConfigureAwait(false);
                if (GsDataManager.IsTrackingPaused) return;
                await _notificationService.FetchAndShowNotificationsAsync().ConfigureAwait(false);
            }
            catch (Exception ex) {
                _logger.Warn(ex, "Server notification fetch failed");
            }
        }

        /// <summary>
        /// Syncs the library and then the achievements of its games. One run at a time covers both,
        /// so no library upload can start while achievements are being read and sent.
        /// </summary>
        private async Task<(SyncLibraryResult library, SyncLibraryResult achievements)> SyncLibraryAndAchievementsAsync() {
            var service = _scrobblingService;
            if (service == null || GsDataManager.IsTrackingPaused) {
                return (SyncLibraryResult.Skipped, SyncLibraryResult.Skipped);
            }

            if (Interlocked.CompareExchange(ref _syncInFlight, 1, 0) != 0) {
                _logger.Info("Sync already in flight; trying again later.");
                _syncOwed = true;
                return (SyncLibraryResult.Skipped, SyncLibraryResult.Skipped);
            }

            try {
                _syncOwed = false;
                var games = PlayniteApi.Library.Games;
                var library = GsSyncHashIndex.HasLibraryBaseline
                    ? await service.SyncLibraryDiffAsync(games)
                    : await service.SyncLibraryFullAsync(games);

                // Achievements must not be sent ahead of their games.
                if (library != SyncLibraryResult.Success && library != SyncLibraryResult.Skipped) {
                    return (library, SyncLibraryResult.Skipped);
                }

                var achievements = await service.SyncAchievementsAsync(games);
                if (achievements == SyncLibraryResult.Deferred) _syncOwed = true;
                return (library, achievements);
            }
            finally {
                Interlocked.Exchange(ref _syncInFlight, 0);
            }
        }

        public override async ValueTask DisposeAsync() {
            // The flush timer is created several awaits into startup, so a shutdown racing
            // startup could otherwise dispose the field before it was assigned, or miss a
            // timer assigned right after. Take the same lock the creation path takes.
            bool alreadyDisposed;
            lock (_timerLock) {
                alreadyDisposed = _disposed;
                _disposed = true;
            }

            if (!alreadyDisposed) {
                GsAccountLinkingService.LinkingStatusChanged -= OnLinkingStatusChanged;

                // Clean up active game session on shutdown
                if (!_dataUnavailable && !GsDataManager.IsTrackingPaused) {
                    try {
                        GsPostHog.Capture("plugin_stopped");
                        await _scrobblingService.OnApplicationStoppedAsync();
                    }
                    catch (Exception ex) {
                        _logger.Error(ex, "Error during application stop cleanup");
                    }
                }

                lock (_timerLock) {
                    try {
                        _pendingFlushTimer?.Dispose();
                        _pendingFlushTimer = null;
                        _achievementSyncTimer?.Dispose();
                        _achievementSyncTimer = null;
                    }
                    catch (Exception ex) {
                        _logger.Error(ex, "Error disposing flush timer");
                    }
                }

                try {
                    GsPostHog.Shutdown();
                }
                catch (Exception ex) {
                    _logger.Error(ex, "Error closing PostHog");
                }

                try {
                    GsSentry.Shutdown();

                    // Only here. Consent changes call Shutdown() too, and detaching the global
                    // handlers there would let a privacy preference disable the plugin's own
                    // fault observation; process teardown is the one moment it is right to.
                    GsSentry.ReleaseGlobalExceptionHandlers();
                }
                catch (Exception ex) {
                    _logger.Error(ex, "Error closing Sentry");
                }

                try {
                    _installTokenGate.Dispose();
                }
                catch (Exception ex) {
                    _logger.Error(ex, "Error disposing install-token gate");
                }

                _apiClient = null;
                _linkingService = null;
                _uriHandler = null;
                _scrobblingService = null;
            }
        }
    }
}
