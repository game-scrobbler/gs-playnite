using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Models;
using GsPlugin.Services;
using Playnite;
using Xunit;
using FakeApi = GsPlugin.Tests.GsScrobblingServiceReliabilityTests.FakeApi;

namespace GsPlugin.Tests {
    /// <summary>Sending the sessions in Playnite's own play history.</summary>
    [Collection("StaticManagerTests")]
    public class GsPlayHistoryImporterTests {
        private static readonly DateTimeOffset _start = new DateTimeOffset(2024, 3, 1, 20, 0, 0, TimeSpan.FromHours(2));

        private readonly FakeApi _api = new FakeApi();
        private readonly List<Game> _games = new List<Game>();
        private readonly List<GameSession> _sessions = new List<GameSession>();

        private GsPlayHistoryImporter Importer() =>
            new GsPlayHistoryImporter(_api, () => _games, () => _sessions, id => id == "src" ? "Steam" : null);

        private static Game Game(string id, string libraryId = "Crow.Steam") =>
            new Game { Id = id, Name = id, LibraryGameId = "steam-" + id, LibraryId = libraryId, SourceId = "src" };

        private void AddSessions(int count) {
            _games.Add(Game("g1"));
            for (var i = 0; i < count; i++) {
                _sessions.Add(new GameSession("g1", "Crow.Steam", "s" + i) { Date = _start.AddHours(i), Length = 60 });
            }
        }

        private GsPluginSettingsViewModel ViewModel(string folder) =>
            new GsPluginSettingsViewModel(folder, new GsAccountLinkingService(_api, null), _api) { HistoryImporter = Importer() };

        [Fact]
        public async Task Read_FindsTheGameOfRecordedAndOfImportedSessions() {
            using (TempPluginDir.CreateWithDataManager("token")) {
                // The library's session names the game with the library's ID, so only the game's list leads to it.
                var imported = new GameSession("steam-g2", "Crow.Steam", "b") { Date = _start, Length = 30 };
                var second = Game("g2");
                second.SessionIds = new HashSet<string> { imported.Id };
                _games.AddRange(new[] { Game("g1"), second, Game("other", "Not.Tracked") });
                _sessions.Add(new GameSession("g1", "Crow.Steam", "a") { Date = _start, Length = 90 });
                _sessions.Add(imported);
                _sessions.Add(new GameSession("other", "Not.Tracked", "c") { Date = _start, Length = 90 });
                _sessions.Add(new GameSession("gone", "Crow.Steam", "d") { Date = _start, Length = 90 });
                _sessions.Add(new GameSession("g1", "Crow.Steam", "running") { Date = _start, Length = 0 });
                _sessions.Add(new GameSession("g1", "Crow.Steam", "undated") { Length = 90 });

                var history = await Importer().ReadAsync();

                Assert.Equal(2, history.Skipped);
                Assert.Equal(2, history.Games);
                Assert.Equal(["g1", "g2"], history.Sessions.Select(s => s.library_item_id));
                var first = history.Sessions[0];
                Assert.Equal(("Crow.Steam", "steam-g1", "Steam", 90L), (first.plugin_id, first.external_game_id, first.source_name, first.duration_sec));
                Assert.Equal("2024-03-01T18:00:00.0000000Z", first.started_at);
                Assert.Empty(_api.Imports);
            }
        }

        [Fact]
        public async Task TypedInSessions_AreMarked_AndTheUserIsTold() {
            using (TempPluginDir.CreateWithDataManager("token")) {
                var fromStore = new GameSession("steam-g1", "Crow.Steam", "store") { Date = _start, Length = 30 };
                var game = Game("g1");
                game.SessionIds = new HashSet<string> { fromStore.Id };
                _games.Add(game);
                _sessions.Add(new GameSession("g1", "Crow.Steam", "recorded") { Date = _start.AddMilliseconds(417), Length = 60 });
                _sessions.Add(new GameSession("g1", "Crow.Steam", "typed") { Date = _start, Length = 60 });
                _sessions.Add(fromStore);
                _api.OnImport = _ => Task.FromResult(new SessionImportRes { success = true });

                var importer = Importer();
                var result = await importer.SendAsync(await importer.ReadAsync());

                Assert.Equal([false, true, false], Assert.Single(_api.Imports).sessions.Select(s => s.hand_entered));
                Assert.Equal(1, result.HandEntered);
                Assert.Contains(LocId.history_import_hand_entered, GsPluginSettingsViewModel.DescribeImport(result));
            }
        }

        [Fact]
        public async Task StoppedImport_GoesOnWhereItStopped() {
            using (TempPluginDir.CreateWithDataManager("token")) {
                AddSessions(GsPlayHistoryImporter.MaxSessionsPerRequest + 5);
                var importer = Importer();
                var history = await importer.ReadAsync();
                _api.OnImport = _ => Task.FromResult(_api.Imports.Count == 1
                    ? new SessionImportRes { success = true, rejected = 2, unchanged = 3 }
                    : new SessionImportRes { success = false, rateLimited = true });

                var stopped = await importer.SendAsync(history);
                Assert.True(stopped.RateLimited);
                Assert.Equal((1000, 1005), (stopped.Sent, stopped.Total));

                _api.OnImport = _ => Task.FromResult(new SessionImportRes { success = true });
                var done = await importer.SendAsync(await importer.ReadAsync());

                Assert.True(done.Complete);
                Assert.Equal((2, 3), (done.Rejected, done.AlreadyImported));
                Assert.Equal([1000, 5, 5], _api.Imports.Select(i => i.sessions.Count));
                Assert.All(_api.Imports, i => Assert.Equal("history", i.tool));
            }
        }

