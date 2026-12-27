using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using GsPlugin.Api;
using GsPlugin.Models;
using GsPlugin.View;
using Playnite;
using Xunit;

namespace GsPlugin.Tests {
    /// <summary>
    /// Covers the choice between the web and the native dashboard, and the figures the native one
    /// shows. Loc returns message ids in tests, so durations are compared with LocId.
    /// </summary>
    [Collection("StaticManagerTests")]
    public class GsDashboardTests {
        private static readonly DateOnly Today = new(2026, 3, 20);

        private sealed class FakeContent : FrameworkElement, IGsDashboardContent, IDisposable {
            public GsDashboardKind Kind { get; init; }
            public int Activations { get; private set; }
            public bool IsDisposed { get; private set; }

            public Task OnActivatedAsync() {
                Activations++;
                return Task.CompletedTask;
            }

            public void Dispose() => IsDisposed = true;
        }

        /// <summary>WPF elements need a single-threaded apartment, which xUnit does not provide.</summary>
        private static void RunOnSta(Func<Task> body) {
            Exception? failure = null;
            var thread = new Thread(() => {
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
                var frame = new DispatcherFrame();
                Dispatcher.CurrentDispatcher.InvokeAsync(async () => {
                    try {
                        await body();
                    }
                    catch (Exception ex) {
                        failure = ex;
                    }
                    finally {
                        frame.Continue = false;
                    }
                });
                Dispatcher.PushFrame(frame);
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (failure != null) {
                ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }

        private static void SetNative(bool native) {
            GsDataManager.MutateAndSave(d => d.UseNativeDashboard = native);
            GsDashboardSurface.NotifyPreferenceChanged();
        }

        private static Task DrainAsync() =>
            Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;

        private static GsDashboardView CreateView(List<FakeContent> created) => new(kind => {
            var content = new FakeContent { Kind = kind };
            created.Add(content);
            return content;
        });

        [Fact]
        public void WebDashboardIsTheDefault_AndPauseOverridesTheChoice() {
            using var temp = TempPluginDir.CreateWithDataManager();
            Assert.Equal(GsDashboardKind.Web, GsDashboardSurface.CurrentKind);

            SetNative(true);
            Assert.Equal(GsDashboardKind.Native, GsDashboardSurface.CurrentKind);

            GsDataManager.PerformOptOut();
            Assert.Equal(GsDashboardKind.OptedOut, GsDashboardSurface.CurrentKind);
        }

        [Fact]
        public void Settings_RadioButtonsMirrorOneStoredChoice() {
            var settings = new GsPluginSettings();
            Assert.True(settings.UseWebDashboard);

            var changed = new List<string?>();
            settings.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
            settings.UseWebDashboard = false;

            Assert.True(settings.UseNativeDashboard);
            Assert.Contains(nameof(GsPluginSettings.UseWebDashboard), changed);
            Assert.Contains(nameof(GsPluginSettings.UseNativeDashboard), changed);

            var json = JsonSerializer.Serialize(settings);
            Assert.DoesNotContain(nameof(GsPluginSettings.UseWebDashboard), json);
            Assert.True(JsonSerializer.Deserialize<GsPluginSettings>(json)!.UseNativeDashboard);
            Assert.False(JsonSerializer.Deserialize<GsPluginSettings>("{}")!.UseNativeDashboard);
        }

        [Fact]
        public void ChangingTheSetting_SwapsAnOpenDashboard() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var created = new List<FakeContent>();
            await using var view = CreateView(created);
            await view.ActivateViewAsync(new AppViewItem.ActivateViewAsyncArgs());

            SetNative(true);
            await DrainAsync();

            Assert.Equal([GsDashboardKind.Web, GsDashboardKind.Native], created.Select(c => c.Kind));
            Assert.True(created[0].IsDisposed);
            Assert.Same(created[1], view.View);
            Assert.Equal(1, created[1].Activations);
        });

        [Fact]
        public void ChangingTheSetting_WhileAnotherViewIsShown_WaitsForActivation() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var created = new List<FakeContent>();
            await using var view = CreateView(created);
            await view.ActivateViewAsync(new AppViewItem.ActivateViewAsyncArgs());
            await view.DeactivateViewAsync(new AppViewItem.DeactivateViewAsyncArgs());

            SetNative(true);
            await DrainAsync();
            Assert.Single(created);

            await view.ActivateViewAsync(new AppViewItem.ActivateViewAsyncArgs());
            Assert.Equal(GsDashboardKind.Native, created.Last().Kind);
        });

