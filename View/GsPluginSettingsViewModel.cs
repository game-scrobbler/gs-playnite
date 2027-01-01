using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Services;
using Playnite.SDK;
using Playnite.SDK.Data;
using Playnite.SDK.Models;
using Sentry;
using PluginClass = GsPlugin.GsPlugin;

namespace GsPlugin.Models {
    /// <summary>
    /// View model for plugin settings that implements ISettings interface.
    /// Handles settings persistence, validation, and account linking operations.
    /// </summary>
    public class GsPluginSettingsViewModel : ObservableObject, ISettings {
        private readonly PluginClass _plugin;
        private readonly GsAccountLinkingService _linkingService;
        private readonly GsAchievementAggregator _achievementHelper;
        private readonly IGsApiClient _apiClient;
        private GsPluginSettings _editingClone;
        private GsPluginSettings _settings;

        private static readonly TimeSpan TokenTtl = TimeSpan.FromMinutes(5);
        private static readonly SemaphoreSlim DeviceLabelSyncGate = new SemaphoreSlim(1, 1);
        internal const int MaxDeviceLabelLength = 50;
        private DispatcherTimer _countdownTimer;
        private DateTimeOffset _countdownDeadline;

        public GsPluginSettings Settings {
            get => _settings;
            set {
                _settings = value;
                OnPropertyChanged();
            }
        }

        public List<string> AvailableThemes { get; set; }

        private bool? _isAnyAchievementProviderInstalled;
        public bool IsAnyAchievementProviderInstalled {
            get {
                if (!_isAnyAchievementProviderInstalled.HasValue)
                    _isAnyAchievementProviderInstalled = _achievementHelper.IsInstalled;
                return _isAnyAchievementProviderInstalled.Value;
            }
        }

        public bool IsAllAchievementProvidersMissing => !IsAnyAchievementProviderInstalled;

        private string _achievementProviderStatusText;
        public string AchievementProviderStatusText {
            get {
                if (_achievementProviderStatusText == null) {
                    var installed = _achievementHelper.GetInstalledProviders();
                    var parts = new System.Collections.Generic.List<string>();
                    foreach (var p in installed) {
                        var version = p.GetVersion();
                        parts.Add(version != null
                            ? $"{p.ProviderName} (v{version})"
                            : p.ProviderName);
                    }

                    _achievementProviderStatusText = parts.Count > 0
                        ? GsLocalization.Format("LOCGsPluginAchievementProviderDetectedFormat",
                            string.Join(", ", parts) + " detected", string.Join(", ", parts))
                        : "";
                }

                return _achievementProviderStatusText;
            }
        }

        public static bool IsLinked => GsDataManager.IsAccountLinked;
        public static string ConnectionStatus => IsLinked
            ? GsLocalization.Get("LOCGsPluginConnectionStatusConnected", "Connected to GameScrobbler")
            : GsLocalization.Get("LOCGsPluginConnectionStatusDisconnected", "Disconnected");
        public static bool ShowLinkingControls => !IsLinked;

        /// <summary>True when the install has a server-issued auth token.</summary>
        public static bool IsInstallTokenActive =>
            !string.IsNullOrEmpty(GsDataManager.DataOrNull?.InstallToken);

        /// <summary>Number of scrobbles waiting to be sent to the server.</summary>
        public static int PendingScrobbleCount =>
            GsDataManager.DataOrNull?.PendingScrobbles?.Count ?? 0;

        /// <summary>True when there is at least one pending scrobble.</summary>
        public static bool HasPendingScrobbles => PendingScrobbleCount > 0;

        /// <summary>Number of scrobbles permanently lost due to repeated server failures.</summary>
        public static int DroppedScrobbleCount =>
            GsDataManager.DataOrNull?.DroppedScrobbleCount ?? 0;

        public static string LastSyncStatus {
            get {
                var syncAt = GsDataManager.Data.LastSyncAt;
                var count = GsDataManager.Data.LastSyncGameCount;
                if (syncAt == null || count == null)
                    return GsLocalization.Get("LOCGsPluginNeverSynced", "Never synced");

                var ago = GsTime.FormatElapsed(DateTime.UtcNow - syncAt.Value);
                return GsLocalization.Format("LOCGsPluginLastSyncedFormat", "Last synced: {0} games · {1}", count.Value.ToString("N0"), ago);
            }
        }

