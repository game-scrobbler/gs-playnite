using System;
using System.Threading.Tasks;
using System.Windows;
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
    /// the setting says, so WebView2 never talks to the server for them.
    /// </summary>
    internal static class GsDashboardSurface {
        /// <summary>Raised when the user saves a different dashboard choice in settings.</summary>
        public static event EventHandler? PreferenceChanged;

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
}
