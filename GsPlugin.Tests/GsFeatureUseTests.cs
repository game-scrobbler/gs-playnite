#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using GsPlugin.Services;
using GsPlugin.View;
using Xunit;

namespace GsPlugin.Tests {
    /// <summary>What is counted, and above all when nothing may be.</summary>
    [Collection("StaticManagerTests")]
    public class GsFeatureUseRecorderTests {
        internal sealed class FakeClient : IGsFeatureUseClient {
            public Func<Task<bool>> Answer { get; set; } = () => Task.FromResult(true);
            public Exception? SendFailure { get; set; }
            public int Checks { get; private set; }
            public List<List<FeatureUseReport>> Requests { get; } = [];
            public IEnumerable<(string, long)> Sent => Requests.SelectMany(r => r).Select(r => (r.Feature, r.ActiveMs));

            public Task<bool> IsFeatureUseEnabledAsync() {
                Checks++;
                return Answer();
            }

            public Task SendFeatureUseAsync(IReadOnlyList<FeatureUseReport> reports) {
                Requests.Add(reports.ToList());
                return SendFailure == null ? Task.CompletedTask : Task.FromException(SendFailure);
            }
        }

        private readonly FakeClient _client = new();
        private TimeSpan _now = TimeSpan.FromHours(1);

        private GsFeatureUseRecorder Recorder() => new(_client, () => _now);

        private void Pass(double seconds) => _now += TimeSpan.FromSeconds(seconds);

        internal static TempPluginDir Install(bool? allowsUsageData = true, string? token = "token") {
            var temp = TempPluginDir.CreateWithDataManager(token);
            if (allowsUsageData is { } allows) {
                Choose(allows);
            }

            return temp;
        }

        internal static void Choose(bool allowsUsageData) => GsDataManager.MutateAndSave(d => {
            d.TelemetryChoiceMade = true;
            d.UpdateFlags(true, false, !allowsUsageData);
        });

        private static async Task ShowAsync(GsFeatureUseRecorder recorder, string? feature, bool isInFront = true) {
            recorder.Show(isInFront, feature);
            await recorder.Work;
        }

        [Fact]
        public async Task APeriod_IsSentWhenTheDashboardIsLeft() {
            using var temp = Install();
            var recorder = Recorder();
            await ShowAsync(recorder, "home");
            Pass(5);
            await ShowAsync(recorder, "library");
            Pass(2);
            Assert.Empty(_client.Requests);

            await ShowAsync(recorder, null, isInFront: false);
            Assert.Equal([("app_open", 0), ("home", 5000), ("library", 2000)], _client.Sent);
        }

        [Fact]
        public async Task TimeInTheBackground_IsNotCounted() {
            using var temp = Install();
            var recorder = Recorder();
            await ShowAsync(recorder, "home");
            Pass(3);
            await ShowAsync(recorder, "home", isInFront: false);
            Pass(600);
            await ShowAsync(recorder, "home");
            Pass(4);
            await ShowAsync(recorder, "home", isInFront: false);
            Assert.Equal([("app_open", 0), ("home", 3000), ("app_open", 0), ("home", 4000)], _client.Sent);
        }

        [Fact]
        public async Task AWebPage_IsNotCounted() {
            using var temp = Install();
            var recorder = Recorder();
            await ShowAsync(recorder, null);
            Pass(60);
            await ShowAsync(recorder, null, isInFront: false);
            Assert.Equal(0, _client.Checks);
            Assert.Empty(_client.Requests);
        }

        [Fact]
        public async Task PeriodsUnderASecond_AreSkipped() {
            using var temp = Install();
            var recorder = Recorder();
            await ShowAsync(recorder, "home");
            Pass(0.999);
            await ShowAsync(recorder, "stats");
            Pass(1);
            await ShowAsync(recorder, null, isInFront: false);
            Assert.Equal([("app_open", 0), ("stats", 1000)], _client.Sent);
        }