        // Linking status change notifications are consolidated on GsAccountLinkingService.LinkingStatusChanged.
        // This forwarding method is kept for convenience from within the view model.
        public static void OnLinkingStatusChanged() {
            GsAccountLinkingService.OnLinkingStatusChanged();
        }

        #region Constructor

        /// <summary>
        /// Initializes a new instance of the GsPluginSettingsViewModel.
        /// </summary>
        /// <param name="plugin">The plugin instance for settings persistence.</param>
        /// <param name="linkingService">The account linking service.</param>
        /// <param name="achievementHelper">The aggregated achievement provider for detection status.</param>
        /// <param name="apiClient">The API client for server communication.</param>
        public GsPluginSettingsViewModel(
            PluginClass plugin,
            GsAccountLinkingService linkingService,
            GsAchievementAggregator achievementHelper,
            IGsApiClient apiClient
        ) {
            // Store plugin reference for save/load operations
            _plugin = plugin ?? throw new ArgumentNullException(nameof(plugin));
            _linkingService = linkingService ?? throw new ArgumentNullException(nameof(linkingService));
            _achievementHelper =
                achievementHelper ?? throw new ArgumentNullException(nameof(achievementHelper));
            _apiClient = apiClient ?? throw new ArgumentNullException(nameof(apiClient));
            AvailableThemes = new List<string> { "Dark", "Light", "System" };

            InitializeSettings();
        }

        /// <summary>
        /// Initializes settings by loading saved data or creating defaults.
        /// </summary>
        private void InitializeSettings() {
            var savedSettings = _plugin.LoadPluginSettings<GsPluginSettings>();
            if (savedSettings != null) {
                LoadExistingSettings(savedSettings);
            }
            else {
                CreateDefaultSettings();
            }

            // Subscribe to property changes for UI updates
            if (Settings != null) {
                Settings.PropertyChanged += (s, e) => OnPropertyChanged("Settings");
            }
        }

        /// <summary>
        /// Loads and validates existing settings from storage.
        /// </summary>
        private void LoadExistingSettings(GsPluginSettings savedSettings) {
            OfferedTelemetry = ResolveUndecidedTelemetry(savedSettings);
            Settings = savedSettings;
            ApplySettingsToData(savedSettings);

            // Log successful load for debugging
            GsSentry.AddBreadcrumb(
                message: "Successfully loaded plugin settings",
                category: "settings",
                data: new Dictionary<string, string> {
                    { "Theme", savedSettings.Theme },
                    { "NewDashboard", savedSettings.NewDashboardExperience.ToString() }
                }
            );

            GsLogger.ShowDebugInfoBox($"Loaded saved settings:\nTheme: {savedSettings.Theme}\nNew Dashboard: {savedSettings.NewDashboardExperience}", "Debug - Settings Loaded");
        }

        /// <summary>
        /// Creates default settings for first-time use.
        /// </summary>
        private void CreateDefaultSettings() {
            Settings = new GsPluginSettings {
                Theme = AvailableThemes[0],

                // Playnite lost the settings, but our own data still holds an earlier "off".
                DisableSentry = GsDataManager.Data.Flags.Contains("no-sentry"),
                DisablePostHog = GsDataManager.Data.Flags.Contains("no-posthog")
            };
            OfferedTelemetry = ResolveUndecidedTelemetry(Settings);

            // Log creation for debugging
            GsSentry.AddBreadcrumb(
                message: "Created new plugin settings",
                category: "settings"
            );

            GsLogger.ShowDebugInfoBox("No saved settings found. Created new settings instance", "Debug - New Settings");
        }

        #endregion

        #region ISettings Implementation

        /// <summary>
        /// Begins the editing process by creating a backup of current settings.
        /// </summary>
        public void BeginEdit() {
            _editingClone = Serialization.GetClone(Settings);
        }

        /// <summary>
        /// Cancels the editing process and reverts to the original settings.
        /// </summary>
        public void CancelEdit() {
            Settings = _editingClone;
            _editingClone = null;
            Settings.IsImporting = _importRun != null;
            Settings.IsDeleting = _isDeletionRunning;
            GsLogger.ShowDebugInfoBox($"Edit Cancelled - Reverted to:\nTheme: {Settings.Theme}", "Debug - Edit Cancelled");
        }

