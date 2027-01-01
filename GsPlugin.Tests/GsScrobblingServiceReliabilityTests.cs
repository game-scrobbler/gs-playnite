using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Models;
using GsPlugin.Services;
using Playnite.SDK.Events;
using Playnite.SDK.Models;
using Xunit;

namespace GsPlugin.Tests {
    [Collection("StaticManagerTests")]
    public class GsScrobblingServiceReliabilityTests {
        private static Game Game() => new Game {
            Id = Guid.NewGuid(),
            Name = "Test Game",
            GameId = "123",
            PluginId = Guid.Parse("CB91DFC9-B977-43BF-8E70-55F46E410FAB")
        };

        private static T Event<T>(Game game) where T : new() {
            var result = new T();
            typeof(T).GetProperty("Game").SetValue(result, game);
            return result;
        }

        private static GsData ReloadSaved(TempPluginDir temp) =>
            JsonSerializer.Deserialize<GsData>(File.ReadAllText(Path.Combine(temp.Path, "gs_data.json")));

        private static GsScrobblingService Service(FakeApi api, IAchievementProvider provider = null) =>
            new GsScrobblingService(api, provider ?? new Provider(), null) {
                QueueStatusPollInterval = TimeSpan.Zero,
                QueueStatusPollBudget = TimeSpan.Zero
            };

        [Fact]
        public async Task StopWhileStartPending_PersistsBothEventsAndCompletesMatchingSession() {
            using (var temp = TempPluginDir.CreateWithDataManager()) {
                var response = new TaskCompletionSource<ScrobbleStartRes>();
                var api = new FakeApi { OnStart = _ => response.Task };
                var service = Service(api);
                var game = Game();
                var start = service.OnGameStartAsync(Event<OnGameStartingEventArgs>(game));
                var stop = service.OnGameStoppedAsync(Event<OnGameStoppedEventArgs>(game));
                Assert.False(stop.IsCompleted);
                Assert.Empty(api.Finishes);
                Assert.Equal(new[] { "start", "finish" }, ReloadSaved(temp).PendingScrobbles.Select(p => p.Type));
                Assert.Empty(GsDataManager.PeekPendingScrobbles()); // Live handlers own their claims.

                response.SetResult(new ScrobbleStartRes { session_id = "session-1" });
                await Task.WhenAll(start, stop);
                Assert.Equal("session-1", Assert.Single(api.Finishes).session_id);
                Assert.Empty(ReloadSaved(temp).PendingScrobbles);
                Assert.Empty(GsDataManager.SnapshotActiveSessions());
            }
        }

        [Fact]
        public async Task RestartWhilePreviousFinishPending_PreservesNewActiveSession() {
            using (var temp = TempPluginDir.CreateWithDataManager()) {
                var response = new TaskCompletionSource<ScrobbleFinishRes>();
                var number = 0;
                var api = new FakeApi {
                    OnStart = _ => Task.FromResult(new ScrobbleStartRes { session_id = "session-" + (++number) }),
                    OnFinish = _ => response.Task
                };
                var service = Service(api);
                var game = Game();
                await service.OnGameStartAsync(Event<OnGameStartingEventArgs>(game));
                var stop = service.OnGameStoppedAsync(Event<OnGameStoppedEventArgs>(game));
                var restart = service.OnGameStartAsync(Event<OnGameStartingEventArgs>(game));
                Assert.False(restart.IsCompleted);
                response.SetResult(new ScrobbleFinishRes());
                await Task.WhenAll(stop, restart);
                Assert.True(GsDataManager.TryGetActiveSession(game.Id.ToString(), out var active));
                Assert.Equal("session-2", active);
                Assert.Equal("session-1", Assert.Single(api.Finishes).session_id);
            }
        }

        [Fact]
        public async Task FailedStartAndStop_RemainInOrderWithoutSendingFinishEarly() {
            using (var temp = TempPluginDir.CreateWithDataManager()) {
                var api = new FakeApi { OnStart = _ => Task.FromResult<ScrobbleStartRes>(null) };
                var service = Service(api);
                var game = Game();
                await service.OnGameStartAsync(Event<OnGameStartingEventArgs>(game));
                await service.OnGameStoppedAsync(Event<OnGameStoppedEventArgs>(game));
                Assert.Empty(api.Finishes);
                var pending = ReloadSaved(temp).PendingScrobbles;
                Assert.Equal(new[] { "start", "finish" }, pending.Select(p => p.Type));
                Assert.Null(pending[1].FinishData.session_id);
            }
        }

        [Fact]
        public async Task Shutdown_PersistsEveryFinishBeforeAwaitingFirstResponse() {
            using (var temp = TempPluginDir.CreateWithDataManager()) {
                GsDataManager.MutateAndSave(d => {
                    d.ActiveSessionsByGameId["game-a"] = "session-a";
                    d.ActiveSessionsByGameId["game-b"] = "session-b";
                });
                var response = new TaskCompletionSource<ScrobbleFinishRes>();
                var api = new FakeApi { OnFinish = _ => response.Task };
                var stopping = Service(api).OnApplicationStoppedAsync();
                Assert.False(stopping.IsCompleted);
                Assert.Single(api.Finishes);
                var saved = ReloadSaved(temp);
                Assert.Equal(2, saved.PendingScrobbles.Count);
                Assert.Empty(saved.ActiveSessionsByGameId);
                Assert.Single(saved.PendingScrobbles.Select(p => p.FinishData.finished_at).Distinct());
                response.SetResult(new ScrobbleFinishRes());
                await stopping;
                Assert.Empty(ReloadSaved(temp).PendingScrobbles);
            }
        }

        [Fact]
        public async Task ShutdownDuringPendingStart_PersistsPairedFinishForReplay() {
            using (var temp = TempPluginDir.CreateWithDataManager()) {
                var response = new TaskCompletionSource<ScrobbleStartRes>();
                var api = new FakeApi { OnStart = _ => response.Task };
                var service = Service(api);
                var start = service.OnGameStartAsync(Event<OnGameStartingEventArgs>(Game()));
                await service.OnApplicationStoppedAsync();
                Assert.Equal(new[] { "start", "finish" }, ReloadSaved(temp).PendingScrobbles.Select(p => p.Type));
                Assert.Empty(GsDataManager.PeekPendingScrobbles()); // Finish cannot overtake claimed start.
                response.SetResult(new ScrobbleStartRes { session_id = "shutdown-session" });
                await start;
                var finish = Assert.Single(GsDataManager.PeekPendingScrobbles());
                Assert.Equal("shutdown-session", finish.FinishData.session_id);
            }
        }

