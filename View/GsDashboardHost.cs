using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GsPlugin.Infrastructure;
using GsPlugin.Models;

namespace GsPlugin.View {
    /// <summary>
    /// The control Playnite shows in the sidebar, the dashboard window or a theme. It holds the
    /// dashboard <see cref="GsDashboardSurface.CurrentKind"/> asks for and replaces it when the
    /// user picks the other one, when tracking is paused, and when the web hub has shut itself
    /// down because Playnite showed another view.
    /// </summary>
    internal sealed class GsDashboardHost : ContentControl, IDisposable {
        private readonly Func<GsDashboardKind, FrameworkElement> _createSurface;
        private readonly bool _keepsContent;
        private GsDashboardKind _kind;
        private bool _isShown;
        private bool _disposed;

        /// <param name="createSurface">Creates the dashboard of this kind.</param>
        /// <param name="keepsContent">
        /// Whether the dashboard stays alive while Playnite shows something else, so that the
        /// user finds the page they left and running AI results. The owner must then dispose this.
        /// </param>
        public GsDashboardHost(Func<GsDashboardKind, FrameworkElement> createSurface, bool keepsContent) {
            _createSurface = createSurface;
            _keepsContent = keepsContent;
            Focusable = false;
            IsTabStop = false;
            HorizontalContentAlignment = HorizontalAlignment.Stretch;
            VerticalContentAlignment = VerticalAlignment.Stretch;
            Loaded += (_, _) => _ = ShowAsync().LogFaults("Showing the dashboard failed");
            Unloaded += (_, _) => Hide();
        }

        public void Dispose() {
            Hide();
            _disposed = true;
            DisposeContent();
        }

        internal async Task ShowAsync() {
            if (_disposed) {
                return;
            }

            if (!_isShown) {
                _isShown = true;
                AddMissingBrushes(Resources, key => TryFindResource(key) as Brush);
                GsDashboardSurface.PreferenceChanged += OnStateChanged;
                GsDataManager.DiagnosticsStateChanged += OnStateChanged;
            }

            UpdateSurface();
            await ActivateContentAsync();
        }

        internal void Hide() {
            if (!_isShown) {
                return;
            }

            _isShown = false;
            GsDashboardSurface.PreferenceChanged -= OnStateChanged;
            GsDataManager.DiagnosticsStateChanged -= OnStateChanged;
            if (!_keepsContent) {
                DisposeContent();
            }
        }

        /// <summary>
        /// Fills in the brushes that Playnite's Fullscreen themes do not define. Those themes also
        /// use TextBrushDark for muted text, while in Desktop themes it is the text on an accent
        /// color, which is how the dashboard uses it.
        /// </summary>
        internal static void AddMissingBrushes(ResourceDictionary resources, Func<string, Brush> find) {
            var dark = find("ControlBackgroundDarkBrush");
            if (dark != null && find("TextBrushDarker") == null) {
                resources["TextBrushDark"] = dark;
            }

            var text = find("TextBrush");
            Add("TextBrushDarker", Fade(text, 0.7));
            Add("NormalBorderBrush", Fade(text, 0.3));
            Add("PanelSeparatorBrush", Fade(text, 0.15));
            Add("NormalBrush", Fade(text, 0.15));
            Add("GridItemBackgroundBrush", dark ?? find("ControlBackgroundBrush"));

            void Add(string key, Brush brush) {
                if (brush != null && find(key) == null) {
                    resources[key] = brush;
                }
            }
        }

        private static Brush Fade(Brush brush, double opacity) {
            if (!(brush is SolidColorBrush { Color: var color })) {
                return brush;
            }

            var faded = new SolidColorBrush(Color.FromArgb((byte)(color.A * opacity), color.R, color.G, color.B));
            faded.Freeze();
            return faded;
        }

        /// <summary>
        /// The events can come from any thread, and the diagnostics one fires for every queued
        /// scrobble, so nothing is posted to the UI thread unless the dashboard has to change.
        /// </summary>
        private void OnStateChanged(object sender, EventArgs e) {
            if (_disposed || _kind == GsDashboardSurface.CurrentKind) {
                return;
            }

            _ = Dispatcher.InvokeAsync(async () => {
                if (!_disposed && _isShown && UpdateSurface()) {
                    await ActivateContentAsync();
                }
            }).Task.Unwrap().LogFaults("Switching the dashboard failed");
        }

        private Task ActivateContentAsync() =>
            Content is IGsDashboardContent content ? content.OnActivatedAsync() : Task.CompletedTask;

        /// <summary>Replaces the content if it is the wrong one or unusable. Returns whether it did.</summary>
        private bool UpdateSurface() {
            var kind = GsDashboardSurface.CurrentKind;
            if (Content != null && kind == _kind && !(Content is IGsDashboardContent { IsDisposed: true })) {
                return false;
            }

            DisposeContent();
            _kind = kind;
            Content = _createSurface(kind);
            return true;
        }

        private void DisposeContent() {
            var content = Content as IDisposable;
            Content = null;
            try {
                content?.Dispose();
            }
            catch (Exception ex) {
                GsLogger.Warn($"Failed to dispose the dashboard: {ex.Message}");
            }
        }
    }
}
