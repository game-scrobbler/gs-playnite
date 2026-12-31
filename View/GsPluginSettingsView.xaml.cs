using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Navigation;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using GsPlugin.Services;
using Playnite;

namespace GsPlugin.View {
    /// <summary>
    /// Interaction logic for GsPluginSettingsView.xaml
    /// </summary>
    public partial class GsPluginSettingsView : UserControl, INotifyPropertyChanged {
        private GsPluginSettingsViewModel _viewModel;
        private GsPluginSettings _subscribedSettings;

        public event PropertyChangedEventHandler? PropertyChanged;

        #region Constructor
        public GsPluginSettingsView() {
            InitializeComponent();
            InitializeEventHandlers();
        }

        /// <summary>
        /// Sets up event handlers for the view lifecycle.
        /// </summary>
        private void InitializeEventHandlers() {
            Loaded += GsPluginSettingsView_Loaded;
            Unloaded += GsPluginSettingsView_Unloaded;

            // Subscribe to static linking status changes (single source of truth)
            GsAccountLinkingService.LinkingStatusChanged += OnLinkingStatusChanged;

            // Subscribe to token/queue state changes for diagnostics indicators
            GsDataManager.DiagnosticsStateChanged += OnDiagnosticsStateChanged;
        }
        #endregion

        protected virtual void OnPropertyChanged(string? propertyName = null) {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        #region View Lifecycle Events

        /// <summary>
        /// Handles cleanup when the view is unloaded.
        /// </summary>
        private void GsPluginSettingsView_Unloaded(object sender, RoutedEventArgs e) {
            // Unsubscribe from events to prevent memory leaks
            GsAccountLinkingService.LinkingStatusChanged -= OnLinkingStatusChanged;
            GsDataManager.DiagnosticsStateChanged -= OnDiagnosticsStateChanged;

            if (_viewModel != null) {
                _viewModel.PropertyChanged -= ViewModel_PropertyChanged;
            }

            if (_subscribedSettings != null) {
                _subscribedSettings.PropertyChanged -= Settings_PropertyChanged;
                _subscribedSettings = null;
            }
        }

        /// <summary>
        /// Handles initialization when the view is loaded.
        /// </summary>
        private void GsPluginSettingsView_Loaded(object sender, RoutedEventArgs e) {
            InitializeViewData();
            SetupViewModelBinding();
        }

        /// <summary>
        /// Initializes view-specific data that doesn't depend on the view model.
        /// </summary>
        private void InitializeViewData() {
            // Display the installation ID
            IDTextBlock.Text = GsDataManager.Data.InstallID;

            // Display last sync status (static property — cannot use XAML {Binding})
            LastSyncStatusTextBlock.Text = GsPluginSettingsViewModel.LastSyncStatus;

            // Display install token status
            UpdateInstallTokenStatus();

            // Display pending scrobble count if any
            UpdatePendingScrobblesStatus();
        }

        private void UpdateInstallTokenStatus() {
            if (GsPluginSettingsViewModel.IsInstallTokenActive) {
                InstallTokenStatusTextBlock.Text = Loc.token_status_active();
                InstallTokenStatusTextBlock.Foreground = new SolidColorBrush(Color.FromRgb(0x4C, 0xAF, 0x50));
            }
            else {
                InstallTokenStatusTextBlock.Text = Loc.token_status_pending();
                InstallTokenStatusTextBlock.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xA5, 0x00));
            }
        }

        private void UpdatePendingScrobblesStatus() {
            int count = GsPluginSettingsViewModel.PendingScrobbleCount;
            if (count > 0) {
                PendingScrobblesTextBlock.Text = Loc.pending_scrobbles_format(count);
                PendingScrobblesBorder.Visibility = Visibility.Visible;
            }
            else {
                PendingScrobblesBorder.Visibility = Visibility.Collapsed;
            }

            int dropped = GsPluginSettingsViewModel.DroppedScrobbleCount;
            if (dropped > 0) {
                DroppedScrobblesTextBlock.Text = Loc.dropped_scrobbles_format(dropped);
                DroppedScrobblesBorder.Visibility = Visibility.Visible;
            }
            else {
                DroppedScrobblesBorder.Visibility = Visibility.Collapsed;
            }
        }