        /// <summary>
        /// Commits the changes and saves settings to storage.
        /// </summary>
        public void EndEdit() {
            var normalizedLabel = NormalizeDeviceLabel(Settings.DeviceLabel);
            Settings.DeviceLabel = normalizedLabel ?? "";

            var dashboardChanged = GsDataManager.Data.UseNativeDashboard != Settings.UseNativeDashboard;
            SavePage(Settings, OfferedTelemetry, s => _plugin.SavePluginSettings(s));
            _editingClone = null;
            if (dashboardChanged) {
                View.GsDashboardSurface.NotifyPreferenceChanged();
            }

            _ = SyncDeviceLabelAsync(_apiClient).LogFaults("Failed to update device label");

            GsSentry.ApplyPreferences();
            GsPostHog.ApplyPreferences();

            GsLogger.ShowDebugInfoBox($"Settings saved:\nTheme: {Settings.Theme}\nNew Dashboard: {Settings.NewDashboardExperience}\nFlags: {string.Join(", ", GsDataManager.Data.Flags)}", "Debug - Settings Saved");
        }

        /// <summary>
        /// Stores the settings page. For a user who has not answered the telemetry question,
        /// turning a telemetry switch on is an answer. Saving anything else is not: the
        /// question still comes, and the earlier choices stay stored as they were.
        /// </summary>
        internal static void SavePage(
            GsPluginSettings settings,
            GsTelemetryAnswer offered,
            Action<GsPluginSettings> persist
        ) {
            var isUndecided = !GsDataManager.Data.TelemetryChoiceMade;
            var isAnswer = isUndecided && (!settings.DisableSentry || !settings.DisablePostHog);
            if (isUndecided && !isAnswer) {
                settings.DisableSentry = !offered.ErrorReports;
                settings.DisablePostHog = !offered.UsageData;
                persist(settings);
                settings.DisableSentry = true;
                settings.DisablePostHog = true;
            }
            else {
                persist(settings);
            }

            ApplySettingsToData(settings, isAnswer);
        }

        /// <summary>
        /// Until the user answered the telemetry question, both switches show what really
        /// happens: nothing is sent. Someone who had already disabled both has answered.
        /// </summary>
        /// <returns>The choices to ask about. One that was disabled before stays off.</returns>
        internal static GsTelemetryAnswer ResolveUndecidedTelemetry(GsPluginSettings settings) {
            if (GsDataManager.Data.TelemetryChoiceMade) {
                return default;
            }

            if (settings.DisableSentry && settings.DisablePostHog) {
                GsDataManager.MutateAndSave(d => d.TelemetryChoiceMade = true);
                return default;
            }

            var offered = new GsTelemetryAnswer(!settings.DisableSentry, !settings.DisablePostHog);
            settings.DisableSentry = true;
            settings.DisablePostHog = true;
            return offered;
        }

        /// <summary>
        /// True while the settings page is open. The telemetry question waits for a later start
        /// then, because storing its answer would also store the unsaved edits.
        /// </summary>
        internal bool IsEditing => _editingClone != null;

        /// <summary>The choices the telemetry question still has to ask about.</summary>
        internal GsTelemetryAnswer OfferedTelemetry { get; private set; }

        /// <summary>
        /// Stores the user's answer to the telemetry question and starts or stops the SDKs.
        /// </summary>
        internal void SaveTelemetryChoice(GsTelemetryAnswer allowed) =>
            SaveTelemetryChoice(Settings, allowed, s => _plugin.SavePluginSettings(s));

        internal static void SaveTelemetryChoice(
            GsPluginSettings settings,
            GsTelemetryAnswer allowed,
            Action<GsPluginSettings> persist
        ) {
            settings.DisableSentry = !allowed.ErrorReports;
            settings.DisablePostHog = !allowed.UsageData;
            persist(settings);
            ApplySettingsToData(settings, isTelemetryChoice: true);

            GsSentry.ApplyPreferences();
            GsPostHog.ApplyPreferences();
        }

