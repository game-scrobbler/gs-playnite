using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using GsPlugin.Services;
using GsPlugin.View;
using Playnite.SDK;
using Playnite.SDK.Events;
using Playnite.SDK.Models;
using Playnite.SDK.Plugins;

namespace GsPlugin {
    public class GsPlugin : GenericPlugin {
        internal const string FirstRunLinkNotificationId = "gs-first-run-link";

        private static readonly ILogger _logger = LogManager.GetLogger();

        /// <summary>
        /// Resolves assembly version mismatches at runtime.
        /// Playnite hosts plugins in its own AppDomain and does not honour plugin-level
        /// binding redirects, so we redirect assemblies that ship with the plugin ourselves.
        /// Also registers a safety net for unobserved task exceptions to prevent finalizer crashes.
        /// </summary>
        static GsPlugin() {
            var pluginDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            AppDomain.CurrentDomain.AssemblyResolve += (sender, args) => {
                var name = new AssemblyName(args.Name);

                // Only resolve deps we ship next to GsPlugin.dll. Playnite's AppDomain is
                // shared across every extension — blindly LoadFrom for arbitrary names can
                // pull the wrong assembly (or re-enter resolve). Sentry version skew across
                // plugins is handled by avoiding APIs that differ between versions (see GsSentry).
                if (string.IsNullOrEmpty(name.Name) || name.Name.StartsWith("Playnite", StringComparison.OrdinalIgnoreCase)) {
                    return null;
                }

                // Strip any directory component before combining. The requested name is not
                // ours to trust, and Path.Combine would happily follow "..\..\x" out of the
                // plugin directory. Belt-and-braces: File.Exists below already confines the
                // load, but the intent is that only a bare file name is ever considered.
                var fileName = Path.GetFileName(name.Name);
                if (string.IsNullOrEmpty(fileName) || fileName != name.Name) {
                    return null;
                }

                var path = Path.Combine(pluginDir, fileName + ".dll");
                if (!File.Exists(path)) {
                    return null;
                }

                // Match on identity, not just simple name. This handler is registered on the
                // shared AppDomain, so it is asked to resolve every extension's failures too.
                // The plugin ships very common assemblies (System.Text.Json, System.Memory,
                // Sentry, Microsoft.Extensions.*), and answering another extension's request
                // for, say, System.Text.Json 4.0.1.0 with our 10.x is a silent downgrade or
                // upgrade of a dependency that extension was never compiled against.
                //
                // Our own package set is the exception, and must be, because it legitimately spans
                // majors: Sentry 6.1.0 asks for System.Text.Json 8.0.0.5 while the set we package
                // resolves to 10.0.0.16. Refusing that request is what made 2.8.3 unloadable.
                // GsAssemblyIdentity.CanServe holds the whole policy, including why the requesting
                // assembly cannot be used to tell the two apart.
                try {
                    var candidate = AssemblyName.GetAssemblyName(path);
                    if (!GsAssemblyIdentity.CanServe(name, candidate)) {
                        return null;
                    }
                }
                catch {
                    // Unreadable metadata — decline rather than guess.
                    return null;
                }

                return Assembly.LoadFrom(path);
            };

            // UnobservedTaskException handling is centralized in
            // GsSentry.EnsureGlobalExceptionHandlers(), which the constructor installs through
            // ApplyPreferences() regardless of consent. It filters by plugin origin, captures to
            // Sentry only when telemetry is enabled, and always calls SetObserved().
        }

        /// <summary>
        /// Private WebView2 profile directory, kept inside the plugin's own data folder. The default
        /// profile is derived from the host process and is therefore shared by every Playnite
        /// extension that hosts a WebView2 — including the dashboard's authenticated cookies and the
        /// URL history holding its access_token.
        /// </summary>
        private string WebViewUserDataFolder => Path.Combine(GetPluginUserDataPath(), "WebView2");

        private GsPluginSettingsViewModel _settings { get; set; }
        private GsApiClient _apiClient;
        private GsAccountLinkingService _linkingService;
        private GsUriHandler _uriHandler;
        private GsScrobblingService _scrobblingService;
        private readonly GsLibrarySyncCoordinator _librarySyncCoordinator;
        private GsAchievementAggregator _achievementHelper;
        private GsUpdateChecker _updateChecker;
        private GsNotificationService _notificationService;

        /// <summary>One for the whole session, so the user returns to the page they left.</summary>
        private GsDashboardHost _sidebarDashboard;
        private bool _disposed;

        /// <summary>
        /// Set when <see cref="GsDataManager.Initialize"/> could not read the data file. Every
        /// entry point below returns early on it, because the services it would use were never
        /// constructed. Checked before <see cref="GsDataManager.IsOptedOut"/>, which reports false
        /// when data is unavailable and so cannot stand in for this.
        /// </summary>
        private readonly bool _dataUnavailable;
        private int _achievementSyncInFlight;
        private Timer _pendingFlushTimer;
        private readonly GsAchievementChangeMonitor _achievementChanges;
        private Timer _achievementChangeTimer;

