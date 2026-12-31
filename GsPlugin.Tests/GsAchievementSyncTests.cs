using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Models;
using GsPlugin.Services;
using GsPlugin.View;
using Playnite;
using Xunit;
using FakeApi = GsPlugin.Tests.GsScrobblingServiceReliabilityTests.FakeApi;

namespace GsPlugin.Tests {
    /// <summary>Reading Playnite 11's stored achievements and sending them.</summary>
    [Collection("StaticManagerTests")]
    public class GsAchievementSyncTests {
        private static readonly DateTimeOffset _unlockedAt = new DateTimeOffset(2026, 5, 1, 14, 0, 0, TimeSpan.FromHours(2));

        private readonly List<GameAchievement> _stored = new List<GameAchievement>();
        private readonly List<Game> _games = new List<Game> { Game("g1"), Game("g2") };
        private readonly FakeApi _api = new FakeApi();
        private Func<IEnumerable<GameAchievement>> _read;

        public GsAchievementSyncTests() => _read = () => _stored;

        private static Game Game(string id) => new Game {
            Id = id,
            Name = "Game " + id,
            LibraryGameId = "steam-" + id,
            LibraryId = "Crow.Steam"
        };

        private static GameAchievement Achievement(
            string gameId, string id, string name, bool unlocked = false, double rarity = 0) => new GameAchievement {
                GameId = gameId,
                AchievementId = id,
                Name = name,
                Rarity = rarity,
                UnlockDate = unlocked ? _unlockedAt : null
            };

        private GsScrobblingService Service() =>
            new GsScrobblingService(_api, null, null, new GsAchievementReader(() => _read())) {
                QueueStatusPollInterval = TimeSpan.Zero,
                QueueStatusPollBudget = TimeSpan.Zero
            };

        private Dictionary<string, List<AchievementItemDto>> ReadAll() => new GsAchievementReader(() => _read()).ReadAll();

        [Fact]
        public void Reader_MapsUnlockDateAndRarity() {
            _stored.Add(Achievement("g1", "1", "A", unlocked: true, rarity: 12.5));
            _stored.Add(Achievement("g1", "2", "B"));

            var items = ReadAll()["g1"];

            Assert.True(items[0].is_unlocked);
            Assert.Equal(new DateTime(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc), items[0].date_unlocked);
            Assert.Equal(12.5f, items[0].rarity_percent);
            Assert.False(items[1].is_unlocked);
            Assert.Null(items[1].date_unlocked);
            Assert.Null(items[1].rarity_percent); // 0 means the source had no rarity data.
        }

        [Fact]
        public void Reader_KeepsTheUnlockedOneOfTwoWithTheSameName() {
            _stored.Add(Achievement("g1", "1", "Same"));
            _stored.Add(Achievement("g1", "2", "Same", unlocked: true));
            _stored.Add(Achievement("g1", "3", " "));

            Assert.True(Assert.Single(ReadAll()["g1"]).is_unlocked);
        }

        [Fact]
        public void Reader_ReportsAFailedReadAsNullNotAsEmpty() {
            _read = () => throw new Exception("database is locked");
            Assert.Null(ReadAll());
        }

        [Fact]
        public async Task LibrarySync_CarriesTheCountsUnlessTurnedOff() {
            using (TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                _stored.Add(Achievement("g1", "1", "A", unlocked: true));
                _stored.Add(Achievement("g1", "2", "B"));

                await Service().SyncLibraryFullAsync(_games);
                Assert.Equal(1, _api.LibraryItems[0].achievement_count_unlocked);
                Assert.Equal(2, _api.LibraryItems[0].achievement_count_total);
                Assert.Null(_api.LibraryItems[1].achievement_count_total);

                _api.LibraryItems.Clear();
                GsDataManager.MutateAndSave(d => d.SyncAchievements = false);
                await Service().SyncLibraryFullAsync(_games);
                Assert.Null(_api.LibraryItems[0].achievement_count_total);
                Assert.Equal(SyncLibraryResult.Skipped, await Service().SyncAchievementsAsync(_games));
                Assert.Equal(0, _api.AchievementUploads);
            }
        }

        [Fact]
        public async Task SendsEverythingFirst_ThenOnlyWhatChanged() {
            using (TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                _stored.Add(Achievement("g1", "1", "A"));
                _stored.Add(Achievement("g2", "1", "B"));
                _stored.Add(Achievement("not-synced", "1", "C"));

                Assert.Equal(SyncLibraryResult.Success, await Service().SyncAchievementsAsync(_games));
                Assert.Equal(new[] { "g1", "g2" }, _api.AchievementItems.Select(g => g.playnite_id));
                var firstHash = GsDataManager.Data.LastAchievementHash;

                Assert.Equal(SyncLibraryResult.Skipped, await Service().SyncAchievementsAsync(_games));
                Assert.Null(_api.AchievementDiff);

                // g1 gets an unlock, g2 loses its achievements.
                _stored.Clear();
                _stored.Add(Achievement("g1", "1", "A", unlocked: true));
                Assert.Equal(SyncLibraryResult.Success, await Service().SyncAchievementsAsync(_games));
                Assert.Equal(firstHash, _api.AchievementDiff.base_snapshot_hash);
                Assert.Equal(GsDataManager.Data.LastAchievementHash, _api.AchievementDiff.result_snapshot_hash);
                Assert.Equal(new[] { "g1", "g2" }, _api.AchievementDiff.changed.Select(g => g.playnite_id));
                Assert.Empty(_api.AchievementDiff.changed[1].achievements);
                Assert.Equal("playnite", _api.AchievementDiff.changed[0].origin_tool);

                Assert.Equal(SyncLibraryResult.Skipped, await Service().SyncAchievementsAsync(_games));
            }
        }

