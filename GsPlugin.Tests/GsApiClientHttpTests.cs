using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Models;
using Xunit;

namespace GsPlugin.Tests {
    /// <summary>
    /// Tests that exercise real GsApiClient methods against a mock HTTP handler.
    /// Requires InternalsVisibleTo("GsPlugin.Tests") for the internal constructor.
    /// </summary>
    [Collection("StaticManagerTests")]
    public class GsApiClientHttpTests {
        /// <summary>
        /// A test HttpMessageHandler that returns a preconfigured response.
        /// Captures the last request for assertion.
        /// </summary>
        private class MockHttpHandler : HttpMessageHandler {
            public HttpStatusCode StatusCode { get; set; } = HttpStatusCode.OK;
            public string ResponseBody { get; set; } = "{}";
            public HttpRequestMessage LastRequest { get; private set; }
            public string LastRequestBody { get; private set; }
            public int CallCount { get; private set; }
            public Func<int, HttpResponseMessage> ResponseFactory { get; set; }

            protected override async Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request, CancellationToken cancellationToken) {
                LastRequest = request;
                CallCount++;
                if (request.Content != null) {
                    LastRequestBody = await request.Content.ReadAsStringAsync();
                }
                return ResponseFactory?.Invoke(CallCount) ?? new HttpResponseMessage(StatusCode) {
                    Content = new StringContent(ResponseBody, System.Text.Encoding.UTF8, "application/json")
                };
            }
        }

        [Theory]
        [InlineData(HttpStatusCode.NotFound, "{\"success\":false,\"code\":\"QUEUE_JOB_NOT_FOUND\"}", true)]
        // A 404 without the code does not confirm that the job is gone.
        [InlineData(HttpStatusCode.NotFound, "{\"success\":false,\"error\":\"Queue item not found\"}", false)]
        [InlineData(HttpStatusCode.NotFound, "<html>not found</html>", false)]
        [InlineData(HttpStatusCode.NotFound, "", false)]
        [InlineData(HttpStatusCode.ServiceUnavailable, "{\"success\":false,\"code\":\"QUEUE_LOOKUP_UNAVAILABLE\"}", false)]
        public async Task GetQueueStatus_TreatsOnlyAConfirmedMissingJobAsGone(HttpStatusCode status, string body, bool missing) {
            var handler = new MockHttpHandler { StatusCode = status, ResponseBody = body };
            var client = new GsApiClient(new HttpClient(handler));

            var result = await client.GetQueueStatus("job-1");

            if (missing) {
                Assert.True(result.JobNotFound);
            }
            else {
                Assert.Null(result);
            }
        }

        [Fact]
        public async Task SyncDiff_RefusedByOpenCircuit_ReportsNotSent() {
            using (TempPluginDir.CreateWithDataManager("test-token")) {
                var handler = new MockHttpHandler { StatusCode = HttpStatusCode.InternalServerError };
                var breaker = new GsCircuitBreaker(failureThreshold: 1, timeout: TimeSpan.FromMinutes(2));
                var client = new GsApiClient(new HttpClient(handler), breaker);

                // A request that went out and failed may have been admitted, so it is not "not sent".
                Assert.Null(await client.SyncLibraryDiff(new LibraryDiffSyncReq { user_id = "user-1" }));
                Assert.Equal(GsCircuitBreaker.CircuitState.Open, breaker.State);
                var calls = handler.CallCount;

                var library = await client.SyncLibraryDiff(new LibraryDiffSyncReq { user_id = "user-1" });
                var achievements = await client.SyncAchievementsDiff(new AchievementsDiffSyncReq { user_id = "user-1" });

                Assert.True(library.NotSent);
                Assert.True(achievements.NotSent);
                Assert.Equal(calls, handler.CallCount);
            }
        }

        // --- StartGameSession Tests ---

        [Fact]
        public async Task StartGameSession_NullInput_ReturnsNull() {
            var handler = new MockHttpHandler();
            var client = new GsApiClient(new HttpClient(handler));

            var result = await client.StartGameSession(null);

            Assert.Null(result);
            Assert.Equal(0, handler.CallCount);
        }

        [Fact]
        public async Task StartGameSession_Successful_ReturnsSessionId() {
            using (var temp = TempPluginDir.CreateWithDataManager("test-token-abc")) {
                var sessionId = Guid.NewGuid().ToString();
                var handler = new MockHttpHandler {
                    ResponseBody = JsonSerializer.Serialize(new {
                        status = "success",
                        data = new {
                            session_id = sessionId
                        },
                        message = "Scrobble started successfully"
                    })
                };
                var client = new GsApiClient(new HttpClient(handler));

                var result = await client.StartGameSession(new ScrobbleStartReq {
                    user_id = "user-1",
                    game_name = "Test Game",
                    game_id = "game-1",
                    plugin_id = "plugin-1"
                });

                Assert.NotNull(result);
                Assert.Equal(sessionId, result.session_id);
                Assert.True(handler.CallCount > 0);
            }
        }

        [Fact]
        public async Task StartGameSession_ServerError_ReturnsNull() {
            using (var temp = TempPluginDir.CreateWithDataManager("test-token")) {
                var handler = new MockHttpHandler {
                    StatusCode = HttpStatusCode.InternalServerError,
                    ResponseBody = "{\"error\":\"internal\"}"
                };
                var client = new GsApiClient(new HttpClient(handler));

                var result = await client.StartGameSession(new ScrobbleStartReq {
                    user_id = "user-1",
                    game_name = "Test",
                    game_id = "g1",
                    plugin_id = "p1"
                });

                Assert.Null(result);
                // Transient 5xx stays retryable (initial + 2 retries).
                Assert.Equal(3, handler.CallCount);
            }
        }

        [Fact]
        public async Task StartGameSession_PermanentFailEnvelope_DoesNotRetry() {
            using (var temp = TempPluginDir.CreateWithDataManager("test-token")) {
                var handler = new MockHttpHandler {
                    StatusCode = HttpStatusCode.BadRequest,
                    ResponseBody = JsonSerializer.Serialize(new {
                        status = "fail",
                        code = "UNSUPPORTED_PLUGIN",
                        message = "plugin not allowed"
                    })
                };
                var client = new GsApiClient(new HttpClient(handler));

                var result = await client.StartGameSession(new ScrobbleStartReq {
                    user_id = "user-1",
                    game_name = "Test",
                    game_id = "g1",
                    plugin_id = "p1"
                });

                Assert.Null(result);
                Assert.Equal(1, handler.CallCount);
            }
        }

        [Fact]
        public async Task StartGameSession_TypedErrorEnvelope_DoesNotRetry() {
            using (var temp = TempPluginDir.CreateWithDataManager("test-token")) {
                var handler = new MockHttpHandler {
                    ResponseBody = JsonSerializer.Serialize(new {
                        status = "error",
                        code = "INTERNAL",
                        message = "start failed"
                    })
                };
                var client = new GsApiClient(new HttpClient(handler));

                var result = await client.StartGameSession(new ScrobbleStartReq {
                    user_id = "user-1",
                    game_name = "Test",
                    game_id = "g1",
                    plugin_id = "p1"
                });

                Assert.Null(result);
                Assert.Equal(1, handler.CallCount);
            }
        }

        [Fact]
        public async Task StartGameSession_OptedOut403_ParsesEnvelopeWithoutRetryOrOpeningCircuit() {
            using (var temp = TempPluginDir.CreateWithDataManager("test-token")) {
                var handler = new MockHttpHandler {
                    StatusCode = HttpStatusCode.Forbidden,
                    ResponseBody = JsonSerializer.Serialize(new {
                        status = "fail",
                        code = "OPTED_OUT",
                        message = "This account has been opted out. Data collection is disabled."
                    })
                };
                var breaker = new GsCircuitBreaker(failureThreshold: 1);
                var client = new GsApiClient(new HttpClient(handler), breaker);

                var result = await client.StartGameSession(new ScrobbleStartReq {
                    user_id = "user-1",
                    game_name = "Test",
                    game_id = "g1",
                    plugin_id = "p1"
                });

                Assert.Null(result);
                Assert.Equal(1, handler.CallCount);
                Assert.Equal(GsCircuitBreaker.CircuitState.Closed, breaker.State);
            }
        }