        [Theory]
        [InlineData(null, "token")]
        [InlineData(false, "token")]
        [InlineData(true, null)]
        public async Task WithoutAYesOrAToken_NothingIsAskedOrSent(bool? allowsUsageData, string? token) {
            using var temp = Install(allowsUsageData, token);
            var recorder = Recorder();
            await ShowAsync(recorder, "home");
            Pass(60);
            recorder.Flush();
            await ShowAsync(recorder, null, isInFront: false);
            Assert.Equal(0, _client.Checks);
            Assert.Empty(_client.Requests);
        }

        [Fact]
        public async Task TimeBeforeTheYes_IsNeverCounted() {
            using var temp = Install(allowsUsageData: null);
            var recorder = Recorder();
            await ShowAsync(recorder, "home");
            Pass(60);
            Choose(true);
            recorder.Refresh();
            await recorder.Work;
            Pass(2);
            await ShowAsync(recorder, null, isInFront: false);
            Assert.Equal([("home", 2000)], _client.Sent);
        }

        [Fact]
        public async Task TimeBeforeTheServerSaidYes_IsNotCounted() {
            using var temp = Install();
            var answer = new TaskCompletionSource<bool>();
            _client.Answer = () => answer.Task;
            var recorder = Recorder();
            recorder.Show(true, "home");
            Pass(60);
            recorder.Show(true, "stats");
            Pass(60);
            answer.SetResult(true);
            await recorder.Work;
            Pass(2);
            await ShowAsync(recorder, null, isInFront: false);
            Assert.Equal([("app_open", 0), ("stats", 2000)], _client.Sent);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ANoOrAFailedAnswer_MeansOff(bool fails) {
            using var temp = Install();
            _client.Answer = () => fails ? Task.FromException<bool>(new InvalidOperationException()) : Task.FromResult(false);
            var recorder = Recorder();
            await ShowAsync(recorder, "home");
            Pass(60);
            await ShowAsync(recorder, null, isInFront: false);
            Assert.Equal(1, _client.Checks);
            Assert.Empty(_client.Requests);
        }

        [Fact]
        public async Task AFailedLaterAnswer_DropsWhatIsNotSent() {
            using var temp = Install();
            var recorder = Recorder();
            await ShowAsync(recorder, "home");
            Pass(GsFeatureUseRecorder.CheckInterval.TotalSeconds);
            _client.Answer = () => Task.FromException<bool>(new InvalidOperationException());
            await ShowAsync(recorder, "stats");
            Assert.Equal(2, _client.Checks);
            Pass(60);
            await ShowAsync(recorder, null, isInFront: false);
            Assert.Empty(_client.Requests);
        }

        [Fact]
        public async Task SwitchingOff_DropsEverything_AlsoWhenItIsSwitchedOnAgain() {
            using var temp = Install();
            var recorder = Recorder();
            await ShowAsync(recorder, "home");
            Pass(10);
            await ShowAsync(recorder, "stats");
            Pass(10);
            Choose(false);
            recorder.Refresh();
            Pass(10);
            Choose(true);
            recorder.Refresh();
            await recorder.Work;
            Pass(3);
            await ShowAsync(recorder, null, isInFront: false);
            Assert.Equal([("stats", 3000)], _client.Sent);
        }

        [Fact]
        public async Task AnotherAccount_DropsTheReportsOfTheLastOne() {
            using var temp = Install();
            var recorder = Recorder();
            await ShowAsync(recorder, "home");
            Pass(10);
            await ShowAsync(recorder, "stats");
            GsDataManager.MutateAndSave(d => d.LinkedUserId = "someone-else");
            Pass(10);
            await ShowAsync(recorder, null, isInFront: false);
            Assert.Empty(_client.Requests);
        }

        [Fact]
        public async Task AFailedRequest_LosesItsReportsOnly() {
            using var temp = Install();
            _client.SendFailure = new InvalidOperationException();
            var recorder = Recorder();
            await ShowAsync(recorder, "home");
            Pass(2);
            await ShowAsync(recorder, null, isInFront: false);
            _client.SendFailure = null;
            _client.Requests.Clear();
            await ShowAsync(recorder, "stats");
            Pass(2);
            await ShowAsync(recorder, null, isInFront: false);
            Assert.Equal([("app_open", 0), ("stats", 2000)], _client.Sent);
        }

        [Fact]
        public async Task Flush_SendsEndedPeriodsInBatches() {
            using var temp = Install();
            var recorder = Recorder();
            await ShowAsync(recorder, "home");
            for (var i = 0; i < 60; i++) {
                Pass(1);
                await ShowAsync(recorder, i % 2 == 0 ? "stats" : "home");
            }

            recorder.Flush();
            await recorder.Work;
            Assert.Equal([50, 11], _client.Requests.Select(r => r.Count));
        }

        [Fact]
        public void EveryTab_HasAFeature() {
            Assert.All(GsHubPages.Create(), p => Assert.NotNull(GsFeatureUseRecorder.FeatureOf(p.Id)));
            Assert.Null(GsFeatureUseRecorder.FeatureOf("new-tab"));
        }

        [Fact]
        public async Task TheRealClock_MeasuresTime() {
            using var temp = Install();
            var recorder = new GsFeatureUseRecorder(_client);
            await ShowAsync(recorder, "home");
            await Task.Delay(1200);
            await ShowAsync(recorder, null, isInFront: false);
            Assert.InRange(_client.Sent.Single(r => r.Item1 == "home").Item2, 1000, 60_000);
        }

        private sealed class Handler(HttpStatusCode status, string body) : HttpMessageHandler {
            public List<(string request, string? token, string? body)> Requests { get; } = [];

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
                Requests.Add(($"{request.Method} {request.RequestUri}",
                    request.Headers.TryGetValues("x-playnite-token", out var tokens) ? tokens.Single() : null,
                    request.Content == null ? null : await request.Content.ReadAsStringAsync()));
                return status == 0
                    ? throw new HttpRequestException("offline")
                    : new HttpResponseMessage(status) { Content = new StringContent(body) };
            }
        }

