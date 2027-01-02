#nullable enable annotations
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using Xunit;

namespace GsPlugin.Tests {
    /// <summary>Covers how the native dashboard gets, keeps and drops its hub session.</summary>
    [Collection("StaticManagerTests")]
    public class GsHubClientTests {
        private sealed class FakeHub : HttpMessageHandler {
            public List<(string request, string token, string body)> Requests { get; } = [];
            public List<HttpRequestMessage> Messages { get; } = [];
            public int Sessions { get; private set; }
            public Func<int, string> Session { get; set; } = number => $$$"""{"session_token":"s{{{number}}}","account_key":"a{{{number}}}","profile":{"name":"Me","image":null}}""";
            public Func<HttpRequestMessage, HttpResponseMessage>? Answer { get; set; }
            public Action? BeforeSession { get; set; }
            public Action? BeforeAnswer { get; set; }
            public Task Hold { get; set; } = Task.CompletedTask;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
                var body = request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync();
                // Requests arrive at the same time, and a list takes one at a time.
                lock (Requests) {
                    Requests.Add(($"{request.Method} {request.RequestUri}", request.Headers.Authorization?.ToString() ?? string.Empty, body));
                    Messages.Add(request);
                }

                if (request.RequestUri!.AbsolutePath == "/api/plugin/dashboard/session") {
                    BeforeSession?.Invoke();
                    return Json(Session(++Sessions));
                }

                await Hold;
                BeforeAnswer?.Invoke();
                return Answer?.Invoke(request) ?? Json("{\"value\":1}");
            }
        }

        private static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
            new(status) { Content = new StringContent(body) };

        private static HttpResponseMessage AccountChanged() => Json("{\"code\":\"account_changed\"}", HttpStatusCode.Conflict);

        private static string? AccountOf(HttpRequestMessage request) =>
            request.Headers.TryGetValues("x-gs-plugin-account", out var key) ? key.Single() : null;

        private static GsHubClient Client(FakeHub hub, string? token = "dash") =>
            new(() => Task.FromResult(token), new HttpClient(hub));