        [Fact]
        public async Task FinishGameSession_OptedOut403_DoesNotRetryAndDoesNotOpenCircuit() {
            using (var temp = TempPluginDir.CreateWithDataManager("test-token")) {
                var handler = new MockHttpHandler {
                    StatusCode = HttpStatusCode.Forbidden,
                    ResponseBody = JsonSerializer.Serialize(new {
                        status = "fail",
                        code = "OPTED_OUT",
                        message = "This account has been opted out. Data collection is disabled."
                    })
                };
                var breaker = new GsCircuitBreaker(failureThreshold: 1);
                var client = new GsApiClient(new HttpClient(handler), breaker);

                var result = await client.FinishGameSession(new ScrobbleFinishReq {
                    user_id = "user-1",
                    game_name = "Test",
                    game_id = "g1",
                    plugin_id = "p1",
                    session_id = Guid.NewGuid().ToString(),
                    started_at = "2026-01-01T00:00:00Z",
                    finished_at = "2026-01-01T00:05:00Z"
                });

                Assert.NotNull(result);
                Assert.Equal(1, handler.CallCount);
                Assert.Equal(GsCircuitBreaker.CircuitState.Closed, breaker.State);
            }
        }

        [Fact]
        public async Task FinishGameSession_UnparsedPermanent403_DoesNotRetryAndDoesNotOpenCircuit() {
            using (var temp = TempPluginDir.CreateWithDataManager("test-token")) {
                var handler = new MockHttpHandler {
                    StatusCode = HttpStatusCode.Forbidden,
                    ResponseBody = "<html>forbidden</html>"
                };
                var breaker = new GsCircuitBreaker(failureThreshold: 1);
                var client = new GsApiClient(new HttpClient(handler), breaker);

                var result = await client.FinishGameSession(new ScrobbleFinishReq {
                    user_id = "user-1",
                    game_name = "Test",
                    game_id = "g1",
                    plugin_id = "p1",
                    session_id = Guid.NewGuid().ToString(),
                    started_at = "2026-01-01T00:00:00Z",
                    finished_at = "2026-01-01T00:05:00Z"
                });

                Assert.Null(result);
                Assert.Equal(1, handler.CallCount);
                Assert.Equal(GsCircuitBreaker.CircuitState.Closed, breaker.State);
            }
        }

        [Fact]
        public async Task StartGameSession_OpenCircuit_SkipsHttp() {
            using (var temp = TempPluginDir.CreateWithDataManager("test-token")) {
                var handler = new MockHttpHandler {
                    StatusCode = HttpStatusCode.InternalServerError,
                    ResponseBody = "{\"error\":\"internal\"}"
                };
                var breaker = new GsCircuitBreaker(
                    failureThreshold: 1, timeout: TimeSpan.FromMinutes(2));
                var client = new GsApiClient(new HttpClient(handler), breaker);

                Assert.Null(await client.StartGameSession(new ScrobbleStartReq {
                    user_id = "user-1",
                    game_name = "Test",
                    game_id = "g1",
                    plugin_id = "p1"
                }));
                var callsAfterFirst = handler.CallCount;
                Assert.True(callsAfterFirst >= 1);
                Assert.Equal(GsCircuitBreaker.CircuitState.Open, breaker.State);

                Assert.Null(await client.StartGameSession(new ScrobbleStartReq {
                    user_id = "user-1",
                    game_name = "Another Game",
                    game_id = "g2",
                    plugin_id = "p1"
                }));
                Assert.Equal(callsAfterFirst, handler.CallCount);
            }
        }

        // --- FinishGameSession Tests ---

        [Fact]
        public async Task FinishGameSession_NullSessionId_ProceedsWithNameBasedMatching() {
            using (var temp = TempPluginDir.CreateWithDataManager("test-token-abc")) {
                var handler = new MockHttpHandler {
                    ResponseBody = JsonSerializer.Serialize(new {
                        status = "success",
                        data = new { duration_seconds = 120 },
                        message = "Scrobble finished successfully"
                    })
                };
                var client = new GsApiClient(new HttpClient(handler));

                var result = await client.FinishGameSession(new ScrobbleFinishReq {
                    user_id = "user-1",
                    game_name = "Test Game",
                    session_id = null
                });

                // Null session_id is allowed when the game name is sent.
                Assert.NotNull(result);
                Assert.True(handler.CallCount > 0);
                Assert.Contains("\"game_name\":\"Test Game\"", handler.LastRequestBody ?? "");
                Assert.DoesNotContain("\"session_id\"", handler.LastRequestBody ?? "");
            }
        }

        [Fact]
        public async Task FinishGameSession_NonUuidSessionId_ClearsToNull() {
            using (var temp = TempPluginDir.CreateWithDataManager("test-token-abc")) {
                var handler = new MockHttpHandler {
                    ResponseBody = JsonSerializer.Serialize(new {
                        status = "success",
                        data = new { duration_seconds = 60 },
                        message = "Scrobble finished successfully"
                    }),
                };
                var client = new GsApiClient(new HttpClient(handler));

                var req = new ScrobbleFinishReq {
                    user_id = "user-1",
                    game_name = "Test Game",
                    session_id = "queued"
                };
                var result = await client.FinishGameSession(req);

                // Non-UUID "queued" is cleared to null on the cloned send payload, not on the caller's object
                Assert.NotNull(result);
                Assert.Equal("queued", req.session_id); // original object must not be mutated
                Assert.True(handler.CallCount > 0);
                Assert.Contains("\"game_name\":\"Test Game\"", handler.LastRequestBody ?? "");
                Assert.DoesNotContain("\"session_id\"", handler.LastRequestBody ?? ""); // null fields are omitted
            }
        }

        [Fact]
        public async Task FinishGameSession_NoSessionIdOrGameName_SendsWhenItCarriesAStartInstant() {
            using (var temp = TempPluginDir.CreateWithDataManager("test-token-abc")) {
                var handler = new MockHttpHandler {
                    ResponseBody = JsonSerializer.Serialize(new {
                        status = "success",
                        data = new { duration_seconds = 3600 },
                        message = "Session recorded from finish event (start never received)"
                    })
                };
                var client = new GsApiClient(new HttpClient(handler));

                // The application-stopped payload: no game_name and no session_id.
                // started_at plus game_id identifies the session exactly.
                var result = await client.FinishGameSession(new ScrobbleFinishReq {
                    user_id = "user-1",
                    game_id = "game-guid-1",
                    started_at = "2026-01-01T10:00:00+02:00",
                    finished_at = "2026-01-01T11:00:00+02:00"
                });

                Assert.NotNull(result);
                Assert.True(handler.CallCount > 0);
                // Asserted on the decoded value, not the raw text: System.Text.Json
                // escapes the offset's plus sign.
                var sent = JsonSerializer.Deserialize<ScrobbleFinishReq>(handler.LastRequestBody ?? "{}");
                Assert.Equal("2026-01-01T10:00:00+02:00", sent.started_at);
            }
        }

