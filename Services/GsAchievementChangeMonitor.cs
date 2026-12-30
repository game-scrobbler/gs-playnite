using System;
using System.Threading;
using System.Threading.Tasks;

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
    internal sealed class GsAchievementChangeMonitor {
        private readonly Func<string> _getStamp;
        private readonly Func<Task<bool>> _sync;
        private string _syncedStamp;
        private string _lastStamp;
        private int _checking;

        /// <param name="getStamp">Reads the current stamp, see <see cref="IAchievementDataStamp"/>.</param>
        /// <param name="sync">Runs a sync. False means it could not run now and has to be repeated.</param>
        public GsAchievementChangeMonitor(Func<string> getStamp, Func<Task<bool>> sync) {
            _getStamp = getStamp;
            _sync = sync;
        }

        /// <summary>Takes the current data as known. Call it before the startup sync reads it.</summary>
        public void Start() => _syncedStamp = _lastStamp = _getStamp();

        /// <summary>
        /// Syncs when the data differs from the last sync and has not changed since the previous
        /// check, so a refresh of many games leads to one sync at its end.
        /// </summary>
        public async Task CheckAsync() {
            if (Interlocked.CompareExchange(ref _checking, 1, 0) != 0) return;
            try {
                var stamp = _getStamp();
                if (stamp == null) return;

                var isStable = stamp == _lastStamp;
                _lastStamp = stamp;
                if (!isStable || stamp == _syncedStamp) return;

                // The stamp was taken before the sync reads the data, so a write during the sync
                // is seen as another change.
                if (await _sync()) _syncedStamp = stamp;
            }
            finally {
                Interlocked.Exchange(ref _checking, 0);
            }
        }
    }
}