        [Fact]
        public async Task Requests_ShareOneSession() {
            using var temp = TempPluginDir.CreateWithDataManager("install-token");
            var hub = new FakeHub();
            var client = Client(hub);
            Assert.Null(client.Profile);

            var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => client.SendAsync(HttpMethod.Get, "home/stats?period=7d")));

            Assert.All(responses, r => Assert.Equal(1, r.Body.Num("value")));
            Assert.Equal(1, hub.Sessions);
            Assert.Equal("""{"access_token":"dash"}""", hub.Requests[0].body);
            Assert.All(hub.Requests.Skip(1), r => {
                Assert.Equal("GET https://gamescrobbler.com/api/plugin/dashboard/home/stats?period=7d", r.request);
                Assert.Equal("Bearer s1", r.token);
            });
            Assert.All(hub.Messages, m => Assert.False(m.Headers.Contains("Cookie") || m.Headers.Contains("Origin")));
            Assert.Equal(new HubProfile("Me", null), client.Profile);
        }

        [Fact]
        public async Task RejectedSession_IsReplacedOnce() {
            using var temp = TempPluginDir.CreateWithDataManager("install-token");
            var hub = new FakeHub { Answer = r => r.Headers.Authorization!.Parameter == "s1" ? Json("{}", HttpStatusCode.Unauthorized) : Json("{\"value\":2}") };
            var client = Client(hub);
            Assert.Equal(2, (await client.SendAsync(HttpMethod.Get, "home/stats")).Body.Num("value"));

            // Refused again with a new session: report it instead of looping.
            hub.Answer = _ => Json("{\"error\":\"no\"}", HttpStatusCode.Unauthorized);
            var refused = await client.SendAsync(HttpMethod.Get, "home/stats");
            Assert.Equal(401, refused.Status);
            Assert.Equal("no", refused.Error);
            Assert.Equal(3, hub.Sessions);
        }

        [Fact]
        public async Task ANewSession_KeepsNamingTheAccountOnScreen() {
            using var temp = TempPluginDir.CreateWithDataManager("install-token");
            var hub = new FakeHub { Answer = r => r.Headers.Authorization!.Parameter == "s1" ? Json("{}", HttpStatusCode.Unauthorized) : AccountChanged() };
            var client = Client(hub);
            var changes = 0;
            client.AccountChanged += (_, _) => changes++;

            var response = await client.SendAsync(HttpMethod.Put, "profile/handle", new { handle = "me" });

            Assert.Equal(409, response.Status);
            Assert.Equal("account_changed", response.Code);
            Assert.Equal(["a1", "a1"], hub.Messages.Where(m => m.Method == HttpMethod.Put).Select(AccountOf));
            Assert.Equal(1, changes);
        }

        [Fact]
        public async Task AChangedAccount_IsReportedOnce_AndNothingIsSentAgain() {
            using var temp = TempPluginDir.CreateWithDataManager("install-token");
            var hub = new FakeHub { Answer = r => r.Headers.Authorization!.Parameter == "s1" ? AccountChanged() : Json("{}") };
            var client = Client(hub);
            var changes = 0;
            client.AccountChanged += (_, _) => {
                Assert.Null(client.Profile);
                Interlocked.Increment(ref changes);
            };

            var hold = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            hub.Hold = hold.Task;
            var sending = Task.WhenAll(Enumerable.Range(0, 3).Select(_ => client.SendAsync(HttpMethod.Post, "accounts/a1/sync")));
            Assert.True(SpinWait.SpinUntil(() => { lock (hub.Requests) { return hub.Requests.Count == 4; } }, 5000));
            hold.SetResult(true);
            var responses = await sending;

            Assert.All(responses, r => Assert.Equal(409, r.Status));
            Assert.Equal(1, changes);
            Assert.Equal(1, hub.Sessions);
            Assert.Equal(3, hub.Requests.Count(r => r.request.EndsWith("/sync")));

            await client.SendAsync(HttpMethod.Post, "accounts/a1/sync");
            Assert.Equal("a2", AccountOf(hub.Messages[^1]));
        }

        [Fact]
        public async Task AnotherConflict_KeepsTheSession() {
            using var temp = TempPluginDir.CreateWithDataManager("install-token");
            var hub = new FakeHub { Answer = _ => Json("{\"error\":\"taken\"}", HttpStatusCode.Conflict) };
            var client = Client(hub);
            client.AccountChanged += (_, _) => Assert.Fail("The account is still the same.");

            Assert.Equal("taken", (await client.SendAsync(HttpMethod.Put, "profile/handle", new { handle = "me" })).Error);
            await client.SendAsync(HttpMethod.Get, "home/stats");
            Assert.Equal(1, hub.Sessions);
        }

        [Fact]
        public async Task LinkingAnAccount_StartsANewSession() {
            using var temp = TempPluginDir.CreateWithDataManager("install-token");
            var hub = new FakeHub();
            var client = Client(hub);
            await client.SendAsync(HttpMethod.Get, "home/stats");

            GsDataManager.MutateAndSave(d => d.LinkedUserId = "someone");
            await client.SendAsync(HttpMethod.Get, "home/stats");

            Assert.Equal(2, hub.Sessions);
            Assert.Equal("Bearer s2", hub.Requests[^1].token);
            Assert.Equal("a2", AccountOf(hub.Messages[^1]));
        }

        [Fact]
        public async Task OptedOut_SendsNothing_AndDropsAnAnswerInFlight() {
            using var temp = TempPluginDir.CreateWithDataManager("install-token");
            var hub = new FakeHub { BeforeAnswer = () => GsDataManager.PerformOptOut() };
            var client = Client(hub);

            Assert.Equal(0, (await client.SendAsync(HttpMethod.Get, "home/stats")).Status);

            var sent = hub.Requests.Count;
            Assert.Equal(0, (await client.SendAsync(HttpMethod.Get, "home/stats")).Status);
            Assert.Equal(sent, hub.Requests.Count);
        }

        [Fact]
        public async Task Failures_AreReportedAsNoAnswer() {
            using var temp = TempPluginDir.CreateWithDataManager("install-token");
            var hub = new FakeHub();
            Assert.Equal(0, (await Client(hub, token: null).SendAsync(HttpMethod.Get, "home/stats")).Status);
            Assert.Empty(hub.Requests);

            hub.Answer = _ => throw new HttpRequestException("offline");
            Assert.Equal(0, (await Client(hub).SendAsync(HttpMethod.Get, "home/stats")).Status);

            // A proxy's HTML error page.
            hub.Answer = _ => Json("<html>", HttpStatusCode.BadGateway);
            var html = await Client(hub).SendAsync(HttpMethod.Get, "home/stats");
            Assert.Equal(502, html.Status);
            Assert.Null(html.Error);
        }

        [Fact]
        public async Task Changes_NameTheAccount_AndStayOnTheDashboard() {
            using var temp = TempPluginDir.CreateWithDataManager("install-token");
            var hub = new FakeHub();
            var client = Client(hub);

            await client.SendAsync(HttpMethod.Put, "profile/handle", new { handle = "me" });
            await client.SendAsync(HttpMethod.Post, "accounts/a1/sync");

            Assert.All(hub.Messages.Skip(1), m => Assert.Equal("a1", AccountOf(m)));
            Assert.Equal("""{"handle":"me"}""", hub.Requests[1].body);
            Assert.Equal("{}", hub.Requests[2].body);

            // The session must never reach another address.
            foreach (var path in new[] { "//evil.example/x", "https://evil.example/x", "/api/other", "../other" }) {
                await Assert.ThrowsAsync<ArgumentException>(() => client.SendAsync(HttpMethod.Get, path));
            }

            Assert.Equal(3, hub.Requests.Count);
        }

        [Theory]
        [InlineData("null")]
        [InlineData("<html>")]
        [InlineData("""{"session_token":"s1"}""")]
        [InlineData("""{"account_key":"a1"}""")]
        public async Task NothingIsSent_WithoutACompleteSession(string session) {
            using var temp = TempPluginDir.CreateWithDataManager("install-token");
            var hub = new FakeHub { Session = _ => session };
            var client = Client(hub);

            Assert.Equal(0, (await client.SendAsync(HttpMethod.Get, "home/stats")).Status);
            Assert.Equal(0, (await client.SendAsync(HttpMethod.Delete, "profile/handle")).Status);
            await Assert.ThrowsAsync<HttpRequestException>(async () => {
                await foreach (var _ in client.StreamAsync("ai/chat", new { })) { }
            });
            Assert.All(hub.Requests, r => Assert.EndsWith("/session", r.request));
        }

        [Fact]
        public async Task Changes_AreNotSent_AfterAnOptOutWhileTheSessionIsOpened() {
            using var temp = TempPluginDir.CreateWithDataManager("install-token");
            var hub = new FakeHub { BeforeSession = GsDataManager.PerformOptOut };

            Assert.Equal(0, (await Client(hub).SendAsync(HttpMethod.Put, "profile/handle", new { handle = "me" })).Status);
            Assert.Single(hub.Requests);
        }

        [Fact]
        public async Task Consent_NamesTheTermsInAHeader() {
            using var temp = TempPluginDir.CreateWithDataManager("install-token");
            var hub = new FakeHub();

            await Client(hub).SendAsync(HttpMethod.Post, "ai/consent", new HubAiConsent("v7"));

            Assert.Equal("v7", hub.Messages[^1].Headers.GetValues("x-gs-ai-consent-version").Single());
            Assert.Equal("{}", hub.Requests[^1].body);
        }

        /// <summary>An answer that starts and then says nothing more.</summary>
        private sealed class SilentStream : MemoryStream {
            private readonly TaskCompletionSource<int> _read = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public TaskCompletionSource<bool> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) {
                Started.TrySetResult(true);
                return _read.Task;
            }

            protected override void Dispose(bool disposing) {
                _read.TrySetException(new ObjectDisposedException(nameof(SilentStream)));
                base.Dispose(disposing);
            }
        }

        [Fact]
        public async Task Stream_EndsWhenItIsCancelled_AlsoWithoutAnAnswer() {
            using var temp = TempPluginDir.CreateWithDataManager("install-token");
            var silent = new SilentStream();
            var hub = new FakeHub { Answer = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(silent) } };
            using var cancel = new CancellationTokenSource();
            var reading = Task.Run(async () => {
                await foreach (var _ in Client(hub).StreamAsync("ai/chat", new { }, cancel.Token)) { }
            });
            await silent.Started.Task;
            cancel.Cancel();
            Assert.Same(reading, await Task.WhenAny(reading, Task.Delay(TimeSpan.FromSeconds(30))));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reading);
        }

        [Fact]
        public async Task Stream_YieldsEveryEvent() {
            using var temp = TempPluginDir.CreateWithDataManager("install-token");
            var hub = new FakeHub { Answer = _ => Json(": ping\n\ndata: {\"type\":\"start\"}\n\ndata: {\"type\":\"token\",\"token\":\"Hi\"}\n\ndata: [DONE]\n\n") };
            var types = new List<string?>();
            await foreach (var item in Client(hub).StreamAsync("ai/chat", new { message = "x" })) {
                types.Add(item.Str("type"));
            }

            Assert.Equal(["start", "token"], types);

            hub.Answer = _ => Json("{}", (HttpStatusCode)429);
            var ex = await Assert.ThrowsAsync<HubRefusedException>(async () => {
                await foreach (var _ in Client(hub).StreamAsync("ai/chat", new { })) { }
            });
            Assert.Equal((HttpStatusCode)429, ex.StatusCode);
        }
    }
}
