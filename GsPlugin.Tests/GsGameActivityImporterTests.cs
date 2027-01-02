using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Models;
using GsPlugin.Services;
using Playnite.SDK.Models;
using Xunit;

namespace GsPlugin.Tests {
    [Collection("StaticManagerTests")]
    public class GsGameActivityImporterTests : IDisposable {
        private static readonly Guid SteamPluginId = Guid.Parse("CB91DFC9-B977-43BF-8E70-55F46E410FAB");

        private readonly TempPluginDir _temp = TempPluginDir.CreateWithDataManager("import-token");
        private readonly RecordingHandler _server = new RecordingHandler();
        private readonly Game _game = new Game("Portal 2") {
            Id = Guid.NewGuid(),
            PluginId = SteamPluginId,
            GameId = "620"
        };

        public void Dispose() {
            _temp.Dispose();
        }

        private sealed class RecordingHandler : HttpMessageHandler {
            public List<string> Bodies { get; } = new List<string>();
            public List<string> Urls { get; } = new List<string>();
            public Func<int, HttpStatusCode> Status { get; set; } = call => HttpStatusCode.OK;
            public TaskCompletionSource<bool> Hold { get; set; }
            public string ResponseBody { get; set; } = "{\"success\":true,\"rejected\":0}";

            protected override async Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request, CancellationToken cancellationToken) {
                Urls.Add(request.RequestUri.AbsolutePath);
                Bodies.Add(request.Content == null ? null : await request.Content.ReadAsStringAsync());
                if (Hold != null) {
                    await Hold.Task;
                }

                return new HttpResponseMessage(Status(Bodies.Count)) {
                    Content = new StringContent(ResponseBody)
                };
            }
        }

        private string DataPath => Path.Combine(_temp.Path, "GameActivity");

        private GsGameActivityImporter CreateImporter() =>
            new GsGameActivityImporter(DataPath, new GsApiClient(new HttpClient(_server)));

        private void WriteFile(Guid gameId, string json) {
            Directory.CreateDirectory(DataPath);
            File.WriteAllText(Path.Combine(DataPath, gameId + ".json"), json);
        }

        private static string Items(params string[] items) =>
            "{\"Id\":\"x\",\"Name\":\"Portal 2\",\"Items\":[" + string.Join(",", items) + "]}";

        private const string Recorded =
            "{\"DateSession\":\"2021-03-01T18:22:11.1234567Z\",\"ElapsedSeconds\":3600,\"GameActionName\":\"Play\"}";

        [Fact]
        public async Task ImportAsync_SendsStartLengthAndStoreIds_AndNothingElse() {
            WriteFile(_game.Id, "{\"Items\":[" + Recorded + "],\"ItemsDetails\":{\"Items\":{\"a\":[{\"CPU\":91}]}}}");

            var result = await CreateImporter().ImportAsync(new[] { _game });

            Assert.True(result.Complete);
            Assert.Equal(1, result.Sent);
            Assert.Equal(0, result.HandEntered);
            Assert.Equal("/api/playnite/v2/session-import", Assert.Single(_server.Urls));
            var body = Assert.Single(_server.Bodies);
            Assert.Contains("\"tool\":\"gameactivity\"", body);
            Assert.Contains($"\"library_item_id\":\"{_game.Id}\"", body);
            Assert.Contains("\"external_game_id\":\"620\"", body);
            Assert.Contains("\"started_at\":\"2021-03-01T18:22:11.1234567Z\"", body);
            Assert.Contains("\"duration_sec\":3600", body);
            Assert.DoesNotContain("hand_entered", body);
            Assert.DoesNotContain("CPU", body);
            Assert.DoesNotContain("GameActionName", body);
            Assert.DoesNotContain("Portal", body);
            Assert.DoesNotContain("source_name", body);
        }

        [Fact]
        public async Task ImportAsync_AddsUpTheSessionsThatAreNotShown_AlsoAfterItWasStopped() {
            WriteTwoRequests();
            var importer = CreateImporter();
            _server.Status = call => call == 2 ? (HttpStatusCode)429 : HttpStatusCode.OK;
            _server.ResponseBody = "{\"success\":true,\"rejected\":0,\"hand_entered\":2}";

            Assert.Equal(2, (await importer.ImportAsync(new[] { _game })).HandEntered);
            var resumed = await importer.ImportAsync(new[] { _game });

            Assert.True(resumed.Complete);
            Assert.Equal(4, resumed.HandEntered);
            Assert.Contains("typed in by hand are not shown: 4.", GsPluginSettingsViewModel.DescribeImport(resumed));
        }