        /// <summary>
        /// A full sync replaces the server-side baseline wholesale, so a snapshot missing a game
        /// it could not read would delete that game's achievements. It has to abort.
        /// </summary>
        [Fact]
        public async Task FailedAchievementRead_AbortsFullSyncWithoutUploading() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var game = Game();
                GsSyncHashIndex.ReplaceAchievementIndex(new Dictionary<string, string> { [game.Id.ToString()] = "old-item" });
                GsDataManager.MutateAndSave(d => d.LastAchievementHash = "old-global");
                var api = new FakeApi();
                var provider = new Provider { Result = AchievementReadResult.Unavailable("unreadable") };
                var result = await Service(api, provider).SyncAchievementsFullAsync(new[] { game });
                Assert.Equal(SyncLibraryResult.Error, result);
                Assert.Equal(0, api.AchievementUploads);
                Assert.Equal("old-global", GsDataManager.Data.LastAchievementHash);
                Assert.Equal("old-item", GsSyncHashIndex.GetAchievementFingerprints()[game.Id.ToString()]);
            }
        }

        /// <summary>
        /// A diff only describes the games it could read, so one unreadable game is skipped
        /// rather than failing the pass. The game must keep its baseline fingerprint and must not
        /// be reported as cleared, which would delete its achievements server-side.
        /// </summary>
        [Fact]
        public async Task FailedAchievementRead_SkipsOnlyThatGameInDiffSync() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var game = Game();
                GsSyncHashIndex.ReplaceAchievementIndex(new Dictionary<string, string> { [game.Id.ToString()] = "old-item" });
                GsDataManager.MutateAndSave(d => d.LastAchievementHash = "old-global");
                var api = new FakeApi();
                var provider = new Provider { Result = AchievementReadResult.Unavailable("unreadable") };
                var service = Service(api, provider);
                var result = await service.SyncAchievementsDiffAsync(new[] { game });
                Assert.Equal(SyncLibraryResult.Skipped, result);
                Assert.Equal(0, api.AchievementUploads);
                Assert.Equal("old-global", GsDataManager.Data.LastAchievementHash);
                Assert.Equal("old-item", GsSyncHashIndex.GetAchievementFingerprints()[game.Id.ToString()]);
                Assert.True(ReloadSaved(temp).PendingAchievementSync.Deferred);

                provider.Result = AchievementReadResult.Available(
                    new List<AchievementItem> { new AchievementItem { Name = "changed" } });
                Assert.Equal(SyncLibraryResult.Success, await service.SyncAchievementsDiffAsync(new[] { game }));
                Assert.Single(api.AchievementDiff.changed);
                Assert.Null(ReloadSaved(temp).PendingAchievementSync);
            }
        }

        /// <summary>
        /// The addon is named, but a game whose achievements only changed addon is not sent again:
        /// otherwise a plugin update would send every library once more.
        /// </summary>
        [Fact]
        public async Task AchievementSync_NamesTheAddon_WithoutCountingItAsAChange() {
            using (TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var game = Game();
                AchievementReadResult Read(string provider, params string[] names) => AchievementReadResult.Available(
                    names.Select(name => new AchievementItem { Name = name }).ToList(), provider);
                var api = new FakeApi();
                var provider = new Provider { Result = Read("SuccessStory", "A") };
                var service = Service(api, provider);

                Assert.Equal(SyncLibraryResult.Success, await service.SyncAchievementsFullAsync(new[] { game }));
                Assert.Equal("successstory", Assert.Single(api.AchievementChunkItems).origin_tool);

                provider.Result = Read("Playnite Achievements", "A");
                Assert.Equal(SyncLibraryResult.Skipped, await service.SyncAchievementsDiffAsync(new[] { game }));

                provider.Result = Read("Playnite Achievements", "A", "B");
                Assert.Equal(SyncLibraryResult.Success, await service.SyncAchievementsDiffAsync(new[] { game }));
                Assert.Equal("playniteachievements", Assert.Single(api.AchievementDiff.changed).origin_tool);

                Assert.Null(Read("Another addon").OriginTool);
            }
        }

        [Fact]
        public async Task ConfirmedEmptyAchievementRead_ClearsOnlyAfterCompletedServerJob() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var game = Game();
                GsSyncHashIndex.ReplaceAchievementIndex(new Dictionary<string, string> { [game.Id.ToString()] = "old-item" });
                GsDataManager.MutateAndSave(d => d.LastAchievementHash = "old-global");
                var api = new FakeApi();
                var result = await Service(api).SyncAchievementsDiffAsync(new[] { game });
                Assert.Equal(SyncLibraryResult.Success, result);
                Assert.Empty(Assert.Single(api.AchievementDiff.changed).achievements);
                Assert.Equal(0, GsSyncHashIndex.AchievementEntryCount);
            }
        }

        [Fact]
        public async Task DisabledAchievementSync_SkipsFullAndDiffWithoutUploading() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                GsDataManager.MutateAndSave(d => {
                    d.SyncAchievements = false;
                    d.PendingAchievementSync = PendingSyncJob.CreateDeferred();
                });
                var api = new FakeApi();
                var service = Service(api);

                Assert.Equal(SyncLibraryResult.Skipped, await service.SyncAchievementsFullAsync(new[] { Game() }));
                Assert.Equal(SyncLibraryResult.Skipped, await service.SyncAchievementsDiffAsync(new[] { Game() }));
                Assert.Equal(0, api.AchievementUploads);
                // With sync off a deferral would only keep the timer busy.
                Assert.Null(ReloadSaved(temp).PendingAchievementSync);

                // An admitted job still needs confirming if sync is turned back on.
                var admitted = new PendingSyncJob("job", true, DateTime.UtcNow);
                GsDataManager.MutateAndSave(d => d.PendingAchievementSync = admitted);
                Assert.Equal(SyncLibraryResult.Skipped, await service.SyncAchievementsDiffAsync(new[] { Game() }));
                Assert.Equal("job", ReloadSaved(temp).PendingAchievementSync.QueueId);
            }
        }

        /// <summary>
        /// Playnite can modify its game collection while a sync enumerates it (a metadata
        /// download or library import running at the same time). The snapshot retries once
        /// instead of failing the sync.
        /// </summary>
        [Fact]
        public async Task AchievementDiff_RetriesTheSnapshotWhenTheCollectionChangesMidEnumeration() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var game = Game();
                GsSyncHashIndex.ReplaceAchievementIndex(new Dictionary<string, string> { [game.Id.ToString()] = "old-item" });
                GsDataManager.MutateAndSave(d => d.LastAchievementHash = "old-global");
                var api = new FakeApi();
                var games = new ModifiedOnFirstEnumeration(game);

                var result = await Service(api).SyncAchievementsDiffAsync(games);

                Assert.Equal(SyncLibraryResult.Success, result);
                Assert.Equal(2, games.Enumerations);
                Assert.Single(api.AchievementDiff.changed);
            }
        }

        /// <summary>Throws "collection was modified" on the first enumeration only.</summary>
        private sealed class ModifiedOnFirstEnumeration : IEnumerable<Game> {
            private readonly Game[] _games;

            public ModifiedOnFirstEnumeration(params Game[] games) {
                _games = games;
            }

            public int Enumerations { get; private set; }

            public IEnumerator<Game> GetEnumerator() {
                Enumerations++;
                if (Enumerations == 1) {
                    throw new InvalidOperationException("Collection was modified; enumeration operation may not execute.");
                }

                return ((IEnumerable<Game>)_games).GetEnumerator();
            }

            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }

        /// <summary>
        /// A status the server actually disowned is the one gs-playnite#83 is about, and it must
        /// leave both baselines alone so the next sync retries.
        /// </summary>
        [Theory]
        [InlineData("library-full", "failed")]
        [InlineData("library-diff", "failed")]
        [InlineData("achievement-full", "partial")]
        [InlineData("achievement-diff", "partial")]
        public async Task RejectedQueueJob_DoesNotCommitEitherBaseline(string path, string status) {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var game = Game();
                var id = game.Id.ToString();
                GsSyncHashIndex.ReplaceLibraryIndex(new Dictionary<string, string> { [id] = "old-library" });
                GsSyncHashIndex.ReplaceAchievementIndex(new Dictionary<string, string> { [id] = "old-achievement" });
                GsDataManager.MutateAndSave(d => { d.LastLibraryHash = "old-library-global"; d.LastAchievementHash = "old-achievement-global"; });
                var api = new FakeApi { QueueStatus = status };
                var provider = new Provider { Result = AchievementReadResult.Available(new List<AchievementItem> { new AchievementItem { Name = "new" } }) };
                var service = Service(api, provider);
                SyncLibraryResult result;
                switch (path) {
                    case "library-full": result = await service.SyncLibraryFullAsync(new[] { game }); break;
                    case "library-diff": result = await service.SyncLibraryDiffAsync(new[] { game }); break;
                    case "achievement-full": result = await service.SyncAchievementsFullAsync(new[] { game }); break;
                    default: result = await service.SyncAchievementsDiffAsync(new[] { game }); break;
                }
                Assert.Equal(SyncLibraryResult.Error, result);
                Assert.Equal("old-library-global", GsDataManager.Data.LastLibraryHash);
                Assert.Equal("old-achievement-global", GsDataManager.Data.LastAchievementHash);
                Assert.Equal("old-library", GsSyncHashIndex.GetLibraryFingerprints()[id]);
                Assert.Equal("old-achievement", GsSyncHashIndex.GetAchievementFingerprints()[id]);
            }
        }

        [Theory]
        [InlineData("library-full")]
        [InlineData("library-diff")]
        [InlineData("achievement-full")]
        [InlineData("achievement-diff")]
        public async Task SlowQueueJob_ReconcilesAfterRestartWithoutUploadingAgain(string path) {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var game = Game();
                var id = game.Id.ToString();
                GsSyncHashIndex.ReplaceLibraryIndex(new Dictionary<string, string> { [id] = "old-library" });
                GsSyncHashIndex.ReplaceAchievementIndex(new Dictionary<string, string> { [id] = "old-achievement" });
                GsDataManager.MutateAndSave(d => { d.LastLibraryHash = "old-library-global"; d.LastAchievementHash = "old-achievement-global"; });
                var api = new FakeApi { QueueStatus = "processing" };
                var provider = new Provider { Result = AchievementReadResult.Available(new List<AchievementItem> { new AchievementItem { Name = "new" } }) };
                var service = Service(api, provider);
                SyncLibraryResult result;
                switch (path) {
                    case "library-full": result = await service.SyncLibraryFullAsync(new[] { game }); break;
                    case "library-diff": result = await service.SyncLibraryDiffAsync(new[] { game }); break;
                    case "achievement-full": result = await service.SyncAchievementsFullAsync(new[] { game }); break;
                    default: result = await service.SyncAchievementsDiffAsync(new[] { game }); break;
                }
                Assert.Equal(SyncLibraryResult.Pending, result);
                var isLibrary = path.StartsWith("library");
                var saved = ReloadSaved(temp);
                var pending = isLibrary ? saved.PendingLibrarySync : saved.PendingAchievementSync;
                Assert.Equal(api.QueueId, pending.QueueId);
                Assert.True(pending.BaselineSaved);
                Assert.NotEqual(isLibrary ? "old-library-global" : "old-achievement-global",
                    isLibrary ? GsDataManager.Data.LastLibraryHash : GsDataManager.Data.LastAchievementHash);
                Assert.NotEqual(isLibrary ? "old-library" : "old-achievement",
                    isLibrary ? GsSyncHashIndex.GetLibraryFingerprints()[id] : GsSyncHashIndex.GetAchievementFingerprints()[id]);

                GsDataManager.Initialize(temp.Path, null);
                GsSyncHashIndex.Initialize(temp.Path);
                var reopenedApi = new FakeApi {
                    OnQueueStatus = () => Task.FromException<QueueStatusRes>(new IOException("Queue status unavailable."))
                };
                var reopened = Service(reopenedApi, provider);
                Func<Task<SyncLibraryResult>> sync = () => isLibrary
                    ? reopened.SyncLibraryDiffAsync(new[] { game })
                    : reopened.SyncAchievementsDiffAsync(new[] { game });

                Assert.Equal(SyncLibraryResult.Pending, await sync());
                Assert.Equal(api.QueueId, Assert.Single(reopenedApi.QueueLookups));
                Assert.Equal(0, reopenedApi.LibraryUploads + reopenedApi.AchievementUploads);

                reopenedApi.OnQueueStatus = null;
                Assert.Equal(SyncLibraryResult.Skipped, await sync());
                Assert.Equal(new[] { api.QueueId, api.QueueId }, reopenedApi.QueueLookups);
                Assert.Equal(0, reopenedApi.LibraryUploads + reopenedApi.AchievementUploads);
                saved = ReloadSaved(temp);
                Assert.Null(isLibrary ? saved.PendingLibrarySync : saved.PendingAchievementSync);
            }
        }

        [Theory]
        [InlineData(true, "failed")]
        [InlineData(false, "partial")]
        [InlineData(true, "not found")]
        [InlineData(false, "not found")]
        public async Task UnconfirmedQueueJob_ReuploadsUnchangedDataWhenJobCannotBeTrusted(bool isLibrary, string status) {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var games = new[] { Game() };
                var provider = new Provider { Result = AchievementReadResult.Available(new List<AchievementItem> { new AchievementItem { Name = "new" } }) };
                var service = Service(new FakeApi { QueueId = "original-job", QueueStatus = "processing" }, provider);
                var initial = isLibrary ? await service.SyncLibraryFullAsync(games) : await service.SyncAchievementsFullAsync(games);
                Assert.Equal(SyncLibraryResult.Pending, initial);

                GsDataManager.Initialize(temp.Path, null);
                GsSyncHashIndex.Initialize(temp.Path);
                var api = new FakeApi { QueueId = "replacement-job" };
                var originalStatus = status == "not found"
                    ? new QueueStatusRes { JobNotFound = true }
                    : new QueueStatusRes { success = true, data = new QueueStatusData { status = status } };
                api.OnQueueStatus = () => Task.FromResult(api.QueueLookups.Last() == "original-job"
                    ? originalStatus
                    : new QueueStatusRes { success = true, data = new QueueStatusData { status = "completed" } });
                var reopened = Service(api, provider);
                var result = isLibrary ? await reopened.SyncLibraryDiffAsync(games) : await reopened.SyncAchievementsDiffAsync(games);

                Assert.Equal(SyncLibraryResult.Success, result);
                Assert.Equal(new[] { "original-job", "replacement-job" }, api.QueueLookups);
                Assert.Equal(1, api.LibraryFullUploads + api.AchievementFullUploads);
                Assert.Equal(1, api.LibraryUploads + api.AchievementUploads);
                if (isLibrary) {
                    Assert.Equal(games[0].Id.ToString(), Assert.Single(api.LibraryChunkItems).playnite_id);
                }
                else {
                    var uploaded = Assert.Single(api.AchievementChunkItems);
                    Assert.Equal(games[0].Id.ToString(), uploaded.playnite_id);
                    Assert.Equal("new", Assert.Single(uploaded.achievements).name);
                }
                Assert.Null(ReloadSaved(temp).PendingLibrarySync);
                Assert.Null(ReloadSaved(temp).PendingAchievementSync);
            }
        }

        /// <summary>
        /// The server accepted the change but one or both local baseline writes failed. A compact
        /// index and global hash from different syncs must not be trusted. Diffing against one can hide a change for good
        /// (an item synced, then removed locally before a restart, matches the old baseline and
        /// the unchanged global hash), so the half must fall back to a full upload, now and after
        /// a restart.
        /// </summary>
        [Theory]
        [InlineData("library-full", true, false)]
        [InlineData("library-full", false, true)]
        [InlineData("library-full", true, true)]
        [InlineData("library-diff", true, false)]
        [InlineData("library-diff", false, true)]
        [InlineData("library-diff", true, true)]
        [InlineData("achievement-full", true, false)]
        [InlineData("achievement-full", false, true)]
        [InlineData("achievement-full", true, true)]
        [InlineData("achievement-diff", true, false)]
        [InlineData("achievement-diff", false, true)]
        [InlineData("achievement-diff", true, true)]
        public async Task AcceptedJobWithFailedLocalSave_DropsTheBaselineSoTheNextRunIsFull(string path, bool blockIndexSave, bool blockDataSave) {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var game = Game();
                var id = game.Id.ToString();
                GsSyncHashIndex.ReplaceLibraryIndex(new Dictionary<string, string> { [id] = "old-library" });
                GsSyncHashIndex.ReplaceAchievementIndex(new Dictionary<string, string> { [id] = "old-achievement" });
                GsDataManager.MutateAndSave(d => { d.LastLibraryHash = "old-library-global"; d.LastAchievementHash = "old-achievement-global"; });
                var isLibrary = path.StartsWith("library");
                var indexPath = Path.Combine(temp.Path, isLibrary ? "gs_library_hashes.json" : "gs_achievement_hashes.json");

                // A directory at the writer's temp path fails the index save deterministically.
                var blocker = indexPath + ".tmp";
                if (blockIndexSave) Directory.CreateDirectory(blocker);
                var dataBlocker = Path.Combine(temp.Path, "gs_data.json.tmp");
                var provider = new Provider { Result = AchievementReadResult.Available(new List<AchievementItem> { new AchievementItem { Name = "new" } }) };
                try {
                    var api = new FakeApi {
                        OnQueueStatus = () => {
                            // Admission must be saved before the final baseline write is blocked.
                            if (blockDataSave) Directory.CreateDirectory(dataBlocker);
                            return Task.FromResult(new QueueStatusRes { success = true, data = new QueueStatusData { status = "completed" } });
                        }
                    };
                    var service = Service(api, provider);
                    SyncLibraryResult result;
                    switch (path) {
                        case "library-full": result = await service.SyncLibraryFullAsync(new[] { game }); break;
                        case "library-diff": result = await service.SyncLibraryDiffAsync(new[] { game }); break;
                        case "achievement-full": result = await service.SyncAchievementsFullAsync(new[] { game }); break;
                        default: result = await service.SyncAchievementsDiffAsync(new[] { game }); break;
                    }

                    Assert.Equal(SyncLibraryResult.Error, result);
                    Assert.False(isLibrary ? GsSyncHashIndex.HasLibraryBaseline : GsSyncHashIndex.HasAchievementsBaseline);
                    Assert.False(File.Exists(indexPath));
                    Assert.Equal(isLibrary ? "old-library-global" : "old-achievement-global",
                        isLibrary ? GsDataManager.Data.LastLibraryHash : GsDataManager.Data.LastAchievementHash);

                    // The other half is untouched.
                    Assert.True(isLibrary ? GsSyncHashIndex.HasAchievementsBaseline : GsSyncHashIndex.HasLibraryBaseline);
                }
                finally {
                    if (blockIndexSave) Directory.Delete(blocker);
                    if (Directory.Exists(dataBlocker)) Directory.Delete(dataBlocker);
                }

                GsDataManager.Initialize(temp.Path, null);
                GsSyncHashIndex.Initialize(temp.Path);
                Assert.False(isLibrary ? GsSyncHashIndex.HasLibraryBaseline : GsSyncHashIndex.HasAchievementsBaseline);
                var pending = isLibrary ? GsDataManager.Data.PendingLibrarySync : GsDataManager.Data.PendingAchievementSync;
                Assert.Equal("job", pending.QueueId);
                Assert.False(pending.BaselineSaved);

                var retryApi = new FakeApi { QueueId = "replacement-job" };
                var reopened = Service(retryApi, provider);
                var retry = isLibrary
                    ? await reopened.SyncLibraryDiffAsync(new[] { game })
                    : await reopened.SyncAchievementsDiffAsync(new[] { game });
                Assert.Equal(SyncLibraryResult.Success, retry);
                Assert.Equal(1, isLibrary ? retryApi.LibraryFullUploads : retryApi.AchievementFullUploads);
            }
        }

        [Fact]
        public async Task PendingLibraryJob_DefersNewChangesUntilTheSavedBaselineIsConfirmed() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var game = Game();
                var initialApi = new FakeApi { QueueId = "original-job", QueueStatus = "processing" };
                Assert.Equal(SyncLibraryResult.Pending, await Service(initialApi).SyncLibraryFullAsync(new[] { game }));
                var submittedHash = ReloadSaved(temp).LastLibraryHash;

                GsDataManager.Initialize(temp.Path, null);
                GsSyncHashIndex.Initialize(temp.Path);
                game.Name = "Changed while syncing";
                var api = new FakeApi { QueueId = "diff-job", QueueStatus = "processing" };
                var reopened = Service(api);

                Assert.Equal(SyncLibraryResult.Pending, await reopened.SyncLibraryDiffAsync(new[] { game }));
                Assert.Equal(0, api.LibraryUploads);
                Assert.Equal("original-job", ReloadSaved(temp).PendingLibrarySync.QueueId);

                api.QueueStatus = "completed";
                Assert.Equal(SyncLibraryResult.Success, await reopened.SyncLibraryDiffAsync(new[] { game }));
                Assert.Equal(0, api.LibraryFullUploads);
                Assert.Equal(submittedHash, api.LibraryDiff.base_snapshot_hash);
                Assert.Equal("Changed while syncing", Assert.Single(api.LibraryDiff.updated).game_name);
                Assert.Equal(new[] { "original-job", "original-job", "diff-job" }, api.QueueLookups);
                Assert.Null(ReloadSaved(temp).PendingLibrarySync);
            }
        }

        [Fact]
        public async Task CompletedQueueJobWithoutSavedBaseline_RebuildsBaselineAfterRestart() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var game = Game();
                GsDataManager.MutateAndSave(d => d.PendingLibrarySync = new PendingSyncJob("interrupted-job", false, DateTime.UtcNow));
                GsDataManager.Initialize(temp.Path, null);
                GsSyncHashIndex.Initialize(temp.Path);

                var api = new FakeApi { QueueId = "replacement-job" };
                var result = await Service(api).SyncLibraryFullAsync(new[] { game });

                Assert.Equal(SyncLibraryResult.Success, result);
                Assert.Equal(new[] { "interrupted-job", "replacement-job" }, api.QueueLookups);
                Assert.Equal(1, api.LibraryFullUploads);
                Assert.Null(ReloadSaved(temp).PendingLibrarySync);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task UnrecordableDiffAdmission_LeavesAFullRecoveryMarker(bool failSave) {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var games = new[] { Game() };
                Assert.Equal(SyncLibraryResult.Success, await Service(new FakeApi()).SyncLibraryFullAsync(games));
                var previousHash = ReloadSaved(temp).LastLibraryHash;
                games[0].Name = "New name";

                var api = new FakeApi { QueueId = failSave ? "job" : null };
                FileStream fileLock = null;
                if (failSave) {
                    api.OnLibraryDiff = () => fileLock = new FileStream(
                        Path.Combine(temp.Path, "gs_data.json"), FileMode.Open, FileAccess.Read, FileShare.Read);
                }

                SyncLibraryResult result;
                try {
                    result = await Service(api).SyncLibraryDiffAsync(games);
                }
                finally {
                    fileLock?.Dispose();
                }

                Assert.Equal(SyncLibraryResult.Error, result);
                Assert.NotNull(api.LibraryDiff);
                var saved = ReloadSaved(temp);
                Assert.Equal(previousHash, saved.LastLibraryHash);
                Assert.Null(saved.PendingLibrarySync.QueueId);

                GsDataManager.Initialize(temp.Path, null);
                GsSyncHashIndex.Initialize(temp.Path);
                var repairApi = new FakeApi();
                Assert.Equal(SyncLibraryResult.Success, await Service(repairApi).SyncLibraryDiffAsync(games));
                Assert.Null(repairApi.LibraryDiff);
                Assert.Equal("New name", Assert.Single(repairApi.LibraryChunkItems).game_name);
                Assert.Null(ReloadSaved(temp).PendingLibrarySync);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task FullLibraryStagingFailure_LeavesNoQueueIntent(bool failBegin) {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var api = new FakeApi { FailLibraryBegin = failBegin, FailLibraryChunk = !failBegin };
                Assert.Equal(SyncLibraryResult.Error, await Service(api).SyncLibraryFullAsync(new[] { Game() }));
                Assert.Equal(failBegin ? 0 : 1, api.LibraryChunkItems.Count);
                Assert.Equal(0, api.LibraryCommits);
                Assert.Null(ReloadSaved(temp).PendingLibrarySync);
            }
        }

        [Theory]
        [InlineData(false, "fail", null, SyncLibraryResult.Error)]
        [InlineData(false, "force-full-sync", "hash_mismatch", SyncLibraryResult.Error)]
        [InlineData(true, "skipped", "unchanged", SyncLibraryResult.Error)]
        [InlineData(false, "skipped", "cooldown_library", SyncLibraryResult.Cooldown)]
        [InlineData(true, "skipped", "cooldown_library", SyncLibraryResult.Cooldown)]
        public async Task UnadmittedLibraryUpload_ReleasesOrDefersNewIntent(bool isDiff, string status, string reason, SyncLibraryResult expected) {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var expires = DateTime.UtcNow.AddHours(1);
                var api = new FakeApi {
                    LibraryResponse = new AsyncQueuedResponse {
                        success = status == "skipped",
                        status = status,
                        reason = reason,
                        cooldownExpiresAt = expires.ToString("O")
                    }
                };
                var service = Service(api);
                var games = new[] { Game() };
                Assert.Equal(expected, isDiff ? await service.SyncLibraryDiffAsync(games) : await service.SyncLibraryFullAsync(games));
                var saved = ReloadSaved(temp);
                if (expected == SyncLibraryResult.Cooldown) {
                    // Postponed, not rejected: the changes stay scheduled without becoming a repair.
                    Assert.True(saved.PendingLibrarySync.Deferred);
                    Assert.Null(saved.PendingLibrarySync.QueueId);
                }
                else {
                    Assert.Null(saved.PendingLibrarySync);
                }
                Assert.Equal(expected == SyncLibraryResult.Cooldown ? (DateTime?)expires : null,
                    isDiff ? saved.LibraryDiffSyncCooldownExpiresAt : saved.SyncCooldownExpiresAt);
            }
        }

        [Fact]
        public async Task DiffDeferredByCooldownAfterConfirmedJob_RunsOnceTheCooldownEnds() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var games = new[] { Game() };
                Assert.Equal(SyncLibraryResult.Success, await Service(new FakeApi()).SyncLibraryFullAsync(games));
                GsDataManager.MutateAndSave(d => d.PendingLibrarySync = new PendingSyncJob("pending-job", true, DateTime.UtcNow));
                games[0].Name = "Edited while the job was pending";

                var api = new FakeApi {
                    QueueId = "diff-job",
                    LibraryResponse = new AsyncQueuedResponse {
                        success = true,
                        status = "skipped",
                        reason = "cooldown_library",
                        cooldownExpiresAt = DateTime.UtcNow.AddHours(1).ToString("O")
                    }
                };
                var service = Service(api);
                var coordinator = new GsLibrarySyncCoordinator(() => service.SyncLibraryDiffAsync(games),
                    () => Task.CompletedTask, _ => { });

                // The timer confirms the pending job, then the follow-up diff meets a cooldown.
                await coordinator.RetryPendingSyncsAsync();
                Assert.Equal(1, api.LibraryUploads);
                Assert.True(ReloadSaved(temp).PendingLibrarySync.Deferred);

                // Still cooling down: the marker keeps the timer coming back without sending.
                await coordinator.RetryPendingSyncsAsync();
                Assert.Equal(1, api.LibraryUploads);

                GsDataManager.MutateAndSave(d => d.LibraryDiffSyncCooldownExpiresAt = DateTime.UtcNow.AddMinutes(-1));
                api.LibraryResponse = null;
                await coordinator.RetryPendingSyncsAsync();
                Assert.Equal(2, api.LibraryUploads);
                Assert.Equal(0, api.LibraryFullUploads);
                Assert.Equal("Edited while the job was pending", Assert.Single(api.LibraryDiff.updated).game_name);
                Assert.Null(ReloadSaved(temp).PendingLibrarySync);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task DiffRefusedByOpenCircuit_RetriesAsADiffAgainstTheSameBaseline(bool isLibrary) {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var games = new[] { Game() };
                var provider = new Provider {
                    Result = AchievementReadResult.Available(
                    new List<AchievementItem> { new AchievementItem { Name = "first" } })
                };
                Assert.Equal(SyncLibraryResult.Success, isLibrary
                    ? await Service(new FakeApi(), provider).SyncLibraryFullAsync(games)
                    : await Service(new FakeApi(), provider).SyncAchievementsFullAsync(games));
                var baseline = ReloadSaved(temp);
                games[0].Name = "Renamed";
                provider.Result = AchievementReadResult.Available(
                    new List<AchievementItem> { new AchievementItem { Name = "first" }, new AchievementItem { Name = "second" } });

                var notSent = new AsyncQueuedResponse { NotSent = true };
                var api = new FakeApi { LibraryResponse = notSent, AchievementResponse = notSent };
                var service = Service(api, provider);
                Assert.Equal(SyncLibraryResult.Error, isLibrary
                    ? await service.SyncLibraryDiffAsync(games)
                    : await service.SyncAchievementsDiffAsync(games));
                var saved = ReloadSaved(temp);
                var pending = isLibrary ? saved.PendingLibrarySync : saved.PendingAchievementSync;
                Assert.True(pending.Deferred);
                Assert.Equal(baseline.LastLibraryHash, saved.LastLibraryHash);
                Assert.Equal(baseline.LastAchievementHash, saved.LastAchievementHash);

                var retryApi = new FakeApi();
                var retry = Service(retryApi, provider);
                Assert.Equal(SyncLibraryResult.Success, isLibrary
                    ? await retry.SyncLibraryDiffAsync(games)
                    : await retry.SyncAchievementsDiffAsync(games));
                if (isLibrary) {
                    Assert.Equal(baseline.LastLibraryHash, retryApi.LibraryDiff.base_snapshot_hash);
                    Assert.Equal(0, retryApi.LibraryFullUploads);
                }
                else {
                    Assert.Equal(baseline.LastAchievementHash, retryApi.AchievementDiff.base_snapshot_hash);
                    Assert.Equal(0, retryApi.AchievementFullUploads);
                }
                saved = ReloadSaved(temp);
                Assert.Null(isLibrary ? saved.PendingLibrarySync : saved.PendingAchievementSync);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task DeferredUpload_IsReleasedWhenNothingIsLeftToSend(bool isLibrary) {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var games = new[] { Game() };
                var provider = new Provider {
                    Result = AchievementReadResult.Available(
                    new List<AchievementItem> { new AchievementItem { Name = "first" } })
                };
                var api = new FakeApi();
                var service = Service(api, provider);
                Assert.Equal(SyncLibraryResult.Success, isLibrary
                    ? await service.SyncLibraryFullAsync(games)
                    : await service.SyncAchievementsFullAsync(games));
                GsDataManager.MutateAndSave(d => {
                    if (isLibrary) d.PendingLibrarySync = PendingSyncJob.CreateDeferred();
                    else d.PendingAchievementSync = PendingSyncJob.CreateDeferred();
                });

                Assert.Equal(SyncLibraryResult.Skipped, isLibrary
                    ? await service.SyncLibraryDiffAsync(games)
                    : await service.SyncAchievementsDiffAsync(games));
                var saved = ReloadSaved(temp);
                Assert.Null(isLibrary ? saved.PendingLibrarySync : saved.PendingAchievementSync);
                Assert.Equal(1, isLibrary ? api.LibraryUploads : api.AchievementUploads);
            }
        }

        [Theory]
        [InlineData(true, 0)]
        [InlineData(false, 0)]
        [InlineData(false, 1)]
        public async Task AchievementUpload_WaitsWhenTheLibraryMovesDuringTheScan(bool isDiff, int settledChecks) {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var games = new[] { Game() };
                var provider = new Provider {
                    Result = AchievementReadResult.Available(
                    new List<AchievementItem> { new AchievementItem { Name = "first" } })
                };
                var api = new FakeApi();
                var service = Service(api, provider);
                if (isDiff) {
                    Assert.Equal(SyncLibraryResult.Success, await service.SyncAchievementsFullAsync(games));
                    provider.Result = AchievementReadResult.Available(
                        new List<AchievementItem> { new AchievementItem { Name = "first" }, new AchievementItem { Name = "second" } });
                }
                var hashBefore = ReloadSaved(temp).LastAchievementHash;
                var uploadsBefore = api.AchievementUploads;

                // settledChecks: how many checks pass before a library sync starts. One lets the
                // full upload stage its chunks, so the library moves before the commit instead.
                var checks = 0;
                service.BeginAchievementScan = () => () => checks++ < settledChecks;
                Assert.Equal(SyncLibraryResult.InFlight, isDiff
                    ? await service.SyncAchievementsDiffAsync(games)
                    : await service.SyncAchievementsFullAsync(games));

                Assert.Equal(uploadsBefore + settledChecks, api.AchievementUploads);
                var saved = ReloadSaved(temp);
                Assert.True(saved.PendingAchievementSync.Deferred);
                Assert.Equal(hashBefore, saved.LastAchievementHash);

                service.BeginAchievementScan = () => () => true;
                Assert.Equal(SyncLibraryResult.Success, isDiff
                    ? await service.SyncAchievementsDiffAsync(games)
                    : await service.SyncAchievementsFullAsync(games));
                Assert.Null(ReloadSaved(temp).PendingAchievementSync);
            }
        }

        [Theory]
        [InlineData(false, "force-full-sync")]
        [InlineData(false, "skipped")]
        [InlineData(true, "fail")]
        [InlineData(true, "skipped")]
        public async Task UnadmittedAchievementUpload_ClearsNewIntent(bool isDiff, string status) {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var api = new FakeApi {
                    AchievementResponse = new AsyncQueuedResponse {
                        success = status == "skipped",
                        status = status
                    }
                };
                var provider = new Provider {
                    Result = AchievementReadResult.Available(
                    new List<AchievementItem> { new AchievementItem { Name = "new" } })
                };

                var service = Service(api, provider);
                var games = new[] { Game() };
                Assert.Equal(SyncLibraryResult.Error, isDiff
                    ? await service.SyncAchievementsDiffAsync(games)
                    : await service.SyncAchievementsFullAsync(games));
                Assert.Equal(1, api.AchievementUploads);
                Assert.Null(ReloadSaved(temp).PendingAchievementSync);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task AchievementRepair_RespectsBackoffAcrossRestart(bool serverCooldown) {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var provider = new Provider {
                    Result = AchievementReadResult.Available(
                    new List<AchievementItem> { new AchievementItem { Name = "new" } })
                };
                var expiry = DateTime.UtcNow.AddHours(2);
                var api = new FakeApi {
                    AchievementResponse = new AsyncQueuedResponse {
                        success = serverCooldown,
                        status = serverCooldown ? "skipped" : "fail",
                        reason = serverCooldown ? "cooldown_achievements" : null,
                        cooldownExpiresAt = serverCooldown ? expiry.ToString("O") : null
                    }
                };
                var games = new[] { Game() };
                GsDataManager.MutateAndSave(d => d.PendingAchievementSync = new PendingSyncJob(null, false, null));
                var result = await Service(api, provider).SyncAchievementsDiffAsync(games);
                Assert.Equal(serverCooldown ? SyncLibraryResult.Cooldown : SyncLibraryResult.Error, result);
                Assert.Equal(1, api.AchievementFullUploads);
                var saved = ReloadSaved(temp);
                Assert.NotNull(saved.PendingAchievementSync);
                if (serverCooldown) {
                    Assert.Equal(expiry, saved.AchievementSyncCooldownExpiresAt);
                }
                else {
                    Assert.True(saved.AchievementSyncCooldownExpiresAt > DateTime.UtcNow.AddMinutes(5));
                }

                GsDataManager.Initialize(temp.Path, null);
                GsSyncHashIndex.Initialize(temp.Path);
                var reopenedApi = new FakeApi();
                var service = Service(reopenedApi, provider);
                Assert.Equal(SyncLibraryResult.Cooldown, await service.SyncAchievementsDiffAsync(games));
                Assert.Equal(SyncLibraryResult.Cooldown, await service.SyncAchievementsFullAsync(games));
                Assert.Equal(0, reopenedApi.AchievementUploads);

                GsDataManager.MutateAndSave(d => d.AchievementSyncCooldownExpiresAt = DateTime.UtcNow.AddMinutes(-1));
                Assert.Equal(SyncLibraryResult.Success, await service.SyncAchievementsDiffAsync(games));
                Assert.Equal(1, reopenedApi.AchievementFullUploads);
                saved = ReloadSaved(temp);
                Assert.Null(saved.PendingAchievementSync);
                Assert.Null(saved.AchievementSyncCooldownExpiresAt);
            }
        }

        [Fact]
        public async Task QueueReconciliation_DiscardsResponseAfterOptOut() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                GsDataManager.MutateAndSave(d => d.PendingLibrarySync = new PendingSyncJob("old-job", true, DateTime.UtcNow));
                var api = new FakeApi {
                    OnQueueStatus = () => {
                        GsDataManager.PerformOptOut();
                        return Task.FromResult(new QueueStatusRes { success = true, data = new QueueStatusData { status = "failed" } });
                    }
                };

                Assert.Equal(SyncLibraryResult.Error, await Service(api).SyncLibraryDiffAsync(new[] { Game() }));
                Assert.Null(ReloadSaved(temp).PendingLibrarySync);
                Assert.Equal(0, api.LibraryUploads);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task ExistingLibraryRepair_ResumesAfterCooldown(bool serverCooldown) {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                GsDataManager.MutateAndSave(d => d.PendingLibrarySync = new PendingSyncJob(null, false, null));
                var api = new FakeApi {
                    LibraryResponse = new AsyncQueuedResponse {
                        success = serverCooldown,
                        status = serverCooldown ? "skipped" : "fail",
                        reason = serverCooldown ? "cooldown_library" : null,
                        cooldownExpiresAt = DateTime.UtcNow.AddHours(1).ToString("O")
                    }
                };
                var service = Service(api);
                var games = new[] { Game() };

                Assert.Equal(serverCooldown ? SyncLibraryResult.Cooldown : SyncLibraryResult.Error,
                    await service.SyncLibraryDiffAsync(games));
                var saved = ReloadSaved(temp);
                Assert.NotNull(saved.PendingLibrarySync);
                Assert.True(saved.SyncCooldownExpiresAt > DateTime.UtcNow.AddMinutes(5));
                Assert.Equal(SyncLibraryResult.Cooldown, await service.SyncLibraryDiffAsync(games));
                Assert.Equal(1, api.LibraryCommits);

                GsDataManager.MutateAndSave(d => d.SyncCooldownExpiresAt = DateTime.UtcNow.AddMinutes(-1));
                api.LibraryResponse = null;
                Assert.Equal(SyncLibraryResult.Success, await service.SyncLibraryDiffAsync(games));
                Assert.Equal(2, api.LibraryCommits);
                Assert.Null(ReloadSaved(temp).PendingLibrarySync);
            }
        }

        [Fact]
        public async Task AchievementRepair_DeferredDuringStaging_DoesNotConsumeBackoff() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                GsDataManager.MutateAndSave(d => d.PendingAchievementSync = new PendingSyncJob(null, false, null));
                var provider = new Provider {
                    Result = AchievementReadResult.Available(
                    new List<AchievementItem> { new AchievementItem { Name = "new" } })
                };
                var api = new FakeApi();
                var service = Service(api, provider);
                var checks = 0;
                service.BeginAchievementScan = () => () => checks++ == 0;

                Assert.Equal(SyncLibraryResult.InFlight, await service.SyncAchievementsFullAsync(new[] { Game() }));
                var saved = ReloadSaved(temp);
                Assert.NotNull(saved.PendingAchievementSync);
                Assert.False(saved.PendingAchievementSync.Deferred);
                Assert.Null(saved.AchievementSyncCooldownExpiresAt);

                service.BeginAchievementScan = () => () => true;
                Assert.Equal(SyncLibraryResult.Success, await service.SyncAchievementsFullAsync(new[] { Game() }));
                Assert.Null(ReloadSaved(temp).PendingAchievementSync);
            }
        }

        [Fact]
        public async Task AchievementStagingFailure_AfterLibraryMoves_KeepsRetryScheduled() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var provider = new Provider {
                    Result = AchievementReadResult.Available(
                    new List<AchievementItem> { new AchievementItem { Name = "new" } })
                };
                var api = new FakeApi { FailAchievementBegin = true };
                var service = Service(api, provider);
                var checks = 0;
                service.BeginAchievementScan = () => () => checks++ == 0;

                Assert.Equal(SyncLibraryResult.InFlight, await service.SyncAchievementsFullAsync(new[] { Game() }));
                Assert.Equal(1, api.AchievementFullUploads);
                Assert.True(ReloadSaved(temp).PendingAchievementSync.Deferred);
            }
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public async Task AchievementScanWithNoChanges_AfterLibraryMoves_KeepsRetryScheduled(bool isDiff, bool hasBaseline) {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var games = new[] { Game() };
                var provider = new Provider {
                    Result = AchievementReadResult.Available(hasBaseline
                    ? new List<AchievementItem> { new AchievementItem { Name = "existing" } }
                    : new List<AchievementItem>())
                };
                var api = new FakeApi();
                var service = Service(api, provider);
                if (hasBaseline) {
                    Assert.Equal(SyncLibraryResult.Success, await service.SyncAchievementsFullAsync(games));
                }

                service.BeginAchievementScan = () => () => false;
                var result = isDiff ? await service.SyncAchievementsDiffAsync(games) : await service.SyncAchievementsFullAsync(games);
                Assert.Equal(SyncLibraryResult.InFlight, result);
                Assert.Equal(hasBaseline ? 1 : 0, api.AchievementUploads);
                Assert.True(ReloadSaved(temp).PendingAchievementSync.Deferred);
            }
        }

        [Fact]
        public async Task QueueJobStillPendingAfterConfirmationWindow_RepairsOnNextSync() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var games = new[] { Game() };
                var initialApi = new FakeApi { QueueStatus = "processing" };
                Assert.Equal(SyncLibraryResult.Pending, await Service(initialApi).SyncLibraryFullAsync(games));
                GsDataManager.MutateAndSave(d => d.PendingLibrarySync =
                    new PendingSyncJob(initialApi.QueueId, true, DateTime.UtcNow.AddHours(-25)));
                GsDataManager.Initialize(temp.Path, null);
                GsSyncHashIndex.Initialize(temp.Path);

                var api = new FakeApi { QueueId = "replacement-job" };
                api.OnQueueStatus = () => Task.FromResult(api.QueueLookups.Last() == initialApi.QueueId
                    ? null
                    : new QueueStatusRes { success = true, data = new QueueStatusData { status = "completed" } });
                Assert.Equal(SyncLibraryResult.Success, await Service(api).SyncLibraryDiffAsync(games));
                Assert.Equal(new[] { initialApi.QueueId, api.QueueId }, api.QueueLookups);
                Assert.Equal(games[0].Id.ToString(), Assert.Single(api.LibraryChunkItems).playnite_id);
            }
        }

        [Theory]
        [InlineData("library-full")]
        [InlineData("library-diff")]
        [InlineData("achievement-full")]
        [InlineData("achievement-diff")]
        public async Task OptOutDuringQueuePoll_RejectsOldIdentityBaseline(string path) {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var game = Game();
                var id = game.Id.ToString();
                GsSyncHashIndex.ReplaceLibraryIndex(new Dictionary<string, string> { [id] = "old-library" });
                GsSyncHashIndex.ReplaceAchievementIndex(new Dictionary<string, string> { [id] = "old-achievement" });
                GsDataManager.MutateAndSave(d => { d.LastLibraryHash = "old-library-global"; d.LastAchievementHash = "old-achievement-global"; });
                var pollReached = new TaskCompletionSource<bool>();
                var response = new TaskCompletionSource<QueueStatusRes>();
                var api = new FakeApi {
                    OnQueueStatus = () => { pollReached.TrySetResult(true); return response.Task; }
                };
                var provider = new Provider { Result = AchievementReadResult.Available(new List<AchievementItem> { new AchievementItem { Name = "new" } }) };
                var service = Service(api, provider);
                Task<SyncLibraryResult> sync;
                switch (path) {
                    case "library-full": sync = service.SyncLibraryFullAsync(new[] { game }); break;
                    case "library-diff": sync = service.SyncLibraryDiffAsync(new[] { game }); break;
                    case "achievement-full": sync = service.SyncAchievementsFullAsync(new[] { game }); break;
                    default: sync = service.SyncAchievementsDiffAsync(new[] { game }); break;
                }
                await pollReached.Task;
                GsDataManager.PerformOptOut();
                var libraryAfterOptOut = GsSyncHashIndex.GetLibraryFingerprints();
                var achievementsAfterOptOut = GsSyncHashIndex.GetAchievementFingerprints();
                response.SetResult(new QueueStatusRes { success = true, data = new QueueStatusData { status = "completed" } });
                Assert.Equal(SyncLibraryResult.Error, await sync);
                Assert.Null(GsDataManager.Data.LastLibraryHash);
                Assert.Null(GsDataManager.Data.LastAchievementHash);
                Assert.Null(ReloadSaved(temp).PendingLibrarySync);
                Assert.Null(ReloadSaved(temp).PendingAchievementSync);
                Assert.Equal(libraryAfterOptOut, GsSyncHashIndex.GetLibraryFingerprints());
                Assert.Equal(achievementsAfterOptOut, GsSyncHashIndex.GetAchievementFingerprints());
            }
        }

        /// <summary>
        /// A game whose source stops being eligible mid-session must not stay tracked. The stop
        /// handler declines to report it, and if it also leaves the active-session entry behind,
        /// the shutdown sweep, which applies no allow-list filter, finishes it at Playnite's
        /// exit time and reports a session that ran until the app closed.
        /// </summary>
        [Fact]
        public async Task StopOfNoLongerAllowedGame_ClearsSessionSoShutdownInventsNoFinish() {
            using (var temp = TempPluginDir.CreateWithDataManager()) {
                var api = new FakeApi();
                var service = Service(api);
                var game = Game();
                await service.OnGameStartAsync(Event<OnGameStartingEventArgs>(game));
                Assert.True(GsDataManager.TryGetActiveSession(game.Id.ToString(), out _));

                // The user retags the running game to a source the allowlist does not recognize.
                game.PluginId = Guid.Empty;
                await service.OnGameStoppedAsync(Event<OnGameStoppedEventArgs>(game));

                Assert.Empty(GsDataManager.SnapshotActiveSessions());
                api.Finishes.Clear();
                await service.OnApplicationStoppedAsync();
                Assert.Empty(api.Finishes);
                Assert.Empty(ReloadSaved(temp).PendingScrobbles);
            }
        }

        /// <summary>Same leak, reached by switching scrobbling off while a game runs.</summary>
        [Fact]
        public async Task StopWhileScrobblingDisabled_ClearsSessionSoShutdownInventsNoFinish() {
            using (var temp = TempPluginDir.CreateWithDataManager()) {
                var api = new FakeApi();
                var service = Service(api);
                var game = Game();
                await service.OnGameStartAsync(Event<OnGameStartingEventArgs>(game));

                GsDataManager.MutateAndSave(d => d.Flags.Add("no-scrobble"));
                await service.OnGameStoppedAsync(Event<OnGameStoppedEventArgs>(game));
                Assert.Empty(GsDataManager.SnapshotActiveSessions());

                // Re-enabled later in the same session, so the shutdown sweep actually runs.
                GsDataManager.MutateAndSave(d => d.Flags.Remove("no-scrobble"));
                api.Finishes.Clear();
                await service.OnApplicationStoppedAsync();
                Assert.Empty(api.Finishes);
            }
        }

        /// <summary>
        /// The shutdown sweep can race a live stop for the same game. Appending unconditionally
        /// left a second finish for an already-finished session persisted in the queue, which a
        /// later flush would send.
        /// </summary>
        [Fact]
        public async Task ShutdownRacingALiveStop_QueuesNoDuplicateFinish() {
            using (var temp = TempPluginDir.CreateWithDataManager()) {
                var release = new TaskCompletionSource<ScrobbleFinishRes>();
                var api = new FakeApi { OnFinish = _ => release.Task };
                var service = Service(api);
                var game = Game();
                await service.OnGameStartAsync(Event<OnGameStartingEventArgs>(game));
                var sessions = GsDataManager.SnapshotActiveSessions();
                Assert.Single(sessions);

                // The live stop lands its durable finish first; shutdown still holds the older snapshot.
                var stop = service.OnGameStoppedAsync(Event<OnGameStoppedEventArgs>(game));
                var finishes = sessions.Select(entry => new PendingScrobble {
                    Type = "finish",
                    QueuedAt = DateTime.Now,
                    FinishData = new ScrobbleFinishReq {
                        game_id = entry.Key,
                        plugin_id = game.PluginId.ToString(),
                        session_id = entry.Value
                    }
                }).ToList();
                Assert.True(GsDataManager.QueueSessionFinishesAndClearActive(
                    sessions, finishes, GsDataManager.Data.InstallID, GsDataManager.Data.IdentityGeneration));

                Assert.Single(GsDataManager.Data.PendingScrobbles, p => p.Type == "finish");
                release.SetResult(new ScrobbleFinishRes());
                await stop;
                Assert.Empty(ReloadSaved(temp).PendingScrobbles);
            }
        }

        /// <summary>
        /// Skipping an unreadable game keeps its achievements on the server, but the result hash
        /// is built only from the games that were readable. Uploading that would hand the server a
        /// baseline describing a snapshot it does not have, and the next diff would fail hash
        /// validation and force a full sync. With two games, one unreadable and one changed, the
        /// diff must be deferred rather than sent.
        /// </summary>
        [Fact]
        public async Task UnreadableGameAlongsideAChangedOne_DefersTheDiffInsteadOfUploading() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var readable = Game();
                var unreadable = Game();
                GsSyncHashIndex.ReplaceAchievementIndex(new Dictionary<string, string> {
                    [readable.Id.ToString()] = "old-readable",
                    [unreadable.Id.ToString()] = "old-unreadable"
                });
                GsDataManager.MutateAndSave(d => d.LastAchievementHash = "old-global");

                var api = new FakeApi();
                var provider = new PerGameProvider();
                provider.Results[readable.Id] = AchievementReadResult.Available(
                    new List<AchievementItem> { new AchievementItem { Name = "changed" } });
                provider.Results[unreadable.Id] = AchievementReadResult.Unavailable("locked");

                var result = await Service(api, provider).SyncAchievementsDiffAsync(new[] { readable, unreadable });

                Assert.Equal(SyncLibraryResult.Skipped, result);
                Assert.Equal(0, api.AchievementUploads);
                Assert.Equal("old-global", GsDataManager.Data.LastAchievementHash);
                var fps = GsSyncHashIndex.GetAchievementFingerprints();
                Assert.Equal("old-readable", fps[readable.Id.ToString()]);
                Assert.Equal("old-unreadable", fps[unreadable.Id.ToString()]);
                // Re-read the entire snapshot once the file becomes available.
                Assert.True(ReloadSaved(temp).PendingAchievementSync.Deferred);
            }
        }

        /// <summary>
        /// An empty result after a real baseline exists means the games went away, not that the
        /// install is new. Committing locally there would record a baseline the server never
        /// agreed to, leaving it serving achievements forever. The empty snapshot must go up.
        /// </summary>
        [Fact]
        public async Task EmptyAchievementsWithPriorBaseline_UploadsInsteadOfCommittingLocally() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var game = Game();
                GsSyncHashIndex.ReplaceAchievementIndex(
                    new Dictionary<string, string> { [game.Id.ToString()] = "old-item" });
                GsDataManager.MutateAndSave(d => d.LastAchievementHash = "old-global");

                var api = new FakeApi();
                var provider = new Provider { Result = AchievementReadResult.Available(null) };

                var result = await Service(api, provider).SyncAchievementsFullAsync(new[] { game });

                Assert.Equal(SyncLibraryResult.Success, result);
                Assert.True(api.AchievementUploads > 0, "The empty snapshot was never sent to the server.");
                Assert.NotEqual("old-global", GsDataManager.Data.LastAchievementHash);
            }
        }

        /// <summary>A genuinely new install still short-circuits without touching the network.</summary>
        [Fact]
        public async Task EmptyAchievementsWithNoPriorBaseline_CommitsLocallyWithoutUploading() {
            using (var temp = TempPluginDir.CreateWithDataManagerAndHashIndex()) {
                var api = new FakeApi();
                var provider = new Provider { Result = AchievementReadResult.Available(null) };

                var result = await Service(api, provider).SyncAchievementsFullAsync(new[] { Game() });

                Assert.Equal(SyncLibraryResult.Skipped, result);
                Assert.Equal(0, api.AchievementUploads);
                Assert.NotNull(GsDataManager.Data.LastAchievementHash);
            }
        }

        /// <summary>
        /// A handler can take the gate from the map and be descheduled before awaiting it. If the
        /// other handler's cleanup retires the entry on "looks uncontended" alone, the paused one
        /// keeps an instance nobody else shares and two handlers for the same game run at once.
        /// Two concurrent starts must serialize: only one may be inside the API call at a time,
        /// and the gate must still be retired afterwards so the map does not grow.
        /// </summary>
        [Fact]
        public async Task ConcurrentHandlersForOneGame_StaySerializedAndStillRetireTheGate() {
            using (var temp = TempPluginDir.CreateWithDataManager()) {
                var inFlight = 0;
                var maxConcurrent = 0;
                var entered = new TaskCompletionSource<bool>();
                var release = new TaskCompletionSource<bool>();
                var api = new FakeApi {
                    OnStart = async _ => {
                        var now = Interlocked.Increment(ref inFlight);
                        InterlockedMax(ref maxConcurrent, now);
                        entered.TrySetResult(true);
                        await release.Task;
                        Interlocked.Decrement(ref inFlight);
                        return new ScrobbleStartRes { session_id = "session" };
                    }
                };
                var service = Service(api);
                var game = Game();

                // Neither is awaited yet: the first holds the gate inside the API call while the
                // second is contending for the same gate.
                var first = service.OnGameStartAsync(Event<OnGameStartingEventArgs>(game));
                var second = service.OnGameStartAsync(Event<OnGameStartingEventArgs>(game));
                await entered.Task;

                release.SetResult(true);
                await Task.WhenAll(first, second);

                Assert.Equal(1, maxConcurrent);
                Assert.Equal(0, service.SessionGateCount);
            }
        }

        private static void InterlockedMax(ref int target, int value) {
            int seen;
            while (value > (seen = Volatile.Read(ref target))) {
                if (Interlocked.CompareExchange(ref target, value, seen) == seen) return;
            }
        }

        private sealed class PerGameProvider : IAchievementProvider, IReliableAchievementProvider {
            public readonly Dictionary<Guid, AchievementReadResult> Results =
                new Dictionary<Guid, AchievementReadResult>();
            public bool IsInstalled => true;
            public bool IsPluginLoaded => true;
            public string ProviderName => "per-game";
            public string GetVersion() => "1";
            public (int unlocked, int total)? GetCounts(Guid gameId) => null;
            public List<AchievementItem> GetAchievements(Guid gameId) {
                var r = ReadAchievements(gameId);
                return r.IsAvailable && r.Achievements.Count > 0 ? r.Achievements : null;
            }
            public AchievementReadResult ReadAchievements(Guid gameId) =>
                Results.TryGetValue(gameId, out var r) ? r : AchievementReadResult.Available(null);
        }

        private sealed class Provider : IAchievementProvider, IReliableAchievementProvider {
            public AchievementReadResult Result = AchievementReadResult.Available(null);
            public bool IsInstalled => true;
            public bool IsPluginLoaded => true;
            public string ProviderName => "test";
            public string GetVersion() => "1";
            public (int unlocked, int total)? GetCounts(Guid gameId) => null;
            public List<AchievementItem> GetAchievements(Guid gameId) => Result.IsAvailable ? Result.Achievements : null;
            public AchievementReadResult ReadAchievements(Guid gameId) => Result;
        }

        private sealed class FakeApi : IGsApiClient {
            public Func<ScrobbleStartReq, Task<ScrobbleStartRes>> OnStart = _ => Task.FromResult(new ScrobbleStartRes { session_id = "session" });
            public Func<ScrobbleFinishReq, Task<ScrobbleFinishRes>> OnFinish = _ => Task.FromResult(new ScrobbleFinishRes());
            public List<ScrobbleFinishReq> Finishes = new List<ScrobbleFinishReq>();
            public List<string> QueueLookups = new List<string>();
            public int LibraryUploads;
            public int LibraryFullUploads;
            public int LibraryCommits;
            public bool FailLibraryBegin;
            public bool FailLibraryChunk;
            public AsyncQueuedResponse LibraryResponse;
            public LibraryDiffSyncReq LibraryDiff;
            public Action OnLibraryDiff;
            public List<GameSyncDto> LibraryChunkItems = new List<GameSyncDto>();
            public List<GameAchievementsDto> AchievementChunkItems = new List<GameAchievementsDto>();
            public int AchievementUploads;
            public int AchievementFullUploads;
            public bool FailAchievementBegin;
            public AsyncQueuedResponse AchievementResponse;
            public AchievementsDiffSyncReq AchievementDiff;
            public string QueueId = "job";
            public string QueueStatus = "completed";
            public Func<Task<QueueStatusRes>> OnQueueStatus;
            private AsyncQueuedResponse Queued() => new AsyncQueuedResponse { success = true, status = "queued", queueId = QueueId };
            public Task<ScrobbleStartRes> StartGameSession(ScrobbleStartReq req) => OnStart(req);
            public Task<ScrobbleFinishRes> FinishGameSession(ScrobbleFinishReq req) { Finishes.Add(req); return OnFinish(req); }
            public Task<AsyncQueuedResponse> SyncLibraryFull(LibraryFullSyncReq req) => throw new NotSupportedException();
            public Task<AsyncQueuedResponse> SyncLibraryDiff(LibraryDiffSyncReq req) {
                LibraryUploads++;
                LibraryDiff = req;
                OnLibraryDiff?.Invoke();
                return Task.FromResult(LibraryResponse ?? Queued());
            }
            public Task<V4SyncBeginRes> SyncLibraryFullBegin(LibraryV4FullSyncBeginReq req) {
                LibraryUploads++;
                LibraryFullUploads++;
                return Task.FromResult(FailLibraryBegin ? null : new V4SyncBeginRes {
                    success = true,
                    status = "started",
                    sync_id = "sync",
                    max_chunk_items = 500
                });
            }
            public Task<V4SyncChunkRes> SyncLibraryFullChunk(LibraryV4ChunkReq req) {
                LibraryChunkItems.AddRange(req.items);
                return Task.FromResult(FailLibraryChunk ? null : new V4SyncChunkRes {
                    success = true,
                    status = "accepted",
                    sync_id = "sync",
                    chunk_index = req.chunk_index
                });
            }
            public Task<AsyncQueuedResponse> SyncLibraryFullCommit(LibraryV4CommitReq req) {
                LibraryCommits++;
                return Task.FromResult(LibraryResponse ?? Queued());
            }
            public Task SyncLibraryFullAbort(string syncId) => Task.CompletedTask;
            public Task<AsyncQueuedResponse> SyncAchievementsFull(AchievementsFullSyncReq req) => throw new NotSupportedException();
            public Task<AsyncQueuedResponse> SyncAchievementsDiff(AchievementsDiffSyncReq req) {
                AchievementUploads++;
                AchievementDiff = req;
                return Task.FromResult(AchievementResponse ?? Queued());
            }
            public Task<V4SyncBeginRes> SyncAchievementsFullBegin(AchievementsV4FullSyncBeginReq req) {
                AchievementUploads++;
                AchievementFullUploads++;
                return Task.FromResult(FailAchievementBegin ? null : new V4SyncBeginRes {
                    success = true,
                    status = "started",
                    sync_id = "sync",
                    max_chunk_items = 500
                });
            }
            public Task<V4SyncChunkRes> SyncAchievementsFullChunk(AchievementsV4ChunkReq req) {
                AchievementChunkItems.AddRange(req.items);
                return Task.FromResult(new V4SyncChunkRes { success = true, status = "accepted", sync_id = "sync", chunk_index = req.chunk_index });
            }
            public Task<AsyncQueuedResponse> SyncAchievementsFullCommit(AchievementsV4CommitReq req) =>
                Task.FromResult(AchievementResponse ?? Queued());
            public Task SyncAchievementsFullAbort(string syncId) => Task.CompletedTask;
            public Task<GameIdsRes> GetGameIds() => Task.FromResult<GameIdsRes>(null);
            public Task<GameDataRes> GetGameData(string playniteGameId) => Task.FromResult<GameDataRes>(null);

            public Task<QueueStatusRes> GetQueueStatus(string queueId) {
                QueueLookups.Add(queueId);
                return OnQueueStatus != null
                    ? OnQueueStatus()
                    : Task.FromResult(new QueueStatusRes { success = true, data = new QueueStatusData { status = QueueStatus } });
            }
            public Task<AllowedPluginsRes> GetAllowedPlugins() => throw new NotSupportedException();
            public Task<TokenVerificationRes> VerifyToken(string token, string playniteId) => throw new NotSupportedException();
            public Task FlushPendingScrobblesAsync() => throw new NotSupportedException();
            public Task<UnlinkRes> UnlinkAccount() => throw new NotSupportedException();
            public Task<DeleteDataRes> RequestDeleteMyData(DeleteDataReq req) => throw new NotSupportedException();
            public Task<OptInRes> RequestOptIn(OptInReq req) => throw new NotSupportedException();
            public Task<RegisterInstallTokenRes> RegisterInstallToken(string installId) => throw new NotSupportedException();
            public Task<string> GetDashboardToken() => throw new NotSupportedException();
            public Task<SessionImportRes> ImportSessions(SessionImportReq req) => throw new NotSupportedException();
            public Task<SessionImportRemoveRes> RemoveImportedSessions(SessionImportRemoveReq req) => throw new NotSupportedException();
            public Task<DeviceLabelRes> UpdateDeviceLabel(string label) => throw new NotSupportedException();
            public Task<PlayniteNotificationsRes> GetNotifications() => throw new NotSupportedException();
        }
    }
}