        [Fact]
        public async Task FinishGameSession_NoSessionIdGameNameOrStartInstant_Aborts() {
            using (var temp = TempPluginDir.CreateWithDataManager("test-token-abc")) {
                var handler = new MockHttpHandler();
                var client = new GsApiClient(new HttpClient(handler));

                var result = await client.FinishGameSession(new ScrobbleFinishReq {
                    user_id = "user-1",
                    game_id = "game-guid-1",
                    finished_at = "2026-01-01T11:00:00+02:00"
                });

                // Nothing identifies the session, so nothing may be sent.
                Assert.Null(result);
                Assert.Equal(0, handler.CallCount);
            }
        }

        // --- RegisterInstallToken Tests ---

        [Fact]
        public async Task RegisterInstallToken_NullInstallId_ReturnsNull() {
            var handler = new MockHttpHandler();
            var client = new GsApiClient(new HttpClient(handler));

            var result = await client.RegisterInstallToken(null);

            Assert.Null(result);
            Assert.Equal(0, handler.CallCount);
        }

        [Fact]
        public async Task RegisterInstallToken_SuccessResponse_ReturnsToken() {
            var handler = new MockHttpHandler {
                ResponseBody = JsonSerializer.Serialize(new {
                    success = true,
                    token = "new-install-token-hex"
                })
            };
            var client = new GsApiClient(new HttpClient(handler));

            var result = await client.RegisterInstallToken("install-uuid-123");

            Assert.NotNull(result);
            Assert.True(result.success);
            Assert.Equal("new-install-token-hex", result.token);
        }

        [Fact]
        public async Task RegisterInstallToken_ConflictResponse_ReturnsErrorCode() {
            var handler = new MockHttpHandler {
                StatusCode = HttpStatusCode.Conflict,
                ResponseBody = JsonSerializer.Serialize(new {
                    success = false,
                    error_code = "PLAYNITE_TOKEN_ALREADY_REGISTERED",
                    error = "Token already registered"
                })
            };
            var client = new GsApiClient(new HttpClient(handler));

            var result = await client.RegisterInstallToken("install-uuid-123");

            Assert.NotNull(result);
            Assert.False(result.success);
            Assert.Equal("PLAYNITE_TOKEN_ALREADY_REGISTERED", result.error_code);
        }

        [Fact]
        public async Task RegisterInstallToken_MalformedJson_ReturnsFallback() {
            var handler = new MockHttpHandler {
                ResponseBody = "not json at all {{"
            };
            var client = new GsApiClient(new HttpClient(handler));

            var result = await client.RegisterInstallToken("install-uuid-123");

            Assert.NotNull(result);
            Assert.False(result.success);
        }

        // --- GetDashboardToken Tests ---

        [Fact]
        public async Task GetDashboardToken_NoInstallToken_ReturnsNull() {
            using (var temp = TempPluginDir.CreateWithDataManager()) { // no token
                var handler = new MockHttpHandler();
                var client = new GsApiClient(new HttpClient(handler));

                var result = await client.GetDashboardToken();

                Assert.Null(result);
                Assert.Equal(0, handler.CallCount);
            }
        }

        [Fact]
        public async Task GetDashboardToken_WithToken_ReturnsToken() {
            using (var temp = TempPluginDir.CreateWithDataManager("valid-install-token")) {
                var handler = new MockHttpHandler {
                    ResponseBody = JsonSerializer.Serialize(new {
                        success = true,
                        token = "short-lived-dashboard-token",
                        expires_in = 600
                    })
                };
                var client = new GsApiClient(new HttpClient(handler));

                var result = await client.GetDashboardToken();

                Assert.Equal("short-lived-dashboard-token", result);
                Assert.Contains("x-playnite-token", handler.LastRequest.Headers.ToString());
            }
        }

        // --- RequestDeleteMyData Tests ---

        [Fact]
        public async Task RequestDeleteMyData_NoInstallToken_ReturnsNull() {
            using (var temp = TempPluginDir.CreateWithDataManager()) { // no token
                var handler = new MockHttpHandler();
                var client = new GsApiClient(new HttpClient(handler));

                var result = await client.RequestDeleteMyData(new DeleteDataReq());

                Assert.Null(result);
                Assert.Equal(0, handler.CallCount);
            }
        }

        [Fact]
        public async Task RequestDeleteMyData_RateLimited_ReturnsFlaggedResult() {
            using (var temp = TempPluginDir.CreateWithDataManager("valid-token")) {
                var handler = new MockHttpHandler {
                    StatusCode = (HttpStatusCode)429
                };
                var client = new GsApiClient(new HttpClient(handler));

                var result = await client.RequestDeleteMyData(new DeleteDataReq());

                Assert.NotNull(result);
                Assert.False(result.success);
                Assert.True(result.rateLimited);
            }
        }

        [Fact]
        public async Task RequestDeleteMyData_Forbidden_ReturnsAlreadyOptedOut() {
            using (var temp = TempPluginDir.CreateWithDataManager("valid-token")) {
                var handler = new MockHttpHandler {
                    StatusCode = HttpStatusCode.Forbidden
                };
                var client = new GsApiClient(new HttpClient(handler));

                var result = await client.RequestDeleteMyData(new DeleteDataReq());

                Assert.NotNull(result);
                Assert.False(result.success);
                Assert.True(result.alreadyOptedOut);
                Assert.False(result.authFailed);
            }
        }

        [Fact]
        public async Task RequestDeleteMyData_Unauthorized_ReturnsAuthFailed() {
            using (var temp = TempPluginDir.CreateWithDataManager("valid-token")) {
                var handler = new MockHttpHandler {
                    StatusCode = HttpStatusCode.Unauthorized
                };
                var client = new GsApiClient(new HttpClient(handler));

                var result = await client.RequestDeleteMyData(new DeleteDataReq());

                Assert.NotNull(result);
                Assert.False(result.success);
                Assert.True(result.authFailed);
                Assert.False(result.alreadyOptedOut);
            }
        }

        // --- UnlinkAccount Tests ---

        [Theory]
        [InlineData(HttpStatusCode.OK, "{\"success\":true}", true)]
        [InlineData(HttpStatusCode.NotFound, "{\"success\":false}", true)]
        [InlineData(HttpStatusCode.Unauthorized, "{\"success\":false}", false)]
        public async Task RequestOptIn_SendsTheTokenFromBeforeTheOptOut_Once(HttpStatusCode status, string body, bool success) {
            using (TempPluginDir.CreateWithDataManager("old-token")) {
                GsDataManager.PerformOptOut();
                var handler = new MockHttpHandler { StatusCode = status, ResponseBody = body };

                var result = await new GsApiClient(new HttpClient(handler)).RequestOptIn(new OptInReq());

                Assert.Equal(success, result.success);
                Assert.Equal("old-token", Assert.Single(handler.LastRequest.Headers.GetValues("x-playnite-token")));
                Assert.DoesNotContain("old-token", handler.LastRequestBody);
                Assert.Equal(1, handler.CallCount);
            }
        }

        [Fact]
        public async Task RequestOptIn_WithoutAKeptToken_SendsNoTokenHeader() {
            using (TempPluginDir.CreateWithDataManager()) {
                GsDataManager.PerformOptOut();
                var handler = new MockHttpHandler { ResponseBody = "{\"success\":true}" };

                Assert.True((await new GsApiClient(new HttpClient(handler)).RequestOptIn(new OptInReq())).success);

                Assert.False(handler.LastRequest.Headers.Contains("x-playnite-token"));
            }
        }

        [Fact]
        public async Task KeptOptInToken_IsNotSentWithAnyOtherRequest() {
            using (TempPluginDir.CreateWithDataManager("old-token")) {
                GsDataManager.PerformOptOut();
                var handler = new MockHttpHandler();
                var client = new GsApiClient(new HttpClient(handler));

                Assert.Null(await client.GetDashboardToken());
                Assert.Null(await client.UnlinkAccount());
                Assert.Equal(0, handler.CallCount);
                await client.RegisterInstallToken(GsDataManager.Data.InstallID);
                Assert.False(handler.LastRequest.Headers.Contains("x-playnite-token"));
                await client.StartGameSession(new ScrobbleStartReq { user_id = "u1", game_name = "Game" });
                Assert.False(handler.LastRequest.Headers.Contains("x-playnite-token"));
            }
        }