        [Fact]
        public async Task ImportAsync_SendsAWholeSecondStartUnchanged() {
            WriteFile(_game.Id, Items("{\"DateSession\":\"2021-03-02T18:00:00Z\",\"ElapsedSeconds\":60}"));

            await CreateImporter().ImportAsync(new[] { _game });

            Assert.Contains("2021-03-02T18:00:00.0000000Z", _server.Bodies[0]);
        }

        [Fact]
        public async Task ImportAsync_ReadsAStartWithoutAZoneAsUtc() {
            WriteFile(_game.Id, Items("{\"DateSession\":\"2021-03-01T18:22:11.5\",\"ElapsedSeconds\":60}"));

            await CreateImporter().ImportAsync(new[] { _game });

            Assert.Contains("2021-03-01T18:22:11.5000000Z", _server.Bodies[0]);
        }

        [Fact]
        public async Task ImportAsync_CountsWhatItCannotSend() {
            var untracked = new Game("ROM") { Id = Guid.NewGuid(), PluginId = Guid.NewGuid(), GameId = "rom" };
            WriteFile(_game.Id, Items(Recorded,
                "{\"DateSession\":\"2021-03-02T18:00:00.5Z\",\"ElapsedSeconds\":0}",
                "{\"DateSession\":null,\"ElapsedSeconds\":5}",
                "null", "7"));
            WriteFile(untracked.Id, Items(Recorded));
            WriteFile(Guid.NewGuid(), Items(Recorded, Recorded));
            WriteFile(Guid.NewGuid(), "{ not json");

            var result = await CreateImporter().ImportAsync(new[] { _game, untracked });

            Assert.Equal(1, result.Sent);
            var text = GsPluginSettingsViewModel.DescribeImport(result);
            Assert.Contains("games you added yourself: 1.", text);
            Assert.Contains("no longer in Playnite: 2.", text);
            Assert.Equal(3, result.Malformed);
            Assert.Contains("cannot be right: 3.", text);
            Assert.Equal(1, result.UnreadableFiles);
        }

