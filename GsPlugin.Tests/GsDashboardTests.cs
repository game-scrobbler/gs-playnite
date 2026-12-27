using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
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
        private static readonly DateTimeOffset Now = new(2026, 3, 20, 15, 0, 0, TimeSpan.FromHours(2));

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

        [Fact]
        public void NativeDashboard_LoadsIntoTheView() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var view = new GsNativeDashboardView(() => Build([]), () => { }, () => { });
            await view.OnActivatedAsync();
            Assert.IsType<GsNativeDashboardData>(view.DataContext);

            var failing = new GsNativeDashboardView(() => throw new InvalidOperationException("boom"), () => { }, () => { });
            await failing.OnActivatedAsync();
            Assert.Null(failing.DataContext);
        });

        private static Game MakeGame(string name, uint playTime, params GameSession[] sessions) => new(name) {
            LibraryId = "Crow.Steam",
            PlayTime = playTime,
            SessionIds = sessions.Select(s => s.Id).ToHashSet()
        };

        private static GameSession Session(DateTimeOffset date, uint length) =>
            new("any", "Crow.Steam", Guid.NewGuid().ToString()) { Date = date, Length = length };

        private static GsNativeDashboardData Build(Game[] games, params GameSession[] sessions) =>
            GsNativeDashboardData.Build(games, sessions, (_) => "Steam", Now);

        [Fact]
        public void EmptyLibrary_HasNothingToChart() {
            var data = Build([]);

            Assert.Equal("0", data.GameCount);
            Assert.Equal(GsNativeDashboardData.DayCount, data.Days.Count);
            Assert.False(data.HasRecentActivity);
            Assert.False(data.HasPlayedGames);
        }

        [Fact]
        public void Days_UseTheUsersCalendarAndOnlyTheirGames() {
            // 23:30 UTC on the 19th is already the 20th at UTC+2.
            var today = Session(new DateTimeOffset(2026, 3, 19, 23, 30, 0, TimeSpan.Zero), 3600);
            var firstDay = Session(new DateTimeOffset(2026, 3, 7, 0, 0, 0, Now.Offset), 1800);
            var tooOld = Session(new DateTimeOffset(2026, 3, 6, 23, 59, 0, Now.Offset), 9000);
            var otherGame = Session(Now, 99999);

            var data = Build([MakeGame("Portal", 1, today, firstDay, tooOld)], today, firstDay, tooOld, otherGame);

            Assert.Equal("3", data.SessionCount);
            Assert.Equal(GsNativeDashboardData.MaxBarHeight, data.Days[^1].BarHeight);
            Assert.Equal(GsNativeDashboardData.MaxBarHeight / 2, data.Days[0].BarHeight);
            Assert.All(data.Days.Skip(1).Take(12), d => Assert.Equal(0, d.BarHeight));
            Assert.Single(data.Days, d => d.Value.Length > 0);
        }

        [Fact]
        public void HiddenGames_CountButAreNeverNamed() {
            var hidden = MakeGame("Secret", 7200);
            hidden.Hidden = true;
            hidden.LastPlayedDate = Now;
            var data = Build([hidden, MakeGame("Portal", 3600), MakeGame("Unplayed", 0)]);

            Assert.Equal("3", data.GameCount);
            Assert.Equal("2", data.PlayedCount);
            Assert.Equal("Portal", Assert.Single(data.MostPlayed).Name);
            Assert.Empty(data.RecentlyPlayed);
        }

        [Fact]
        public void MostPlayed_IsSortedCappedAndScaled() {
            var games = Enumerable.Range(1, 15).Select(i => MakeGame("Game " + i, (uint)i * 1000)).ToArray();
            var data = Build(games);

            Assert.Equal(GsNativeDashboardData.ListLength, data.MostPlayed.Count);
            Assert.Equal("Game 15", data.MostPlayed[0].Name);
            Assert.Equal(1, data.MostPlayed[0].Share);
            Assert.Equal(14.0 / 15, data.MostPlayed[1].Share, 6);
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