        internal static void ApplySettingsToData(GsPluginSettings settings, bool isTelemetryChoice = false) {
            var normalizedLabel = NormalizeDeviceLabel(settings.DeviceLabel);
            GsDataManager.MutateAndSave(d => {
                d.Theme = settings.Theme;
                d.UpdateFlags(settings.DisableSentry, settings.DisableScrobbling, settings.DisablePostHog);
                if (isTelemetryChoice) {
                    d.TelemetryChoiceMade = true;
                    d.TelemetryTextVersion = GsTelemetryQuestion.TextVersion;
                }

                d.NewDashboardExperience = settings.NewDashboardExperience;
                d.UseNativeDashboard = settings.UseNativeDashboard;
                d.SyncAchievements = settings.SyncAchievements;
                d.TrackNonLibraryGames = settings.TrackNonLibraryGames;
                d.ShowUpdateNotifications = settings.ShowUpdateNotifications;
                d.ShowImportantNotifications = settings.ShowImportantNotifications;
                d.DeviceLabel = normalizedLabel;
            });
        }

        internal static string NormalizeDeviceLabel(string raw) {
            if (string.IsNullOrWhiteSpace(raw)) {
                return null;
            }

            return raw.Trim();
        }

        internal static async Task SyncDeviceLabelAsync(IGsApiClient apiClient) {
            if (apiClient == null) {
                return;
            }

            await DeviceLabelSyncGate.WaitAsync();
            try {
                var data = GsDataManager.DataOrNull;
                if (data == null) {
                    return;
                }

                var currentLabel = NormalizeDeviceLabel(data.DeviceLabel);
                if (!ShouldSyncDeviceLabel(
                    data.LastSyncedDeviceLabel,
                    currentLabel,
                    GsDataManager.IsTrackingPaused,
                    data.InstallToken)) {
                    return;
                }

                var expectedInstallId = data.InstallID;
                var expectedGeneration = data.IdentityGeneration;
                var res = await apiClient.UpdateDeviceLabel(currentLabel);
                if (res != null && res.success) {
                    GsDataManager.TryMutateIfActiveIdentity(expectedInstallId, expectedGeneration, d => {
                        d.LastSyncedDeviceLabel = currentLabel;
                    });
                }
            }
            finally {
                DeviceLabelSyncGate.Release();
            }
        }

        internal static bool ShouldSyncDeviceLabel(
            string previousLabel,
            string newLabel,
            bool isTrackingPaused,
            string installToken) {
            if (isTrackingPaused || string.IsNullOrEmpty(installToken)) {
                return false;
            }

            return !string.Equals(
                NormalizeDeviceLabel(previousLabel),
                NormalizeDeviceLabel(newLabel),
                StringComparison.Ordinal);
        }

        public bool VerifySettings(out List<string> errors) {
            errors = new List<string>();

            if (string.IsNullOrEmpty(Settings.Theme) || !AvailableThemes.Contains(Settings.Theme)) {
                errors.Add($"Invalid theme. Valid options: {string.Join(", ", AvailableThemes)}");
            }

            var normalizedLabel = NormalizeDeviceLabel(Settings.DeviceLabel);
            if (normalizedLabel != null && normalizedLabel.Length > MaxDeviceLabelLength) {
                errors.Add(GsLocalization.Format(
                    "LOCGsPluginDeviceLabelTooLongFormat",
                    $"Device label must be {MaxDeviceLabelLength} characters or fewer.",
                    MaxDeviceLabelLength));
            }

            return errors.Count == 0;
        }

        #endregion

        #region Account Linking Operations

        /// <summary>
        /// Disconnects the linked account via the centralized service.
        /// </summary>
        public async Task UnlinkAccount() {
            try {
                var result = await _linkingService.UnlinkAccountAsync();
                if (result.Success) {
                    Settings.LinkStatusMessage = GsLocalization.Get("LOCGsPluginStatusDisconnected", "Account disconnected.");
                }
                else if (result.ErrorMessage != "Cancelled") {
                    Settings.LinkStatusMessage = result.ErrorMessage;
                }
            }
            catch (Exception ex) {
                GsLogger.Error("Unhandled exception in UnlinkAccount", ex);
                GsSentry.CaptureException(ex, "Unhandled exception in UnlinkAccount");
                Settings.LinkStatusMessage = GsLocalization.Format("LOCGsPluginErrorFormat", $"Error: {ex.Message}", ex.Message);
            }
        }

