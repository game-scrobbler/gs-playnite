using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Services;
using Xunit;

namespace GsPlugin.Tests {
    public class GsAchievementChangeMonitorTests {
        private string _stamp = "a";
        private int _syncs;
        private bool _canSync = true;
        private bool _isEnabled = true;

        private GsAchievementChangeMonitor Started() {
            var monitor = new GsAchievementChangeMonitor(() => _stamp, () => _isEnabled, () => {
                _syncs++;
                return Task.FromResult(_canSync);
            });
            monitor.Start(Timeout.InfiniteTimeSpan);
            return monitor;
        }

        [Fact]
        public async Task SyncsOnceAfterTheDataStopsChanging() {
            var monitor = Started();
            await monitor.CheckAsync();
            Assert.Equal(0, _syncs);

            _stamp = "b";
            await monitor.CheckAsync();
            _stamp = "c";
            await monitor.CheckAsync();
            Assert.Equal(0, _syncs); // Still being written.

            await monitor.CheckAsync();
            await monitor.CheckAsync();
            Assert.Equal(1, _syncs);
        }

        [Fact]
        public async Task RepeatsASyncThatCouldNotRun() {
            var monitor = Started();
            _stamp = "b";
            _canSync = false;
            await monitor.CheckAsync();
            await monitor.CheckAsync();
            _canSync = true;
            await monitor.CheckAsync();
            await monitor.CheckAsync();
            Assert.Equal(2, _syncs);
        }

        [Fact]
        public async Task ASyncThatKeepsFailing_IsTriedLessOften_UntilTheDataChanges() {
            var monitor = Started();
            _stamp = "b";
            _canSync = false;
            await monitor.CheckAsync();
            var triedAt = new List<int>();
            for (var check = 1; check <= 200; check++) {
                var before = _syncs;
                await monitor.CheckAsync();
                if (_syncs > before) {
                    triedAt.Add(check);
                }
            }

            // Once a minute at first, once an hour in the end.
            Assert.Equal(new[] { 1, 2, 4, 8, 16, 32, 64, 124, 184 }, triedAt);

            _stamp = "c";
            await monitor.CheckAsync();
            var tried = _syncs;
            await monitor.CheckAsync();
            await monitor.CheckAsync();
            Assert.Equal(tried + 2, _syncs);
        }

        [Fact]
        public async Task AnUnreadableStampIsNotAChange() {
            var monitor = Started();
            _stamp = null;
            await monitor.CheckAsync();
            await monitor.CheckAsync();
            _stamp = "a";
            await monitor.CheckAsync();
            await monitor.CheckAsync();
            Assert.Equal(0, _syncs);
        }

        [Fact]
        public async Task WhileTurnedOff_NothingSyncs_AndTheChangeIsKept() {
            var monitor = Started();
            _stamp = "b";
            _isEnabled = false;
            await monitor.CheckAsync();
            await monitor.CheckAsync();
            Assert.Equal(0, _syncs);

            _isEnabled = true;
            await monitor.CheckAsync();
            await monitor.CheckAsync();
            Assert.Equal(1, _syncs);
        }

        [Fact]
        public async Task ChecksAtTheIntervalUntilDisposed() {
            var checks = 0;
            using (var threeChecks = new CountdownEvent(3)) {
                var monitor = new GsAchievementChangeMonitor(() => {
                    if (Interlocked.Increment(ref checks) <= 3) {
                        threeChecks.Signal();
                    }
                    return "a";
                }, () => true, () => Task.FromResult(true));
                monitor.Start(TimeSpan.FromMilliseconds(10));
                Assert.True(threeChecks.Wait(TimeSpan.FromSeconds(30)));

                monitor.Dispose();
                await Task.Delay(100); // For a check that was already running.
                var atDispose = Volatile.Read(ref checks);
                await Task.Delay(200);
                Assert.Equal(atDispose, Volatile.Read(ref checks));

                // Startup can still be on its way here while Playnite closes.
                monitor.Start(TimeSpan.FromMilliseconds(10));
                await Task.Delay(100);
                Assert.Equal(atDispose + 1, Volatile.Read(ref checks));
            }
        }