        [Fact]
        public async Task FailedRead_SendsNothingAndKeepsTheBaseline() {
            using (TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                _stored.Add(Achievement("g1", "1", "A"));
                await Service().SyncAchievementsAsync(_games);
                var hash = GsDataManager.Data.LastAchievementHash;

                _read = () => throw new Exception("database is locked");
                Assert.Equal(SyncLibraryResult.Deferred, await Service().SyncAchievementsAsync(_games));
                Assert.Equal(1, _api.AchievementUploads);
                Assert.Equal(hash, GsDataManager.Data.LastAchievementHash);
                Assert.Equal(1, GsSyncHashIndex.AchievementEntryCount);
            }
        }

        [Fact]
        public async Task ServerAskingForEverything_GetsAFullUpload() {
            using (TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                _stored.Add(Achievement("g1", "1", "A"));
                await Service().SyncAchievementsAsync(_games);
                _api.AchievementItems.Clear();

                // Even an empty list goes up, since the server still holds the old achievements.
                _stored.Clear();
                _api.AchievementDiffResponse = new AsyncQueuedResponse { status = "force-full-sync" };
                Assert.Equal(SyncLibraryResult.Success, await Service().SyncAchievementsAsync(_games));
                Assert.Equal(3, _api.AchievementUploads); // First full, diff, second full.
                Assert.Equal(0, GsSyncHashIndex.AchievementEntryCount);
            }
        }

        [Fact]
        public async Task ServerCooldown_IsKept() {
            using (TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                _stored.Add(Achievement("g1", "1", "A"));
                await Service().SyncAchievementsAsync(_games);

                _stored.Add(Achievement("g1", "2", "B"));
                _api.AchievementDiffResponse = new AsyncQueuedResponse {
                    success = true,
                    status = "skipped",
                    reason = "cooldown_active",
                    cooldownExpiresAt = DateTime.UtcNow.AddHours(1).ToString("O")
                };
                Assert.Equal(SyncLibraryResult.Cooldown, await Service().SyncAchievementsAsync(_games));
                Assert.Equal(SyncLibraryResult.Cooldown, await Service().SyncAchievementsAsync(_games));
                Assert.Equal(2, _api.AchievementUploads);
            }
        }

        [Fact]
        public async Task WaitsForTheLibraryJob() {
            using (TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                _stored.Add(Achievement("g1", "1", "A"));
                var service = Service();
                _api.QueueStatus = "processing";
                Assert.Equal(SyncLibraryResult.Success, await service.SyncLibraryFullAsync(_games));
                Assert.Equal(SyncLibraryResult.Deferred, await service.SyncAchievementsAsync(_games));
                Assert.Equal(0, _api.AchievementUploads);

                _api.QueueStatus = "completed";
                Assert.Equal(SyncLibraryResult.Success, await service.SyncAchievementsAsync(_games));
                Assert.Equal(1, _api.AchievementUploads);
            }
        }

        [Fact]
        public async Task FailedLibraryJob_MakesTheNextLibrarySyncAFullOne() {
            using (TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                _stored.Add(Achievement("g1", "1", "A"));
                var service = Service();
                _api.QueueStatus = "processing";
                await service.SyncLibraryFullAsync(_games);

                _api.QueueStatus = "failed";
                Assert.Equal(SyncLibraryResult.Deferred, await service.SyncAchievementsAsync(_games));
                Assert.Equal(0, _api.AchievementUploads);
                Assert.False(GsSyncHashIndex.HasLibraryBaseline);
                Assert.Null(GsDataManager.Data.LastLibraryHash);
            }
        }

        [Theory]
        [InlineData(SyncLibraryResult.Skipped, SyncLibraryResult.Success, SyncLibraryResult.Success)]
        [InlineData(SyncLibraryResult.Success, SyncLibraryResult.Error, SyncLibraryResult.Error)]
        [InlineData(SyncLibraryResult.Success, SyncLibraryResult.Deferred, SyncLibraryResult.Success)]
        [InlineData(SyncLibraryResult.Cooldown, SyncLibraryResult.Skipped, SyncLibraryResult.Cooldown)]
        public void ManualSync_ShowsOneResultForBothHalves(
            SyncLibraryResult library, SyncLibraryResult achievements, SyncLibraryResult shown) =>
            Assert.Equal(shown, GsLibrarySyncOperation.Combine(library, achievements));
    }
}
