using System;
using System.Data.SQLite;
using System.IO;
using System.Threading.Tasks;
using GsPlugin.Services;
using Xunit;

namespace GsPlugin.Tests {
    public class GsAchievementChangeMonitorTests {
        private string _stamp = "a";
        private int _syncs;
        private bool _canSync = true;

        private GsAchievementChangeMonitor Started() {
            var monitor = new GsAchievementChangeMonitor(() => _stamp, () => {
                _syncs++;
                return Task.FromResult(_canSync);
            });
            monitor.Start();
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
        public void SuccessStoryStamp_ChangesWhenAGameFileIsWritten() {
            using (var temp = TempPluginDir.Create()) {
                var helper = new GsSuccessStoryHelper(temp.Path);
                var file = Path.Combine(temp.Path, Guid.NewGuid() + ".json");
                File.WriteAllText(file, "{}");
                var before = helper.GetDataStamp();
                Assert.Equal(before, helper.GetDataStamp());

                File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(1));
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

        private static void Execute(SQLiteConnection connection, string sql) {
            using (var command = new SQLiteCommand(sql, connection)) command.ExecuteNonQuery();
        }
    }
}