        [Fact]
        public async Task UnlinkAccount_NoInstallToken_ReturnsNull() {
            using (var temp = TempPluginDir.CreateWithDataManager()) { // no token
                var handler = new MockHttpHandler();
                var client = new GsApiClient(new HttpClient(handler));

                var result = await client.UnlinkAccount();

                Assert.Null(result);
                Assert.Equal(0, handler.CallCount);
            }
        }

        [Fact]
        public async Task UnlinkAccount_WithToken_ReturnsSuccessAndAttachesHeader() {
            using (var temp = TempPluginDir.CreateWithDataManager("valid-token")) {
                var handler = new MockHttpHandler {
                    ResponseBody = JsonSerializer.Serialize(new {
                        success = true
                    })
                };
                var client = new GsApiClient(new HttpClient(handler));

                var result = await client.UnlinkAccount();

                Assert.NotNull(result);
                Assert.True(result.success);
                Assert.NotNull(handler.LastRequest);
                Assert.Equal(HttpMethod.Post, handler.LastRequest.Method);
                Assert.True(handler.LastRequest.Headers.Contains("x-playnite-token"));
                Assert.Equal("{}", handler.LastRequestBody);
            }
        }

        [Fact]
        public async Task UnlinkAccount_ServerError_PreservesErrorMessage() {
            using (var temp = TempPluginDir.CreateWithDataManager("valid-token")) {
                var handler = new MockHttpHandler {
                    StatusCode = HttpStatusCode.BadRequest,
                    ResponseBody = JsonSerializer.Serialize(new {
                        success = false,
                        error = "Already disconnected"
                    })
                };
                var client = new GsApiClient(new HttpClient(handler));

                var result = await client.UnlinkAccount();

                Assert.NotNull(result);
                Assert.False(result.success);
                Assert.Equal("Already disconnected", result.error);
            }
        }

        // --- GetNotifications Tests ---

        [Fact]
        public async Task GetNotifications_NoInstallToken_ReturnsNull() {
            using (var temp = TempPluginDir.CreateWithDataManager()) { // no token
                var handler = new MockHttpHandler();
                var client = new GsApiClient(new HttpClient(handler));

                var result = await client.GetNotifications();

                Assert.Null(result);
                Assert.Equal(0, handler.CallCount);
            }
        }

        [Fact]
        public async Task GetNotifications_WithToken_ReturnsNotifications() {
            using (var temp = TempPluginDir.CreateWithDataManager("valid-token")) {
                var handler = new MockHttpHandler {
                    ResponseBody = JsonSerializer.Serialize(new {
                        success = true,
                        notifications = new[] {
                            new { id = "n1", title = "Hello", message = "World", notification_type = "info" }
                        }
                    })
                };
                var client = new GsApiClient(new HttpClient(handler));

                var result = await client.GetNotifications();

                Assert.NotNull(result);
                Assert.True(result.success);
                Assert.Single(result.notifications);
                Assert.Equal("n1", result.notifications[0].id);
            }
        }

        // --- FlushPendingScrobblesAsync Tests ---

        [Fact]
        public async Task FlushPendingScrobblesAsync_EmptyQueue_DoesNothing() {
            using (var temp = TempPluginDir.CreateWithDataManager("valid-token")) {
                var handler = new MockHttpHandler();
                var client = new GsApiClient(new HttpClient(handler));

                await client.FlushPendingScrobblesAsync();

                Assert.Equal(0, handler.CallCount);
            }
        }

        [Fact]
        public async Task FlushPendingScrobblesAsync_WithPendingItems_SendsAndRemoves() {
            using (var temp = TempPluginDir.CreateWithDataManager("valid-token")) {
                GsDataManager.EnqueuePendingScrobble(new PendingScrobble {
                    Type = "start",
                    StartData = new ScrobbleStartReq {
                        user_id = "u1",
                        game_name = "Game",
                        game_id = "g1",
                        plugin_id = "p1"
                    },
                    QueuedAt = DateTime.UtcNow
                });

                var handler = new MockHttpHandler {
                    ResponseBody = JsonSerializer.Serialize(new {
                        success = true,
                        status = "queued",
                        queueId = "q-1"
                    })
                };
                var client = new GsApiClient(new HttpClient(handler));

                await client.FlushPendingScrobblesAsync();

                Assert.True(handler.CallCount > 0);
                Assert.Empty(GsDataManager.PeekPendingScrobbles());
            }
        }

        /// <summary>
        /// After an opt-back-in, tracking stays paused until Playnite restarts. The circuit
        /// breaker's recovery callback calls the flush directly, with no plugin-level gate in
        /// front of it, so the flush has to check the paused state itself; checking only
        /// IsOptedOut let a queued item go out in that window.
        /// </summary>
        [Fact]
        public async Task FlushPendingScrobblesAsync_RestartPendingAfterOptIn_SendsNothing() {
            using (var temp = TempPluginDir.CreateWithDataManager("valid-token")) {
                GsDataManager.PerformOptOut();
                Assert.True(GsDataManager.PerformOptIn());
                Assert.False(GsDataManager.IsOptedOut);
                Assert.True(GsDataManager.IsTrackingPaused);

                GsDataManager.EnqueuePendingScrobble(new PendingScrobble {
                    Type = "start",
                    StartData = new ScrobbleStartReq {
                        user_id = "u1",
                        game_name = "Game",
                        game_id = "g1",
                        plugin_id = "p1"
                    },
                    QueuedAt = DateTime.UtcNow
                });

                var handler = new MockHttpHandler {
                    ResponseBody = JsonSerializer.Serialize(new {
                        success = true,
                        status = "queued",
                        queueId = "q-1"
                    })
                };
                var client = new GsApiClient(new HttpClient(handler));

                await client.FlushPendingScrobblesAsync();

                Assert.Equal(0, handler.CallCount);
                Assert.Single(GsDataManager.PeekPendingScrobbles());
            }
        }

        [Fact]
        public async Task FlushPendingScrobblesAsync_FailedItem_IncrementsAttempts() {
            using (var temp = TempPluginDir.CreateWithDataManager("valid-token")) {
                GsDataManager.EnqueuePendingScrobble(new PendingScrobble {
                    Type = "start",
                    StartData = new ScrobbleStartReq {
                        user_id = "u1",
                        game_name = "Game",
                        game_id = "g1",
                        plugin_id = "p1"
                    },
                    QueuedAt = DateTime.UtcNow,
                    FlushAttempts = 0
                });

                var handler = new MockHttpHandler {
                    StatusCode = HttpStatusCode.BadRequest,
                    ResponseBody = "{\"status\":\"fail\",\"code\":\"SOMETHING_ELSE\"}"
                };
                var client = new GsApiClient(new HttpClient(handler));

                await client.FlushPendingScrobblesAsync();

                // Item should still be in the queue with incremented FlushAttempts
                var remaining = GsDataManager.PeekPendingScrobbles();
                Assert.Single(remaining);
                Assert.Equal(1, remaining[0].FlushAttempts);
            }
        }