        [Fact]
        public async Task AnotherInstallIdentity_StopsTheImport() {
            using (TempPluginDir.CreateWithDataManager("token")) {
                AddSessions(GsPlayHistoryImporter.MaxSessionsPerRequest + 5);
                var importer = Importer();
                _api.OnImport = _ => {
                    GsDataManager.MutateAndSave(d => d.InstallToken = "other");
                    return Task.FromResult(new SessionImportRes { success = true });
                };

                var result = await importer.SendAsync(await importer.ReadAsync());

                Assert.False(result.Complete);
                Assert.Single(_api.Imports);
            }
        }

        [Fact]
        public async Task Settings_SendNothingBeforeTheUserAgreed() {
            using (var temp = TempPluginDir.CreateWithDataManager("token")) {
                AddSessions(2);
                var viewModel = ViewModel(temp.Path);

                await viewModel.ImportHistory(_ => false);
                Assert.Empty(_api.Imports);
                Assert.Equal("", viewModel.Settings.ImportStatusMessage);

                await viewModel.ImportHistory(_ => true);
                Assert.Equal(2, Assert.Single(_api.Imports).sessions.Count);
                Assert.False(viewModel.Settings.IsImporting);
            }
        }

        [Fact]
        public async Task Settings_RunOneImportAtATime_AlsoAfterCancel() {
            using (var temp = TempPluginDir.CreateWithDataManager("token")) {
                AddSessions(1);
                var response = new TaskCompletionSource<SessionImportRes>();
                var asked = new TaskCompletionSource();
                _api.OnImport = _ => {
                    asked.SetResult();
                    return response.Task;
                };
                var viewModel = ViewModel(temp.Path);
                viewModel.BeginEdit();
                var import = viewModel.ImportHistory(_ => true);
                await asked.Task.WaitAsync(TimeSpan.FromSeconds(10));

                viewModel.CancelEdit();
                Assert.True(viewModel.Settings.IsImporting);
                await viewModel.ImportHistory(_ => true);
                await viewModel.RemoveHistoryImport();
                Assert.Single(_api.Imports);

                response.SetResult(new SessionImportRes { success = true });
                await import;
                Assert.False(viewModel.Settings.IsImporting);
            }
        }

        [Fact]
        public async Task DeviceName_IsSentOnce_AndAgainAfterAFailure() {
            using (TempPluginDir.CreateWithDataManager("token")) {
                GsDataManager.MutateAndSave(d => d.DeviceLabel = "Living room");
                _api.RejectsDeviceLabel = true;
                await GsPluginSettingsViewModel.SyncDeviceLabelAsync(_api);
                Assert.Null(GsDataManager.Data.LastSyncedDeviceLabel);

                _api.RejectsDeviceLabel = false;
                await GsPluginSettingsViewModel.SyncDeviceLabelAsync(_api);
                await GsPluginSettingsViewModel.SyncDeviceLabelAsync(_api);
                GsDataManager.MutateAndSave(d => d.DeviceLabel = null);
                await GsPluginSettingsViewModel.SyncDeviceLabelAsync(_api);

                Assert.Equal(new[] { "Living room", "Living room", null }, _api.DeviceLabels);
            }
        }

        [Fact]
        public void DeviceName_IsSentAgainForANewIdentity() {
            var data = new GsData { DeviceLabel = "PC", LastSyncedDeviceLabel = "PC" };
            data.ClearIdentityBoundState(IdentityClearScope.InstallToken);
            Assert.Equal("PC", data.DeviceLabel);
            Assert.Null(data.LastSyncedDeviceLabel);
        }

        [Fact]
        public void LinkOffer_IsMadeOnce_AlsoWhenTheFirstRunWasCutShort() {
            using (var temp = TempPluginDir.CreateWithDataManager("token")) {
                var notifications = new Notifications();
                GsPlugin.OfferLinkingOnce(notifications);
                Assert.Empty(notifications.Shown);

                GsPlugin.PrepareLinkOffer();
                GsDataManager.Initialize(temp.Path, null);
                GsPlugin.OfferLinkingOnce(notifications);
                Assert.Equal(GsPlugin.LinkPromptId, Assert.Single(notifications.Shown));

                notifications.Shown.Clear();
                GsDataManager.Initialize(temp.Path, null);
                GsPlugin.PrepareLinkOffer();
                GsPlugin.OfferLinkingOnce(notifications);
                Assert.Empty(notifications.Shown);
            }
        }

        [Fact]
        public void LinkOffer_IsNotMadeToALinkedAccount_NorAfterItWasUnlinked() {
            using (TempPluginDir.CreateWithDataManager("token")) {
                var notifications = new Notifications();
                GsPlugin.PrepareLinkOffer();
                GsDataManager.MutateAndSave(d => d.LinkedUserId = "someone");
                GsPlugin.OfferLinkingOnce(notifications);

                GsDataManager.MutateAndSave(d => d.LinkedUserId = null);
                GsPlugin.OfferLinkingOnce(notifications);
                Assert.Empty(notifications.Shown);
            }
        }

        private sealed class Notifications : INotificationsAPI {
            public List<string> Shown { get; } = new List<string>();
            public void Add(NotificationMessage message) => Shown.Add(message.Id);
            public void Remove(string id) => Shown.Remove(id);
        }
    }
}
