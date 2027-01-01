using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Services;
using Playnite;
using Sentry;

namespace GsPlugin.Models {
    /// <summary>
    /// View model for plugin settings. Handles settings persistence, validation, and account linking operations.
    /// </summary>
    public class GsPluginSettingsViewModel : ObservableObject {
        private readonly string _settingsFilePath;
        private readonly GsAccountLinkingService _linkingService;
        private readonly IGsApiClient _apiClient;
        private GsPluginSettings _editingClone;
        private GsPluginSettings _settings;

        private static readonly TimeSpan TokenTtl = TimeSpan.FromMinutes(5);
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

        public static bool IsLinked => GsDataManager.IsAccountLinked;
        public static string ConnectionStatus => IsLinked
            ? Loc.connection_status_connected()
            : Loc.connection_status_disconnected();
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
                    return Loc.never_synced();

                var ago = GsTime.FormatElapsed(DateTime.UtcNow - syncAt.Value);
                return count == 1 ? Loc.last_synced_one(ago) : Loc.last_synced_format(count.Value.ToString("N0"), ago);
            }
        }

        // Linking status change notifications are consolidated on GsAccountLinkingService.LinkingStatusChanged.
        // This forwarding method is kept for convenience from within the view model.
        public static void OnLinkingStatusChanged() {
            GsAccountLinkingService.OnLinkingStatusChanged();
        }

        private readonly GsPlugin? _plugin;

        #region Constructor

        /// <summary>
        /// Initializes a new instance of the GsPluginSettingsViewModel.
        /// </summary>
        /// <param name="userDataDir">The plugin's user data directory (PlayniteApi.UserDataDir).</param>
        /// <param name="linkingService">The account linking service.</param>
        /// <param name="apiClient">The API client for server communication.</param>
        /// <param name="plugin">
        /// Owning plugin, used only to register an install token on demand from "Delete My Data".
        /// Null in tests, where that path is not exercised.
        /// </param>
        public GsPluginSettingsViewModel(
            string userDataDir,
            GsAccountLinkingService linkingService,
            IGsApiClient apiClient,
            GsPlugin? plugin = null
        ) {
            _plugin = plugin;
            _settingsFilePath = Path.Combine(
                userDataDir ?? throw new ArgumentNullException(nameof(userDataDir)),
                "settings.json");
            _linkingService = linkingService ?? throw new ArgumentNullException(nameof(linkingService));
            _apiClient = apiClient ?? throw new ArgumentNullException(nameof(apiClient));
            AvailableThemes = new List<string> { "Dark", "Light", "System" };

            InitializeSettings();
        }

        /// <summary>
        /// Initializes settings by loading saved data or creating defaults.
        /// </summary>
        private void InitializeSettings() {
            GsPluginSettings savedSettings = null;
            if (File.Exists(_settingsFilePath)) {
                try {
                    var json = File.ReadAllText(_settingsFilePath);
                    savedSettings = JsonSerializer.Deserialize<GsPluginSettings>(json);
                }
                catch (Exception ex) {
                    GsLogger.Warn($"[GsPluginSettingsViewModel] Failed to load settings: {ex.Message}");
                }
            }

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

            // Sync settings to GsDataManager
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
            var json = JsonSerializer.Serialize(Settings);
            _editingClone = JsonSerializer.Deserialize<GsPluginSettings>(json);
        }

        /// <summary>
        /// Cancels the editing process and reverts to the original settings.
        /// </summary>
        public void CancelEdit() {
            var importStatus = Settings.ImportStatusMessage;
            Settings = _editingClone;
            _editingClone = null;

            // An import or a deletion goes on when the settings close.
            Settings.IsImporting = _importRun != null;
            Settings.ImportStatusMessage = importStatus;
            Settings.IsDeleting = _isDeletionRunning;
            GsLogger.ShowDebugInfoBox($"Edit Cancelled - Reverted to:\nTheme: {Settings.Theme}", "Debug - Edit Cancelled");
        }

        /// <summary>
        /// Commits the changes and saves settings to storage.
        /// </summary>
        public void EndEdit() {
            Settings.DeviceLabel = NormalizeDeviceLabel(Settings.DeviceLabel) ?? "";

            var dashboardChanged = GsDataManager.Data.UseNativeDashboard != Settings.UseNativeDashboard;
            SavePage(Settings, OfferedTelemetry, SaveFile);
            _editingClone = null;

            _ = SyncDeviceLabelAsync(_apiClient).LogFaults("Failed to update the device name");

            GsSentry.ApplyPreferences();
            GsPostHog.ApplyPreferences();

            if (dashboardChanged) {
                View.GsDashboardSurface.NotifyPreferenceChanged();
            }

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
            SaveTelemetryChoice(Settings, allowed, SaveFile);

        private void SaveFile(GsPluginSettings settings) {
            try {
                File.WriteAllText(_settingsFilePath, JsonSerializer.Serialize(settings));
            }
            catch (Exception ex) {
                GsLogger.Warn($"[GsPluginSettingsViewModel] Failed to save settings: {ex.Message}");
            }
        }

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
                d.ShowUpdateNotifications = settings.ShowUpdateNotifications;
                d.ShowImportantNotifications = settings.ShowImportantNotifications;
                d.DeviceLabel = normalizedLabel;
            });
        }

        public bool VerifySettings(out List<string> errors) {
            errors = new List<string>();

            if (string.IsNullOrEmpty(Settings.Theme) || !AvailableThemes.Contains(Settings.Theme)) {
                errors.Add($"Invalid theme. Valid options: {string.Join(", ", AvailableThemes)}");
            }

            if (NormalizeDeviceLabel(Settings.DeviceLabel)?.Length > MaxDeviceLabelLength) {
                errors.Add(Loc.device_label_too_long(MaxDeviceLabelLength));
            }

            return errors.Count == 0;
        }

        #endregion

        #region Device Name

        internal const int MaxDeviceLabelLength = 50;

        // Two changes in a row must reach the server in their order.
        private static readonly SemaphoreSlim _deviceLabelGate = new SemaphoreSlim(1, 1);

        internal static string? NormalizeDeviceLabel(string? label) =>
            string.IsNullOrWhiteSpace(label) ? null : label.Trim();

        /// <summary>
        /// Sends the name of this PC when the server has another one. A failed attempt is made up
        /// for by the next call.
        /// </summary>
        internal static async Task SyncDeviceLabelAsync(IGsApiClient apiClient) {
            await _deviceLabelGate.WaitAsync();
            try {
                var data = GsDataManager.DataOrNull;
                if (data == null || GsDataManager.IsTrackingPaused || string.IsNullOrEmpty(data.InstallToken)) {
                    return;
                }

                var label = data.DeviceLabel;
                if (label == data.LastSyncedDeviceLabel) {
                    return;
                }

                var installId = data.InstallID;
                var generation = data.IdentityGeneration;
                if (await apiClient.UpdateDeviceLabel(label) is { success: true }) {
                    GsDataManager.TryMutateIfActiveIdentity(installId, generation, d => d.LastSyncedDeviceLabel = label);
                }
            }
            finally {
                _deviceLabelGate.Release();
            }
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
                    Settings.LinkStatusMessage = Loc.status_disconnected();
                }
                else if (result.ErrorMessage != "Cancelled") {
                    Settings.LinkStatusMessage = result.ErrorMessage;
                }
            }
            catch (Exception ex) {
                GsLogger.Error("Unhandled exception in UnlinkAccount", ex);
                GsSentry.CaptureException(ex, "Unhandled exception in UnlinkAccount");
                Settings.LinkStatusMessage = Loc.error_format(ex.Message);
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
                Settings.LinkStatusMessage = Loc.please_enter_token();
                return false;
            }

            return true;
        }

        /// <summary>
        /// Performs the actual account linking operation using the centralized service.
        /// </summary>
        private async Task PerformLinking() {
            Settings.IsLinking = true;
            Settings.LinkStatusMessage = Loc.verifying_token();
            bool preserveToken = false;

            try {
                var result = await _linkingService.LinkAccountAsync(Settings.LinkToken, LinkingContext.ManualSettings);

                if (result.Success) {
                    Settings.LinkStatusMessage = Loc.link_success();

                    // Note: OnLinkingStatusChanged() is already called inside LinkAccountAsync
                }
                else if (result.IsTokenExpiry) {
                    Settings.LinkStatusMessage = Loc.status_token_expired();
                }
                else if (result.IsNetworkError) {
                    preserveToken = true;
                    Settings.LinkStatusMessage = Loc.network_error_retry_format(result.ErrorMessage);
                }
                else {
                    Settings.LinkStatusMessage = result.ErrorMessage;
                }
            }
            catch (Exception ex) {
                preserveToken = true;
                Settings.LinkStatusMessage = Loc.error_retry_format(ex.Message);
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

        /// <summary>
        /// Starts a local countdown for a token that was just generated. It is only a hint.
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

            Settings.TokenCountdown = Loc.token_countdown_format(((int)remaining.TotalMinutes).ToString(), remaining.Seconds.ToString("D2"));
        }

        #endregion

        #region Play History Import

        /// <summary>Null when Playnite's play history is not available, which leaves the import disabled.</summary>
        internal GsPlayHistoryImporter? HistoryImporter { get; set; }

        // Kept here and not in Settings, because Playnite's Cancel replaces that object.
        private TaskCompletionSource? _importRun;
        private bool _isDeletionRunning;

        /// <summary>Sends the sessions in Playnite's play history, once the user has seen what that is.</summary>
        /// <param name="confirm">Shows the text and returns whether to go on.</param>
        internal Task ImportHistory(Func<string, bool> confirm) => RunImportAsync(async (importer) => {
            Settings.ImportStatusMessage = Loc.history_import_reading();
            var history = await importer.ReadAsync();
            if (history.Sessions.Count > 0
                && !confirm(Loc.history_import_confirm_body(history.Sessions.Count.ToString("N0"), history.Games.ToString("N0")))) {
                Settings.ImportStatusMessage = "";
                return;
            }

            void ShowProgress(int sent, int total) =>
                Settings.ImportStatusMessage = Loc.history_import_progress(sent.ToString("N0"), total.ToString("N0"));

            ShowProgress(0, history.Sessions.Count);
            Settings.ImportStatusMessage = DescribeImport(await importer.SendAsync(history, ShowProgress, () => _isDeletionRunning));
        });

        /// <summary>Takes back every session this install imported from Playnite's play history.</summary>
        internal Task RemoveHistoryImport() => RunImportAsync(async (importer) => {
            Settings.ImportStatusMessage = Loc.history_import_removing();
            Settings.ImportStatusMessage = await importer.RemoveAsync() is { success: true } removed
                ? Loc.history_import_removed(removed.removed.ToString("N0"))
                : Loc.history_import_remove_failed();
        });

        private async Task RunImportAsync(Func<GsPlayHistoryImporter, Task> action) {
            if (HistoryImporter is not { } importer || _importRun != null || _isDeletionRunning || GsDataManager.IsTrackingPaused) {
                return;
            }

            var run = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _importRun = run;
            Settings.IsImporting = true;
            try {
                if (string.IsNullOrEmpty(GsDataManager.DataOrNull?.InstallToken) && _plugin != null) {
                    await _plugin.EnsureInstallTokenReadyAsync();
                }

                if (string.IsNullOrEmpty(GsDataManager.DataOrNull?.InstallToken)) {
                    Settings.ImportStatusMessage = Loc.history_import_no_token();
                    return;
                }

                await action(importer);
            }
            catch (Exception ex) {
                Settings.ImportStatusMessage = Loc.delete_error();
                GsLogger.Error("Play history import failed", ex);
                GsSentry.CaptureException(ex, "Play history import failed");
            }
            finally {
                _importRun = null;
                Settings.IsImporting = false;
                run.SetResult();
            }
        }

        internal static string DescribeImport(PlayHistoryImportResult result) {
            var sent = result.Sent.ToString("N0");
            var total = result.Total.ToString("N0");
            var parts = new List<string> {
                result.RateLimited ? Loc.history_import_rate_limited(sent, total)
                    : !result.Complete ? Loc.history_import_stopped(sent, total)
                    : result.Total == 0 ? Loc.history_import_nothing()
                    : Loc.history_import_done((result.Sent - result.Rejected).ToString("N0"))
            };

            void Add(int count, Func<object, string> text) {
                if (count > 0) {
                    parts.Add(text(count.ToString("N0")));
                }
            }

            Add(result.AlreadyImported, Loc.history_import_already);
            Add(result.HandEntered, Loc.history_import_hand_entered);
            Add(result.Rejected, Loc.history_import_rejected);
            Add(result.Skipped, Loc.history_import_skipped);
            return string.Join(" ", parts);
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
                Settings.DeleteStatusMessage = Loc.deleting_requesting();
                if (_importRun is { } import) {
                    await import.Task;
                }

                // Deletion needs a token. If startup registration failed (e.g. transient network
                // error), register on demand first.
                if (string.IsNullOrEmpty(GsDataManager.DataOrNull?.InstallToken) && _plugin != null) {
                    await _plugin.EnsureInstallTokenReadyAsync();
                }

                if (string.IsNullOrEmpty(GsDataManager.DataOrNull?.InstallToken)) {
                    Settings.DeleteStatusMessage = Loc.delete_no_token();
                    return;
                }

                var result = await _apiClient.RequestDeleteMyData(new DeleteDataReq());

                if (result != null && result.success) {
                    // Capture analytics before opt-out disables telemetry
                    GsPostHog.Capture("data_deletion_requested");
                    GsDataManager.PerformOptOut();
                    GsSentry.ApplyPreferences();
                    GsPostHog.ApplyPreferences();
                    GsSyncHashIndex.ClearAll();
                    Settings.DeleteStatusMessage = Loc.delete_success();

                    // Notify UI to refresh connection status and button visibility
                    OnLinkingStatusChanged();
                }
                else if (result != null && result.alreadyOptedOut) {
                    // This install is already opted out. Sync local state so the Delete button hides
                    // instead of looping on a failure the user can never clear by retrying.
                    GsDataManager.PerformOptOut();
                    GsSentry.ApplyPreferences();
                    GsPostHog.ApplyPreferences();
                    GsSyncHashIndex.ClearAll();
                    Settings.DeleteStatusMessage = Loc.delete_already_done();
                    OnLinkingStatusChanged();
                }
                else if (result != null && result.rateLimited) {
                    Settings.DeleteStatusMessage = Loc.delete_rate_limited();
                }
                else if (result != null && result.authFailed) {
                    Settings.DeleteStatusMessage = Loc.delete_auth_failed();
                }
                else {
                    Settings.DeleteStatusMessage = Loc.delete_failed();
                }
            }
            catch (Exception ex) {
                Settings.DeleteStatusMessage = Loc.delete_error();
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
        /// Clears the local opt-out state once the server agreed, so that the install
        /// registers again on next startup.
        /// </summary>
        public async Task OptBackIn() {
            Settings.DeleteStatusMessage = Loc.opt_back_in_requesting();
            var outcome = await GsOptBackIn.TryAsync(_apiClient);
            Settings.DeleteStatusMessage = GsOptBackIn.MessageFor(outcome);
            if (outcome == GsOptBackIn.Outcome.Success) {
                OnLinkingStatusChanged();
            }
        }

        #endregion

    }
}