        /// <summary>
        /// Synchronizes _pendingFlushTimer creation (OnApplicationStarted, after several
        /// awaits) with its disposal (Dispose()) so a shutdown racing startup can't leave
        /// an orphaned timer created after _disposed was already set.
        /// </summary>
        private readonly object _timerLock = new object();

        /// <summary>
        /// Serializes the install-token registration flow so startup (EnsureInstallTokenAsync)
        /// and on-demand callers (EnsureInstallTokenReadyAsync, e.g. the "Delete My Data"
        /// button) cannot register concurrently and double-register the install.
        /// </summary>
        private readonly SemaphoreSlim _installTokenGate = new SemaphoreSlim(1, 1);

        /// <summary>
        /// Unique identifier for the plugin itself.
        /// </summary>
        public override Guid Id { get; } = Guid.Parse("32975fed-6915-4dd3-a230-030cdc5265ae");

        /// <summary>
        /// Constructor for the plugin. Initializes all required services and components.
        /// </summary>
        /// <param name="api">Instance of Playnite API to be injected.</param>
        public GsPlugin(IPlayniteAPI api) : base(api) {
            // Initialize GsDataManager
            try {
                GsDataManager.Initialize(GetPluginUserDataPath(), null);
            }
            catch (Exception ex) {
                // Initialize deliberately refuses to invent a fresh install over a file it could
                // not read: consent lives in that file, and a new identity would silently re-enable
                // telemetry for someone who had opted out. Preserving it is right. Letting the
                // throw escape the constructor was not: the extension then failed to construct at
                // all, so settings, "Delete My Data" and opt-out were unreachable and the only
                // remedy was deleting the file by hand.
                //
                // Stay constructed and completely inert instead: no services, no sync, no
                // scrobbling, no telemetry (nothing is sent, so consent is still honoured), and
                // tell the user where the file is so they can move or repair it.
                _dataUnavailable = true;
                _logger.Error(ex, "Plugin data could not be read; starting in a disabled state.");
                Properties = new GenericPluginProperties { HasSettings = false };
                try {
                    PlayniteApi.Notifications.Add(new NotificationMessage(
                        "gs-data-unreadable",
                        GsLocalization.Format("LOCGsPluginDataUnreadable",
                            "Game Scrobbler could not read its saved data and is disabled for this session. "
                            + "The file was left untouched at {0} so it can be repaired or removed.",
                            Path.Combine(GetPluginUserDataPath(), "gs_data.json")),
                        NotificationType.Error));
                }
                catch (Exception notifyEx) {
                    _logger.Error(notifyEx, "Could not surface the unreadable-data notification");
                }

                return;
            }

            // Initialize snapshot manager for diff-based sync
            GsSyncHashIndex.Initialize(GetPluginUserDataPath());

            // Initialize API client
            _apiClient = new GsApiClient();

            // Initialize centralized account linking service
            _linkingService = new GsAccountLinkingService(_apiClient, api);

            // Initialize achievement providers (SuccessStory and Playnite Achievements)
            var successStoryHelper = new GsSuccessStoryHelper(api);
            var playniteAchievementsHelper = new GsPlayniteAchievementsHelper(api);
            _achievementHelper = new GsAchievementAggregator(successStoryHelper, playniteAchievementsHelper);

            // Create settings with linking service and achievement helper dependencies
            _settings = new GsPluginSettingsViewModel(this, _linkingService, _achievementHelper, _apiClient);

            // Load saved privacy preferences before starting either telemetry SDK.
            GsSentry.ApplyPreferences();
            GsPostHog.ApplyPreferences();
            Properties = new GenericPluginProperties {
                HasSettings = true
            };

            // Initialize scrobbling services
            var integrationAccountReader = new GsIntegrationAccountReader(api);
            _scrobblingService = new GsScrobblingService(_apiClient, _achievementHelper, integrationAccountReader);
            _librarySyncCoordinator = new GsLibrarySyncCoordinator(
                () => GsSyncHashIndex.HasLibraryBaseline
                    ? _scrobblingService.SyncLibraryDiffAsync(PlayniteApi.Database.Games)
                    : _scrobblingService.SyncLibraryFullAsync(PlayniteApi.Database.Games),
                () => _disposed ? Task.CompletedTask : SyncAchievementsWithDiffAsync(),
                SetPendingLibrarySyncNotification);
            _scrobblingService.BeginAchievementScan = _librarySyncCoordinator.BeginAchievementScan;
            _achievementChanges = new GsAchievementChangeMonitor(
                _achievementHelper.GetDataStamp,
                () => Application.Current?.Dispatcher.InvokeAsync(SyncChangedAchievementsAsync).Task.Unwrap()
                    ?? Task.FromResult(false));

            // Initialize and register URI handler for automatic account linking
            _uriHandler = new GsUriHandler(api, _linkingService);
            _uriHandler.RegisterUriHandler();
            GsAccountLinkingService.LinkingStatusChanged += OnLinkingStatusChanged;

            // Initialize update checker
            _updateChecker = new GsUpdateChecker(api);

            // Initialize server notification service
            _notificationService = new GsNotificationService(api, _apiClient, Id);

            // Expose the dashboard as a theme-embeddable control so theme developers can place
            // it inside their Desktop or Fullscreen themes. Playnite renders a control named
            // "GameScrobbler_Dashboard" in theme XAML by calling GetGameViewControl below.
            // This is how the plugin becomes usable in Fullscreen mode, which has no sidebar.
            AddCustomElementSupport(new AddCustomElementSupportArgs {
                SourceName = "GameScrobbler",
                ElementList = new List<string> { "Dashboard" }
            });
        }

