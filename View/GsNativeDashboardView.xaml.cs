using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using Playnite;

namespace GsPlugin.View {
    /// <summary>
    /// The native dashboard: a WPF view of the account's synced statistics in the user's
    /// Playnite theme. The alternative to the web hub in <see cref="MySidebarView"/>, chosen in settings.
    /// </summary>
    internal partial class GsNativeDashboardView : UserControl, IGsDashboardContent {
        private readonly Func<Task<StatsRes?>> _load;
        private readonly Action _syncLibrary;
        private readonly Action _openSettings;
        private int _loadVersion;

        /// <param name="load">Fetches the statistics from the server. Null means the request failed.</param>
        /// <param name="syncLibrary">Starts a library sync.</param>
        /// <param name="openSettings">Opens the plugin settings.</param>
        public GsNativeDashboardView(Func<Task<StatsRes?>> load, Action syncLibrary, Action openSettings) {
            InitializeComponent();
            _load = load;
            _syncLibrary = syncLibrary;
            _openSettings = openSettings;
        }

        /// <summary>Holds no resources, so it can be shown again at any time.</summary>
        public bool IsDisposed => false;

        /// <summary>Reloads every time the dashboard is shown.</summary>
        public async Task OnActivatedAsync() {
            var version = ++_loadVersion;
            SyncStatusText.Text = GsPluginSettingsViewModel.LastSyncStatus;
            ShowMessage(Loc.native_dashboard_loading());

            StatsRes? stats = null;
            GsNativeDashboardData? data = null;
            try {
                stats = await _load();
                data = stats?.summary == null
                    ? null
                    : GsNativeDashboardData.FromStats(stats, DateOnly.FromDateTime(DateTime.UtcNow));
            }
            catch (Exception ex) {
                stats = null;
                GsLogger.Error("Failed to load the native dashboard", ex);
                GsSentry.CaptureException(ex, "Failed to load the native dashboard");
            }

            // A newer load is running and will show its own result.
            if (version != _loadVersion) {
                return;
            }

            // After a failed refresh the previous figures stay, below the message.
            if (stats == null) {
                ShowMessage(Loc.native_dashboard_failed());
                return;
            }

            DataContext = data;
            Body.Visibility = data == null ? Visibility.Collapsed : Visibility.Visible;
            ShowMessage(data == null ? Loc.native_dashboard_no_stats() : null);
        }

        private void ShowMessage(string? message) {
            MessageText.Text = message ?? string.Empty;
            MessageText.Visibility = message == null ? Visibility.Collapsed : Visibility.Visible;
        }

        private void Refresh_Click(object sender, RoutedEventArgs e) =>
            _ = OnActivatedAsync().LogFaults("Refreshing the native dashboard failed");

        private void Sync_Click(object sender, RoutedEventArgs e) => _syncLibrary();

        private void OpenSettings_Click(object sender, RoutedEventArgs e) => _openSettings();
    }
}