        [Fact]
        public void ReturningToADisposedDashboard_RebuildsIt() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var created = new List<FakeContent>();
            await using var view = CreateView(created);
            await view.ActivateViewAsync(new AppViewItem.ActivateViewAsyncArgs());
            await view.DeactivateViewAsync(new AppViewItem.DeactivateViewAsyncArgs());

            // What MySidebarView does to itself on Unloaded.
            created[0].Dispose();
            await view.ActivateViewAsync(new AppViewItem.ActivateViewAsyncArgs());

            Assert.Equal(2, created.Count);
            Assert.Same(created[1], view.View);
            Assert.Equal(1, created[1].Activations);

            // A usable one is kept.
            await view.ActivateViewAsync(new AppViewItem.ActivateViewAsyncArgs());
            Assert.Equal(2, created.Count);
        });

        [Fact]
        public void OptingOut_ReplacesAnOpenNativeDashboard() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            SetNative(true);
            var created = new List<FakeContent>();
            await using var view = CreateView(created);
            await view.ActivateViewAsync(new AppViewItem.ActivateViewAsyncArgs());

            await Task.Run(GsDataManager.PerformOptOut);
            await DrainAsync();

            Assert.Equal(GsDashboardKind.OptedOut, created.Last().Kind);
        });

        [Fact]
        public void DisposedView_IgnoresLaterChanges() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var created = new List<FakeContent>();
            var view = CreateView(created);
            await view.ActivateViewAsync(new AppViewItem.ActivateViewAsyncArgs());
            await view.DisposeAsync();

            SetNative(true);
            await DrainAsync();

            Assert.True(Assert.Single(created).IsDisposed);
        });

        private static StatsRes Stats(params StatsGameDto[] games) => new() {
            summary = new StatsSummaryDto { totalGames = 3, totalPlayCount = 2, totalSessions = 41, totalPlaytime = 7200, currentStreak = 5, totalAchievementsUnlocked = 12 },
            playtime = [.. games]
        };

        [Fact]
        public void NativeDashboard_ShowsServerStats_AndKeepsThemWhenARefreshFails() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var responses = new Queue<Func<Task<StatsRes?>>>([
                () => Task.FromResult<StatsRes?>(Stats()),
                () => Task.FromResult<StatsRes?>(null),
                () => throw new InvalidOperationException("boom"),
                () => Task.FromResult<StatsRes?>(new StatsRes { reason = "not_linked" })
            ]);
            var view = new GsNativeDashboardView(() => responses.Dequeue()(), () => { }, () => { });

            await view.OnActivatedAsync();
            var shown = Assert.IsType<GsNativeDashboardData>(view.DataContext);
            Assert.Equal("41", shown.SessionCount);
            Assert.Equal(Visibility.Collapsed, view.MessageText.Visibility);

            // No answer, then an exception: the figures stay, with a message above them.
            for (var i = 0; i < 2; i++) {
                await view.OnActivatedAsync();
                Assert.Same(shown, view.DataContext);
                Assert.Equal(Visibility.Visible, view.Body.Visibility);
                Assert.Equal(LocId.native_dashboard_failed, view.MessageText.Text);
            }

            // The account no longer has stats, so old ones must not stay on screen.
            await view.OnActivatedAsync();
            Assert.Null(view.DataContext);
            Assert.Equal(Visibility.Collapsed, view.Body.Visibility);
            Assert.Equal(LocId.native_dashboard_no_stats, view.MessageText.Text);
        });

        [Fact]
        public void NativeDashboard_IgnoresAnOlderResponseThatArrivesLast() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var first = new TaskCompletionSource<StatsRes?>();
            var second = new TaskCompletionSource<StatsRes?>();
            var pending = new Queue<Task<StatsRes?>>([first.Task, second.Task]);
            var view = new GsNativeDashboardView(() => pending.Dequeue(), () => { }, () => { });

            var older = view.OnActivatedAsync();
            var newer = view.OnActivatedAsync();
            second.SetResult(Stats());
            await newer;
            var shown = view.DataContext;
            first.SetResult(null);
            await older;

            Assert.NotNull(shown);
            Assert.Same(shown, view.DataContext);
            Assert.Equal(Visibility.Collapsed, view.MessageText.Visibility);
        });

        [Fact]
        public void Stats_WithoutLists_HaveNothingToChart() {
            var data = GsNativeDashboardData.FromStats(new StatsRes { summary = new StatsSummaryDto() }, Today);

            Assert.Equal("0", data.GameCount);
            Assert.Equal(GsNativeDashboardData.DayCount, data.Days.Count);
            Assert.False(data.HasRecentActivity);
            Assert.False(data.HasPlayedGames);
        }

        [Fact]
        public void Days_CoverTheLastTwoWeeksOfServerDates() {
            var stats = Stats();
            stats.playtimeByDate = [
                new StatsDayDto { date = "2026-03-06", playtime = 9000 },
                new StatsDayDto { date = "2026-03-07", playtime = 1800 },
                new StatsDayDto { date = "2026-03-20", playtime = 3600 }
            ];

            var data = GsNativeDashboardData.FromStats(stats, Today);

            Assert.Equal(GsNativeDashboardData.MaxBarHeight, data.Days[^1].BarHeight);
            Assert.Equal(GsNativeDashboardData.MaxBarHeight / 2, data.Days[0].BarHeight);
            Assert.All(data.Days.Skip(1).Take(12), d => Assert.Equal(0, d.BarHeight));
            Assert.Single(data.Days, d => d.Value.Length > 0);
        }

        [Fact]
        public void Lists_AreSortedByPlaytimeCappedAndScaled() {
            var stats = Stats([.. Enumerable.Range(1, 15).Select(i => new StatsGameDto { gameTitle = "Game " + i, playtime = i * 1000 })]);
            stats.platforms = [
                new StatsBreakdownDto { name = "steam", playtime = 100 },
                new StatsBreakdownDto { name = "gog", playtime = 400 },
                new StatsBreakdownDto { name = "epic", playtime = 0 }
            ];

            var data = GsNativeDashboardData.FromStats(stats, Today);

            Assert.Equal(GsNativeDashboardData.ListLength, data.MostPlayed.Count);
            Assert.Equal("Game 15", data.MostPlayed[0].Name);
            Assert.Equal(1, data.MostPlayed[0].Share);
            Assert.Equal(14.0 / 15, data.MostPlayed[1].Share, 6);
            Assert.Equal(["GOG", "Steam"], data.Platforms.Select(p => p.Name));
        }

        [Theory]
        [InlineData(0, LocId.native_dashboard_minutes)]
        [InlineData(30, LocId.native_dashboard_under_a_minute)]
        [InlineData(300, LocId.native_dashboard_minutes)]
        [InlineData(3600, LocId.native_dashboard_hours)]
        [InlineData(5400, LocId.native_dashboard_hours_minutes)]
        [InlineData(360060, LocId.native_dashboard_hours)]
        public void FormatDuration_PicksTheUnit(long seconds, string expected) {
            Assert.Equal(expected, GsNativeDashboardData.FormatDuration(seconds));
        }
    }
}