        /// <summary>
        /// Performs account linking with the provided token.
        /// </summary>
        public async Task LinkAccount() {
            try {
                if (!ValidateLinkToken()) return;
                StartCountdown();
                await PerformLinking();
            }
            catch (Exception ex) {
                GsLogger.Error("Unhandled exception in LinkAccount", ex);
                GsSentry.CaptureException(ex, "Unhandled exception in LinkAccount");
            }
        }

        /// <summary>
        /// Validates the link token before attempting to link.
        /// </summary>
        /// <returns>True if token is valid, false otherwise.</returns>
        private bool ValidateLinkToken() {
            if (string.IsNullOrWhiteSpace(Settings.LinkToken)) {
                Settings.LinkStatusMessage = GsLocalization.Get("LOCGsPluginPleaseEnterToken", "Please enter a token");
                return false;
            }

            return true;
        }

        /// <summary>
        /// Performs the actual account linking operation using the centralized service.
        /// </summary>
        private async Task PerformLinking() {
            Settings.IsLinking = true;
            Settings.LinkStatusMessage = GsLocalization.Get("LOCGsPluginVerifyingToken", "Verifying token...");
            bool preserveToken = false;

            try {
                var result = await _linkingService.LinkAccountAsync(Settings.LinkToken, LinkingContext.ManualSettings);

                if (result.Success || result.IsAlreadyLinkedConflict) {
                    Settings.LinkStatusMessage = FormatManualLinkResultMessage(result, GsDataManager.Data.LinkedUserName);

                    // Note: OnLinkingStatusChanged() is already called inside LinkAccountAsync
                }
                else if (result.IsTokenExpiry) {
                    Settings.LinkStatusMessage = GsLocalization.Get("LOCGsPluginStatusTokenExpired", "Token expired — click \"Open website to link\" to get a new one.");
                }
                else if (result.IsNetworkError) {
                    preserveToken = true;
                    Settings.LinkStatusMessage = GsLocalization.Format("LOCGsPluginNetworkErrorRetryFormat",
                        $"{result.ErrorMessage} Click \"Link Account\" to retry.", result.ErrorMessage);
                }
                else {
                    Settings.LinkStatusMessage = result.ErrorMessage;
                }
            }
            catch (Exception ex) {
                preserveToken = true;
                Settings.LinkStatusMessage = GsLocalization.Format("LOCGsPluginErrorRetryFormat",
                    $"Error: {ex.Message} Click \"Link Account\" to retry.", ex.Message);
            }
            finally {
                Settings.IsLinking = false;
                StopCountdown();

                // Preserve the token on network errors so the user can retry without re-entering it
                if (!preserveToken) {
                    Settings.LinkToken = "";
                }
            }
        }

        internal static string FormatManualLinkResultMessage(LinkingResult result, string linkedUserName) {
            if (result.Success) {
                return result.AlreadyLinkedToSameAccount
                    ? GsAccountLinkingService.FormatAlreadyLinkedSameAccountMessage(result.DisplayName)
                    : GsLocalization.Get("LOCGsPluginLinkSuccess", "Successfully linked account!");
            }

            if (result.IsAlreadyLinkedConflict) {
                return GsAccountLinkingService.FormatAlreadyLinkedConflictMessage(linkedUserName);
            }

            return result.ErrorMessage;
        }

        /// <summary>
        /// Starts a local countdown timer from now, assuming the token was just generated
        /// and has the standard 5-minute TTL. The countdown is a UX hint — the server is
        /// still the authority on actual expiry.
        /// </summary>
        public void StartCountdown() {
            _countdownDeadline = DateTimeOffset.UtcNow.Add(TokenTtl);
            UpdateCountdownText();

            if (_countdownTimer == null) {
                _countdownTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                _countdownTimer.Tick += (s, e) => UpdateCountdownText();
            }

            _countdownTimer.Start();
        }

        /// <summary>
        /// Stops the countdown timer and clears the display.
        /// </summary>
        public void StopCountdown() {
            _countdownTimer?.Stop();
            if (Settings != null) {
                Settings.TokenCountdown = "";
            }
        }