        [Theory]
        [InlineData(200, """{"enabled":true}""", true)]
        [InlineData(200, """{"enabled":false}""", false)]
        [InlineData(200, """{"enabled":"true"}""", false)]
        [InlineData(200, "{}", false)]
        [InlineData(200, "", false)]
        [InlineData(200, "<html></html>", false)]
        [InlineData(500, """{"enabled":true}""", false)]
        [InlineData(0, "", false)]
        public async Task OnlyAClearYes_TurnsItOn(int status, string body, bool expected) {
            using var temp = Install();
            var handler = new Handler((HttpStatusCode)status, body);
            var breaker = new GsCircuitBreaker(failureThreshold: 1);
            IGsFeatureUseClient client = new GsApiClient(new HttpClient(handler), breaker);
            Assert.Equal(expected, await client.IsFeatureUseEnabledAsync());
            Assert.Equal([("GET https://api.gamescrobbler.com/api/playnite/v3/feature-use", "token", null)], handler.Requests);

            // Scrobbling must not stop because of this.
            Assert.Equal(GsCircuitBreaker.CircuitState.Closed, breaker.State);
        }

        [Fact]
        public async Task Reports_HaveNothingButTheFeatureAndTheTime() {
            using var temp = Install();
            var handler = new Handler(HttpStatusCode.NoContent, string.Empty);
            IGsFeatureUseClient client = new GsApiClient(new HttpClient(handler));
            await client.SendFeatureUseAsync([new("app_open", 0), new("home", 1500)]);
            var (request, token, body) = Assert.Single(handler.Requests);
            Assert.Equal(("POST https://api.gamescrobbler.com/api/playnite/v3/feature-use", "token"), (request, token));
            Assert.Equal($$"""{"clientVersion":"{{GsSentry.GetPluginVersion()}}","reports":[{"feature":"app_open","activeMs":0},{"feature":"home","activeMs":1500}]}""", body);
        }

