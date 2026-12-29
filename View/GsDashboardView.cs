using System;
using System.Threading.Tasks;
using System.Windows;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using Playnite;

namespace GsPlugin.View {
    /// <summary>
    /// Hosts the dashboard (web hub, native dashboard or opted-out panel, chosen by
    /// <see cref="GsDashboardSurface"/>) as a Playnite 11 app view.
    ///
    /// Playnite asks for an app view once and keeps the instance for the rest of the session, so
    /// the content is replaced in here: when the user picks the other dashboard, when tracking is
    /// paused, and when the web hub has disposed itself because the user went to another view.
    /// </summary>
    internal sealed class GsDashboardView : AppViewItem {
        private readonly Func<GsDashboardKind, FrameworkElement> _createSurface;
        private GsDashboardKind _kind;
        private bool _active;
        private bool _disposed;

        public GsDashboardView(Func<GsDashboardKind, FrameworkElement> createSurface) {
            _createSurface = createSurface;
            _kind = GsDashboardSurface.CurrentKind;
            View = createSurface(_kind);
            GsDashboardSurface.PreferenceChanged += OnStateChanged;
            GsDataManager.DiagnosticsStateChanged += OnStateChanged;
        }

        public override async Task ActivateViewAsync(ActivateViewAsyncArgs args) {
            _active = true;
            UpdateSurface();
            await ActivateContentAsync();
        }

        public override Task DeactivateViewAsync(DeactivateViewAsyncArgs args) {
            _active = false;
            return Task.CompletedTask;
        }

        /// <summary>
        /// Closing Playnite never raises <c>Unloaded</c>, so this is the only point the WebView2
        /// controller gets closed on exit. Without it the browser processes of the private
        /// profile outlived Playnite: five msedgewebview2 processes were still running two
        /// minutes after a shutdown in alpha 11.0.11.0.
        /// </summary>
        public override async ValueTask DisposeAsync() {
            _disposed = true;
            GsDashboardSurface.PreferenceChanged -= OnStateChanged;
            GsDataManager.DiagnosticsStateChanged -= OnStateChanged;

            if (View is FrameworkElement surface) {
                if (surface.Dispatcher.CheckAccess()) {
                    DisposeSurface(surface);
                }
                else {
                    await surface.Dispatcher.InvokeAsync(() => DisposeSurface(surface));
                }
            }

            await base.DisposeAsync();
        }

        private static void DisposeSurface(FrameworkElement surface) {
            if (surface is not IDisposable disposable) {
                return;
            }

            try {
                disposable.Dispose();
                GsLogger.Info("Dashboard view disposed");
            }
            catch (Exception ex) {
                GsLogger.Warn($"Failed to dispose the dashboard view: {ex.Message}");
            }
        }

        /// <summary>
        /// The events can come from any thread, and the diagnostics one fires for every queued
        /// scrobble, so nothing is posted to the UI thread unless the dashboard has to change.
        /// </summary>
        private void OnStateChanged(object? sender, EventArgs e) {
            if (_disposed || !_active || _kind == GsDashboardSurface.CurrentKind || View is not FrameworkElement surface) {
                return;
            }

            _ = surface.Dispatcher.InvokeAsync(async () => {
                if (!_disposed && _active && UpdateSurface()) {
                    await ActivateContentAsync();
                }
            }).Task.Unwrap().LogFaults("Switching the dashboard failed");
        }

        private Task ActivateContentAsync() =>
            View is IGsDashboardContent content ? content.OnActivatedAsync() : Task.CompletedTask;

        /// <summary>Replaces the content if it is the wrong one or unusable. Returns whether it did.</summary>
        private bool UpdateSurface() {
            var kind = GsDashboardSurface.CurrentKind;
            if (kind == _kind && View is not IGsDashboardContent { IsDisposed: true }) {
                return false;
            }

            var previous = View;
            View = _createSurface(kind);
            _kind = kind;
            if (previous != null) {
                DisposeSurface(previous);
            }

            return true;
        }
    }
}