        private void UpdateCountdownText() {
            var remaining = _countdownDeadline - DateTimeOffset.UtcNow;
            if (remaining <= TimeSpan.Zero) {
                // Timer expired — clear the countdown display but do NOT
                // set an expiry status message. The server is authoritative;
                // the in-flight VerifyToken call may still succeed.
                _countdownTimer?.Stop();
                Settings.TokenCountdown = "";
                return;
            }

            Settings.TokenCountdown = GsLocalization.Format("LOCGsPluginTokenCountdownFormat", "Token expires in ~{0}:{1}", (int)remaining.TotalMinutes, remaining.Seconds.ToString("D2"));
        }

        #endregion

        #region GameActivity Import

        private GsGameActivityImporter _gameActivityImporter;
        internal GsGameActivityImporter GameActivityImporter {
            get => _gameActivityImporter ?? (_gameActivityImporter = new GsGameActivityImporter(
                GsGameActivityImporter.ResolveDataPath(_plugin.PlayniteApi.Paths.ExtensionsDataPath), _apiClient));
            set => _gameActivityImporter = value;
        }

        public bool HasGameActivityData => GameActivityImporter.HasData;

        public bool IsGameActivityDataMissing => !HasGameActivityData;

        /// <summary>
        /// Sends the sessions GameActivity recorded. Runs only from the button in settings.
        /// </summary>
        public Task ImportGameActivity() => ImportGameActivity(_plugin.PlayniteApi.Database.Games);

        internal Task ImportGameActivity(IEnumerable<Game> games) => RunImportAsync(async () => {
            Settings.ImportStatusMessage = GsLocalization.Get("LOCGsPluginImportInProgress", "Importing...");
            var result = await GameActivityImporter.ImportAsync(
                games,
                (sent, total) => Settings.ImportStatusMessage = GsLocalization.Format(
                    "LOCGsPluginImportProgressFormat", "Sessions sent: {0} of {1}...", sent, total),
                () => _isDeletionRunning);
            Settings.ImportStatusMessage = DescribeImport(result);
            Settings.ImportSkippedGames = ListSkippedGames(result);
        });

        /// <summary>Takes back every session this install imported from GameActivity.</summary>
        public Task RemoveGameActivityImport() => RunImportAsync(async () => {
            Settings.ImportStatusMessage = GsLocalization.Get("LOCGsPluginImportRemoving", "Removing...");
            var res = await GameActivityImporter.RemoveAsync();
            Settings.ImportStatusMessage = res != null && res.success
                ? GsLocalization.Format("LOCGsPluginImportRemovedFormat", "Imported sessions removed: {0}.", res.removed)
                : GsLocalization.Get("LOCGsPluginImportRemoveFailed",
                    "The imported sessions could not be removed. Please try again later.");
        });

        // Set while an import or its removal runs. Kept here and not in Settings, because Playnite
        // replaces that object when the user cancels.
        private TaskCompletionSource<bool> _importRun;
        private bool _isDeletionRunning;

        private async Task RunImportAsync(Func<Task> action) {
            if (_importRun != null || _isDeletionRunning || GsDataManager.IsTrackingPaused) {
                return;
            }

            var run = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _importRun = run;
            Settings.IsImporting = true;
            Settings.ImportSkippedGames = "";
            try {
                if (string.IsNullOrEmpty(GsDataManager.DataOrNull?.InstallToken)) {
                    await _plugin.EnsureInstallTokenReadyAsync();
                }

                if (string.IsNullOrEmpty(GsDataManager.DataOrNull?.InstallToken)) {
                    Settings.ImportStatusMessage = GsLocalization.Get("LOCGsPluginImportNoToken",
                        "Couldn't reach GameScrobbler. Check your internet connection and try again.");
                    return;
                }

                await action();
            }
            catch (Exception ex) {
                Settings.ImportStatusMessage = GsLocalization.Get("LOCGsPluginDeleteError",
                    "An error occurred. Please try again later.");
                GsLogger.Error("GameActivity import failed", ex);
                GsSentry.CaptureException(ex, "GameActivity import failed");
            }
            finally {
                _importRun = null;
                Settings.IsImporting = false;
                run.SetResult(true);
            }
        }