        [Theory]
        [InlineData(null, "token")]
        [InlineData(false, "token")]
        [InlineData(true, null)]
        public async Task TheClient_ChecksTheChoiceAgain(bool? allowsUsageData, string? token) {
            using var temp = Install(allowsUsageData, token);
            var handler = new Handler(HttpStatusCode.OK, """{"enabled":true}""");
            IGsFeatureUseClient client = new GsApiClient(new HttpClient(handler));
            Assert.False(await client.IsFeatureUseEnabledAsync());
            await client.SendFeatureUseAsync([new("home", 1500)]);
            Assert.Empty(handler.Requests);
        }

        [Fact]
        public async Task AnOpenCircuit_IsRespected() {
            using var temp = Install();
            var handler = new Handler(HttpStatusCode.OK, """{"enabled":true}""");
            var breaker = new GsCircuitBreaker(failureThreshold: 1);
            await breaker.ExecuteAsync(() => Task.FromResult(false), maxRetries: 0, isFailure: r => !r);
            IGsFeatureUseClient client = new GsApiClient(new HttpClient(handler), breaker);
            Assert.False(await client.IsFeatureUseEnabledAsync());
            Assert.Empty(handler.Requests);
        }
    }

    public partial class GsDashboardTests {
        [Fact]
        public void TheDashboard_ReportsThePageInFront() => RunOnSta(async () => {
            using var temp = GsFeatureUseRecorderTests.Install();
            var client = new GsFeatureUseRecorderTests.FakeClient();
            var now = TimeSpan.Zero;
            var recorder = new GsFeatureUseRecorder(client, () => now);
            var isInFront = true;
            var view = NativeView(Hub());
            view.IsInFront = () => isInFront;
            view.CountUse(recorder);

            async Task StepAsync(Func<Task> step) {
                now += TimeSpan.FromSeconds(2);
                await step();
                await recorder.Work;
            }

            Task Navigate(string page) {
                view.Navigate(page);
                return DrainAsync();
            }

            Task Click(System.Windows.Controls.Button button) {
                button.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                return DrainAsync();
            }

            await StepAsync(view.OnActivatedAsync);
            await StepAsync(() => Navigate("library"));

            // The web version of a tab is not counted.
            await StepAsync(() => Click(view.ToggleWebButton));
            await StepAsync(() => Navigate("stats"));
            view.Query.Open("Notifications", GsHubPages.LoadNotificationsAsync);
            await StepAsync(view.ShowPageAsync);
            await StepAsync(() => Click(view.BackButton));

            // Hidden, or behind another window.
            isInFront = false;
            await StepAsync(view.ShowPageAsync);
            await StepAsync(() => Navigate("roast"));
            Assert.Equal([("app_open", 0), ("home", 2000), ("library", 2000), ("stats", 2000), ("notifications", 2000), ("stats", 2000)], client.Sent);

            // Without a window of its own it is never in front.
            view.IsInFront = null;
            await StepAsync(() => Navigate("home"));
            await StepAsync(() => Navigate("lists"));
            view.Dispose();
            await recorder.Work;
            Assert.Single(client.Requests);
        });

        [Fact]
        public void SwitchingOffUsageData_StopsTheDashboardAtOnce() => RunOnSta(async () => {
            using var temp = GsFeatureUseRecorderTests.Install();
            var client = new GsFeatureUseRecorderTests.FakeClient();
            var now = TimeSpan.Zero;
            var recorder = new GsFeatureUseRecorder(client, () => now);
            var view = NativeView(Hub());
            view.IsInFront = () => true;
            view.CountUse(recorder);
            await view.OnActivatedAsync();
            await recorder.Work;
            now += TimeSpan.FromSeconds(10);
            GsFeatureUseRecorderTests.Choose(false);
            GsPostHog.ApplyPreferences();
            GsFeatureUseRecorderTests.Choose(true);
            view.Dispose();
            await recorder.Work;
            Assert.Empty(client.Requests);
        });
    }
}
