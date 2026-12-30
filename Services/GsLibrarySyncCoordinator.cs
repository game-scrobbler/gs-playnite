using System;
using System.Threading.Tasks;
using GsPlugin.Models;

namespace GsPlugin.Services {
    /// <summary>Serializes library sync and coordinates achievement retries with the library queue.</summary>
    internal sealed class GsLibrarySyncCoordinator {
        private readonly Func<Task<SyncLibraryResult>> _syncLibrary;
        private readonly Func<Task> _syncAchievements;
        private readonly Action<bool> _setPendingNotification;
        private readonly object _librarySyncLock = new object();
        private bool _librarySyncInFlight;
        private long _librarySyncStarts;
        private bool _rerunRequested;

        public GsLibrarySyncCoordinator(Func<Task<SyncLibraryResult>> syncLibrary, Func<Task> syncAchievements,
            Action<bool> setPendingNotification) {
            _syncLibrary = syncLibrary;
            _syncAchievements = syncAchievements;
            _setPendingNotification = setPendingNotification;
        }

        public async Task<SyncLibraryResult> SyncLibraryAsync(bool notifyWhenPending = false) {
            if (GsDataManager.IsTrackingPaused) {
                return SyncLibraryResult.Skipped;
            }

            bool retrying;
            lock (_librarySyncLock) {
                if (_librarySyncInFlight) {
                    _rerunRequested = true;
                    return SyncLibraryResult.InFlight;
                }

                _librarySyncInFlight = true;
                retrying = _rerunRequested;
                _rerunRequested = false;
                _librarySyncStarts++;
            }

            var released = false;
            try {
                while (true) {
                    var result = await RunLibrarySyncAsync(notifyWhenPending);
                    lock (_librarySyncLock) {
                        if (_rerunRequested && !GsDataManager.IsTrackingPaused
                            && (result == SyncLibraryResult.Success || result == SyncLibraryResult.Skipped)) {
                            retrying = true;
                            _rerunRequested = false;
                            _librarySyncStarts++;
                            continue;
                        }

                        // Pending jobs already drive the timer. Retain an overlap through a cooldown
                        // even when the upload never reached the point of saving a pending record.
                        _rerunRequested = result == SyncLibraryResult.Cooldown && (retrying || _rerunRequested);
                        _librarySyncInFlight = false;
                        released = true;
                        return result;
                    }
                }
            }
            finally {
                if (!released) {
                    lock (_librarySyncLock) {
                        _librarySyncInFlight = false;
                    }
                }
            }
        }

        private async Task<SyncLibraryResult> RunLibrarySyncAsync(bool notifyWhenPending) {
            var result = await _syncLibrary();
            var queueId = GsDataManager.DataOrNull?.PendingLibrarySync?.QueueId;
            if (string.IsNullOrEmpty(queueId)) {
                _setPendingNotification(false);
            }
            else if (notifyWhenPending && result == SyncLibraryResult.Pending) {
                _setPendingNotification(true);
            }

            return result;
        }

        public bool CanSyncAchievements(SyncLibraryResult libraryResult) =>
            libraryResult != SyncLibraryResult.Error && libraryResult != SyncLibraryResult.Pending
            && libraryResult != SyncLibraryResult.InFlight
            && IsLibrarySettled(null);

        /// <summary>
        /// Syncs after an addon updated achievements. The library goes first because its games
        /// carry the achievement counts.
        /// </summary>
        /// <param name="syncAchievements">Returns false when it has to be repeated.</param>
        /// <returns>False when this has to be repeated, because nothing is saved that will do it.</returns>
        public async Task<bool> SyncChangedAchievementsAsync(Func<Task<bool>> syncAchievements) {
            var result = await SyncLibraryAsync();
            if (result == SyncLibraryResult.InFlight) {
                return false;
            }

            // The retry of a library sync that is still owed or unconfirmed covers achievements.
            return CanSyncAchievements(result) ? await syncAchievements() : HasPendingLibrarySync();
        }

        /// <summary>
        /// Whether nothing more has to be done for this achievement sync: it succeeded, or the
        /// saved pending record makes the five-minute timer repeat it.
        /// </summary>
        public static bool IsAchievementSyncDoneOrSaved(SyncLibraryResult result) =>
            result == SyncLibraryResult.Success || result == SyncLibraryResult.Skipped || result == SyncLibraryResult.Pending
            || GsDataManager.DataOrNull?.PendingAchievementSync != null;

        /// <summary>
        /// Called when an achievement scan starts. The returned check, made just before the upload,
        /// is true only if no library sync has started since, none is running, and no library
        /// upload is unconfirmed or still owed. A library sync that starts mid-scan can be adding
        /// games the scan already read, and their achievements must not reach the server ahead of
        /// the library job that creates them.
        /// </summary>
        public Func<bool> BeginAchievementScan() {
            lock (_librarySyncLock) {
                var starts = _librarySyncStarts;
                return () => IsLibrarySettled(starts);
            }
        }

        private bool IsLibrarySettled(long? starts) {
            lock (_librarySyncLock) {
                return (!starts.HasValue || starts.Value == _librarySyncStarts)
                    && !_librarySyncInFlight && !_rerunRequested
                    && GsDataManager.DataOrNull?.PendingLibrarySync == null;
            }
        }

        private bool HasPendingLibrarySync() {
            lock (_librarySyncLock) {
                return _rerunRequested || GsDataManager.DataOrNull?.PendingLibrarySync != null;
            }
        }

        private static bool HasPendingAchievementSync() {
            var data = GsDataManager.DataOrNull;
            return data?.SyncAchievements == true && data.PendingAchievementSync != null;
        }

        public bool HasPendingSyncs() => HasPendingLibrarySync() || HasPendingAchievementSync();

        public async Task RetryPendingSyncsAsync() {
            if (GsDataManager.IsTrackingPaused) {
                return;
            }

            var retryLibrary = HasPendingLibrarySync();
            if (!retryLibrary && !HasPendingAchievementSync()) {
                return;
            }

            var result = retryLibrary
                ? await SyncLibraryAsync()
                : SyncLibraryResult.Skipped;
            if (CanSyncAchievements(result)) {
                await _syncAchievements();
            }
        }
    }
}