        /// <summary>
        /// Shared wrapper for the Playnite event-handler overrides. Skips <paramref name="body"/>
        /// when tracking is paused, turns any unhandled exception into a log entry plus a
        /// Sentry report so nothing escapes an "async void" handler and crashes Playnite, and
        /// always invokes <paramref name="callBase"/> afterwards, on every path.
        /// </summary>
        /// <param name="name">Handler name used in the log and Sentry messages.</param>
        /// <param name="callBase">Invokes base.OnXxx(args). Must run on every path.</param>
        /// <param name="body">Handler work, run only when tracking is not paused.</param>
        private static async Task GuardedAsync(string name, Action callBase, Func<Task> body) {
            try {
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
            finally {
                callBase();
            }
        }

        /// <summary>
        /// Called before a game is started. This happens when the user clicks Play but before the game actually launches.
        /// </summary>
        public override async void OnGameStarting(OnGameStartingEventArgs args) {
            if (_dataUnavailable) { base.OnGameStarting(args); return; }
            await GuardedAsync("OnGameStarting", () => base.OnGameStarting(args), async () => {
                GsPostHog.Capture("game_session_started", new Dictionary<string, object> {
                    { "platform_id", args.Game?.PluginId.ToString() ?? "unknown" }
                });
                await _scrobblingService.OnGameStartAsync(args);
            });
        }

        /// <summary>
        /// Called when a game stops running. This happens when the game process exits.
        /// </summary>
        public override async void OnGameStopped(OnGameStoppedEventArgs args) {
            if (_dataUnavailable) { base.OnGameStopped(args); return; }
            await GuardedAsync("OnGameStopped", () => base.OnGameStopped(args), async () => {
                GsPostHog.Capture("game_session_ended", new Dictionary<string, object> {
                    { "elapsed_seconds", args.ElapsedSeconds },
                    { "platform_id", args.Game?.PluginId.ToString() ?? "unknown" }
                });
                await _scrobblingService.OnGameStoppedAsync(args);
            });
        }

        /// <summary>
        /// Called when the application is started and initialized. This is a good place for one-time initialization tasks.
        /// </summary>
        public override async void OnApplicationStarted(OnApplicationStartedEventArgs args) {
            if (_dataUnavailable || GsDataManager.IsTrackingPaused) { base.OnApplicationStarted(args); return; }
            var sw = System.Diagnostics.Stopwatch.StartNew();

            // Detect first run before any async work: no prior sync and no token yet.
            bool isFirstRun = GsDataManager.Data.LastSyncAt == null
                && string.IsNullOrEmpty(GsDataManager.Data.InstallToken);
            try {
                GsPostHog.Capture("plugin_started", new Dictionary<string, object> {
                    { "version", GsSentry.GetPluginVersion() },
                    { "linked", !string.IsNullOrEmpty(GsDataManager.DataOrNull?.LinkedUserId) },
                    { "first_run", isFirstRun }
                });

                if (isFirstRun) {
                    PlayniteApi.Notifications.Add(new NotificationMessage(
                        "gs-first-run-setup",
                        "Game Scrobbler: Setting up for the first time\u2026",
                        NotificationType.Info));
                }

                // Start install-token registration immediately, in parallel with the independent
                // startup work below. v4 sync is token-authenticated, so the task is joined just
                // before the first sync rather than sending an unauthenticated begin request.
                var tokenTask = EnsureInstallTokenAsync();

                // Fire-and-forget: fetch server notifications on a background thread after token
                // registration completes, so we never block the startup critical path and notifications
                // are available even when the token is freshly registered on first run.
                _ = FetchNotificationsAfterTokenAsync(tokenTask);

                // Re-check after token registration (opt-out or opt-back-in can land during startup)
                if (GsDataManager.IsTrackingPaused) { return; }

                // Run refresh and update check in parallel — they are independent network calls.
                // Best-effort: failures are logged but do not block library sync.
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
                if (GsDataManager.IsTrackingPaused) { return; }

                // Flush pending scrobbles fire-and-forget so library sync starts immediately.
                // The periodic timer below catches any items not flushed by the time it fires.
                _ = _apiClient.FlushPendingScrobblesAsync().LogFaults("Startup flush failed");

                // Every five minutes, retry queued scrobbles and reconcile outstanding sync jobs.
                // Started before awaiting the install token, so a failed registration cannot leave
                // the session without retries; the first tick is five minutes away.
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
                                if (_librarySyncCoordinator.HasPendingSyncs()) {
                                    _ = Application.Current?.Dispatcher.InvokeAsync(() => {
                                        if (!_disposed) {
                                            _ = _librarySyncCoordinator.RetryPendingSyncsAsync().LogFaults("Periodic sync reconciliation failed");
                                        }
                                    });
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

                await StartAchievementChangeChecksAsync();
                var startupSyncResult = await _librarySyncCoordinator.SyncLibraryAsync(notifyWhenPending: true);
                if (startupSyncResult == SyncLibraryResult.Cooldown) {
                    _logger.Info("Startup library sync skipped: sync cooldown is still active.");
                }

                if (isFirstRun) {
                    PlayniteApi.Notifications.Remove("gs-first-run-setup");
                    if (startupSyncResult == SyncLibraryResult.Success) {
                        PlayniteApi.Notifications.Add(new NotificationMessage(
                            "gs-first-run-done",
                            "Game Scrobbler: Setup complete \u2014 your library has been synced.",
                            NotificationType.Info));
                    }
                    else if (startupSyncResult == SyncLibraryResult.Error) {
                        PlayniteApi.Notifications.Add(new NotificationMessage(
                            "gs-first-run-error",
                            "Game Scrobbler: First-time sync failed. It will retry automatically on next launch.",
                            NotificationType.Error));
                    }
                }

                // Wait for the library job before syncing achievements that reference its games.
                if (_librarySyncCoordinator.CanSyncAchievements(startupSyncResult)) {
                    _ = SyncAchievementsWithDiffAsync().LogFaults("Startup achievement sync failed");
                }

                sw.Stop();
                GsPostHog.Capture("startup_completed", new Dictionary<string, object> {
                    { "elapsed_ms", sw.ElapsedMilliseconds },
                    { "sync_result", startupSyncResult.ToString() }
                });
            }
            catch (Exception ex) {
                _logger.Error(ex, "Unhandled exception in OnApplicationStarted");
                GsSentry.CaptureException(ex, "Unhandled exception in OnApplicationStarted");
            }
            finally {
                if (isFirstRun) {
                    PlayniteApi.Notifications.Remove("gs-first-run-setup");
                    TryShowFirstRunLinkNotification(PlayniteApi.Notifications, isFirstRun, () => OpenLinkingPageInBrowser());
                }

                base.OnApplicationStarted(args);
            }
        }

        /// <summary>
        /// Called when the application is shutting down. This is the place to clean up resources.
        /// </summary>
        public override async void OnApplicationStopped(OnApplicationStoppedEventArgs args) {
            if (_dataUnavailable) { base.OnApplicationStopped(args); return; }
            await GuardedAsync("OnApplicationStopped", () => base.OnApplicationStopped(args), async () => {
                GsPostHog.Capture("plugin_stopped");
                await _scrobblingService.OnApplicationStoppedAsync();
            });
        }

        /// <summary>
        /// Called when a library update has been finished. This happens after games are imported or metadata is updated.
        /// </summary>
        public override async void OnLibraryUpdated(OnLibraryUpdatedEventArgs args) {
            if (_dataUnavailable) { base.OnLibraryUpdated(args); return; }
            await GuardedAsync("OnLibraryUpdated", () => base.OnLibraryUpdated(args), async () => {
                GsPostHog.Capture("library_synced", new Dictionary<string, object> {
                    { "game_count", PlayniteApi.Database.Games?.Count ?? 0 }
                });
                var librarySyncResult = await _librarySyncCoordinator.SyncLibraryAsync();
                if (librarySyncResult == SyncLibraryResult.Cooldown) {
                    _logger.Info("Library updated sync skipped: sync cooldown is still active.");
                }

                if (_librarySyncCoordinator.CanSyncAchievements(librarySyncResult)) {
                    _ = SyncAchievementsWithDiffAsync().LogFaults("Library-update achievement sync failed");
                }
            });
        }

        /// <summary>
        /// Gets plugin settings or null if plugin doesn't provide any settings.
        /// Called by Playnite when it needs to access the plugin's settings.
        /// </summary>
        /// <param name="firstRunSettings">True if this is the first time settings are being requested (e.g., during first run of the plugin).</param>
        /// <returns>The settings object for this plugin.</returns>
        public override ISettings GetSettings(bool firstRunSettings) {
            if (_dataUnavailable) return null;
            return (ISettings)_settings;
        }

        /// <summary>
        /// Gets plugin settings view or null if plugin doesn't provide settings view.
        /// Called by Playnite when it needs to display the plugin's settings UI.
        /// </summary>
        /// <param name="firstRunSettings">True if this is the first time settings are being displayed (e.g., during first run of the plugin).</param>
        /// <returns>A UserControl that represents the settings view.</returns>
        public override UserControl GetSettingsView(bool firstRunSettings) {
            if (_dataUnavailable) return null;
            return new GsPluginSettingsView();
        }

        /// <summary>
        /// Returns a theme-embeddable control by name. Playnite calls this when a theme
        /// (Desktop or Fullscreen) contains a control named "GameScrobbler_&lt;Name&gt;", which was
        /// registered via <see cref="Plugin.AddCustomElementSupport"/> in the constructor.
        ///
        /// This is the integration point that makes the plugin usable in Fullscreen mode:
        /// Fullscreen has no sidebar, so theme developers place the dashboard control themselves.
        /// </summary>
        /// <param name="args">Requested element name and the current application mode.</param>
        /// <returns>The requested control, or null when unknown or data is unreadable.</returns>
        public override Control GetGameViewControl(GetGameViewControlArgs args) {
            if (_dataUnavailable) {
                return null;
            }

            if (args.Name == "Dashboard") {
                return new GsDashboardHost(CreateDashboardSurface, keepsContent: false);
            }

            return null;
        }

        /// <summary>
        /// Gets sidebar items provided by this plugin.
        /// Called by Playnite when building the sidebar menu.
        /// </summary>
        /// <returns>A collection of SidebarItem objects to be displayed in the sidebar.</returns>
        public override IEnumerable<SidebarItem> GetSidebarItems() {
            if (_dataUnavailable) yield break;

            // Load the icon from the plugin directory, with a fallback if the file is missing or corrupt
            object iconImage = null;
            try {
                var iconPath = Path.Combine(Path.GetDirectoryName(GetType().Assembly.Location), "icon.png");
                if (File.Exists(iconPath)) {
                    iconImage = new Image {
                        Source = new BitmapImage(new Uri(iconPath))
                    };
                }
            }
            catch (Exception ex) {
                _logger.Warn(ex, "Failed to load sidebar icon");
            }

            yield return new SidebarItem {
                Type = (SiderbarItemType)1,
                Title = "Game Scrobbler",
                Icon = iconImage,
                Opened = () => _sidebarDashboard ?? (_sidebarDashboard = new GsDashboardHost(CreateDashboardSurface, keepsContent: true)),
            };
        }

        /// <summary>
        /// Gets main menu items provided by this plugin.
        /// Called by Playnite when building the Extensions top-level menu.
        /// </summary>
        /// <returns>A collection of MainMenuItem objects to be displayed under Extensions → Game Scrobbler.</returns>
        public override IEnumerable<MainMenuItem> GetMainMenuItems(GetMainMenuItemsArgs args) {
            // Nothing here works without readable plugin data.
            if (_dataUnavailable) yield break;
            yield return new MainMenuItem {
                Description = GsLocalization.Get("LOCGsPluginMenuOpenDashboard", "Open Dashboard"),
                MenuSection = "@Game Scrobbler",
                Action = _ => OpenDashboardWindow()
            };
            if (GsDataManager.IsTrackingPaused) {
                yield return new MainMenuItem {
                    Description = GsLocalization.Get("LOCGsPluginMenuOpenSettings", "Open Settings"),
                    MenuSection = "@Game Scrobbler",
                    Action = _ => PlayniteApi.MainView.OpenPluginSettings(Id)
                };
                yield break;
            }

            yield return new MainMenuItem {
                Description = GsLocalization.Get("LOCGsPluginMenuSyncLibrary", "Sync Library Now"),
                MenuSection = "@Game Scrobbler",
                Action = _ => SyncLibraryNow()
            };

            yield return new MainMenuItem {
                Description = GsLocalization.Get("LOCGsPluginMenuOpenSettings", "Open Settings"),
                MenuSection = "@Game Scrobbler",
                Action = _ => PlayniteApi.MainView.OpenPluginSettings(Id)
            };
        }

        /// <summary>
        /// Adds the game's stats to its context menu. Only for one game that Game Scrobbler would
        /// sync: for any other game the server has nothing to show.
        /// </summary>
        public override IEnumerable<GameMenuItem> GetGameMenuItems(GetGameMenuItemsArgs args) {
            if (_dataUnavailable || GsDataManager.IsTrackingPaused || args.Games?.Count != 1 || !GsAllowedPlugins.IsAllowed(args.Games[0])) {
                yield break;
            }

            var game = args.Games[0];
            yield return new GameMenuItem {
                Description = Loc.menu_game_stats(),
                Action = _ => ShowGameStatsAsync(game).LogFaults("Showing game stats failed")
            };
        }

        /// <summary>
        /// Playnite's global search. It matches on the name alone and mixes every extension's
        /// commands, so each name carries the product name.
        /// </summary>
        public override IEnumerable<SearchItem> GetSearchGlobalCommands() {
            if (_dataUnavailable) yield break;
            yield return CreateSearchItem(Loc.menu_open_dashboard(), OpenDashboardWindow);
            if (!GsDataManager.IsTrackingPaused) {
                yield return CreateSearchItem(Loc.menu_sync_library(), SyncLibraryNow);
            }

            yield return CreateSearchItem(Loc.menu_open_settings(), OpenSettings);
        }

        private static SearchItem CreateSearchItem(string name, Action action) =>
            new SearchItem($"Game Scrobbler: {name}", new SearchItemAction(name, action));

        private async Task ShowGameStatsAsync(Game game) {
            var response = await _apiClient.GetGameData(game.Id.ToString());
            PlayniteApi.Dialogs.ShowMessage(GsGameStats.Format(game.Name, response), "Game Scrobbler");
        }

        private void SyncLibraryNow() => _ = SyncLibraryNowAsync().LogFaults("Manual library sync failed");

        /// <summary>Runs a library sync the user asked for and shows how it ended.</summary>
        private async Task SyncLibraryNowAsync() {
            try {
                var result = await _librarySyncCoordinator.SyncLibraryAsync();
                string message;
                if (result == SyncLibraryResult.Success) {
                    message = GsLocalization.Get("LOCGsPluginSyncCompleted", "Library sync completed.");
                }
                else if (result == SyncLibraryResult.Skipped) {
                    message = GsLocalization.Get("LOCGsPluginSyncUpToDate", "Library is already up to date.");
                }
                else if (result == SyncLibraryResult.Pending) {
                    message = GetPendingLibrarySyncMessage();
                }
                else if (result == SyncLibraryResult.InFlight) {
                    message = GsLocalization.Get("LOCGsPluginSyncInFlight", "A library sync is already running.");
                }
                else if (result == SyncLibraryResult.Cooldown) {
                    var expiry = GsDataManager.Data.SyncCooldownExpiresAt
                        ?? GsDataManager.Data.LibraryDiffSyncCooldownExpiresAt;
                    if (expiry.HasValue) {
                        var timeLeft = GsTime.FormatRemaining(expiry.Value - DateTime.UtcNow);
                        message = GsLocalization.Format("LOCGsPluginSyncCooldownFormat",
                            $"Library was already synced recently. Try again in {timeLeft}.", timeLeft);
                    }
                    else {
                        message = GsLocalization.Get("LOCGsPluginSyncCooldownGeneric", "Library was already synced recently. Please try again later.");
                    }
                }
                else {
                    message = GsLocalization.Get("LOCGsPluginSyncFailed", "Library sync failed. Check logs for details.");
                }

                if (_librarySyncCoordinator.CanSyncAchievements(result)) {
                    _ = SyncAchievementsWithDiffAsync().LogFaults("Manual achievement sync failed");
                }

                PlayniteApi.Dialogs.ShowMessage(message, "Game Scrobbler");
            }
            catch (Exception ex) {
                _logger.Error(ex, "Error in Sync Library Now menu action");
                GsSentry.CaptureException(ex, "Error in Sync Library Now menu action");
                PlayniteApi.Dialogs.ShowMessage(GsLocalization.Get("LOCGsPluginSyncError", "Library sync encountered an error."), "Game Scrobbler");
            }
        }

        private void OpenSettings() => PlayniteApi.MainView.OpenPluginSettings(Id);

        /// <summary>Builds the dashboard a <see cref="GsDashboardHost"/> asks for.</summary>
        private FrameworkElement CreateDashboardSurface(GsDashboardKind kind) {
            switch (kind) {
                case GsDashboardKind.OptedOut:
                    return new OptedOutView(_apiClient, OpenSettings);
                case GsDashboardKind.Native:
                    return new GsNativeDashboardView(
                        new GsHubClient(GetDashboardTokenAsync),
                        tab => new MySidebarView(_apiClient, WebViewUserDataFolder, OpenSettings, tab, hidesSiteMenu: true),
                        SyncLibraryNow,
                        OpenSettings,
                        new GsLocalCovers(() => PlayniteApi.Database.Games, PlayniteApi.Database.GetFullFilePath).Find);
                default:
                    return new MySidebarView(_apiClient, WebViewUserDataFolder, OpenSettings);
            }
        }

        /// <summary>
        /// The dashboard can be opened before startup has registered the install, or after that
        /// failed, and requesting a dashboard token needs the install token.
        /// </summary>
        private async Task<string> GetDashboardTokenAsync() {
            await EnsureInstallTokenReadyAsync();
            return await _apiClient.GetDashboardToken();
        }

        private void OpenDashboardWindow() {
            var window = PlayniteApi.Dialogs.CreateWindow(new WindowCreationOptions {
                ShowMinimizeButton = true,
                ShowMaximizeButton = true,
                ShowCloseButton = true
            });
            window.Title = "Game Scrobbler Dashboard";
            window.Width = 1200;
            window.Height = 800;
            var dashboard = new GsDashboardHost(CreateDashboardSurface, keepsContent: false);
            window.Content = dashboard;
            window.Owner = PlayniteApi.Dialogs.GetCurrentAppWindow();
            window.WindowStartupLocation = System.Windows.WindowStartupLocation.CenterOwner;
            window.ShowDialog();
            dashboard.Dispose();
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
        /// Ensures the install has a valid server-issued auth token stored in GsData.
        /// Starts in parallel with other startup work and is awaited before the first v4 sync.
        ///
        /// Flow:
        ///   - If a token is already stored → nothing to do.
        ///   - If no token → call /v2/register. On success store the token.
        ///   - If register returns 409 PLAYNITE_TOKEN_ALREADY_REGISTERED → local token was lost.
        ///     Rotate to a new InstallID (abandoning the old server-side identity) and re-register
        ///     immediately. This is deterministic and requires no missing old token.
        ///   - Persisting the token is guarded against a concurrent opt-out.
        /// </summary>
        private async Task EnsureInstallTokenAsync() {
            if (!string.IsNullOrEmpty(GsDataManager.Data.InstallToken)) {
                // Token already present — nothing to do.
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

                // Retry up to 3 times with exponential backoff (2 s, 4 s) for transient network errors.
                // A non-null result (success or known error code) breaks the loop immediately.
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
                    // SetInstallTokenIfActive atomically checks opt-out and writes under lock,
                    // preventing a race where PerformOptOut() clears the token between our check
                    // and our write.
                    if (GsDataManager.SetInstallTokenIfActive(result.token)) {
                        _logger.Info("Install token registered and stored successfully");
                    }
                    else {
                        _logger.Warn("EnsureInstallTokenAsync: opt-out occurred during registration; token discarded");
                    }

                    return;
                }

                // 409: token already issued for this install ID but the local copy was lost.
                // Recovery: rotate to a fresh InstallID so we can re-register immediately without
                // needing the missing old token. The old server-side identity is abandoned.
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

        /// <summary>
        /// Waits for token registration to complete, then fetches and displays server notifications.
        /// Runs fire-and-forget so it never blocks the startup critical path.
        /// </summary>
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

        internal static bool ShouldShowFirstRunLinkPrompt(bool isFirstRun, bool isAccountLinked, bool isTrackingPaused) {
            return isFirstRun && !isAccountLinked && !isTrackingPaused;
        }

        internal static string BuildLinkPageUrl(string installId) {
            return !string.IsNullOrWhiteSpace(installId)
                ? $"https://gamescrobbler.com/link?install_id={Uri.EscapeDataString(installId)}"
                : "https://gamescrobbler.com/link";
        }

        internal static void OpenLinkingPageInBrowser(Action<ProcessStartInfo> launcher = null) {
            try {
                var startInfo = new ProcessStartInfo(BuildLinkPageUrl(GsDataManager.DataOrNull?.InstallID)) {
                    UseShellExecute = true
                };
                if (launcher != null) {
                    launcher(startInfo);
                }
                else {
                    Process.Start(startInfo);
                }
            }
            catch (Exception ex) {
                _logger.Warn(ex, "Failed to open linking page from first-run notification");
            }
        }

        internal static void TryShowFirstRunLinkNotification(INotificationsAPI notifications, bool isFirstRun, Action onClick) {
            if (notifications == null) {
                return;
            }

            try {
                if (ShouldShowFirstRunLinkPrompt(isFirstRun, GsDataManager.IsAccountLinked, GsDataManager.IsTrackingPaused)) {
                    notifications.Add(new NotificationMessage(
                        FirstRunLinkNotificationId,
                        GsLocalization.Get(
                            "LOCGsPluginFirstRunLinkPrompt",
                            "Already use GameScrobbler? Link this PC in your browser to sync with your existing account."),
                        NotificationType.Info,
                        onClick));

                    // Re-check in case account linking completed concurrently before Add().
                    if (GsDataManager.IsAccountLinked) {
                        notifications.Remove(FirstRunLinkNotificationId);
                    }
                }
            }
            catch (Exception notifyEx) {
                _logger.Warn(notifyEx, "Failed to display first-run link notification");
            }
        }

        internal static void TryDismissFirstRunLinkNotification(INotificationsAPI notifications) {
            if (notifications == null || !GsDataManager.IsAccountLinked) {
                return;
            }

            try {
                notifications.Remove(FirstRunLinkNotificationId);
            }
            catch (Exception ex) {
                _logger.Warn(ex, "Failed to remove first-run link notification after account linking");
            }
        }

        private void OnLinkingStatusChanged(object sender, EventArgs e) {
            TryDismissFirstRunLinkNotification(PlayniteApi.Notifications);
        }

        private static string GetPendingLibrarySyncMessage() =>
            GsLocalization.Get("LOCGsPluginSyncPending", "Your library sync is awaiting confirmation from GameScrobbler.");

        private void SetPendingLibrarySyncNotification(bool isPending) {
            if (isPending) {
                PlayniteApi.Notifications.Add(new NotificationMessage(
                    "gs-library-sync-pending", GetPendingLibrarySyncMessage(), NotificationType.Info));
            }
            else {
                PlayniteApi.Notifications.Remove("gs-library-sync-pending");
            }
        }

        /// <summary>
        /// Runs an achievements sync using full or diff based on whether a snapshot baseline exists.
        /// Guarded against concurrent execution — overlapping calls are skipped.
        /// </summary>
        /// <returns>False when another achievement sync was already running.</returns>
        private async Task<bool> SyncAchievementsWithDiffAsync() {
            if (GsDataManager.IsTrackingPaused) {
                return true;
            }

            if (Interlocked.CompareExchange(ref _achievementSyncInFlight, 1, 0) != 0) {
                _logger.Info("Achievement sync already in flight — skipping.");
                return false;
            }

            try {
                if (GsSyncHashIndex.HasAchievementsBaseline) {
                    await _scrobblingService.SyncAchievementsDiffAsync(PlayniteApi.Database.Games);
                }
                else {
                    await _scrobblingService.SyncAchievementsFullAsync(PlayniteApi.Database.Games);
                }
            }
            catch (Exception ex) {
                _logger.Error(ex, "Achievement sync failed");
                GsSentry.CaptureException(ex, "Achievement sync failed");
            }
            finally {
                Interlocked.Exchange(ref _achievementSyncInFlight, 0);
            }

            return true;
        }

        /// <summary>Every minute, looks for data an achievement addon has written since the last sync.</summary>
        private async Task StartAchievementChangeChecksAsync() {
            await Task.Run(() => _achievementChanges.Start());
            lock (_timerLock) {
                if (_disposed) return;
                _achievementChangeTimer = new Timer(_ => {
                    if (_disposed || GsDataManager.IsTrackingPaused || !GsDataManager.Data.SyncAchievements) return;
                    _ = _achievementChanges.CheckAsync().LogFaults("Sync after achievement change failed");
                }, null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
            }
        }

        /// <summary>
        /// Syncs after an addon updated achievements. The library goes first because its games
        /// carry the achievement counts.
        /// </summary>
        /// <returns>False when another sync was running, so this one has to be repeated.</returns>
        private async Task<bool> SyncChangedAchievementsAsync() {
            if (_disposed) return true;
            var result = await _librarySyncCoordinator.SyncLibraryAsync();
            if (result == SyncLibraryResult.InFlight) return false;

            // Otherwise the library sync failed or is unconfirmed, and its own retry covers achievements.
            return !_librarySyncCoordinator.CanSyncAchievements(result) || await SyncAchievementsWithDiffAsync();
        }

        /// <summary>
        /// Releases resources used by the plugin.
        /// </summary>
        public override void Dispose() {
            bool alreadyDisposed;
            lock (_timerLock) {
                alreadyDisposed = _disposed;
                _disposed = true;

                try {
                    _pendingFlushTimer?.Dispose();
                    _pendingFlushTimer = null;
                    _achievementChangeTimer?.Dispose();
                    _achievementChangeTimer = null;
                }
                catch (Exception ex) {
                    _logger.Error(ex, "Error disposing flush timer");
                }
            }

            if (!alreadyDisposed) {
                GsAccountLinkingService.LinkingStatusChanged -= OnLinkingStatusChanged;

                try {
                    _sidebarDashboard?.Dispatcher.Invoke(_sidebarDashboard.Dispose);
                    _sidebarDashboard = null;
                }
                catch (Exception ex) {
                    _logger.Error(ex, "Error disposing the dashboard");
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

            base.Dispose();
        }
    }
}
