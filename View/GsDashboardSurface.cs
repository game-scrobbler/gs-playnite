using System;
using System.Collections;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;

namespace GsPlugin.View {
    internal enum GsDashboardKind {
        /// <summary>The gamescrobbler.com hub in a WebView2.</summary>
        Web,

        /// <summary>The same hub drawn with WPF controls.</summary>
        Native,

        /// <summary>Native panel shown while tracking is paused.</summary>
        OptedOut
    }

    /// <summary>A dashboard that loads its content when Playnite shows it.</summary>
    internal interface IGsDashboardContent {
        /// <summary>True once the content has shut itself down and cannot be shown again.</summary>
        bool IsDisposed { get; }

        Task OnActivatedAsync();
    }

    /// <summary>
    /// Decides which dashboard to show. Paused installs always get the opted-out panel, whatever
    /// the setting says, so neither dashboard talks to the server for them.
    /// </summary>
    internal static class GsDashboardSurface {
        /// <summary>Raised when the user saves a different dashboard choice in settings.</summary>
        public static event EventHandler PreferenceChanged;

        public static GsDashboardKind CurrentKind {
            get {
                if (GsDataManager.IsTrackingPaused) {
                    return GsDashboardKind.OptedOut;
                }

                return GsDataManager.DataOrNull?.UseNativeDashboard == true
                    ? GsDashboardKind.Native
                    : GsDashboardKind.Web;
            }
        }

        public static void NotifyPreferenceChanged() => PreferenceChanged?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>
    /// Coordinates dashboard token fetches and WebView2 navigation so overlapping
    /// refreshes cannot overwrite a newer account state and transient refresh errors
    /// do not replace an already-loaded Hub.
    /// </summary>
    internal sealed class GsDashboardNavigationController {
        private readonly IGsApiClient _apiClient;
        private readonly string _hubPath;
        private int _navigationId;

        /// <param name="apiClient">Client used to fetch the short-lived dashboard token.</param>
        /// <param name="hubTab">Id of the hub tab to open.</param>
        public GsDashboardNavigationController(IGsApiClient apiClient, string hubTab = "home") {
            _apiClient = apiClient;
            _hubPath = hubTab == "home" ? string.Empty : "/" + Uri.EscapeDataString(hubTab);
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
                        url = $"https://gamescrobbler.com/dashboard/hub{_hubPath}?access_token={Uri.EscapeDataString(dashboardToken)}&theme={theme}";
                        GsLogger.Info("Dashboard URL built with access_token (install UUID not in URL)");
                    }
                    else {
                        GsLogger.Error("GetDashboardToken failed for a registered install; aborting dashboard navigation");
                        if (!isRefresh || !HasNavigated) {
                            showError(Loc.dashboard_load_failed());
                        }

                        return;
                    }
                }
                else {
                    GsLogger.Error("NavigateToDashboard called without install token; aborting");
                    if (!isRefresh || !HasNavigated) {
                        showError(Loc.dashboard_load_failed());
                    }

                    return;
                }

                if (navigationId != _navigationId) {
                    return;
                }

                if (!isWebViewReady()) {
                    if (!isRefresh || !HasNavigated) {
                        showError(Loc.dashboard_load_failed());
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
                    showError(Loc.dashboard_load_failed());
                }
            }
        }
    }
}
