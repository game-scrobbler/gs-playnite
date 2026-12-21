using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using Playnite.SDK;

namespace GsPlugin.Services {
    /// <summary>
    /// Fetches server-side notifications at startup and displays them
    /// in Playnite's native notification tray.
    /// </summary>
    internal class GsNotificationService {
        private static readonly ILogger _logger = LogManager.GetLogger();
        private readonly IPlayniteAPI _playniteApi;
        private readonly IGsApiClient _apiClient;
        private readonly Guid _pluginId;
        private const string NotifIdPrefix = "gs-server-notif-";
        private const string WebBaseUrl = "https://gamescrobbler.com";
        private const int MaxShownIds = 100;

        public GsNotificationService(IPlayniteAPI playniteApi, IGsApiClient apiClient, Guid pluginId) {
            _playniteApi = playniteApi;
            _apiClient = apiClient;
            _pluginId = pluginId;
        }

        /// <summary>
        /// Fetches active notifications from the server and shows new ones in Playnite.
        /// Skips notifications that were already shown in a previous session.
        /// Called from a background thread — marshals UI work onto the dispatcher.
        /// </summary>
        public async Task FetchAndShowNotificationsAsync() {
            if (!GsDataManager.Data.ShowImportantNotifications) {
                return;
            }

            var installToken = GsDataManager.DataOrNull?.InstallToken;
            if (string.IsNullOrEmpty(installToken)) {
                return;
            }

            var result = await _apiClient.GetNotifications();
            if (result == null || result.notifications == null || result.notifications.Count == 0) {
                return;
            }

            // Take a snapshot of already-shown IDs under the lock to avoid racing with other threads.
            var alreadyShown = GsDataManager.GetShownNotificationIds();
            var toShow = new List<(string id, NotificationType type, string message, Action action)>();

            foreach (var notif in result.notifications) {
                if (string.IsNullOrEmpty(notif.id) || alreadyShown.Contains(notif.id)) {
                    continue;
                }

                var playniteType = MapNotificationType(notif.notification_type);
                var clickAction = CreateClickAction(notif.action_url);

                var message = !string.IsNullOrEmpty(notif.title)
                    ? $"{notif.title}: {notif.message}"
                    : notif.message;

                toShow.Add((notif.id, playniteType, message, clickAction));
            }

            if (toShow.Count == 0) {
                return;
            }

            // Marshal notification display onto the UI dispatcher to avoid cross-thread exceptions.
            // Wrapped in try/catch so a dispatcher fault cannot surface as an unhandled exception
            // that would be captured by Sentry as a false plugin error.
            try {
                Application.Current.Dispatcher.Invoke(() => {
                    foreach (var (id, type, message, action) in toShow) {
                        _playniteApi.Notifications.Add(new NotificationMessage(
                            NotifIdPrefix + id,
                            message,
                            type,
                            action));
                    }
                });
            }
            catch (Exception ex) {
                GsLogger.Warn($"GsNotificationService: dispatcher invoke failed: {ex.Message}");
                return;
            }

            // Atomically record shown IDs and persist under the GsDataManager lock.
            var newIds = toShow.Select(t => t.id).ToList();
            GsDataManager.RecordShownNotifications(newIds, MaxShownIds);
            GsLogger.Info($"Displayed {toShow.Count} server notification(s)");
        }

        internal static string ResolveActionUrl(string actionUrl) {
            if (string.IsNullOrEmpty(actionUrl)) {
                return null;
            }

            if (actionUrl.StartsWith("/", StringComparison.Ordinal)) {
                if (!IsSafeRelativePath(actionUrl)) {
                    return null;
                }

                return WebBaseUrl + actionUrl;
            }

            return actionUrl;
        }

        internal static string SanitizeForLog(string value) {
            if (string.IsNullOrEmpty(value)) {
                return string.Empty;
            }

            var sb = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++) {
                char c = value[i];
                if (c == '\r') {
                    sb.Append("\\r");
                }
                else if (c == '\n') {
                    sb.Append("\\n");
                }
                else if (char.IsControl(c)) {
                    sb.Append($"\\u{(int)c:X4}");
                }
                else {
                    sb.Append(c);
                }
            }

            return sb.ToString();
        }

        internal Action CreateClickAction(
            string actionUrl,
            Action<string> launchUrl = null,
            Action openSettings = null,
            Action openAddons = null) {
            if (string.IsNullOrEmpty(actionUrl)) {
                return null;
            }

            if (actionUrl == "gs://settings") {
                var settingsAction = openSettings ?? (() => _playniteApi.MainView.OpenPluginSettings(_pluginId));
                return () => {
                    try {
                        settingsAction();
                    }
                    catch (Exception ex) {
                        GsLogger.Warn($"Failed to open settings: {ex.Message}");
                    }
                };
            }

            if (actionUrl == "gs://addons") {
                var addonsAction = openAddons ?? OpenAddonsDialog;
                return () => {
                    try {
                        addonsAction();
                    }
                    catch (Exception ex) {
                        GsLogger.Warn($"Failed to open add-ons dialog: {ex.Message}");
                    }
                };
            }

            var resolvedUrl = ResolveActionUrl(actionUrl);
            if (resolvedUrl == null) {
                GsLogger.Warn($"Notification action_url rejected (invalid relative path): {SanitizeForLog(actionUrl)}");
                return null;
            }

            if (resolvedUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) {
                if (!IsTrustedUrl(resolvedUrl)) {
                    GsLogger.Warn($"Notification action_url rejected (untrusted host): {SanitizeForLog(resolvedUrl)}");
                    return null;
                }

                var openUrl = launchUrl ?? (url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }));
                return () => {
                    try {
                        openUrl(resolvedUrl);
                    }
                    catch (Exception ex) {
                        GsLogger.Warn($"Failed to open URL {SanitizeForLog(resolvedUrl)}: {ex.Message}");
                    }
                };
            }

            GsLogger.Warn($"Notification action_url ignored (unsupported scheme): {SanitizeForLog(actionUrl)}");
            return null;
        }

        private static NotificationType MapNotificationType(string backendType) {
            switch (backendType) {
                case "error":
                    return NotificationType.Error;
                default:
                    return NotificationType.Info;
            }
        }

        private static bool IsSafeRelativePath(string path) {
            if (path.Length == 0 || path[0] != '/' || path.StartsWith("//", StringComparison.Ordinal)) {
                return false;
            }

            for (int i = 0; i < path.Length; i++) {
                char c = path[i];
                if (char.IsControl(c) || char.IsWhiteSpace(c) || c == '\\') {
                    return false;
                }
            }

            return true;
        }

        private static bool IsTrustedUrl(string url) {
            return GsPlayniteHelper.IsTrustedUrl(url);
        }

        private static void OpenAddonsDialog() {
            GsPlayniteHelper.OpenAddonsDialog();
        }
    }
}
