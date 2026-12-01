using System;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Models;

namespace GsPlugin.Services {
    /// <summary>Serializes library sync and coordinates achievement retries with the library queue.</summary>
    internal sealed class GsLibrarySyncCoordinator {
        private readonly Func<Task<SyncLibraryResult>> _syncLibrary;
        private readonly Func<Task> _syncAchievements;
        private readonly Action<bool> _setPendingNotification;
        private int _librarySyncInFlight;
        private long _librarySyncStarts;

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

            if (Interlocked.CompareExchange(ref _librarySyncInFlight, 1, 0) != 0) {
                return SyncLibraryResult.InFlight;
            }

            Interlocked.Increment(ref _librarySyncStarts);
            try {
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
            finally {
                Interlocked.Exchange(ref _librarySyncInFlight, 0);
            }
        }

        public bool CanSyncAchievements(SyncLibraryResult libraryResult) =>
            libraryResult != SyncLibraryResult.Error && libraryResult != SyncLibraryResult.Pending
            && libraryResult != SyncLibraryResult.InFlight
            && IsLibrarySettled();

        /// <summary>
        /// Called when an achievement scan starts. The returned check, made just before the upload,
        /// is true only if no library sync has started since, none is running, and no library
        /// upload is unconfirmed or still owed. A library sync that starts mid-scan can be adding
        /// games the scan already read, and their achievements must not reach the server ahead of
        /// the library job that creates them.
        /// </summary>
        public Func<bool> BeginAchievementScan() {
            var starts = Interlocked.Read(ref _librarySyncStarts);
            return () => Interlocked.Read(ref _librarySyncStarts) == starts && IsLibrarySettled();
        }

        private bool IsLibrarySettled() =>
            Volatile.Read(ref _librarySyncInFlight) == 0
            && GsDataManager.DataOrNull?.PendingLibrarySync == null;

        public async Task RetryPendingSyncsAsync() {
            if (GsDataManager.IsTrackingPaused) {
                return;
            }

            var data = GsDataManager.DataOrNull;
            if (data?.PendingLibrarySync == null && data?.PendingAchievementSync == null) {
                return;
            }

            var result = data.PendingLibrarySync != null
                ? await SyncLibraryAsync()
                : SyncLibraryResult.Skipped;
            if (CanSyncAchievements(result)) {
                await _syncAchievements();
            }
        }
    }
}
