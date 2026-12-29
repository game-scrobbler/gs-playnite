#nullable enable annotations
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Infrastructure;
using GsPlugin.Models;

namespace GsPlugin.Api {
    /// <summary>An answer from the hub. <see cref="Status"/> is 0 when none arrived.</summary>
    internal sealed record HubResponse(int Status, JsonElement Body) {
        public bool IsSuccess => Status is >= 200 and < 300;
        public string? Error => Body.Str("error");
    }

    /// <summary>The server answered a stream request with an error.</summary>
    internal sealed class HubRefusedException : HttpRequestException {
        public HubRefusedException(HttpStatusCode statusCode)
            : base("Hub stream refused") {
            StatusCode = statusCode;
        }

        public HttpStatusCode StatusCode { get; }
    }

    internal interface IGsHubClient {
        /// <summary>
        /// Sends a request as the account behind this install. A path that starts with a slash
        /// counts from the site root. Never throws for a failed request.
        /// </summary>
        Task<HubResponse> SendAsync(HttpMethod method, string path, object? body = null, CancellationToken cancellationToken = default);

        /// <summary>Posts and yields the JSON payload of every server-sent event.</summary>
        /// <exception cref="HttpRequestException">The request was refused or the connection failed.</exception>
        IAsyncEnumerable<JsonElement> StreamAsync(string path, object body, CancellationToken cancellationToken = default);

        /// <summary>Reads a file, or null when that failed.</summary>
        Task<byte[]?> DownloadAsync(string path, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Signs in the way the dashboard page does and keeps the session in memory only.
    ///
    /// Bypasses the shared circuit breaker, because it only feeds a view.
    /// </summary>
    internal sealed class GsHubClient : IGsHubClient {
        internal static readonly Uri BaseUri = new("https://gamescrobbler.com/");
        internal const string PlanningPath = "hub/workspace";
        internal const string TabActivityPath = "hub/tab-activity";
        internal const string AiConsentPath = "/api/consent/ai";

        /// <summary>Names the text in the hub_consent_* strings. Change both together.</summary>
        private const string AiConsentVersion = "3";
        private static readonly HttpClient _defaultHttpClient = new(new HttpClientHandler {
            // The session cookie is handled here, and must not follow a redirect to another host.
            UseCookies = false,
            AllowAutoRedirect = false
        }) {
            // AI generations answer after up to 45 seconds.
            Timeout = TimeSpan.FromSeconds(100)
        };

        /// <summary>The account can change with any of these, and the session must not outlive it.</summary>
        private sealed record SessionOwner(string InstallId, int Generation, string? LinkedUserId);

        private sealed record Session(SessionOwner Owner, CookieContainer Cookies) {
            public string? UserId { get; set; }
        }

        private readonly Func<Task<string?>> _getDashboardToken;
        private readonly HttpClient _httpClient;
        private readonly SemaphoreSlim _sessionGate = new(1, 1);
        private Session? _session;

        /// <param name="getDashboardToken">Requests a short-lived dashboard token, or null on failure.</param>
        /// <param name="httpClient">Replaces the default client in tests. Must not handle cookies.</param>
        public GsHubClient(Func<Task<string?>> getDashboardToken, HttpClient? httpClient = null) {
            _getDashboardToken = getDashboardToken;
            _httpClient = httpClient ?? _defaultHttpClient;
        }

        private static SessionOwner? CurrentOwner() {
            var data = GsDataManager.DataOrNull;
            return data == null || GsDataManager.IsTrackingPaused
                ? null
                : new SessionOwner(data.InstallID, data.IdentityGeneration, data.LinkedUserId);
        }

        public async Task<HubResponse> SendAsync(HttpMethod method, string path, object? body = null, CancellationToken cancellationToken = default) {
            try {
                using var response = await SendWithSessionAsync(method, path, body, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);
                if (response == null) {
                    return new HubResponse(0, default);
                }

                var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!response.IsSuccessStatusCode) {
                    GsLogger.Warn($"Hub request {method} {PathOnly(path)} returned {(int)response.StatusCode}");
                }

                return new HubResponse((int)response.StatusCode, Parse(text));
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested && IsTransportFailure(ex)) {
                GsLogger.Warn($"Hub request {method} {PathOnly(path)} failed: {ex.Message}");
                return new HubResponse(0, default);
            }
        }

        public async Task<byte[]?> DownloadAsync(string path, CancellationToken cancellationToken = default) {
            try {
                using var response = await SendWithSessionAsync(HttpMethod.Get, path, null, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);
                return response is { IsSuccessStatusCode: true }
                    ? await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false)
                    : null;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested && IsTransportFailure(ex)) {
                GsLogger.Warn($"Hub download {PathOnly(path)} failed: {ex.Message}");
                return null;
            }
        }

