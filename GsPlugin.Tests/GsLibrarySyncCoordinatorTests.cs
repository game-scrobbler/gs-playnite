using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GsPlugin.Models;
using GsPlugin.Services;
using Xunit;

namespace GsPlugin.Tests {
    [Collection("StaticManagerTests")]
    public class GsLibrarySyncCoordinatorTests {
        [Fact]
        public async Task OverlappingStartup_DoesNotNotifyOrStartAchievements() {
            using (TempPluginDir.CreateWithDataManager()) {
                var response = new TaskCompletionSource<SyncLibraryResult>();
                var notifications = new List<bool>();
                var coordinator = new GsLibrarySyncCoordinator(() => response.Task,
                    () => throw new InvalidOperationException("An overlapping sync must not start achievements."),
                    notifications.Add);

                var manual = coordinator.SyncLibraryAsync();
                var startup = await coordinator.SyncLibraryAsync(notifyWhenPending: true);
                Assert.Equal(SyncLibraryResult.InFlight, startup);
                Assert.False(coordinator.CanSyncAchievements(startup));
                Assert.False(coordinator.CanSyncAchievements(SyncLibraryResult.Success));
                Assert.Empty(notifications);

                response.SetResult(SyncLibraryResult.Success);
                Assert.Equal(SyncLibraryResult.Success, await manual);
                Assert.Equal(new[] { false, false }, notifications);
                Assert.True(coordinator.CanSyncAchievements(SyncLibraryResult.Success));
                Assert.False(coordinator.CanSyncAchievements(SyncLibraryResult.Error));
            }
        }

        [Fact]
        public async Task OverlappingLibraryChange_RemainsScheduledThroughACooldown() {
            using (TempPluginDir.CreateWithDataManager()) {
                var response = new TaskCompletionSource<SyncLibraryResult>();
                var calls = 0;
                var nextResult = SyncLibraryResult.Cooldown;
                var achievementCalls = 0;
                var coordinator = new GsLibrarySyncCoordinator(
                    () => ++calls == 1 ? response.Task : Task.FromResult(nextResult),
                    () => {
                        achievementCalls++;
                        return Task.CompletedTask;
                    }, _ => { });

                var initial = coordinator.SyncLibraryAsync();
                Assert.Equal(SyncLibraryResult.InFlight, await coordinator.SyncLibraryAsync());
                response.SetResult(SyncLibraryResult.Cooldown);
                Assert.Equal(SyncLibraryResult.Cooldown, await initial);
                Assert.True(coordinator.HasPendingSyncs());

                await coordinator.RetryPendingSyncsAsync();
                Assert.Equal(2, calls);
                Assert.Equal(0, achievementCalls);

                nextResult = SyncLibraryResult.Success;
                await coordinator.RetryPendingSyncsAsync();
                Assert.Equal(3, calls);
                Assert.Equal(1, achievementCalls);
                Assert.False(coordinator.HasPendingSyncs());
            }
        }

        [Theory]
        [InlineData(SyncLibraryResult.Success, true, 1, true)]
        [InlineData(SyncLibraryResult.Success, false, 1, false)]
        [InlineData(SyncLibraryResult.Cooldown, true, 1, true)]
        [InlineData(SyncLibraryResult.Error, true, 0, false)] // Nothing is saved that would repeat it.
        [InlineData(SyncLibraryResult.InFlight, true, 0, false)]
        public async Task ChangedAchievements_SyncAfterTheLibrary(SyncLibraryResult library, bool canSync, int expectedSyncs, bool expected) {
            using (TempPluginDir.CreateWithDataManager()) {
                var syncs = 0;
                var coordinator = new GsLibrarySyncCoordinator(() => Task.FromResult(library), () => Task.CompletedTask, _ => { });

                Assert.Equal(expected, await coordinator.SyncChangedAchievementsAsync(() => {
                    syncs++;
                    return Task.FromResult(canSync);
                }));
                Assert.Equal(expectedSyncs, syncs);
            }
        }

        [Theory]
        [InlineData(SyncLibraryResult.Error)]
        [InlineData(SyncLibraryResult.Pending)]
        public async Task ChangedAchievements_AreLeftToASavedLibraryRetry(SyncLibraryResult library) {
            using (TempPluginDir.CreateWithDataManager()) {
                GsDataManager.MutateAndSave(d => d.PendingLibrarySync = new PendingSyncJob("job", false, DateTime.UtcNow));
                var coordinator = new GsLibrarySyncCoordinator(() => Task.FromResult(library), () => Task.CompletedTask, _ => { });

                Assert.True(await coordinator.SyncChangedAchievementsAsync(() => throw new InvalidOperationException("must wait")));
            }
        }

