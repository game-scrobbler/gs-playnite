#nullable enable annotations
using System;
using System.Windows;
using System.Windows.Threading;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Services;

namespace GsPlugin.View {
    /// <summary>Tells the recorder which page is in front. A tab's web version is the website's own page, so it is left out.</summary>
    internal partial class GsNativeDashboardView {
        private static readonly TimeSpan _sendInterval = TimeSpan.FromMinutes(5);

        private readonly DispatcherTimer _sendTimer = new() { Interval = _sendInterval };
        private GsFeatureUseRecorder? _featureUse;
        private Window? _window;

        /// <summary>Whether the user is looking at the dashboard. Replaced in tests, which have no window.</summary>
        internal Func<bool>? IsInFront { get; set; }

        private string? ShownFeature => ShowsWeb
            ? null
            : GsFeatureUseRecorder.FeatureOf(Query.Load == (HubLoader)GsHubPages.LoadNotificationsAsync ? GsFeatureUseRecorder.NotificationsPage : Page.Id);

        /// <summary>Starts counting the use of the pages, for users who allow usage data.</summary>
        internal GsNativeDashboardView CountUse(IGsFeatureUseClient client) => CountUse(new GsFeatureUseRecorder(client));

        internal GsNativeDashboardView CountUse(GsFeatureUseRecorder recorder) {
            _featureUse = recorder;
            _sendTimer.Tick += (_, _) => recorder.Flush();
            Loaded += (_, _) => ReportFeature();
            Unloaded += (_, _) => ReportFeature();
            IsVisibleChanged += (_, _) => ReportFeature();
            GsPostHog.PreferencesApplied += recorder.Refresh;
            return this;
        }

        private void ReportFeature() {
            if (_featureUse == null || IsDisposed) {
                return;
            }

            WatchWindow(Window.GetWindow(this));
            var isInFront = IsInFront?.Invoke() ?? (IsVisible && _window is { IsActive: true });
            _featureUse.Show(isInFront, isInFront ? ShownFeature : null);
            _sendTimer.IsEnabled = isInFront;
        }

        /// <summary>The dashboard can be in Playnite's window or in one of its own.</summary>
        private void WatchWindow(Window? window) {
            if (window == _window) {
                return;
            }

            if (_window != null) {
                _window.Activated -= Window_ActiveChanged;
                _window.Deactivated -= Window_ActiveChanged;
            }

            _window = window;
            if (window != null) {
                window.Activated += Window_ActiveChanged;
                window.Deactivated += Window_ActiveChanged;
            }
        }

        private void Window_ActiveChanged(object? sender, EventArgs e) => ReportFeature();

        private void StopFeatureUse() {
            _sendTimer.Stop();
            WatchWindow(null);
            if (_featureUse is { } recorder) {
                GsPostHog.PreferencesApplied -= recorder.Refresh;
                recorder.Show(false, null);
            }
        }
    }
}
