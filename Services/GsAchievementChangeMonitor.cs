using System;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Infrastructure;

namespace GsPlugin.Services {
    /// <summary>A provider that can tell cheaply whether its stored data changed.</summary>
    public interface IAchievementDataStamp {
        /// <summary>
        /// A value that differs whenever the stored data was written. Null when it could not be
        /// determined, which says nothing about a change.
        /// </summary>
        string GetDataStamp();
    }

    /// <summary>
    /// Starts a sync when an achievement addon has written new data. The addons usually refresh
    /// after a game closes, and Playnite raises no event for that.
    /// </summary>
    /// <remarks>
    /// This compares stamps at an interval instead of using a FileSystemWatcher: reading the
    /// SQLite database touches its side files, so a watcher could be triggered by our own sync.
    /// </remarks>
    internal sealed class GsAchievementChangeMonitor : IDisposable {
        /// <summary>The longest pause between two tries, in checks.</summary>
        private const int MaxPause = 60;

        private readonly Func<string> _getStamp;
        private readonly Func<bool> _isEnabled;
        private readonly Func<Task<bool>> _sync;
        private readonly object _timerLock = new object();
        private Timer _timer;
        private bool _isDisposed;
        private string _syncedStamp;
        private string _lastStamp;
        private int _checking;
        private int _pause;
        private int _checksToSkip;

        /// <param name="getStamp">Reads the current stamp, see <see cref="IAchievementDataStamp"/>.</param>
        /// <param name="isEnabled">Whether achievements may be synced now.</param>
        /// <param name="sync">Runs a sync. False means it has to be repeated.</param>
        public GsAchievementChangeMonitor(Func<string> getStamp, Func<bool> isEnabled, Func<Task<bool>> sync) {
            _getStamp = getStamp;
            _isEnabled = isEnabled;
            _sync = sync;
        }

        /// <summary>
        /// Takes the current data as known and checks it at this interval. Call it before the
        /// startup sync reads the data.
        /// </summary>
        public void Start(TimeSpan interval) {
            _syncedStamp = _lastStamp = _getStamp();
            lock (_timerLock) {
                if (!_isDisposed) {
                    _timer = new Timer(_ => CheckAsync().LogFaults("Sync after achievement change failed"), null, interval, interval);
                }
            }
        }

        public void Dispose() {
            lock (_timerLock) {
                _isDisposed = true;
                _timer?.Dispose();
            }
        }

        /// <summary>
        /// Syncs when the data differs from the last sync and has not changed since the previous
        /// check, so a refresh of many games leads to one sync at its end. A sync that has to be
        /// repeated is tried at the next check, and then with pauses that double, because the
        /// server can also refuse the data for good.
        /// </summary>
        public async Task CheckAsync() {
            if (!_isEnabled() || Interlocked.CompareExchange(ref _checking, 1, 0) != 0) {
                return;
            }

            try {
                var stamp = _getStamp();
                if (stamp == null) {
                    return;
                }

                var isStable = stamp == _lastStamp;
                _lastStamp = stamp;
                if (!isStable) {
                    _pause = _checksToSkip = 0;
                    return;
                }

                if (stamp == _syncedStamp || _checksToSkip-- > 0) {
                    return;
                }

                // The stamp was taken before the sync reads the data, so a write during the sync
                // is seen as another change.
                if (await _sync()) {
                    _syncedStamp = stamp;
                    _pause = _checksToSkip = 0;
                }
                else {
                    _checksToSkip = _pause;
                    _pause = Math.Min((_pause * 2) + 1, MaxPause - 1);
                }
            }
            finally {
                Interlocked.Exchange(ref _checking, 0);
            }
        }
    }
}