        internal static string DescribeImport(GameActivityImportResult result) {
            var parts = new List<string>();
            if (!result.Complete) {
                parts.Add(result.RateLimited
                    ? GsLocalization.Format("LOCGsPluginImportRateLimitedFormat",
                        "Sessions sent: {0} of {1}. That is the limit for now. Import again in an hour to send the rest.",
                        result.Sent, result.Total)
                    : GsLocalization.Format("LOCGsPluginImportStoppedFormat",
                        "The import stopped. Sessions sent: {0} of {1}. Import again to send the rest. Nothing is added twice.",
                        result.Sent, result.Total));
            }
            else if (result.Total == 0) {
                parts.Add(GsLocalization.Get("LOCGsPluginImportNothing", "There were no sessions to import."));
            }
            else {
                parts.Add(GsLocalization.Format("LOCGsPluginImportDoneFormat",
                    "Sessions sent: {0}. The ones you did not have yet will appear on your dashboard soon.",
                    result.Sent - result.Rejected));
            }

            if (result.AlreadyImported > 0) {
                parts.Add(GsLocalization.Format("LOCGsPluginImportAlreadyFormat",
                    "Already imported before: {0}.", result.AlreadyImported));
            }

            int leftOut = result.Rejected + result.Malformed;
            if (leftOut > 0) {
                parts.Add(GsLocalization.Format("LOCGsPluginImportRejectedFormat",
                    "Left out, because the time or length cannot be right: {0}.", leftOut));
            }

            if (result.HandEntered > 0) {
                parts.Add(GsLocalization.Format("LOCGsPluginImportHandEnteredFormat",
                    "Sessions typed in by hand are not shown: {0}.", result.HandEntered));
            }

            foreach (var group in result.SkippedGames.GroupBy(game => game.InPlaynite).OrderByDescending(g => g.Key)) {
                parts.Add(DescribeSkipped(group.Key, group.Sum(game => game.Sessions)));
            }

            if (result.UnreadableFiles > 0) {
                parts.Add(GsLocalization.Format("LOCGsPluginImportUnreadableFormat",
                    "Files that could not be read: {0}.", result.UnreadableFiles));
            }

            return string.Join(" ", parts);
        }

        private static string DescribeSkipped(bool inPlaynite, int sessions) => inPlaynite
            ? GsLocalization.Format("LOCGsPluginImportSkippedLibraryFormat",
                "Sessions skipped because the game's library is not supported, for example emulated games or games you added yourself: {0}.",
                sessions)
            : GsLocalization.Format("LOCGsPluginImportSkippedRemovedFormat",
                "Sessions skipped because the game is no longer in Playnite: {0}.", sessions);

        /// <summary>The skipped games by reason, each with its number of sessions.</summary>
        internal static string ListSkippedGames(GameActivityImportResult result) {
            var unnamed = GsLocalization.Get("LOCGsPluginImportSkippedUnnamed", "Game without a name");
            var groups = result.SkippedGames
                .GroupBy(game => game.InPlaynite)
                .OrderByDescending(group => group.Key)
                .Select(group => string.Join(Environment.NewLine,
                    new[] { DescribeSkipped(group.Key, group.Sum(game => game.Sessions)) }.Concat(group
                        .Select(game => (name: string.IsNullOrWhiteSpace(game.Name) ? unnamed : game.Name, game.Sessions))
                        .OrderBy(game => game.name, StringComparer.CurrentCultureIgnoreCase)
                        .Select(game => $"- {game.name} ({game.Sessions})"))));

            return string.Join(Environment.NewLine + Environment.NewLine, groups);
        }

        #endregion

        #region Data Deletion

