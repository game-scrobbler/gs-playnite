// System.Collections.Generic is required for WPF _wpftmp assembly compilation —
// it triggers transitive assembly loading that lets the XAML compiler resolve
// Playnite.SDK.ObservableObject's base type chain.
using System.Collections.Generic;
using Playnite.SDK;
using Playnite.SDK.Data;

namespace GsPlugin.Models {
    /// <summary>
    /// Represents the settings data model for the GS Plugin.
    /// Contains all user-configurable options and runtime state.
    /// </summary>
    public class GsPluginSettings : ObservableObject {
        private string _theme = "Dark";
        public string Theme {
            get => _theme;
            set => SetValue(ref _theme, value);
        }

        private string _deviceLabel = "";
        public string DeviceLabel {
            get => _deviceLabel;
            set => SetValue(ref _deviceLabel, value);
        }

        private bool _disableSentry = false;
        public bool DisableSentry {
            get => _disableSentry;
            set {
                _disableSentry = value;
                OnPropertyChanged();
            }
        }

        private bool _disableScrobbling = false;
        public bool DisableScrobbling {
            get => _disableScrobbling;
            set {
                _disableScrobbling = value;
                OnPropertyChanged();
            }
        }

        private bool _disablePostHog = false;
        public bool DisablePostHog {
            get => _disablePostHog;
            set {
                _disablePostHog = value;
                OnPropertyChanged();
            }
        }

        private bool _newDashboardExperience = false;
        public bool NewDashboardExperience {
            get => _newDashboardExperience;
            set {
                _newDashboardExperience = value;
                OnPropertyChanged();
            }
        }

        private bool _useNativeDashboard = true;

        /// <summary>Which dashboard to show: the native one, or the web hub when false.</summary>
        public bool UseNativeDashboard {
            get => _useNativeDashboard;
            set {
                _useNativeDashboard = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(UseWebDashboard));
            }
        }

        /// <summary>The opposite of <see cref="UseNativeDashboard"/>, for the second radio button.</summary>
        [DontSerialize]
        public bool UseWebDashboard {
            get => !UseNativeDashboard;
            set => UseNativeDashboard = !value;
        }

        private bool _syncAchievements = true;
        public bool SyncAchievements {
            get => _syncAchievements;
            set {
                _syncAchievements = value;
                OnPropertyChanged();
            }
        }

        private bool _trackNonLibraryGames = false;
        public bool TrackNonLibraryGames {
            get => _trackNonLibraryGames;
            set {
                _trackNonLibraryGames = value;
                OnPropertyChanged();
            }
        }

        private bool _showUpdateNotifications = true;
        public bool ShowUpdateNotifications {
            get => _showUpdateNotifications;
            set {
                _showUpdateNotifications = value;
                OnPropertyChanged();
            }
        }

        private bool _showImportantNotifications = true;
        public bool ShowImportantNotifications {
            get => _showImportantNotifications;
            set {
                _showImportantNotifications = value;
                OnPropertyChanged();
            }
        }

        private string _linkToken = "";
        public string LinkToken {
            get => _linkToken;
            set {
                _linkToken = value;
                OnPropertyChanged();
            }
        }

        private bool _isLinking = false;
        public bool IsLinking {
            get => _isLinking;
            set {
                _isLinking = value;
                OnPropertyChanged();
            }
        }

        private string _linkStatusMessage = "";
        public string LinkStatusMessage {
            get => _linkStatusMessage;
            set {
                _linkStatusMessage = value;
                OnPropertyChanged();
            }
        }

        private string _tokenCountdown = "";
        public string TokenCountdown {
            get => _tokenCountdown;
            set {
                _tokenCountdown = value;
                OnPropertyChanged();
            }
        }

        private bool _isImporting = false;
        [DontSerialize]
        public bool IsImporting {
            get => _isImporting;
            set {
                _isImporting = value;
                OnPropertyChanged();
            }
        }

        private string _importStatusMessage = "";
        [DontSerialize]
        public string ImportStatusMessage {
            get => _importStatusMessage;
            set {
                _importStatusMessage = value;
                OnPropertyChanged();
            }
        }

        private string _importSkippedGames = "";

        /// <summary>The games the last import skipped, one per line. Empty when there were none.</summary>
        [DontSerialize]
        public string ImportSkippedGames {
            get => _importSkippedGames;
            set {
                _importSkippedGames = value;
                OnPropertyChanged();
            }
        }

        private bool _isDeleting = false;
        public bool IsDeleting {
            get => _isDeleting;
            set {
                _isDeleting = value;
                OnPropertyChanged();
            }
        }

        private string _deleteStatusMessage = "";
        public string DeleteStatusMessage {
            get => _deleteStatusMessage;
            set {
                _deleteStatusMessage = value;
                OnPropertyChanged();
            }
        }
    }
}
