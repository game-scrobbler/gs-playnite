#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;

namespace GsPlugin.Services {
    /// <summary>
    /// Counts which pages of the native dashboard are used and for how long, for users who allowed
    /// usage data. It knows the page's feature only, never what the page shows. Reports wait in
    /// memory, and every reason to stop (the user switched usage data off, another account, the
    /// server does not take them) drops them.
    /// </summary>
    internal sealed class GsFeatureUseRecorder {
        internal const string AppOpen = "app_open";
        internal const int MaxReportsPerRequest = 50;
        internal static readonly TimeSpan MinPeriod = TimeSpan.FromSeconds(1);

        /// <summary>How long an answer of the server counts.</summary>
        internal static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(15);

        /// <summary>
        /// The feature of each tab of the dashboard. A page opened from a tab counts as that tab.
        /// A new tab is not counted until it is added here.
        /// </summary>
        private static readonly Dictionary<string, string> _featuresByTab = new() {
            ["home"] = "home",
            ["universe"] = "universe",
            ["timeline"] = "timeline",
            ["wrapped"] = "wrapped",
            ["dossier"] = "dossier",
            ["roast"] = "roast",
            ["chat"] = "chat",
            ["recommendations"] = "recommendations",
            ["library"] = "library",
            ["lists"] = "lists",
            ["achievements"] = "achievements",
            ["stats"] = "stats",
            ["social"] = "social",
            ["settings"] = "settings",
            [NotificationsPage] = "notifications"
        };

        /// <summary>Not a tab: the page the bell opens over any of them.</summary>
        internal const string NotificationsPage = "notifications";

        internal static string? FeatureOf(string page) => _featuresByTab.TryGetValue(page, out var feature) ? feature : null;

        /// <summary>Whose use it is. Reports never outlive a change of it.</summary>
        private sealed record Owner(string? InstallId, int Generation, string? LinkedUserId);

        private readonly IGsFeatureUseClient _client;
        private readonly Func<TimeSpan> _clock;
        private readonly object _lock = new();
        private readonly List<FeatureUseReport> _pending = [];
        private Owner? _owner;
        private bool _isInFront;
        private string? _feature;
        private TimeSpan? _startedAt;

        /// <summary>Whether this time in front was already counted, or began before it could be.</summary>
        private bool _isOpenCounted;
        private bool _isEnabled;
        private bool _isChecking;
        private TimeSpan? _checkedAt;

        /// <summary>Changes whenever everything is dropped, so that running work notices.</summary>
        private int _version;

        /// <param name="client">Asks the server and sends the reports.</param>
        /// <param name="clock">Replaces the clock in tests.</param>
        public GsFeatureUseRecorder(IGsFeatureUseClient client, Func<TimeSpan>? clock = null) {
            _client = client;
            _clock = clock ?? AwakeTime;
        }

        /// <summary>The latest request in the background, for tests.</summary>
        internal Task Work { get; private set; } = Task.CompletedTask;

        /// <param name="isInFront">Whether the user can see the dashboard and its window is the active one.</param>
        /// <param name="feature">The feature on screen, or null for one that is not counted here.</param>
        public void Show(bool isInFront, string? feature) {
            lock (_lock) {
                Update();
                feature = isInFront ? feature : null;
                if (isInFront == _isInFront && feature == _feature) {
                    return;
                }

                EndPeriod();
                _isInFront = isInFront;
                _feature = feature;
                if (!isInFront) {
                    _isOpenCounted = false;
                    SendPending();
                }

                Update();
            }
        }

        /// <summary>Applies a changed choice or account at once.</summary>
        public void Refresh() {
            lock (_lock) {
                Update();
            }
        }

        /// <summary>Sends the periods that have ended.</summary>
        public void Flush() {
            lock (_lock) {
                Update();
                SendPending();
            }
        }

        /// <summary>Null when nothing may be counted.</summary>
        private static Owner? CurrentOwner() {
            var data = GsDataManager.DataOrNull;
            return data == null || string.IsNullOrEmpty(data.InstallToken) || !GsTelemetryConsent.HasConsent("no-posthog")
                ? null
                : new Owner(data.InstallID, data.IdentityGeneration, data.LinkedUserId);
        }

        private void Update() {
            var owner = CurrentOwner();
            if (owner == null || owner != _owner) {
                Drop();
                _owner = owner;
            }

            if (owner == null || _feature == null) {
                return;
            }

            if (_isEnabled) {
                StartPeriod();
            }

            if (!_isChecking && (_checkedAt is not { } checkedAt || _clock() - checkedAt >= CheckInterval)) {
                _isChecking = true;
                var version = _version;
                Work = Task.Run(() => CheckAsync(version));
            }
        }

        /// <summary>Forgets everything, and what is on screen only counts from a later start.</summary>
        private void Drop() {
            _version++;
            _pending.Clear();
            _startedAt = null;
            _isEnabled = false;
            _isChecking = false;
            _checkedAt = null;
            _isOpenCounted = _isInFront;
        }

        private async Task CheckAsync(int version) {
            var isEnabled = false;
            try {
                isEnabled = await _client.IsFeatureUseEnabledAsync().ConfigureAwait(false);
            }
            catch (Exception ex) {
                GsLogger.Warn($"Could not ask whether feature use is taken: {ex.Message}");
            }

            lock (_lock) {
                if (version != _version) {
                    return;
                }

                if (!isEnabled) {
                    Drop();
                }

                _isChecking = false;
                _isEnabled = isEnabled;
                _checkedAt = _clock();
                Update();
            }
        }

        private void StartPeriod() {
            if (_startedAt != null) {
                return;
            }

            if (!_isOpenCounted) {
                _isOpenCounted = true;
                _pending.Add(new FeatureUseReport(AppOpen, 0));
            }

            _startedAt = _clock();
        }

        private void EndPeriod() {
            if (_startedAt is { } startedAt && _feature is { } feature) {
                var active = _clock() - startedAt;
                if (active >= MinPeriod) {
                    _pending.Add(new FeatureUseReport(feature, (long)active.TotalMilliseconds));
                }
            }

            _startedAt = null;
        }

        private void SendPending() {
            if (!_isEnabled || _pending.Count == 0) {
                return;
            }

            var reports = _pending.ToList();
            var version = _version;
            _pending.Clear();
            Work = Task.Run(() => SendAsync(reports, version));
        }

        private async Task SendAsync(List<FeatureUseReport> reports, int version) {
            try {
                for (var i = 0; i < reports.Count; i += MaxReportsPerRequest) {
                    lock (_lock) {
                        if (version != _version || CurrentOwner() != _owner) {
                            return;
                        }
                    }

                    await _client.SendFeatureUseAsync(reports.Skip(i).Take(MaxReportsPerRequest).ToList()).ConfigureAwait(false);
                }
            }
            catch (Exception ex) {
                GsLogger.Warn($"Could not send feature use: {ex.Message}");
            }
        }

        /// <summary>Time since Windows started without the time it slept, when nobody used a page.</summary>
        private static TimeSpan AwakeTime() {
            QueryUnbiasedInterruptTime(out var ticks);
            return TimeSpan.FromTicks((long)ticks);
        }

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool QueryUnbiasedInterruptTime(out ulong unbiasedTime);
    }
}