        /// <summary>
        /// Requests data deletion from the server and transitions the plugin to opted-out state.
        /// </summary>
        public async Task DeleteMyData() {
            if (_isDeletionRunning) {
                return;
            }

            // An import that is still sending would put sessions back after the deletion. It stops
            // before its next request, and the deletion waits for that.
            _isDeletionRunning = true;
            try {
                Settings.IsDeleting = true;
                Settings.DeleteStatusMessage = GsLocalization.Get("LOCGsPluginDeletingRequesting", "Requesting data deletion...");

                if (_importRun != null) {
                    await _importRun.Task;
                }

                // Deletion is strictly token-authenticated. If startup registration failed
                // (e.g. transient network error), the local token stays empty for the whole
                // session and every delete attempt would fail before reaching the server —
                // the "it keeps failing" symptom. Register a token on demand first.
                if (string.IsNullOrEmpty(GsDataManager.DataOrNull?.InstallToken)) {
                    await _plugin.EnsureInstallTokenReadyAsync();
                }

                if (string.IsNullOrEmpty(GsDataManager.DataOrNull?.InstallToken)) {
                    Settings.DeleteStatusMessage = GsLocalization.Get("LOCGsPluginDeleteNoToken",
                        "Couldn't reach GameScrobbler to authorize the deletion. Check your internet connection and try again.");
                    return;
                }

                var result = await _apiClient.RequestDeleteMyData(new DeleteDataReq());

                if (result != null && result.success) {
                    // Capture analytics before opt-out disables telemetry
                    GsPostHog.Capture("data_deletion_requested");
                    GsDataManager.PerformOptOut();
                    GsSentry.ApplyPreferences();
                    GsPostHog.ApplyPreferences();
                    if (!GsSyncHashIndex.ClearAll()) {
                        GsLogger.Warn("Data deletion: hash index wipe was incomplete; a legacy snapshot or compact index file may remain on disk until a later retry.");
                    }

                    Settings.DeleteStatusMessage = GsLocalization.Get("LOCGsPluginDeleteSuccess", "Your data has been deleted. The plugin is now disabled.");

                    // Notify UI to refresh connection status and button visibility
                    OnLinkingStatusChanged();
                }
                else if (result != null && result.alreadyOptedOut) {
                    // Server says this install is already opted out — the data is gone.
                    // Sync local state so the Delete button hides instead of looping on a
                    // failure the user can never clear by retrying.
                    GsDataManager.PerformOptOut();
                    GsSentry.ApplyPreferences();
                    GsPostHog.ApplyPreferences();
                    if (!GsSyncHashIndex.ClearAll()) {
                        GsLogger.Warn("Data deletion: hash index wipe was incomplete; a legacy snapshot or compact index file may remain on disk until a later retry.");
                    }

                    Settings.DeleteStatusMessage = GsLocalization.Get("LOCGsPluginDeleteAlreadyDone",
                        "Your data has already been deleted. The plugin is now disabled.");
                    OnLinkingStatusChanged();
                }
                else if (result != null && result.rateLimited) {
                    Settings.DeleteStatusMessage = GsLocalization.Get("LOCGsPluginDeleteRateLimited", "Too many deletion requests. Please wait 15 minutes and try again.");
                }
                else if (result != null && result.authFailed) {
                    Settings.DeleteStatusMessage = GsLocalization.Get("LOCGsPluginDeleteAuthFailed",
                        "This installation couldn't be verified. Reconnect your account, then try deleting again.");
                }
                else {
                    Settings.DeleteStatusMessage = GsLocalization.Get("LOCGsPluginDeleteFailed", "Failed to request data deletion. Please try again later.");
                }
            }
            catch (Exception ex) {
                Settings.DeleteStatusMessage = GsLocalization.Get("LOCGsPluginDeleteError", "An error occurred. Please try again later.");
                GsLogger.Error("Error requesting data deletion", ex);
                GsSentry.CaptureException(ex, "Error requesting data deletion");
            }
            finally {
                _isDeletionRunning = false;
                Settings.IsDeleting = false;
            }
        }

        /// <summary>
        /// Re-enables the plugin after a previous opt-out / data deletion.
        /// Calls the server to clear the opted-out flag and reset the token,
        /// then clears local opt-out state so /v2/register runs on next startup.
        /// </summary>
        public async Task OptBackIn() {
            Settings.DeleteStatusMessage = GsLocalization.Get("LOCGsPluginOptBackInRequesting", "Re-enabling...");
            var outcome = await GsOptBackIn.TryAsync(_apiClient);
            Settings.DeleteStatusMessage = GsOptBackIn.MessageFor(outcome);
            if (outcome == GsOptBackIn.Outcome.Success) {
                OnLinkingStatusChanged();
            }
        }

        #endregion

    }
}