        [Fact]
        public void TheAggregatorsStamp_CoversEveryProvider_AndIsUnknownWhenOneFails() {
            using (var temp = TempPluginDir.Create()) {
                var working = new GsSuccessStoryHelper(temp.Path);
                Assert.Equal("/", new GsAchievementAggregator(new BrokenProvider(false), new BrokenProvider(false)).GetDataStamp());
                Assert.Equal(working.GetDataStamp() + "/", new GsAchievementAggregator(working, new BrokenProvider(false)).GetDataStamp());
                Assert.Null(new GsAchievementAggregator(working, new BrokenProvider(true)).GetDataStamp());
            }
        }

        [Fact]
        public void SuccessStoryStamp_ChangesWhenAGameFileIsWritten() {
            using (var temp = TempPluginDir.Create()) {
                var helper = new GsSuccessStoryHelper(temp.Path);
                var file = Path.Combine(temp.Path, Guid.NewGuid() + ".json");
                File.WriteAllText(file, "{}");
                var before = helper.GetDataStamp();
                Assert.Equal(before, helper.GetDataStamp());

                File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(1));
                Assert.NotEqual(before, helper.GetDataStamp());

                // Another file with a time in the future does not hide a write.
                File.WriteAllText(Path.Combine(temp.Path, Guid.NewGuid() + ".json"), "{}");
                File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddYears(1));
                before = helper.GetDataStamp();
                foreach (var other in Directory.GetFiles(temp.Path)) {
                    if (other != file) {
                        File.SetLastWriteTimeUtc(other, DateTime.UtcNow.AddMinutes(-5));
                    }
                }

                Assert.NotEqual(before, helper.GetDataStamp());
            }
        }

        [Fact]
        public void PlayniteAchievementsStamp_SeesTheWriteAheadLogButNotOurOwnReads() {
            using (var temp = TempPluginDir.Create()) {
                var path = Path.Combine(temp.Path, "achievement_cache.db");
                var helper = new GsPlayniteAchievementsHelper(path);
                Assert.Equal("", helper.GetDataStamp());

                using (var writer = new SQLiteConnection($"Data Source={path};Pooling=False;")) {
                    writer.Open();
                    Execute(writer, "PRAGMA journal_mode=WAL; PRAGMA wal_autocheckpoint=0; CREATE TABLE T (X);");
                    var before = helper.GetDataStamp();
                    helper.ReadAchievements(Guid.NewGuid());
                    Assert.Equal(before, helper.GetDataStamp());

                    Execute(writer, "INSERT INTO T VALUES (1);");
                    Assert.NotEqual(before, helper.GetDataStamp());
                }

                // The log is gone now. Reading may bring an empty one back.
                var closed = helper.GetDataStamp();
                helper.ReadAchievements(Guid.NewGuid());
                Assert.Equal(closed, helper.GetDataStamp());
                SQLiteConnection.ClearAllPools();
            }
        }

        /// <summary>Its data is missing, or there but unreadable.</summary>
        private sealed class BrokenProvider : AchievementProviderBase {
            private readonly bool _hasData;

            public BrokenProvider(bool hasData) : base(Guid.Empty, null) {
                _hasData = hasData;
            }

            public override string ProviderName => "Broken";
            protected override bool HasLocalData => _hasData;
            public override (int unlocked, int total)? GetCounts(Guid gameId) => null;
            protected override List<AchievementItem> ReadAchievementsCore(Guid gameId) => null;
            protected override string ReadDataStamp() => throw new IOException("locked");
        }

        private static void Execute(SQLiteConnection connection, string sql) {
            using (var command = new SQLiteCommand(sql, connection)) command.ExecuteNonQuery();
        }
    }
}