        [Fact]
        public async Task FlushPendingScrobblesAsync_MaxAttempts_DropsItem() {
            using (var temp = TempPluginDir.CreateWithDataManager("valid-token")) {
                GsDataManager.EnqueuePendingScrobble(new PendingScrobble {
                    Type = "start",
                    StartData = new ScrobbleStartReq {
                        user_id = "u1",
                        game_name = "Game",
                        game_id = "g1",
                        plugin_id = "p1"
                    },
                    QueuedAt = DateTime.UtcNow,
                    FlushAttempts = 4 // One more rejection will hit max (5)
                });

                var handler = new MockHttpHandler {
                    StatusCode = HttpStatusCode.BadRequest,
                    ResponseBody = "{\"status\":\"fail\",\"code\":\"SOMETHING_ELSE\"}"
                };
                var client = new GsApiClient(new HttpClient(handler));

                await client.FlushPendingScrobblesAsync();

                // Item should be dropped after reaching max attempts
                Assert.Empty(GsDataManager.PeekPendingScrobbles());
            }
        }

        [Fact]
        public async Task FlushPendingScrobblesAsync_InvalidRequest_DropsTheSessionAtOnce() {
            using (TempPluginDir.CreateWithDataManager("valid-token")) {
                EnqueueSession("bad");
                EnqueueSession("good");
                MockHttpHandler handler = null;
                handler = new MockHttpHandler {
                    ResponseFactory = _ => handler.LastRequestBody.Contains("\"bad\"")
                        ? new HttpResponseMessage(HttpStatusCode.BadRequest) {
                            Content = new StringContent("{\"status\":\"fail\",\"code\":\"INVALID_REQUEST\"}")
                        }
                        : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("") }
                };
                var client = new GsApiClient(new HttpClient(handler), CreateInstantBreaker());

                // The finish can stand on its own, so it gets its own try after the start.
                await client.FlushPendingScrobblesAsync();
                await client.FlushPendingScrobblesAsync();

                Assert.All(GsDataManager.PeekPendingScrobbles(), p => Assert.Equal("good|p1", GsDataManager.GameKeyOf(p)));
                Assert.Equal(2, GsDataManager.PeekPendingScrobbles().Count);
            }
        }

        private static GsCircuitBreaker CreateInstantBreaker() =>
            new GsCircuitBreaker(failureThreshold: 1, timeout: TimeSpan.Zero, retryDelay: TimeSpan.Zero);

        private static void EnqueueSession(string gameId) {
            const string startedAt = "2026-01-01T10:00:00+00:00";
            GsDataManager.EnqueuePendingScrobble(new PendingScrobble {
                Type = "start",
                StartData = new ScrobbleStartReq {
                    game_id = gameId,
                    plugin_id = "p1",
                    game_name = gameId,
                    started_at = startedAt
                }
            });
            GsDataManager.EnqueuePendingScrobble(new PendingScrobble {
                Type = "finish",
                FinishData = new ScrobbleFinishReq {
                    game_id = gameId,
                    plugin_id = "p1",
                    game_name = gameId,
                    started_at = startedAt,
                    finished_at = "2026-01-01T11:00:00+00:00"
                }
            });
        }

        [Fact]
        public async Task FlushPendingScrobblesAsync_LongOffline_KeepsSessionAndSendsItOnce() {
            using (TempPluginDir.CreateWithDataManager("valid-token")) {
                EnqueueSession("game-1");
                var sessionId = Guid.NewGuid().ToString();
                var online = false;
                var sent = new List<string>();
                MockHttpHandler handler = null;
                handler = new MockHttpHandler {
                    ResponseFactory = _ => {
                        if (!online) throw new HttpRequestException("offline");
                        sent.Add(handler.LastRequest.RequestUri.AbsolutePath);
                        return new HttpResponseMessage(HttpStatusCode.OK) {
                            Content = new StringContent(
                                "{\"status\":\"success\",\"data\":{\"session_id\":\"" + sessionId + "\"}}",
                                System.Text.Encoding.UTF8, "application/json")
                        };
                    }
                };
                var client = new GsApiClient(new HttpClient(handler), CreateInstantBreaker());

                // Twenty passes are 100 minutes of the five-minute timer.
                for (var i = 0; i < 20; i++) {
                    await client.FlushPendingScrobblesAsync();
                }

                Assert.True(handler.CallCount >= 20);
                Assert.Equal(2, GsDataManager.PeekPendingScrobbles().Count);
                Assert.All(GsDataManager.PeekPendingScrobbles(), p => Assert.Equal(0, p.FlushAttempts));
                Assert.Equal(0, GsDataManager.Data.DroppedScrobbleCount);

                online = true;
                await client.FlushPendingScrobblesAsync();
                await client.FlushPendingScrobblesAsync();

                Assert.Equal(new[] {
                    "/api/playnite/v3/scrobble/start", "/api/playnite/v3/scrobble/finish"
                }, sent);
                Assert.Empty(GsDataManager.PeekPendingScrobbles());
            }
        }

        [Theory]
        [InlineData(HttpStatusCode.InternalServerError, "{\"status\":\"error\",\"code\":\"INTERNAL_ERROR\"}")]
        [InlineData(HttpStatusCode.BadGateway, "<html>bad gateway</html>")]
        [InlineData((HttpStatusCode)429, "{\"status\":\"fail\",\"code\":\"RATE_LIMITED\"}")]
        // A proxy, a firewall or a Wi-Fi login page answered, not the API.
        [InlineData(HttpStatusCode.Forbidden, "<html>blocked</html>")]
        [InlineData(HttpStatusCode.OK, "<html>sign in to the Wi-Fi</html>")]
        public async Task FlushPendingScrobblesAsync_OutageAnswers_DoNotCountAsRejections(HttpStatusCode status, string body) {
            using (TempPluginDir.CreateWithDataManager("valid-token")) {
                EnqueueSession("game-1");
                var handler = new MockHttpHandler { StatusCode = status, ResponseBody = body };
                var client = new GsApiClient(new HttpClient(handler), CreateInstantBreaker());

                for (var i = 0; i < 7; i++) {
                    await client.FlushPendingScrobblesAsync();
                }

                Assert.True(handler.CallCount >= 7);
                Assert.Equal(2, GsDataManager.PeekPendingScrobbles().Count);
                Assert.Equal(0, GsDataManager.Data.DroppedScrobbleCount);
            }
        }

        [Fact]
        public async Task FlushPendingScrobblesAsync_RateLimitedFinish_StaysQueued() {
            using (TempPluginDir.CreateWithDataManager("valid-token")) {
                GsDataManager.EnqueuePendingScrobble(new PendingScrobble {
                    Type = "finish",
                    FinishData = new ScrobbleFinishReq {
                        game_id = "game-1",
                        plugin_id = "p1",
                        game_name = "Game",
                        started_at = "2026-01-01T10:00:00+00:00",
                        finished_at = "2026-01-01T11:00:00+00:00"
                    }
                });
                var handler = new MockHttpHandler {
                    StatusCode = (HttpStatusCode)429,
                    ResponseBody = "{\"status\":\"fail\",\"code\":\"RATE_LIMITED\"}"
                };
                var client = new GsApiClient(new HttpClient(handler), CreateInstantBreaker());

                await client.FlushPendingScrobblesAsync();

                Assert.Equal(0, Assert.Single(GsDataManager.PeekPendingScrobbles()).FlushAttempts);
            }
        }

        [Fact]
        public async Task FlushPendingScrobblesAsync_FailingGameDoesNotHoldBackOtherGames() {
            using (TempPluginDir.CreateWithDataManager("valid-token")) {
                EnqueueSession("game-1");
                EnqueueSession("game-2");
                EnqueueSession("game-3");
                MockHttpHandler handler = null;
                handler = new MockHttpHandler {
                    ResponseFactory = _ => {
                        var failing = !handler.LastRequestBody.Contains("game-3");
                        return new HttpResponseMessage(failing ? HttpStatusCode.InternalServerError : HttpStatusCode.OK) {
                            Content = new StringContent(
                                failing ? "{\"status\":\"error\"}" : "{\"status\":\"success\",\"data\":{}}",
                                System.Text.Encoding.UTF8, "application/json")
                        };
                    }
                };
                var cooldown = TimeSpan.FromMilliseconds(500);
                var client = new GsApiClient(new HttpClient(handler),
                    new GsCircuitBreaker(failureThreshold: 1, timeout: cooldown));

                // The first failure opens the circuit and ends the pass, so the third game gets
                // its turn only because the two that failed no longer go first.
                await client.FlushPendingScrobblesAsync();
                Assert.Equal(6, GsDataManager.PeekPendingScrobbles().Count);
                for (var i = 0; i < 2; i++) {
                    await Task.Delay(cooldown + cooldown);
                    await client.FlushPendingScrobblesAsync();
                }

                var pending = GsDataManager.PeekPendingScrobbles();
                Assert.Equal(new[] { "start", "finish", "start", "finish" }, pending.Select(p => p.Type));
                Assert.DoesNotContain(pending, p => (p.StartData?.game_id ?? p.FinishData.game_id) == "game-3");
            }
        }

        [Fact]
        public async Task FlushPendingScrobblesAsync_QueueClearedDuringSend_SendsNothingMore() {
            using (TempPluginDir.CreateWithDataManager("valid-token")) {
                EnqueueSession("game-1");
                EnqueueSession("game-2");
                var handler = new MockHttpHandler {
                    ResponseFactory = _ => {
                        // What unlinking does to the queue while the first send is on its way.
                        GsDataManager.MutateAndSave(d => d.PendingScrobbles.Clear());
                        return new HttpResponseMessage(HttpStatusCode.Forbidden) {
                            Content = new StringContent("<html></html>", System.Text.Encoding.UTF8, "text/html")
                        };
                    }
                };

                await new GsApiClient(new HttpClient(handler)).FlushPendingScrobblesAsync();

                Assert.Equal(1, handler.CallCount);
            }
        }

        [Fact]
        public async Task FlushPendingScrobblesAsync_InvalidType_DropsItem() {
            using (var temp = TempPluginDir.CreateWithDataManager("valid-token")) {
                GsDataManager.EnqueuePendingScrobble(new PendingScrobble {
                    Type = "unknown",
                    QueuedAt = DateTime.UtcNow
                });

                var handler = new MockHttpHandler();
                var client = new GsApiClient(new HttpClient(handler));

                await client.FlushPendingScrobblesAsync();

                Assert.Empty(GsDataManager.PeekPendingScrobbles());
                Assert.Equal(0, handler.CallCount); // No HTTP call for invalid type
            }
        }

        // --- PostJsonAsync gzip behavior ---

        [Fact]
        public async Task FlushPendingScrobblesAsync_OpenCooldownPreservesAttempts() {
            using (var temp = TempPluginDir.CreateWithDataManager("valid-token")) {
                var pending = new PendingScrobble {
                    Type = "start",
                    StartData = new ScrobbleStartReq { game_id = "game-1", game_name = "Game" },
                    FlushAttempts = 4
                };
                GsDataManager.EnqueuePendingScrobble(pending);
                var breaker = new GsCircuitBreaker(failureThreshold: 1, timeout: TimeSpan.FromHours(1));
                await breaker.ExecuteAsync(() => Task.FromResult(false), maxRetries: 0, isFailure: r => !r);
                var handler = new MockHttpHandler();
                var client = new GsApiClient(new HttpClient(handler), breaker);

                await client.FlushPendingScrobblesAsync();

                Assert.Equal(0, handler.CallCount);
                Assert.Equal(4, Assert.Single(GsDataManager.PeekPendingScrobbles()).FlushAttempts);
            }
        }

        [Fact]
        public async Task FlushPendingScrobblesAsync_ExpiredOpenCircuitProbesWithoutOtherCalls() {
            using (var temp = TempPluginDir.CreateWithDataManager("valid-token")) {
                GsDataManager.EnqueuePendingScrobble(new PendingScrobble {
                    Type = "start",
                    StartData = new ScrobbleStartReq { game_id = "game-1", game_name = "Game" },
                    FlushAttempts = 4
                });
                var breaker = new GsCircuitBreaker(failureThreshold: 1, timeout: TimeSpan.Zero);
                await breaker.ExecuteAsync(() => Task.FromResult(false), maxRetries: 0, isFailure: r => !r);
                Assert.Equal(GsCircuitBreaker.CircuitState.Open, breaker.State);
                var handler = new MockHttpHandler { ResponseBody = "{\"status\":\"success\"}" };
                var client = new GsApiClient(new HttpClient(handler), breaker);

                await client.FlushPendingScrobblesAsync();

                Assert.Equal(1, handler.CallCount);
                Assert.Equal(GsCircuitBreaker.CircuitState.Closed, breaker.State);
                Assert.Empty(GsDataManager.PeekPendingScrobbles());
            }
        }

        [Fact]
        public async Task FlushPendingScrobblesAsync_CircuitOpeningDoesNotBurnLaterItemAttempts() {
            using (var temp = TempPluginDir.CreateWithDataManager("valid-token")) {
                for (var i = 0; i < 2; i++) {
                    GsDataManager.EnqueuePendingScrobble(new PendingScrobble {
                        Type = "start",
                        StartData = new ScrobbleStartReq { game_id = "game-" + i, game_name = "Game " + i }
                    });
                }
                var breaker = new GsCircuitBreaker(failureThreshold: 1, timeout: TimeSpan.FromHours(1));
                var handler = new MockHttpHandler { StatusCode = HttpStatusCode.ServiceUnavailable };
                var client = new GsApiClient(new HttpClient(handler), breaker);

                await client.FlushPendingScrobblesAsync();

                var pending = GsDataManager.PeekPendingScrobbles();
                Assert.Equal(1, handler.CallCount);
                Assert.Equal(0, pending[0].FlushAttempts);
                Assert.Equal(0, pending[1].FlushAttempts);
            }
        }

        [Fact]
        public async Task FlushPendingScrobblesAsync_FailedStartCannotBeOvertakenAndRecoveryPairsFinish() {
            using (var temp = TempPluginDir.CreateWithDataManager("valid-token")) {
                var sessionId = Guid.NewGuid().ToString();
                GsDataManager.EnqueuePendingScrobble(new PendingScrobble {
                    Type = "start",
                    StartData = new ScrobbleStartReq { game_id = "game-1", plugin_id = "plugin-1", game_name = "Game" }
                });
                GsDataManager.EnqueuePendingScrobble(new PendingScrobble {
                    Type = "finish",
                    FinishData = new ScrobbleFinishReq { game_id = "game-1", plugin_id = "plugin-1", game_name = "Game" }
                });
                var handler = new MockHttpHandler {
                    ResponseFactory = call => new HttpResponseMessage(HttpStatusCode.OK) {
                        Content = new StringContent(call == 1
                            ? "{\"status\":\"fail\",\"code\":\"TRY_LATER\"}"
                            : call == 2
                                ? "{\"status\":\"success\",\"data\":{\"session_id\":\"" + sessionId + "\"}}"
                                : "{\"status\":\"success\",\"data\":{\"duration_seconds\":30}}",
                            System.Text.Encoding.UTF8, "application/json")
                    }
                };
                var client = new GsApiClient(new HttpClient(handler));

                await client.FlushPendingScrobblesAsync();

                var pending = GsDataManager.PeekPendingScrobbles();
                Assert.Equal(1, handler.CallCount);
                Assert.Equal(2, pending.Count);
                Assert.Equal(1, pending[0].FlushAttempts);
                Assert.Equal(0, pending[1].FlushAttempts);

                await client.FlushPendingScrobblesAsync();

                Assert.Equal(3, handler.CallCount);
                Assert.Contains(sessionId, handler.LastRequestBody);
                Assert.Empty(GsDataManager.PeekPendingScrobbles());
            }
        }

        [Fact]
        public async Task FlushPendingScrobblesAsync_TerminalStartFailureDropsDependentFinishTogether() {
            using (var temp = TempPluginDir.CreateWithDataManager("valid-token")) {
                GsDataManager.EnqueuePendingScrobble(new PendingScrobble {
                    Type = "start",
                    StartData = new ScrobbleStartReq { game_id = "game-1", plugin_id = "plugin-1", game_name = "Game" },
                    FlushAttempts = 4
                });
                GsDataManager.EnqueuePendingScrobble(new PendingScrobble {
                    Type = "finish",
                    FinishData = new ScrobbleFinishReq { game_id = "game-1", plugin_id = "plugin-1", game_name = "Game" }
                });
                var nextStart = new PendingScrobble {
                    Type = "start",
                    StartData = new ScrobbleStartReq { game_id = "game-1", plugin_id = "plugin-1", game_name = "Game" }
                };
                GsDataManager.EnqueuePendingScrobble(nextStart);
                var handler = new MockHttpHandler { ResponseBody = "{\"status\":\"fail\",\"code\":\"REJECTED\"}" };
                var client = new GsApiClient(new HttpClient(handler));

                await client.FlushPendingScrobblesAsync();

                Assert.Equal(1, handler.CallCount);
                Assert.Same(nextStart, Assert.Single(GsDataManager.PeekPendingScrobbles()));
                Assert.Equal(0, nextStart.FlushAttempts);
                Assert.Equal(2, GsDataManager.Data.DroppedScrobbleCount);
            }
        }

        [Fact]
        public async Task FlushPendingScrobblesAsync_RecoveredStartWithoutStopBecomesActiveSession() {
            using (var temp = TempPluginDir.CreateWithDataManager("valid-token")) {
                var sessionId = Guid.NewGuid().ToString();
                GsDataManager.MutateAndSave(d => d.PendingStartGameIds.Add("game-1"));
                GsDataManager.EnqueuePendingScrobble(new PendingScrobble {
                    Type = "start",
                    StartData = new ScrobbleStartReq { game_id = "game-1", plugin_id = "plugin-1", game_name = "Game" }
                });
                var handler = new MockHttpHandler {
                    ResponseBody = "{\"status\":\"success\",\"data\":{\"session_id\":\"" + sessionId + "\"}}"
                };
                var client = new GsApiClient(new HttpClient(handler));

                await client.FlushPendingScrobblesAsync();

                Assert.Empty(GsDataManager.PeekPendingScrobbles());
                Assert.Equal(sessionId, GsDataManager.Data.ActiveSessionsByGameId["game-1"]);
                Assert.DoesNotContain("game-1", GsDataManager.Data.PendingStartGameIds);
            }
        }

        [Theory]
        [InlineData(408)]
        [InlineData(429)]
        [InlineData(500)]
        [InlineData(503)]
        public async Task V4TransientJsonResponse_RetriesAndReturnsRecovery(int status) {
            using (var temp = TempPluginDir.CreateWithDataManager("valid-token")) {
                var handler = new MockHttpHandler {
                    ResponseFactory = call => new HttpResponseMessage(call == 1 ? (HttpStatusCode)status : HttpStatusCode.OK) {
                        Content = new StringContent(call == 1
                            ? "{\"success\":false,\"status\":\"force-full-sync\"}"
                            : "{\"success\":true,\"sync_id\":\"recovered\"}", System.Text.Encoding.UTF8, "application/json")
                    }
                };
                var breaker = new GsCircuitBreaker();
                var client = new GsApiClient(new HttpClient(handler), breaker);

                var result = await client.SyncLibraryFullBegin(new LibraryV4FullSyncBeginReq());

                Assert.True(result.success);
                Assert.Equal("recovered", result.sync_id);
                Assert.Equal(2, handler.CallCount);
                Assert.Equal(GsCircuitBreaker.CircuitState.Closed, breaker.State);
            }
        }

        [Theory]
        [InlineData(true, true)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(false, false)]
        public async Task DiffPermanentRejection_PreservesNonAdmissionResponse(bool isLibrary, bool typedResponse) {
            using (var temp = TempPluginDir.CreateWithDataManager("valid-token")) {
                var handler = new MockHttpHandler {
                    StatusCode = HttpStatusCode.Forbidden,
                    ResponseBody = typedResponse
                        ? "{\"success\":false,\"status\":\"fail\"}"
                        : "{\"error\":\"Forbidden\"}"
                };
                var client = new GsApiClient(new HttpClient(handler));

                var result = isLibrary
                    ? await client.SyncLibraryDiff(new LibraryDiffSyncReq())
                    : await client.SyncAchievementsDiff(new AchievementsDiffSyncReq());

                Assert.False(result.success);
                Assert.Equal("fail", result.status);
                Assert.Equal(1, handler.CallCount);
            }
        }

        [Fact]
        public async Task DiffPermanentRejectionOnRetry_PreservesUncertainAdmission() {
            using (TempPluginDir.CreateWithDataManager("valid-token")) {
                var handler = new MockHttpHandler {
                    ResponseFactory = attempt => new HttpResponseMessage(attempt == 1
                        ? HttpStatusCode.ServiceUnavailable
                        : HttpStatusCode.Forbidden) {
                        Content = new StringContent("{\"success\":false,\"status\":\"fail\"}")
                    }
                };
                var client = new GsApiClient(new HttpClient(handler));

                Assert.Null(await client.SyncLibraryDiff(new LibraryDiffSyncReq()));
                Assert.Equal(2, handler.CallCount);
            }
        }

        [Fact]
        public async Task V4StagingAndAchievementCommit_UseTheExpectedEndpoints() {
            using (TempPluginDir.CreateWithDataManager("valid-token")) {
                var handler = new MockHttpHandler();
                var client = new GsApiClient(new HttpClient(handler));

                Assert.NotNull(await client.SyncLibraryFullChunk(new LibraryV4ChunkReq()));
                Assert.EndsWith("/api/playnite/v4/library/sync-full/chunk", handler.LastRequest.RequestUri.AbsolutePath);
                Assert.NotNull(await client.SyncAchievementsFullBegin(new AchievementsV4FullSyncBeginReq()));
                Assert.EndsWith("/api/playnite/v4/achievements/sync-full/begin", handler.LastRequest.RequestUri.AbsolutePath);
                Assert.NotNull(await client.SyncAchievementsFullChunk(new AchievementsV4ChunkReq()));
                Assert.EndsWith("/api/playnite/v4/achievements/sync-full/chunk", handler.LastRequest.RequestUri.AbsolutePath);
                Assert.NotNull(await client.SyncAchievementsFullCommit(new AchievementsV4CommitReq()));
                Assert.EndsWith("/api/playnite/v4/achievements/sync-full/commit", handler.LastRequest.RequestUri.AbsolutePath);
            }
        }

        [Fact]
        public async Task V4PermanentBusinessRejection_PreservesOutcomeWithoutRetryOrCircuitFailure() {
            using (var temp = TempPluginDir.CreateWithDataManager("valid-token")) {
                var handler = new MockHttpHandler {
                    StatusCode = HttpStatusCode.BadRequest,
                    ResponseBody = "{\"success\":false,\"status\":\"force-full-sync\",\"reason\":\"hash_mismatch\"}"
                };
                var breaker = new GsCircuitBreaker(failureThreshold: 1);
                var client = new GsApiClient(new HttpClient(handler), breaker);

                var result = await client.SyncLibraryFullCommit(new LibraryV4CommitReq());

                Assert.False(result.success);
                Assert.Equal("force-full-sync", result.status);
                Assert.Equal(1, handler.CallCount);
                Assert.Equal(GsCircuitBreaker.CircuitState.Closed, breaker.State);
            }
        }

        [Fact]
        public async Task V4RepeatedJsonServerErrors_OpenCircuit() {
            using (var temp = TempPluginDir.CreateWithDataManager("valid-token")) {
                var handler = new MockHttpHandler {
                    StatusCode = HttpStatusCode.ServiceUnavailable,
                    ResponseBody = "{\"success\":false}"
                };
                var breaker = new GsCircuitBreaker(failureThreshold: 3);
                var client = new GsApiClient(new HttpClient(handler), breaker);

                Assert.Null(await client.SyncLibraryFullBegin(new LibraryV4FullSyncBeginReq()));
                Assert.Null(await client.SyncLibraryFullBegin(new LibraryV4FullSyncBeginReq()));

                Assert.Equal(3, handler.CallCount);
                Assert.Equal(GsCircuitBreaker.CircuitState.Open, breaker.State);
            }
        }

        [Fact]
        public async Task StartGameSession_AttachesInstallTokenHeader() {
            using (var temp = TempPluginDir.CreateWithDataManager("my-secret-token")) {
                var handler = new MockHttpHandler {
                    ResponseBody = JsonSerializer.Serialize(new {
                        success = true,
                        status = "queued",
                        queueId = "q-1"
                    })
                };
                var client = new GsApiClient(new HttpClient(handler));

                await client.StartGameSession(new ScrobbleStartReq {
                    game_name = "Test",
                    game_id = "g1",
                    plugin_id = "p1"
                });

                Assert.NotNull(handler.LastRequest);
                Assert.True(handler.LastRequest.Headers.Contains("x-playnite-token"));
            }
        }

        // --- UpdateDeviceLabel Tests ---

        [Fact]
        public async Task UpdateDeviceLabel_ReturnsResponseAndAttachesToken_When200WithLabel() {
            using (TempPluginDir.CreateWithDataManager("device-label-token")) {
                var handler = new MockHttpHandler {
                    StatusCode = HttpStatusCode.OK,
                    ResponseBody = "{\"success\":true,\"label\":\"Living Room PC\"}"
                };
                var client = new GsApiClient(new HttpClient(handler));

                var result = await client.UpdateDeviceLabel("Living Room PC");

                Assert.NotNull(result);
                Assert.True(result.success);
                Assert.Equal("Living Room PC", result.label);
                Assert.Null(result.error);
                Assert.Equal(1, handler.CallCount);
                Assert.Equal(HttpMethod.Post, handler.LastRequest.Method);
                Assert.Equal("https://api.gamescrobbler.com/api/playnite/v2/device-label",
                    handler.LastRequest.RequestUri.ToString());
                Assert.True(handler.LastRequest.Headers.Contains("x-playnite-token"));
                Assert.Contains("device-label-token", handler.LastRequest.Headers.GetValues("x-playnite-token"));
                Assert.Contains("\"label\":\"Living Room PC\"", handler.LastRequestBody);
            }
        }

        [Fact]
        public async Task UpdateDeviceLabel_SendsNullLabelAndReturnsResponse_WhenClearing() {
            using (TempPluginDir.CreateWithDataManager("device-label-token")) {
                var handler = new MockHttpHandler {
                    StatusCode = HttpStatusCode.OK,
                    ResponseBody = "{\"success\":true,\"label\":null}"
                };
                var client = new GsApiClient(new HttpClient(handler));

                var result = await client.UpdateDeviceLabel(null);

                Assert.NotNull(result);
                Assert.True(result.success);
                Assert.Null(result.label);
                Assert.Equal(1, handler.CallCount);
                Assert.Contains("\"label\":null", handler.LastRequestBody);
            }
        }

        [Theory]
        [InlineData(HttpStatusCode.NotFound, "{\"success\":false,\"error\":\"Not found\"}")]
        [InlineData(HttpStatusCode.InternalServerError, "{\"success\":false,\"error\":\"Server error\"}")]
        public async Task UpdateDeviceLabel_ReturnsNull_OnErrorStatus(HttpStatusCode statusCode, string body) {
            using (TempPluginDir.CreateWithDataManager("device-label-token")) {
                var handler = new MockHttpHandler {
                    StatusCode = statusCode,
                    ResponseBody = body
                };
                var client = new GsApiClient(new HttpClient(handler));

                var result = await client.UpdateDeviceLabel("Gaming PC");

                Assert.Null(result);
                Assert.Equal(1, handler.CallCount);
            }
        }

        [Fact]
        public async Task UpdateDeviceLabel_ReturnsNullWithoutHttpCall_WhenInstallTokenMissing() {
            using (TempPluginDir.CreateWithDataManager()) {
                var handler = new MockHttpHandler();
                var client = new GsApiClient(new HttpClient(handler));

                var result = await client.UpdateDeviceLabel("Gaming PC");

                Assert.Null(result);
                Assert.Equal(0, handler.CallCount);
            }
        }

        [Fact]
        public async Task GetGameData_SendsTheInstallTokenAndReadsTheGame() {
            using (TempPluginDir.CreateWithDataManager("test-token")) {
                var handler = new MockHttpHandler {
                    ResponseBody = "{\"success\":true,\"game\":{\"playnite_id\":\"a b\",\"playtime_sec\":90,\"play_count\":2}}"
                };
                var client = new GsApiClient(new HttpClient(handler));

                var result = await client.GetGameData("a b");

                Assert.Equal(90, result.game.playtime_sec);
                Assert.Equal(2, result.game.play_count);
                Assert.EndsWith("/api/playnite/v2/game-data?playnite_id=a%20b", handler.LastRequest.RequestUri.AbsoluteUri);
                Assert.Equal("test-token", Assert.Single(handler.LastRequest.Headers.GetValues("x-playnite-token")));
            }
        }

        [Theory]
        [InlineData(HttpStatusCode.InternalServerError, "{}")]
        [InlineData(HttpStatusCode.OK, "<html>")]
        public async Task GetGameData_FailureReturnsNull(HttpStatusCode status, string body) {
            using (TempPluginDir.CreateWithDataManager("test-token")) {
                var client = new GsApiClient(new HttpClient(new MockHttpHandler { StatusCode = status, ResponseBody = body }));

                Assert.Null(await client.GetGameData("game-1"));
            }
        }

        [Fact]
        public async Task GetGameData_WithoutTokenSendsNothing() {
            using (TempPluginDir.CreateWithDataManager()) {
                var handler = new MockHttpHandler();

                Assert.Null(await new GsApiClient(new HttpClient(handler)).GetGameData("game-1"));
                Assert.Equal(0, handler.CallCount);
            }
        }

        [Fact]
        public async Task GetGameIds_SendsTheInstallTokenAndReadsTheIds() {
            using (TempPluginDir.CreateWithDataManager("test-token")) {
                var handler = new MockHttpHandler {
                    ResponseBody = "{\"success\":true,\"games\":[{\"playnite_id\":\"a\",\"game_id\":11,\"canonical_game_id\":10}]}"
                };

                var game = Assert.Single((await new GsApiClient(new HttpClient(handler)).GetGameIds()).games);

                Assert.Equal(("a", 11L, 10L), (game.playnite_id, game.game_id, game.canonical_game_id));
                Assert.EndsWith("/api/playnite/v2/game-ids", handler.LastRequest.RequestUri.AbsoluteUri);
                Assert.Equal("test-token", Assert.Single(handler.LastRequest.Headers.GetValues("x-playnite-token")));
            }
        }

        [Fact]
        public async Task GetGameIds_OnAServerWithoutIt_ReturnsNull() {
            using (TempPluginDir.CreateWithDataManager("test-token")) {
                Assert.Null(await new GsApiClient(new HttpClient(new MockHttpHandler { StatusCode = HttpStatusCode.NotFound, ResponseBody = "{}" })).GetGameIds());
            }
        }
    }
}
