using System;
using System.Collections;
using System.Threading.Tasks;
using System.Windows.Controls;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;

namespace GsPlugin.View {
    /// <summary>
    /// Picks the dashboard control for sidebar, theme embed, and the Extensions window.
    /// Opted-out installs get a native panel so WebView2 never talks to the server.
    /// </summary>
    internal static class GsDashboardSurface {
        public static Control Create(
            IGsApiClient apiClient,
            string webViewUserDataFolder,
            Action openSettings) {
            if (GsDataManager.IsTrackingPaused) {
                return new OptedOutView(apiClient, openSettings);
            }

            return new MySidebarView(apiClient, webViewUserDataFolder, openSettings);
        }
    }

    /// <summary>
    /// Coordinates dashboard token fetches and WebView2 navigation so overlapping
    /// refreshes cannot overwrite a newer account state and transient refresh errors
    /// do not replace an already-loaded Hub.
    /// </summary>
    internal sealed class GsDashboardNavigationController {
        private readonly IGsApiClient _apiClient;
        private int _navigationId;

        public GsDashboardNavigationController(IGsApiClient apiClient) {
            _apiClient = apiClient;
        }

        public bool HasNavigated { get; private set; }
        public DateTime LastNavigatedAtUtc { get; private set; } = DateTime.MinValue;

        internal static bool RestoreWebViewChild(IList children, object webView) {
            if (children == null || webView == null || children.Contains(webView)) {
                return false;
            }

            children.Clear();
            children.Add(webView);
            return true;
        }

        internal static void ScheduleRefreshOnLinkingChange(bool disposed, Action<Action> dispatch, Action refresh) {
            if (!disposed) {
                dispatch(refresh);
            }
        }

        public Task NavigateAsync(
            bool isRefresh,
            Func<bool> cannotLoadHub,
            Action showOptedOut,
            Func<bool> isWebViewReady,
            Action restoreWebView,
            Action<string> navigate,
            Action<string> showError) {
            return NavigateAsync(
                isRefresh,
                cannotLoadHub,
                showOptedOut,
                () => !string.IsNullOrEmpty(GsDataManager.DataOrNull?.InstallToken),
                () => GsDataManager.Data.Theme,
                () => _apiClient != null
                    ? _apiClient.GetDashboardToken()
                    : Task.FromResult<string>(null),
                isWebViewReady,
                restoreWebView,
                navigate,
                showError);
        }

        internal async Task NavigateAsync(
            bool isRefresh,
            Func<bool> cannotLoadHub,
            Action showOptedOut,
            Func<bool> hasInstallToken,
            Func<string> getTheme,
            Func<Task<string>> getDashboardToken,
            Func<bool> isWebViewReady,
            Action restoreWebView,
            Action<string> navigate,
            Action<string> showError) {
            int navigationId = ++_navigationId;
            try {
                if (cannotLoadHub()) {
                    showOptedOut();
                    return;
                }

                string theme = Uri.EscapeDataString((getTheme() ?? "Dark").ToLower());
                string url;

                if (hasInstallToken()) {
                    var dashboardToken = await getDashboardToken();

                    if (navigationId != _navigationId) {
                        return;
                    }

                    if (cannotLoadHub()) {
                        showOptedOut();
                        return;
                    }

                    if (!string.IsNullOrEmpty(dashboardToken)) {
                        url = $"https://gamescrobbler.com/dashboard/hub?access_token={Uri.EscapeDataString(dashboardToken)}&theme={theme}";
                        GsLogger.Info("Dashboard URL built with access_token (install UUID not in URL)");
                    }
                    else {
                        GsLogger.Error("GetDashboardToken failed for a registered install; aborting dashboard navigation");
                        if (!isRefresh || !HasNavigated) {
                            showError("Failed to load Game Scrobbler dashboard. Please try again later.");
                        }

                        return;
                    }
                }
                else {
                    GsLogger.Error("NavigateToDashboard called without install token; aborting");
                    if (!isRefresh || !HasNavigated) {
                        showError("Failed to load Game Scrobbler dashboard. Please try again later.");
                    }

                    return;
                }

                if (navigationId != _navigationId) {
                    return;
                }

                if (!isWebViewReady()) {
                    if (!isRefresh || !HasNavigated) {
                        showError("Failed to load Game Scrobbler dashboard. Please try again later.");
                    }

                    return;
                }

                restoreWebView();
                HasNavigated = true;
                LastNavigatedAtUtc = DateTime.UtcNow;
                navigate(url);
            }
            catch (Exception ex) {
                if (navigationId != _navigationId) {
                    return;
                }

                if (cannotLoadHub()) {
                    showOptedOut();
                    return;
                }

                GsLogger.Error("Failed to navigate to dashboard", ex);
                GsSentry.CaptureException(ex, "Failed to navigate to dashboard");
                if (!isRefresh || !HasNavigated) {
                    showError("Failed to load Game Scrobbler dashboard. Please try again later.");
                }
            }
        }
    }
}
