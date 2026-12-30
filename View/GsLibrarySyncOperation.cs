using System;
using System.Threading.Tasks;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using GsPlugin.Services;
using Playnite;

namespace GsPlugin.View {
    /// <summary>
    /// A library sync the user asked for, shown in Playnite's own background operations list.
    /// Automatic syncs do not use it: they would put an entry there on every launch.
    /// </summary>
    internal sealed class GsLibrarySyncOperation : BackgroundOperation {
        private readonly Func<Task<SyncLibraryResult>> _sync;
        private readonly Action<string> _notifyProblem;
        private Task _work = Task.CompletedTask;

        /// <param name="sync">Runs the sync.</param>
        /// <param name="notifyProblem">
        /// Told why nothing was synced. The operations list is easy to miss, and the user asked
        /// for this sync.
        /// </param>
        public GsLibrarySyncOperation(Func<Task<SyncLibraryResult>> sync, Action<string> notifyProblem)
            : base("gs-library-sync", Loc.sync_operation_name()) {
            _sync = sync;
            _notifyProblem = notifyProblem;
            ProgressIsIndeterminate = true;
        }

        /// <summary>Playnite expects this to return once the work has started, not when it ends.</summary>
        public override Task StartAsync(StartArgs args) {
            Status = Loc.sync_in_progress();
            _work = Task.Run(RunAsync);
            return Task.CompletedTask;
        }

        /// <summary>
        /// An upload in progress cannot be recalled, so stopping waits for it to end. Returning
        /// early would show "Cancelled" for a sync that then goes through.
        /// </summary>
        public override Task StopAsync(StopArgs args) => _work;

        /// <summary>
        /// The one result to show for both halves of a sync: a failure of either, else success when
        /// either sent something, else what the library reported.
        /// </summary>
        internal static SyncLibraryResult Combine(SyncLibraryResult library, SyncLibraryResult achievements) {
            if (library is SyncLibraryResult.Error or SyncLibraryResult.Cooldown) return library;
            return achievements is SyncLibraryResult.Error or SyncLibraryResult.Success ? achievements : library;
        }

        internal static string DescribeResult(SyncLibraryResult result) {
            switch (result) {
                case SyncLibraryResult.Success:
                    return Loc.sync_completed();
                case SyncLibraryResult.Skipped:
                    return Loc.sync_up_to_date();
                case SyncLibraryResult.Cooldown:
                    var expiry = GsDataManager.Data.SyncCooldownExpiresAt
                        ?? GsDataManager.Data.LibraryDiffSyncCooldownExpiresAt;
                    return expiry.HasValue
                        ? Loc.sync_cooldown_format(GsTime.FormatRemaining(expiry.Value - DateTime.UtcNow))
                        : Loc.sync_cooldown_generic();
                default:
                    return Loc.sync_failed();
            }
        }

        private async Task RunAsync() {
            string message;
            bool failed;
            try {
                var result = await _sync();
                message = DescribeResult(result);
                failed = result == SyncLibraryResult.Error;
                if (failed || result == SyncLibraryResult.Cooldown) {
                    _notifyProblem(message);
                }
            }
            catch (Exception ex) {
                GsLogger.Error("Error in Sync Library Now", ex);
                GsSentry.CaptureException(ex, "Error in Sync Library Now menu action");
                message = Loc.sync_error();
                failed = true;
                _notifyProblem(message);
            }

            ProgressIsIndeterminate = false;
            Status = message;
            if (failed) {
                await OperationFailedAsync(new FailedEventArgs(message));
            }
            else {
                await OperationFinishedAsync(new FinishedEventArgs());
            }
        }
    }
}