        public async IAsyncEnumerable<JsonElement> StreamAsync(string path, object body, [EnumeratorCancellation] CancellationToken cancellationToken = default) {
            using var response = await SendWithSessionAsync(HttpMethod.Post, path, body, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false)
                ?? throw new HttpRequestException("No hub session");
            if (!response.IsSuccessStatusCode) {
                GsLogger.Warn($"Hub stream {PathOnly(path)} returned {(int)response.StatusCode}");
                throw new HubRefusedException(response.StatusCode);
            }

            // Reading a line cannot be cancelled on .NET Framework, but closing the response ends it.
            using var closing = cancellationToken.Register(response.Dispose);
            using var reader = new StreamReader(await response.Content.ReadAsStreamAsync().ConfigureAwait(false), Encoding.UTF8);
            while (await ReadLineAsync(reader, cancellationToken).ConfigureAwait(false) is { } line) {
                if (line.StartsWith("data:", StringComparison.Ordinal) && Parse(line[5..]) is { ValueKind: JsonValueKind.Object } payload) {
                    yield return payload;
                }
            }
        }

        private static async Task<string?> ReadLineAsync(StreamReader reader, CancellationToken cancellationToken) {
            try {
                var line = await reader.ReadLineAsync().ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                return line;
            }
            catch (Exception ex) when (cancellationToken.IsCancellationRequested && ex is not OperationCanceledException) {
                throw new OperationCanceledException(ex.Message, ex, cancellationToken);
            }
        }

        /// <summary>Sends once, and once more with a new session if the server no longer accepts the old one.</summary>
        private async Task<HttpResponseMessage?> SendWithSessionAsync(HttpMethod method, string path, object? body, HttpCompletionOption completion, CancellationToken cancellationToken) {
            Session? rejected = null;
            while (true) {
                var session = await GetSessionAsync(rejected, cancellationToken).ConfigureAwait(false);
                if (session == null) {
                    return null;
                }

                using var request = CreateRequest(session, method, path);
                var isPlanning = path.StartsWith(PlanningPath, StringComparison.Ordinal);
                if (isPlanning || path == TabActivityPath || method != HttpMethod.Get) {
                    // Changes are bound to the account they were made for, and not sent without one.
                    session.UserId ??= await GetUserIdAsync(session, cancellationToken).ConfigureAwait(false);
                    if (session.UserId != null) {
                        request.Headers.Add("x-gs-expected-user", session.UserId);
                        if (isPlanning) {
                            request.Headers.Add("x-gs-workspace-account", session.UserId);
                        }
                    }
                    else if (method != HttpMethod.Get) {
                        // An expired session has no account either, so a new one gets a try.
                        if (rejected == null) {
                            rejected = session;
                            continue;
                        }

                        GsLogger.Warn($"Hub request {method} {PathOnly(path)} was not sent: the account is unknown");
                        return null;
                    }
                }

                if (method != HttpMethod.Get) {
                    if (path == AiConsentPath && method == HttpMethod.Post) {
                        request.Headers.Add("x-gs-ai-consent-version", AiConsentVersion);
                    }

                    if (body != null || method != HttpMethod.Delete) {
                        request.Content = JsonContent(body ?? new { });
                    }
                }

                // The user can opt out or change accounts while the session or the account is read.
                if (CurrentOwner() != session.Owner) {
                    return null;
                }

                var response = await _httpClient.SendAsync(request, completion, cancellationToken).ConfigureAwait(false);

                // An opt-out or account change while waiting makes this answer someone else's.
                if (CurrentOwner() != session.Owner) {
                    response.Dispose();
                    return null;
                }

                if (response.StatusCode != HttpStatusCode.Unauthorized || rejected != null) {
                    StoreCookies(session.Cookies, response);
                    return response;
                }

                response.Dispose();
                rejected = session;
            }
        }

