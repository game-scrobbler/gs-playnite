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
            public List<(string request, string cookie, string body)> Requests { get; } = [];
            public int Sessions { get; private set; }
            public Func<HttpRequestMessage, HttpResponseMessage>? Answer { get; set; }
            public Action? BeforeAnswer { get; set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
                var cookie = request.Headers.TryGetValues("Cookie", out var values) ? string.Join("; ", values) : string.Empty;
                var body = request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync();
                // Requests arrive at the same time, and a list takes one at a time.
                lock (Requests) {
                    Requests.Add(($"{request.Method} {request.RequestUri}", cookie, body));
                }

                if (request.RequestUri!.AbsolutePath == "/api/playnite/resolve-token") {
                    var session = Json("{\"ok\":true}");
                    session.Headers.TryAddWithoutValidation("Set-Cookie",
                        $"__Secure-gs.session_token=s{++Sessions}; Path=/; Expires=Wed, 01 Jan 2098 00:00:00 GMT; HttpOnly; Secure; SameSite=Lax");
                    return session;
                }

                BeforeAnswer?.Invoke();
                return Answer?.Invoke(request) ?? Json("{\"value\":1}");
            }
        }

        private static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
            new(status) { Content = new StringContent(body) };

        private const string Account = "{\"user\":{\"id\":\"u1\"}}";

        private static bool AsksForAccount(HttpRequestMessage request) => request.RequestUri!.AbsolutePath == "/api/auth/get-session";

        private static GsHubClient Client(FakeHub hub, string? token = "dash") =>
            new(() => Task.FromResult(token), new HttpClient(hub));

        [Fact]
        public async Task Requests_ShareOneSession() {
            using var temp = TempPluginDir.CreateWithDataManager("install-token");
            var hub = new FakeHub();
            var client = Client(hub);

            var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => client.SendAsync(HttpMethod.Get, "hub/stats?period=7d")));

            Assert.All(responses, r => Assert.Equal(1, r.Body.Num("value")));
            Assert.Equal(1, hub.Sessions);
            Assert.Contains("\"access_token\":\"dash\"", hub.Requests[0].body);
            Assert.All(hub.Requests.Skip(1), r => {
                Assert.Equal("GET https://gamescrobbler.com/api/dashboard/hub/stats?period=7d", r.request);
                Assert.Equal("__Secure-gs.session_token=s1", r.cookie);
            });
        }

        [Fact]
        public async Task RejectedSession_IsReplacedOnce() {
            using var temp = TempPluginDir.CreateWithDataManager("install-token");
            var hub = new FakeHub { Answer = r => r.Headers.GetValues("Cookie").Single().EndsWith("s1") ? Json("{}", HttpStatusCode.Unauthorized) : Json("{\"value\":2}") };
            var client = Client(hub);
            Assert.Equal(2, (await client.SendAsync(HttpMethod.Get, "hub/stats")).Body.Num("value"));

            // Refused again with a new session: report it instead of looping.
            hub.Answer = _ => Json("{\"error\":\"no\"}", HttpStatusCode.Unauthorized);
            var refused = await client.SendAsync(HttpMethod.Get, "hub/stats");
            Assert.Equal(401, refused.Status);
            Assert.Equal("no", refused.Error);
            Assert.Equal(3, hub.Sessions);
        }

        [Fact]
        public async Task LinkingAnAccount_StartsANewSession() {
            using var temp = TempPluginDir.CreateWithDataManager("install-token");
            var hub = new FakeHub();
            var client = Client(hub);
            await client.SendAsync(HttpMethod.Get, "hub/stats");

            GsDataManager.MutateAndSave(d => d.LinkedUserId = "someone");
            await client.SendAsync(HttpMethod.Get, "hub/stats");

            Assert.Equal(2, hub.Sessions);
            Assert.EndsWith("s2", hub.Requests[^1].cookie);
        }

        [Fact]
        public async Task OptedOut_SendsNothing_AndDropsAnAnswerInFlight() {
            using var temp = TempPluginDir.CreateWithDataManager("install-token");
            var hub = new FakeHub { BeforeAnswer = () => GsDataManager.PerformOptOut() };
            var client = Client(hub);

            Assert.Equal(0, (await client.SendAsync(HttpMethod.Get, "hub/stats")).Status);

            var sent = hub.Requests.Count;
            Assert.Equal(0, (await client.SendAsync(HttpMethod.Get, "hub/stats")).Status);
            Assert.Equal(sent, hub.Requests.Count);
        }

        [Fact]
        public async Task Failures_AreReportedAsNoAnswer() {
            using var temp = TempPluginDir.CreateWithDataManager("install-token");
            var hub = new FakeHub();
            Assert.Equal(0, (await Client(hub, token: null).SendAsync(HttpMethod.Get, "hub/stats")).Status);
            Assert.Empty(hub.Requests);

            hub.Answer = _ => throw new HttpRequestException("offline");
            Assert.Equal(0, (await Client(hub).SendAsync(HttpMethod.Get, "hub/stats")).Status);

            // A proxy's HTML error page.
            hub.Answer = _ => Json("<html>", HttpStatusCode.BadGateway);
            var html = await Client(hub).SendAsync(HttpMethod.Get, "hub/stats");
            Assert.Equal(502, html.Status);
            Assert.Null(html.Error);
        }

        [Fact]
        public async Task Changes_NameTheAccount_WhichIsReadOnce() {
            using var temp = TempPluginDir.CreateWithDataManager("install-token");
            var expected = new List<string>();
            var hub = new FakeHub {
                Answer = r => {
                    if (AsksForAccount(r)) {
                        return Json(Account);
                    }

                    expected.Add($"{r.Method} {r.RequestUri!.AbsolutePath} {(r.Headers.TryGetValues("x-gs-expected-user", out var id) ? id.Single() : "-")}");
                    return Json("{}");
                }
            };
            var client = Client(hub);

            await client.SendAsync(HttpMethod.Get, "hub/stats");
            await client.SendAsync(HttpMethod.Put, "hub/handle", new { handle = "me" });
            await client.SendAsync(HttpMethod.Post, "/api/accounts/a1/sync");

            Assert.Equal(["GET /api/dashboard/hub/stats -", "PUT /api/dashboard/hub/handle u1", "POST /api/accounts/a1/sync u1"], expected);
            Assert.Single(hub.Requests, r => r.request.EndsWith("/api/auth/get-session"));
            Assert.Equal("{}", hub.Requests[^1].body);

            // The session cookie must never reach another host.
            await Assert.ThrowsAsync<ArgumentException>(() => client.SendAsync(HttpMethod.Get, "//evil.example/x"));
            Assert.DoesNotContain(hub.Requests, r => r.request.Contains("evil"));
        }

        [Theory]
        [InlineData("null", HttpStatusCode.OK)]
        [InlineData("{}", HttpStatusCode.Unauthorized)]
        [InlineData("<html>", HttpStatusCode.BadGateway)]
        public async Task Changes_AreNotSent_WhenTheAccountIsUnknown(string answer, HttpStatusCode status) {
            using var temp = TempPluginDir.CreateWithDataManager("install-token");
            var hub = new FakeHub { Answer = r => AsksForAccount(r) ? Json(answer, status) : Json("{}") };
            var client = Client(hub);

            Assert.Equal(0, (await client.SendAsync(HttpMethod.Put, "hub/handle", new { handle = "me" })).Status);
            Assert.Equal(0, (await client.SendAsync(HttpMethod.Delete, "hub/handle")).Status);
            await Assert.ThrowsAsync<HttpRequestException>(async () => {
                await foreach (var _ in client.StreamAsync("hub/ai-chat/stream", new { })) { }
            });
            Assert.DoesNotContain(hub.Requests, r => r.request.Contains("/api/dashboard/"));

            // Reading does not need the account.
            Assert.Equal(200, (await client.SendAsync(HttpMethod.Get, "hub/stats")).Status);
        }

        [Fact]
        public async Task Changes_AreNotSent_AfterAnOptOutDuringTheAccountLookup() {
            using var temp = TempPluginDir.CreateWithDataManager("install-token");
            var hub = new FakeHub {
                Answer = r => {
                    if (AsksForAccount(r)) {
                        GsDataManager.PerformOptOut();
                    }

                    return Json(Account);
                }
            };

            Assert.Equal(0, (await Client(hub).SendAsync(HttpMethod.Put, "hub/tab-activity", new { tab = "home" })).Status);
            Assert.DoesNotContain(hub.Requests, r => r.request.StartsWith("PUT "));
        }

        /// <summary>A server that answers and then says nothing more.</summary>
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
            var hub = new FakeHub { Answer = r => AsksForAccount(r) ? Json(Account) : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(silent) } };
            using var cancel = new CancellationTokenSource();
            var reading = Task.Run(async () => {
                await foreach (var _ in Client(hub).StreamAsync("hub/ai-chat/stream", new { }, cancel.Token)) { }
            });
            await silent.Started.Task;
            cancel.Cancel();
            Assert.Same(reading, await Task.WhenAny(reading, Task.Delay(TimeSpan.FromSeconds(30))));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reading);
        }

        [Fact]
        public async Task Changes_GetANewSession_WhenTheOldOneHasNoAccount() {
            using var temp = TempPluginDir.CreateWithDataManager("install-token");
            var hub = new FakeHub { Answer = r => AsksForAccount(r) ? Json(r.Headers.GetValues("Cookie").Single().EndsWith("s1") ? "null" : Account) : Json("{\"value\":2}") };

            Assert.Equal(2, (await Client(hub).SendAsync(HttpMethod.Put, "hub/handle", new { handle = "me" })).Body.Num("value"));
            Assert.Equal(2, hub.Sessions);
            Assert.Single(hub.Requests, r => r.request.StartsWith("PUT "));
        }

        [Fact]
        public async Task Stream_YieldsEveryEvent() {
            using var temp = TempPluginDir.CreateWithDataManager("install-token");
            var hub = new FakeHub { Answer = r => AsksForAccount(r) ? Json(Account) : Json(": ping\n\ndata: {\"type\":\"start\"}\n\ndata: {\"type\":\"token\",\"token\":\"Hi\"}\n\ndata: [DONE]\n\n") };
            var types = new List<string?>();
            await foreach (var item in Client(hub).StreamAsync("hub/ai-chat/stream", new { message = "x" })) {
                types.Add(item.Str("type"));
            }

            Assert.Equal(["start", "token"], types);

            hub.Answer = r => AsksForAccount(r) ? Json(Account) : Json("{}", (HttpStatusCode)429);
            var ex = await Assert.ThrowsAsync<HubRefusedException>(async () => {
                await foreach (var _ in Client(hub).StreamAsync("hub/ai-chat/stream", new { })) { }
            });
            Assert.Equal((HttpStatusCode)429, ex.StatusCode);
        }
    }
}