        [Theory]
        [InlineData(SyncLibraryResult.Success, true)]
        [InlineData(SyncLibraryResult.Skipped, true)]
        [InlineData(SyncLibraryResult.Pending, true)]
        [InlineData(SyncLibraryResult.Error, false)]
        [InlineData(SyncLibraryResult.Cooldown, false)]
        [InlineData(SyncLibraryResult.InFlight, false)]
        public void AnAchievementSync_IsRepeated_UnlessItIsDoneOrSaved(SyncLibraryResult result, bool isDone) {
            using (TempPluginDir.CreateWithDataManager()) {
                Assert.Equal(isDone, GsLibrarySyncCoordinator.IsAchievementSyncDoneOrSaved(result));

                GsDataManager.MutateAndSave(d => d.PendingAchievementSync = new PendingSyncJob(null, false, null, deferred: true));
                Assert.True(GsLibrarySyncCoordinator.IsAchievementSyncDoneOrSaved(result));
            }
        }

        [Fact]
        public async Task RetryWaitsForLibraryConfirmationBeforeStartingAchievements() {
            using (TempPluginDir.CreateWithDataManager()) {
                var notifications = new List<bool>();
                var achievementSyncs = 0;
                var result = SyncLibraryResult.Pending;
                var coordinator = new GsLibrarySyncCoordinator(() => {
                    GsDataManager.Data.PendingLibrarySync = result == SyncLibraryResult.Pending
                        ? new PendingSyncJob("library-job", true, DateTime.UtcNow)
                        : null;
                    return Task.FromResult(result);
                }, () => {
                    achievementSyncs++;
                    return Task.CompletedTask;
                }, notifications.Add);

                Assert.Equal(SyncLibraryResult.Pending, await coordinator.SyncLibraryAsync(notifyWhenPending: true));
                await coordinator.RetryPendingSyncsAsync();
                Assert.Equal(new[] { true }, notifications);
                Assert.Equal(0, achievementSyncs);

                result = SyncLibraryResult.Skipped;
                await coordinator.RetryPendingSyncsAsync();
                Assert.Equal(new[] { true, false }, notifications);
                Assert.Equal(1, achievementSyncs);
            }
        }

        [Fact]
        public async Task AchievementScanCheck_FailsOnceALibrarySyncStartsOrAwaitsConfirmation() {
            using (TempPluginDir.CreateWithDataManager()) {
                var response = new TaskCompletionSource<SyncLibraryResult>();
                var coordinator = new GsLibrarySyncCoordinator(() => response.Task,
                    () => Task.CompletedTask, _ => { });

                var untouched = coordinator.BeginAchievementScan();
                Assert.True(untouched());

                var startedDuringScan = coordinator.BeginAchievementScan();
                var library = coordinator.SyncLibraryAsync();
                Assert.False(startedDuringScan());
                Assert.False(coordinator.BeginAchievementScan()());

                response.SetResult(SyncLibraryResult.Success);
                await library;
                // The library finished, but this scan may still hold games it was adding.
                Assert.False(startedDuringScan());
                Assert.True(coordinator.BeginAchievementScan()());

                var scan = coordinator.BeginAchievementScan();
                GsDataManager.Data.PendingLibrarySync = PendingSyncJob.CreateDeferred();
                Assert.False(scan());
                GsDataManager.Data.PendingLibrarySync = null;
                Assert.True(scan());
            }
        }

        [Fact]
        public async Task RetryRunsAchievementOnlyWorkAndHonorsTrackingPause() {
            using (TempPluginDir.CreateWithDataManager()) {
                var achievementSyncs = 0;
                var coordinator = new GsLibrarySyncCoordinator(
                    () => throw new InvalidOperationException("No library sync is pending."),
                    () => {
                        achievementSyncs++;
                        return Task.CompletedTask;
                    },
                    _ => throw new InvalidOperationException("No library notification should change."));

                await coordinator.RetryPendingSyncsAsync();
                Assert.Equal(0, achievementSyncs);

                GsDataManager.Data.PendingAchievementSync = new PendingSyncJob("achievement-job", true, DateTime.UtcNow);
                await coordinator.RetryPendingSyncsAsync();
                Assert.Equal(1, achievementSyncs);

                GsDataManager.Data.SyncAchievements = false;
                Assert.False(coordinator.HasPendingSyncs());
                await coordinator.RetryPendingSyncsAsync();
                Assert.Equal(1, achievementSyncs);
                Assert.NotNull(GsDataManager.Data.PendingAchievementSync);

                GsDataManager.PerformOptOut();
                await coordinator.RetryPendingSyncsAsync();
                Assert.Equal(SyncLibraryResult.Skipped, await coordinator.SyncLibraryAsync());
                Assert.Equal(1, achievementSyncs);
            }
        }
    }
}