        private static HttpRequestMessage CreateRequest(Session session, HttpMethod method, string path) {
            var uri = new Uri(BaseUri, path.StartsWith("/", StringComparison.Ordinal) ? path : "/api/dashboard/" + path);
            if (uri.Host != BaseUri.Host) {
                throw new ArgumentException("Not a hub path", nameof(path));
            }

            var request = new HttpRequestMessage(method, uri);
            request.Headers.Add("Cookie", session.Cookies.GetCookieHeader(uri));
            return request;
        }

        private async Task<string?> GetUserIdAsync(Session session, CancellationToken cancellationToken) {
            using var request = CreateRequest(session, HttpMethod.Get, "/api/auth/get-session");
            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            return Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false)).Str("user.id");
        }

        /// <summary>Returns the shared session, creating one if there is none, or only the rejected one.</summary>
        private async Task<Session?> GetSessionAsync(Session? rejected, CancellationToken cancellationToken) {
            await _sessionGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try {
                var owner = CurrentOwner();
                if (owner == null) {
                    _session = null;
                    return null;
                }

                if (_session != null && _session.Owner == owner && _session != rejected) {
                    return _session;
                }

                _session = null;
                var token = await _getDashboardToken().ConfigureAwait(false);

                // Requesting the token can register the install, which changes the owner.
                owner = CurrentOwner();
                if (string.IsNullOrEmpty(token) || owner == null) {
                    return null;
                }

                using var response = await _httpClient.PostAsync(
                    new Uri(BaseUri, "api/playnite/resolve-token"),
                    JsonContent(new { access_token = token }),
                    cancellationToken).ConfigureAwait(false);
                var cookies = new CookieContainer();
                StoreCookies(cookies, response);
                if (!response.IsSuccessStatusCode || cookies.Count == 0 || CurrentOwner() != owner) {
                    GsLogger.Warn($"Could not open a hub session (status {(int)response.StatusCode})");
                    return null;
                }

                return _session = new Session(owner, cookies);
            }
            finally {
                _sessionGate.Release();
            }
        }

        private static StringContent JsonContent(object body) =>
            new(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

        private static void StoreCookies(CookieContainer cookies, HttpResponseMessage response) {
            if (!response.Headers.TryGetValues("Set-Cookie", out var headers)) {
                return;
            }

            foreach (var header in headers) {
                try {
                    cookies.SetCookies(BaseUri, header);
                }
                catch (CookieException ex) {
                    GsLogger.Warn($"Ignored a hub cookie: {ex.Message}");
                }
            }
        }

        private static JsonElement Parse(string text) {
            try {
                using var document = JsonDocument.Parse(text);
                return document.RootElement.Clone();
            }
            catch (JsonException) {
                return default;
            }
        }

        internal static bool IsTransportFailure(Exception ex) =>
            ex is HttpRequestException or IOException or OperationCanceledException;

        /// <summary>Queries can hold what the user searched for, which does not belong in a log.</summary>
        private static string PathOnly(string path) => path.Split('?')[0];
    }

    /// <summary>Reads JSON whose fields may be missing, null or of another type without throwing.</summary>
    internal static class HubJson {
        /// <summary>The value at a dotted path, or an undefined element.</summary>
        public static JsonElement At(this JsonElement element, string path) {
            foreach (var name in path.Split('.')) {
                if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out element)) {
                    return default;
                }
            }

            return element;
        }

        public static string? Str(this JsonElement element, string path) {
            var value = element.At(path);
            return value.ValueKind switch {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Number => value.GetRawText(),
                _ => null
            };
        }

        public static double? Num(this JsonElement element, string path) =>
            element.At(path) is { ValueKind: JsonValueKind.Number } value ? value.GetDouble() : null;

        public static bool Flag(this JsonElement element, string path) =>
            element.At(path).ValueKind == JsonValueKind.True;

        public static DateTimeOffset? Date(this JsonElement element, string path) =>
            element.At(path) is { ValueKind: JsonValueKind.String } value && value.TryGetDateTimeOffset(out var date) ? date : null;

        public static IEnumerable<JsonElement> Items(this JsonElement element, string path) =>
            element.At(path) is { ValueKind: JsonValueKind.Array } value ? value.EnumerateArray() : [];
    }
}
