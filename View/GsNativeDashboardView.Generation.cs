#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Infrastructure;
using GsPlugin.Models;

namespace GsPlugin.View {
    /// <summary>
    /// The AI generations. They take minutes, so they run beside the pages: the user can go on
    /// and leave the page meanwhile, and finds the result, or the reason why there is none, there.
    /// </summary>
    internal partial class GsNativeDashboardView {
        private sealed record Account(string? InstallId, int Generation, string? LinkedUserId);

        /// <summary>What has a result of its own.</summary>
        private sealed record GenerationKey(Account Account, string PageId, string Source, string Locale);

        private readonly Dictionary<GenerationKey, CancellationTokenSource> _running = [];

        /// <summary>What was generated since the dashboard was opened, also without success. None of it starts by itself again.</summary>
        private readonly HashSet<GenerationKey> _generated = [];

        /// <summary>Why a generation failed, until its page has shown it.</summary>
        private readonly Dictionary<GenerationKey, string> _failed = [];
        private volatile Account _account = CurrentAccount();

        /// <summary>Whether the user can see the dashboard. Replaced in tests, which have no window.</summary>
        internal Func<bool> IsOnScreen { get; set; }

        private static Account CurrentAccount() {
            var data = GsDataManager.DataOrNull;
            return new(data?.InstallID, data?.IdentityGeneration ?? 0, data?.LinkedUserId);
        }

        /// <summary>Null for a page opened from another one, which generates nothing.</summary>
        private static GenerationKey? KeyOf(string pageId, HubQuery query) =>
            query.IsDetail ? null : new(CurrentAccount(), pageId, query.Get("source"), GsHubPages.Locale());

        private bool IsGenerating(GenerationKey? key) => key != null && _running.ContainsKey(key);

        /// <summary>Whether this is the page's first result, which may start by itself.</summary>
        private bool MayStart(GenerationKey? key) =>
            key != null && key == KeyOf(Page.Id, Query) && !IsDisposed && IsOnScreen() && !_generated.Contains(key);

        /// <summary>One at a time for each result, so a second click cannot repeat a paid generation.</summary>
        private async Task GenerateAsync(HubAction action) {
            var query = Query;
            if (IsDisposed || KeyOf(Page.Id, query) is not { } key || IsGenerating(key)) {
                return;
            }

            // The button of the page before, while the one for another platform loads.
            if (action.Source != null && action.Source != query.Get("source")) {
                return;
            }

            // At the start, so that an empty result or a failure cannot start another one.
            _generated.Add(key);
            _failed.Remove(key);
            var run = _running[key] = new CancellationTokenSource();
            ShowContent(null);

            string? error;
            try {
                error = await action.Run(run.Token);
            }
            catch (OperationCanceledException) when (run.IsCancellationRequested) {
                return;
            }
            catch (Exception ex) {
                error = Loc.hub_error_change_failed();
                GsLogger.Error("A native dashboard generation failed", ex);
                GsSentry.CaptureException(ex, "A native dashboard generation failed");
            }

            // Already forgotten by StopGenerations.
            if (run.IsCancellationRequested) {
                return;
            }

            _running.Remove(key);
            if (error != null) {
                _failed[key] = error;
            }

            // A reload would cancel a change the user is making right now.
            while (_busy is { } busy) {
                await busy.Task;
            }

            // Another page, or the dashboard itself, loads this when the user returns to it.
            if (!IsDisposed && !ShowsWeb && IsOnScreen() && _shown == query && key == KeyOf(Page.Id, query)) {
                await ShowPageAsync();
            }
        }

        private void StopGenerations() {
            var runs = _running.Values.ToList();
            _running.Clear();
            _failed.Clear();
            foreach (var run in runs) {
                run.Cancel();
            }
        }

        /// <summary>
        /// Comes from any thread and for every queued scrobble, so nothing is posted to the UI
        /// thread unless the account changed or tracking was paused.
        /// </summary>
        private void Data_Changed(object? sender, EventArgs e) {
            var account = CurrentAccount();
            if (account != _account || GsDataManager.IsTrackingPaused) {
                _account = account;
                _ = Dispatcher.InvokeAsync(StopGenerations);
            }
        }
    }
}
