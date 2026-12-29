using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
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
            public string ResponseBody { get; set; } = "{\"success\":true,\"rejected\":0}";

            protected override async Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request, CancellationToken cancellationToken) {
                Bodies.Add(await request.Content.ReadAsStringAsync());
                Urls.Add(request.RequestUri.AbsolutePath);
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
            Assert.Contains("\"hand_entered\":false", body);
            Assert.DoesNotContain("CPU", body);
            Assert.DoesNotContain("GameActionName", body);
            Assert.DoesNotContain("Portal", body);
        }

        [Fact]
        public async Task ImportAsync_MarksAWholeSecondStartAsTypedByHand() {
            WriteFile(_game.Id, Items(Recorded,
                "{\"DateSession\":\"2021-03-02T18:00:00Z\",\"ElapsedSeconds\":60}"));

            var result = await CreateImporter().ImportAsync(new[] { _game });

            Assert.Equal(2, result.Sent);
            Assert.Equal(1, result.HandEntered);
            Assert.Contains("\"hand_entered\":true", _server.Bodies[0]);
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
                "{\"DateSession\":null,\"ElapsedSeconds\":5}"));
            WriteFile(untracked.Id, Items(Recorded));
            WriteFile(Guid.NewGuid(), Items(Recorded, Recorded));
            WriteFile(Guid.NewGuid(), "{ not json");

            var result = await CreateImporter().ImportAsync(new[] { _game, untracked });

            Assert.Equal(1, result.Sent);
            Assert.Equal(3, result.SkippedSessions);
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
                SkippedSessions = 2,
                UnreadableFiles = 3
            });

            Assert.StartsWith("The import stopped. Sessions sent: 4 of 10.", text);
            Assert.Contains("typed in by hand are not shown: 1.", text);
            Assert.Contains("not supported: 2.", text);
            Assert.Contains("could not be read: 3.", text);
        }

        // The real constructor needs a running Playnite.
        private GsPluginSettingsViewModel CreateViewModel() {
            var vm = (GsPluginSettingsViewModel)FormatterServices.GetUninitializedObject(typeof(GsPluginSettingsViewModel));
            vm.Settings = new GsPluginSettings();
            vm.GameActivityImporter = CreateImporter();
            return vm;
        }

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
        public async Task ImportButton_DoesNothingWhileAnImportRuns() {
            WriteFile(_game.Id, Items(Recorded));
            var vm = CreateViewModel();
            vm.Settings.IsImporting = true;

            await vm.ImportGameActivity(new[] { _game });

            Assert.Empty(_server.Bodies);
            Assert.True(vm.Settings.IsImporting);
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
                Assert.Empty(_server.Bodies);
            }
        }
    }
}