        /// <summary>
        /// Sets up data binding and event subscriptions with the view model.
        /// </summary>
        private void SetupViewModelBinding() {
            _viewModel = DataContext as GsPluginSettingsViewModel;
            if (_viewModel != null) {
                // Subscribe to view model property changes
                _viewModel.PropertyChanged += ViewModel_PropertyChanged;

                // Subscribe to the current settings object immediately so we don't
                // miss property changes (e.g. IsDeleting) that fire before the
                // ViewModel_PropertyChanged handler re-subscribes on a "Settings" change.
                if (_viewModel.Settings != null) {
                    _viewModel.Settings.PropertyChanged += Settings_PropertyChanged;
                    _subscribedSettings = _viewModel.Settings;
                }

                // Initialize UI state
                UpdateConnectionStatus();
                UpdateLinkingState();
                UpdateOptOutState();
                UpdateImportState();
            }
        }
        #endregion

        /// <summary>
        /// Handles changes to the linking status from external sources.
        /// </summary>
        private void OnLinkingStatusChanged(object sender, EventArgs e) {
            // Ensure UI updates happen on the UI thread
            Dispatcher.Invoke(() => {
                UpdateConnectionStatus();
                UpdateOptOutState();
                UpdateImportState();
            });
        }

        private void OnDiagnosticsStateChanged(object sender, EventArgs e) {
            Dispatcher.Invoke(() => {
                UpdateInstallTokenStatus();
                UpdatePendingScrobblesStatus();
                UpdateOptOutState();
                UpdateConnectionStatus();
                LastSyncStatusTextBlock.Text = GsPluginSettingsViewModel.LastSyncStatus;
            });
        }

        /// <summary>
        /// Handles property changes on the main view model.
        /// </summary>
        private void ViewModel_PropertyChanged(object sender, PropertyChangedEventArgs e) {
            if (e.PropertyName == "Settings") {
                // Unsubscribe from old settings to prevent duplicate handlers
                if (_subscribedSettings != null) {
                    _subscribedSettings.PropertyChanged -= Settings_PropertyChanged;
                }

                // Subscribe to the new settings object property changes
                var settings = _viewModel?.Settings;
                if (settings != null) {
                    settings.PropertyChanged += Settings_PropertyChanged;
                }

                _subscribedSettings = settings;
                UpdateImportState();
            }
        }

        /// <summary>
        /// Handles property changes on the settings object.
        /// Status message text and visibility are bound directly in XAML, so only
        /// the in-progress flags need to be reflected here.
        /// </summary>
        private void Settings_PropertyChanged(object sender, PropertyChangedEventArgs e) {
            switch (e.PropertyName) {
                case nameof(GsPluginSettings.IsLinking):
                    UpdateLinkingState();

                    // Also check connection status when linking completes
                    if (!_viewModel.Settings.IsLinking) {
                        UpdateConnectionStatus();
                    }

                    break;

                case nameof(GsPluginSettings.IsDeleting):
                    UpdateDeletingState();
                    UpdateImportState();
                    break;

                case nameof(GsPluginSettings.IsImporting):
                    UpdateImportState();
                    break;
            }
        }

        #region UI Update Methods