        [Theory]
        [InlineData(429, true)]
        [InlineData(500, false)]
        public async Task ImportAsync_StopsWhenARequestFails(int status, bool rateLimited) {
            int total = GsGameActivityImporter.MaxSessionsPerRequest + 1;
            var start = new DateTime(2021, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(5);
            WriteFile(_game.Id, Items(Enumerable.Range(0, total)
                .Select(i => $"{{\"DateSession\":\"{start.AddHours(i):o}\",\"ElapsedSeconds\":60}}").ToArray()));
            _server.Status = call => call == 1 ? HttpStatusCode.OK : (HttpStatusCode)status;

            var result = await CreateImporter().ImportAsync(new[] { _game });

            Assert.False(result.Complete);
            Assert.Equal(GsGameActivityImporter.MaxSessionsPerRequest, result.Sent);
            Assert.Equal(total, result.Total);
            Assert.Equal(rateLimited, result.RateLimited);
        }

        private void WriteTwoRequests() =>
            WriteFile(_game.Id, Items(Enumerable.Range(0, GsGameActivityImporter.MaxSessionsPerRequest + 1)
                .Select(i => $"{{\"DateSession\":\"{new DateTime(2021, 1, 1, 0, 0, 0, 5, DateTimeKind.Utc).AddHours(i):o}\",\"ElapsedSeconds\":60}}")
                .ToArray()));

        [Fact]
        public async Task ImportAsync_GoesOnWhereItStopped_AndStartsOverAfterThat() {
            WriteTwoRequests();
            var importer = CreateImporter();
            _server.Status = call => call == 2 ? (HttpStatusCode)429 : HttpStatusCode.OK;

            _server.ResponseBody = "{\"success\":true,\"unchanged\":1,\"rejected\":1}";

            Assert.False((await importer.ImportAsync(new[] { _game })).Complete);
            var resumed = await importer.ImportAsync(new[] { _game });
            Assert.True(resumed.Complete);
            Assert.Equal(2, resumed.Rejected);
            Assert.Equal(2, resumed.AlreadyImported);
            Assert.Equal(3, _server.Bodies.Count);
            Assert.Equal(_server.Bodies[1].Split('{').Length, _server.Bodies[2].Split('{').Length);

            await importer.ImportAsync(new[] { _game });
            Assert.Equal(5, _server.Bodies.Count);
        }

        [Fact]
        public async Task ImportAsync_StopsBetweenRequests_WhenTrackingIsPaused() {
            WriteTwoRequests();

            var result = await CreateImporter().ImportAsync(
                new[] { _game }, (sent, total) => GsDataManager.PerformOptOut());

            Assert.False(result.Complete);
            Assert.Single(_server.Bodies);
        }

        [Fact]
        public async Task ImportAsync_TellsRefusedAndKnownSessionsFromNewOnes() {
            WriteFile(_game.Id, Items(Recorded, Recorded, Recorded));
            _server.ResponseBody = "{\"success\":true,\"imported\":0,\"updated\":1,\"unchanged\":1,\"rejected\":1}";

            var result = await CreateImporter().ImportAsync(new[] { _game });

            Assert.Empty(result.SkippedGames);
            Assert.Equal("", GsPluginSettingsViewModel.ListSkippedGames(result));
            var text = GsPluginSettingsViewModel.DescribeImport(result);
            Assert.StartsWith("Sessions sent: 2.", text);
            Assert.Contains("Already imported before: 2.", text);
            Assert.Contains("cannot be right: 1.", text);
        }

        [Fact]
        public async Task ImportAsync_SendsNothing_WhenGameActivityWasNeverUsed() {
            var importer = CreateImporter();

            Assert.False(importer.HasData);
            var result = await importer.ImportAsync(new[] { _game });

            Assert.Equal(0, result.Total);
            Assert.Empty(_server.Bodies);
            Assert.Equal("There were no sessions to import.", GsPluginSettingsViewModel.DescribeImport(result));
        }

        [Fact]
        public void DescribeImport_SaysWhatWasLeftOut() {
            var text = GsPluginSettingsViewModel.DescribeImport(new GameActivityImportResult {
                Total = 10,
                Sent = 4,
                HandEntered = 1,
                UnreadableFiles = 3
            });

            Assert.StartsWith("The import stopped. Sessions sent: 4 of 10.", text);
            Assert.Contains("typed in by hand are not shown: 1.", text);
            Assert.Contains("could not be read: 3.", text);
        }

        // The real constructor needs a running Playnite.
        private GsPluginSettingsViewModel CreateViewModel() {
            var vm = (GsPluginSettingsViewModel)FormatterServices.GetUninitializedObject(typeof(GsPluginSettingsViewModel));
            vm.Settings = new GsPluginSettings();
            vm.GameActivityImporter = CreateImporter();
            return vm;
        }

        private static void SetPrivateField(GsPluginSettingsViewModel vm, string name, object value) =>
            typeof(GsPluginSettingsViewModel)
                .GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(vm, value);

        private static List<string> RecordMessages(GsPluginSettings settings) {
            var messages = new List<string>();
            settings.PropertyChanged += (sender, e) => {
                if (e.PropertyName == nameof(GsPluginSettings.ImportStatusMessage)) {
                    messages.Add(settings.ImportStatusMessage);
                }
            };
            return messages;
        }

        [Fact]
        public async Task ImportButton_ReportsProgressThenTheResult() {
            WriteFile(_game.Id, Items(Recorded));
            var vm = CreateViewModel();
            var messages = RecordMessages(vm.Settings);

            Assert.True(vm.HasGameActivityData);
            Assert.False(vm.IsGameActivityDataMissing);
            await vm.ImportGameActivity(new[] { _game });

            Assert.Equal(new[] {
                "Importing...",
                "Sessions sent: 1 of 1...",
                "Sessions sent: 1. The ones you did not have yet will appear on your dashboard soon."
            }, messages);
            Assert.False(vm.Settings.IsImporting);
        }

        [Fact]
        public async Task ImportButton_ListsTheSkippedGames_UntilTheNextRun() {
            var rom = new Game("Zelda") { Id = Guid.NewGuid(), PluginId = Guid.Empty };
            var disc = new Game("") { Id = Guid.NewGuid(), PluginId = Guid.Empty };
            WriteFile(_game.Id, Items(Recorded));
            WriteFile(rom.Id, Items(Recorded, Recorded));
            // No name in Playnite: the one GameActivity stored is shown.
            WriteFile(disc.Id, "{\"Name\":\"Age of Empires\",\"Items\":[" + Recorded + "]}");
            // Removed from Playnite: the name is the one GameActivity stored, if it did.
            WriteFile(Guid.NewGuid(), Items(Recorded));
            WriteFile(Guid.NewGuid(), "{\"Name\":null,\"Items\":[" + Recorded + "]}");
            WriteFile(Guid.NewGuid(), "{\"Name\":\"Never played\",\"Items\":[]}");
            var vm = CreateViewModel();

            await vm.ImportGameActivity(new[] { _game, rom, disc });

            Assert.Equal(new[] {
                "Sessions skipped because the game's library is not supported, for example emulated games or games you added yourself: 3.",
                "- Age of Empires (1)",
                "- Zelda (2)",
                "",
                "Sessions skipped because the game is no longer in Playnite: 2.",
                "- Game without a name (1)",
                "- Portal 2 (1)"
            }, vm.Settings.ImportSkippedGames.Split(new[] { Environment.NewLine }, StringSplitOptions.None));
            Assert.DoesNotContain("Zelda", Assert.Single(_server.Bodies));

            // The next run clears the list even when it fails before it reads anything.
            GsDataManager.Data.InstallToken = null;
            await vm.ImportGameActivity(new[] { _game });
            Assert.Equal("", vm.Settings.ImportSkippedGames);
            Assert.Single(_server.Bodies);
        }

        [Fact]
        public async Task ImportButton_DoesNothingWhileAnImportRuns_EvenAfterSettingsWereCanceled() {
            WriteFile(_game.Id, Items(Recorded));
            var vm = CreateViewModel();
            _server.Hold = new TaskCompletionSource<bool>();
            // BeginEdit clones with a serializer only a running Playnite has.
            SetPrivateField(vm, "_editingClone", new GsPluginSettings());
            var running = vm.ImportGameActivity(new[] { _game });

            vm.CancelEdit();
            Assert.True(vm.Settings.IsImporting);
            await vm.RemoveGameActivityImport();
            _server.Hold.SetResult(true);
            await running;

            Assert.Equal("/api/playnite/v2/session-import", Assert.Single(_server.Urls));
            Assert.False(vm.Settings.IsImporting);
        }

        [Fact]
        public async Task DeleteMyData_StopsARunningImportFirst_AndNoneStartsMeanwhile() {
            WriteTwoRequests();
            var vm = CreateViewModel();
            SetPrivateField(vm, "_apiClient", new GsApiClient(new HttpClient(_server)));
            _server.Hold = new TaskCompletionSource<bool>();
            var importing = vm.ImportGameActivity(new[] { _game });
            Assert.True(SpinWait.SpinUntil(() => _server.Bodies.Count == 1, 5000));

            var deleting = vm.DeleteMyData();
            SetPrivateField(vm, "_editingClone", new GsPluginSettings());
            vm.CancelEdit();
            Assert.True(vm.Settings.IsDeleting);
            await vm.DeleteMyData();
            await vm.ImportGameActivity(new[] { _game });
            Assert.Single(_server.Urls);
            _server.Status = call => call == 1 ? HttpStatusCode.OK : HttpStatusCode.InternalServerError;
            _server.Hold.SetResult(true);
            await Task.WhenAll(importing, deleting);

            Assert.Equal(1, _server.Urls.Count(url => url.EndsWith("/session-import")));
            Assert.Equal(2, _server.Urls.Count);
            Assert.DoesNotContain("session-import", _server.Urls.Last());
        }

        [Fact]
        public async Task ImportButton_DoesNothingAfterOptOut() {
            WriteFile(_game.Id, Items(Recorded));
            var vm = CreateViewModel();
            GsDataManager.PerformOptOut();

            await vm.ImportGameActivity(new[] { _game });

            Assert.Empty(_server.Bodies);
        }

        [Fact]
        public async Task ImportButton_CanBePressedAgainAfterAnError() {
            var vm = CreateViewModel();

            await vm.ImportGameActivity(new[] { _game }.Select<Game, Game>(g => throw new InvalidOperationException("boom")));

            Assert.Equal("An error occurred. Please try again later.", vm.Settings.ImportStatusMessage);
            Assert.False(vm.Settings.IsImporting);
        }

        [Theory]
        [InlineData(HttpStatusCode.OK, "Imported sessions removed: 7.")]
        [InlineData(HttpStatusCode.InternalServerError, "The imported sessions could not be removed. Please try again later.")]
        public async Task RemoveButton_NamesTheToolAndReportsTheResult(HttpStatusCode status, string message) {
            _server.ResponseBody = "{\"success\":true,\"removed\":7}";
            _server.Status = call => status;
            var vm = CreateViewModel();

            await vm.RemoveGameActivityImport();

            Assert.Equal(message, vm.Settings.ImportStatusMessage);
            Assert.Equal("/api/playnite/v2/session-import/remove", Assert.Single(_server.Urls));
            Assert.Equal("{\"tool\":\"gameactivity\"}", _server.Bodies[0]);
        }

        [Fact]
        public async Task ApiClient_SendsNothingWithoutAnInstallToken() {
            using (TempPluginDir.CreateWithDataManager()) {
                var client = new GsApiClient(new HttpClient(_server));

                Assert.Null(await client.ImportSessions(new SessionImportReq()));
                Assert.Null(await client.RemoveImportedSessions(new SessionImportRemoveReq()));
                Assert.Empty(_server.Urls);
            }
        }
    }
}
