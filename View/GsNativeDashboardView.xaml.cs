using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using Playnite;

namespace GsPlugin.View {
    /// <summary>
    /// The native dashboard: a WPF view of the local library in the user's Playnite theme. The
    /// alternative to the web hub in <see cref="MySidebarView"/>, chosen in settings.
    /// </summary>
    internal partial class GsNativeDashboardView : UserControl, IGsDashboardContent {
        private readonly Func<GsNativeDashboardData> _load;
        private readonly Action _syncLibrary;
        private readonly Action _openSettings;
        private int _loadVersion;

        /// <param name="load">Computes the figures. Runs on a background thread.</param>
        /// <param name="syncLibrary">Starts a library sync.</param>
        /// <param name="openSettings">Opens the plugin settings.</param>
        public GsNativeDashboardView(Func<GsNativeDashboardData> load, Action syncLibrary, Action openSettings) {
            InitializeComponent();
            _load = load;
            _syncLibrary = syncLibrary;
            _openSettings = openSettings;
        }

        /// <summary>Holds no resources, so it can be shown again at any time.</summary>
        public bool IsDisposed => false;

        /// <summary>Reloads every time the dashboard is shown, so it includes the last session.</summary>
        public async Task OnActivatedAsync() {
            var version = ++_loadVersion;
            SyncStatusText.Text = GsPluginSettingsViewModel.LastSyncStatus;
            try {
                var data = await Task.Run(_load);
                if (version != _loadVersion) {
                    return;
                }

                DataContext = data;
                Body.Visibility = Visibility.Visible;
                ErrorText.Visibility = Visibility.Collapsed;
            }
            catch (Exception ex) {
                GsLogger.Error("Failed to load the native dashboard", ex);
                GsSentry.CaptureException(ex, "Failed to load the native dashboard");
                if (version == _loadVersion) {
                    Body.Visibility = Visibility.Collapsed;
                    ErrorText.Visibility = Visibility.Visible;
                }
            }
        }

        private void Sync_Click(object sender, RoutedEventArgs e) => _syncLibrary();

        private void OpenSettings_Click(object sender, RoutedEventArgs e) => _openSettings();
    }
}
