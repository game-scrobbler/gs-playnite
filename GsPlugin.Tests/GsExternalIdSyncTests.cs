using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Models;
using GsPlugin.Services;
using Playnite;
using Xunit;
using FakeApi = GsPlugin.Tests.GsScrobblingServiceReliabilityTests.FakeApi;

namespace GsPlugin.Tests {
    /// <summary>Store IDs are outside the library hash, so the sync has to notice them by itself.</summary>
    [Collection("StaticManagerTests")]
    public class GsExternalIdSyncTests {
        private readonly FakeApi _api = new FakeApi();
        private readonly List<Game> _games = new List<Game> { Game("g1"), Game("g2") };

        private static Game Game(string id) => new Game {
            Id = id,
            Name = "Game " + id,
            LibraryGameId = "steam-" + id,
            LibraryId = "Crow.Steam"
        };

        private static void SetIds(Game game, params (string type, string id)[] ids) =>
            game.ExternalIdentifiers = new ObservableCollection<ExternalIdentifier>(ids.Select(i => new ExternalIdentifier(i.type, i.id)));

        // A new service each time, as after a restart.
        private Task<SyncLibraryResult> SyncAsync() => new GsScrobblingService(_api, null, null) {
            QueueStatusPollInterval = TimeSpan.Zero,
            QueueStatusPollBudget = TimeSpan.Zero
        }.SyncLibraryDiffAsync(_games);

        /// <summary>The state an earlier version of the plugin left: everything synced, no IDs.</summary>
        private void SyncedWithoutIds() {
            var library = _games.Select(g => new GameSyncDto {
                playnite_id = g.Id,
                game_id = g.LibraryGameId,
                plugin_id = g.LibraryId,
                game_name = g.Name,
                is_installed = g.InstallState == InstallState.Installed,
                user_score = g.UserScore,
                is_favorite = g.Favorite,
                is_hidden = g.Hidden
            }).ToList();
            GsSyncHashIndex.ReplaceLibraryIndex(library.ToDictionary(g => g.playnite_id, GsHashUtils.ComputeLibraryItemFingerprint));
            GsDataManager.MutateAndSave(d => {
                d.LastLibraryHash = GsHashUtils.ComputeLibraryHash(library);
                d.LastIntegrationAccountsHash = "";
            });
        }

        [Fact]
        public async Task GamesWithIds_AreSentOnce_AndAgainWhenTheIdsChange() {
            using (TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                SyncedWithoutIds();
                SetIds(_games[0], ("steam", "10"), ("igdb", "20"));

                Assert.Equal(SyncLibraryResult.Success, await SyncAsync());
                Assert.Equal(SyncLibraryResult.Skipped, await SyncAsync());
                var diff = Assert.Single(_api.LibraryDiffs);
                Assert.Empty(diff.added);
                Assert.Equal(diff.base_snapshot_hash, diff.result_snapshot_hash);
                var sent = Assert.Single(diff.updated);
                Assert.Equal("g1", sent.playnite_id);
                Assert.Equal([("steam", "10"), ("igdb", "20")], sent.external_ids.Select(i => (i.type, i.id)));

                SetIds(_games[0], ("igdb", "20"), ("steam", "10"));
                Assert.Equal(SyncLibraryResult.Skipped, await SyncAsync());

                SetIds(_games[0]);
                Assert.Equal(SyncLibraryResult.Success, await SyncAsync());
                Assert.Empty(Assert.Single(_api.LibraryDiffs[1].updated).external_ids);
            }
        }

        [Fact]
        public async Task RejectedIds_AreSentAgain() {
            using (TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                SyncedWithoutIds();
                SetIds(_games[0], ("steam", "10"));
                _api.QueueStatus = "failed";
                Assert.Equal(SyncLibraryResult.Error, await SyncAsync());

                _api.QueueStatus = "completed";
                Assert.Equal(SyncLibraryResult.Success, await SyncAsync());
                Assert.Equal(2, _api.LibraryDiffs.Count);
            }
        }

        [Fact]
        public async Task ManyGamesWithNewIds_AreSentInChunks_UntilAccepted() {
            using (TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                _games.Clear();
                _games.AddRange(Enumerable.Range(0, 501).Select(i => Game("g" + i)));
                SyncedWithoutIds();
                foreach (var game in _games) {
                    SetIds(game, ("steam", game.Id));
                }

                _api.QueueStatus = "failed";
                Assert.Equal(SyncLibraryResult.Error, await SyncAsync());
                Assert.Equal(501, _api.LibraryItems.Count);

                _api.QueueStatus = "completed";
                Assert.Equal(SyncLibraryResult.Success, await SyncAsync());
                Assert.Equal(1002, _api.LibraryItems.Count);
                Assert.All(_api.LibraryItems, i => Assert.Single(i.external_ids));

                Assert.Equal(SyncLibraryResult.Skipped, await SyncAsync());
                Assert.Equal(1002, _api.LibraryItems.Count);
                Assert.Empty(_api.LibraryDiffs);
            }
        }

        [Fact]
        public async Task RepairedIndex_DoesNotCountIdsAsSent() {
            using (TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                SyncedWithoutIds();
                SetIds(_games[0], ("steam", "10"));
                GsSyncHashIndex.ApplyLibraryDiff(new Dictionary<string, string>(), new List<string> { "g2" });

                Assert.Equal(SyncLibraryResult.Success, await SyncAsync());
                Assert.Empty(_api.LibraryDiffs);
                Assert.Equal(SyncLibraryResult.Success, await SyncAsync());
                Assert.Equal("g1", Assert.Single(Assert.Single(_api.LibraryDiffs).updated).playnite_id);
            }
        }

        [Fact]
        public void UnusableIds_AreLeftOut() {
            var game = Game("g1");
            SetIds(game, ("steam", "10"), (" steam ", "10"), ("", "1"), ("gog", " "), ("gog", new string('1', 256)));
            var id = Assert.Single(GsScrobblingService.ReadExternalIds(game));
            Assert.Equal(("steam", "10"), (id.type, id.id));
        }
    }
}