        /// <summary>
        /// Updates the connection status display and related UI elements.
        /// </summary>
        private void UpdateConnectionStatus() {
            bool trackingPaused = GsDataManager.IsTrackingPaused;

            if (GsDataManager.IsOptedOut) {
                ConnectionStatusTextBlock.Text = Loc.connection_status_opted_out();
                ConnectionStatusTextBlock.Foreground = new SolidColorBrush(Colors.Gray);
            }
            else if (GsDataManager.PendingRestartAfterOptIn) {
                ConnectionStatusTextBlock.Text = Loc.opted_out_restart_title();
                ConnectionStatusTextBlock.Foreground = new SolidColorBrush(Colors.Gray);
            }
            else {
                ConnectionStatusTextBlock.Text = GsPluginSettingsViewModel.ConnectionStatus;
                ConnectionStatusTextBlock.Foreground = GsPluginSettingsViewModel.IsLinked
                    ? new SolidColorBrush(Colors.Green)
                    : new SolidColorBrush(Colors.Red);
            }

            // Hide linking controls while tracking is paused or already linked
            var linkingVisibility = (!trackingPaused && GsPluginSettingsViewModel.ShowLinkingControls)
                ? Visibility.Visible
                : Visibility.Collapsed;
            OpenWebsiteToLinkButton.Visibility = linkingVisibility;
            ManualTokenSeparator.Visibility = linkingVisibility;
            LinkingControlsGrid.Visibility = linkingVisibility;

            // Show disconnect button only when linked and tracking is not paused
            DisconnectAccountButton.Visibility = (!trackingPaused && GsPluginSettingsViewModel.IsLinked)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        /// <summary>
        /// Updates the UI state during linking operations.
        /// </summary>
        private void UpdateLinkingState() {
            if (_viewModel?.Settings == null) return;

            bool isLinking = _viewModel.Settings.IsLinking;

            // Disable controls during linking
            TokenTextBox.IsEnabled = !isLinking;
            LinkAccountButton.IsEnabled = !isLinking;

            // Update button text
            LinkAccountButton.Content = isLinking
                ? Loc.linking_in_progress()
                : Loc.link_account_button();
        }

        #endregion

        #region User Interaction Handlers

        /// <summary>
        /// Shows the standard localized error dialog for a failed user action.
        /// </summary>
        private static void ShowErrorDialog(string message) {
            MessageBox.Show(
                message,
                Loc.error_dialog_title(),
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }

        /// <summary>
        /// Handles the link account button click event.
        /// </summary>
        private void LinkAccount_Click(object sender, RoutedEventArgs e) {
            _ = _viewModel?.LinkAccount().LogFaults("Unhandled exception in LinkAccount", asError: true);
        }

        /// <summary>
        /// Handles the disconnect account button click event.
        /// </summary>
        private async void DisconnectAccount_Click(object sender, RoutedEventArgs e) {
            if (_viewModel == null) return;
            DisconnectAccountButton.IsEnabled = false;
            try {
                await _viewModel.UnlinkAccount();
            }
            finally {
                DisconnectAccountButton.IsEnabled = true;
            }
        }

        /// <summary>
        /// Opens the gamescrobbler.com account linking page with the InstallID pre-filled.
        /// </summary>
        private void OpenWebsiteToLink_Click(object sender, RoutedEventArgs e) {
            try {
                var installId = GsDataManager.Data.InstallID;
                var url = $"https://gamescrobbler.com/link?install_id={installId}";
                Process.Start(new ProcessStartInfo {
                    FileName = url,
                    UseShellExecute = true
                });
            }
            catch (Exception ex) {
                MessageBox.Show(
                    Loc.open_url_failed_format(ex.Message),
                    Loc.error_dialog_title(),
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// Handles clicking on text blocks to copy their content to clipboard.
        /// </summary>
        private void TextBlock_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) {
            if (!(sender is TextBlock textBlock)) return;

            try {
                Clipboard.SetText(textBlock.Text);
                MessageBox.Show(
                    Loc.copied_to_clipboard(),
                    Loc.copied_dialog_title(),
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex) {
                MessageBox.Show(
                    Loc.copy_failed_format(ex.Message),
                    Loc.error_dialog_title(),
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// Handles the Delete My Data button click with two-stage confirmation.
        /// </summary>
        private void DeleteMyData_Click(object sender, RoutedEventArgs e) {
            var result = MessageBox.Show(
                Loc.delete_confirm_body(),
                Loc.delete_confirm_title(),
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result != System.Windows.MessageBoxResult.Yes) return;

            var confirmResult = MessageBox.Show(
                Loc.delete_final_body(),
                Loc.delete_final_title(),
                MessageBoxButton.YesNo,
                MessageBoxImage.Exclamation);

            if (confirmResult != System.Windows.MessageBoxResult.Yes) return;

            _ = _viewModel?.DeleteMyData().LogFaults("Unhandled exception in DeleteMyData", asError: true);
        }

        /// <summary>Shows what would be sent, then sends it.</summary>
        private void ImportHistory_Click(object sender, RoutedEventArgs e) {
            _ = _viewModel?.ImportHistory((text) => Ask(text, Loc.history_import_title(), MessageBoxImage.Question))
                .LogFaults("Unhandled exception in ImportHistory", asError: true);
        }

        private void RemoveHistoryImport_Click(object sender, RoutedEventArgs e) {
            if (!Ask(Loc.history_import_remove_confirm_body(), Loc.history_import_remove_button(), MessageBoxImage.Warning)) return;

            _ = _viewModel?.RemoveHistoryImport().LogFaults("Unhandled exception in RemoveHistoryImport", asError: true);
        }

        private static bool Ask(string text, string title, MessageBoxImage image) =>
            MessageBox.Show(text, title, MessageBoxButton.YesNo, image) == System.Windows.MessageBoxResult.Yes;

        private void UpdateImportState() {
            if (_viewModel?.Settings is not { } settings) return;

            var canRun = _viewModel.HistoryImporter != null
                && !settings.IsImporting && !settings.IsDeleting && !GsDataManager.IsTrackingPaused;
            ImportHistoryButton.IsEnabled = canRun;
            RemoveHistoryImportButton.IsEnabled = canRun;
        }

        /// <summary>
        /// Updates the delete button state during deletion.
        /// </summary>
        private void UpdateDeletingState() {
            if (_viewModel?.Settings == null) return;

            bool isDeleting = _viewModel.Settings.IsDeleting;
            DeleteMyDataButton.IsEnabled = !isDeleting;
            DeleteMyDataButton.Content = isDeleting
                ? Loc.deleting_in_progress()
                : Loc.delete_my_data_button();
        }

        /// <summary>
        /// Toggles Delete / Opt-Back-In button visibility based on opt-out state.
        /// </summary>
        private void UpdateOptOutState() {
            bool isOptedOut = GsDataManager.IsOptedOut;
            bool pendingRestart = GsDataManager.PendingRestartAfterOptIn;
            DeleteMyDataButton.Visibility = isOptedOut || pendingRestart
                ? Visibility.Collapsed
                : Visibility.Visible;
            OptBackInButton.Visibility = isOptedOut ? Visibility.Visible : Visibility.Collapsed;
            OptedOutBanner.Visibility = isOptedOut || pendingRestart
                ? Visibility.Visible
                : Visibility.Collapsed;

            if (pendingRestart) {
                OptedOutBannerTitle.Text = Loc.opted_out_restart_title();
                OptedOutBannerBody.Text = Loc.opted_out_restart_body();
                OptedOutBannerHint.Visibility = Visibility.Collapsed;
                return;
            }

            OptedOutBannerTitle.Text = Loc.opted_out_title();
            OptedOutBannerBody.Text = Loc.opted_out_body();
            OptedOutBannerHint.Text = Loc.opted_out_hint();
            OptedOutBannerHint.Visibility = Visibility.Visible;
        }

        /// <summary>
        /// Handles the Opt Back In button click.
        /// </summary>
        private async void OptBackIn_Click(object sender, RoutedEventArgs e) {
            var result = MessageBox.Show(
                Loc.opt_back_in_confirm_body(),
                Loc.opt_back_in_confirm_title(),
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result != System.Windows.MessageBoxResult.Yes || _viewModel == null) return;

            OptBackInButton.IsEnabled = false;
            try {
                await _viewModel.OptBackIn();
            }
            finally {
                UpdateOptOutState();
                UpdateConnectionStatus();
                OptBackInButton.IsEnabled = true;
            }
        }

        /// <summary>
        /// Handles hyperlink navigation requests.
        /// </summary>
        private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e) {
            try {
                Process.Start(new ProcessStartInfo {
                    FileName = e.Uri.AbsoluteUri,
                    UseShellExecute = true
                });
                e.Handled = true;
            }
            catch (Exception ex) {
                MessageBox.Show(
                    Loc.open_url_failed_format(ex.Message),
                    Loc.error_dialog_title(),
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
        #endregion
    }
}
