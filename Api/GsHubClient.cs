#nullable enable annotations
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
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
        public string? Code => Body.Str("code");
    }

    /// <summary>The name and picture of the account.</summary>
    internal sealed record HubProfile(string? Name, string? Image);

    /// <summary>The body for agreeing to the AI terms. Names the text the user has read.</summary>
    internal sealed record HubAiConsent(string Version);

    /// <summary>The server answered a stream request with an error.</summary>
    internal sealed class HubRefusedException : HttpRequestException {
        public HubRefusedException(HttpStatusCode statusCode)
            : base("Hub stream refused") {
            StatusCode = statusCode;
        }

        public HttpStatusCode StatusCode { get; }
    }

    internal interface IGsHubClient {
        /// <summary>Another account is behind this install now, so nothing on screen may be used any more. Comes from any thread.</summary>
        event EventHandler? AccountChanged;

        /// <summary>Who is signed in. Null until a request was answered.</summary>
        HubProfile? Profile { get; }

        /// <summary>Sends a request as the account behind this install. Never throws for a failed request.</summary>
        Task<HubResponse> SendAsync(HttpMethod method, string path, object? body = null, CancellationToken cancellationToken = default);

        /// <summary>Posts and yields the JSON payload of every server-sent event.</summary>
        /// <exception cref="HttpRequestException">The request was refused or the connection failed.</exception>
        IAsyncEnumerable<JsonElement> StreamAsync(string path, object body, CancellationToken cancellationToken = default);

        /// <summary>Reads a file, or null when that failed.</summary>
        Task<byte[]?> DownloadAsync(string path, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Reads and changes the dashboard's data with a short session that is kept in memory only.
    ///
    /// Bypasses the shared circuit breaker, because it only feeds a view.
    /// </summary>
    internal sealed class GsHubClient : IGsHubClient {
        internal static readonly Uri BaseUri = new("https://gamescrobbler.com/api/plugin/dashboard/");
        private static readonly HttpClient _defaultHttpClient = new(new HttpClientHandler {
            UseCookies = false,

            // The session must not follow a redirect to another host.
            AllowAutoRedirect = false
        }) {
            // AI generations answer after up to 45 seconds.
            Timeout = TimeSpan.FromSeconds(100)
        };

        /// <summary>The account can change with any of these, and the session must not outlive it.</summary>
        private sealed record SessionOwner(string InstallId, int Generation, string? LinkedUserId);

        /// <summary>Not a record, because its text must never end up in a log.</summary>
        private sealed class Session(SessionOwner owner, string token, string account) {
            public SessionOwner Owner => owner;
            public string Token => token;
            public string Account => account;
        }

        private readonly Func<Task<string?>> _getDashboardToken;
        private readonly HttpClient _httpClient;
        private readonly SemaphoreSlim _sessionGate = new(1, 1);
        private Session? _session;

        /// <summary>The account whose data is on screen. A new session does not change it.</summary>
        private string? _account;
        private SessionOwner? _accountOwner;

        public event EventHandler? AccountChanged;

        public HubProfile? Profile { get; private set; }

        /// <param name="getDashboardToken">Requests a short-lived dashboard token, or null on failure.</param>
        /// <param name="httpClient">Replaces the default client in tests.</param>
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

                using var request = CreateRequest(session, method, path, body);

                // The user can opt out or change accounts while the session is opened.
                if (CurrentOwner() != session.Owner) {
                    return null;
                }

                var response = await _httpClient.SendAsync(request, completion, cancellationToken).ConfigureAwait(false);

                // An opt-out or account change while waiting makes this answer someone else's.
                if (CurrentOwner() != session.Owner) {
                    response.Dispose();
                    return null;
                }

                if (response.StatusCode == HttpStatusCode.Conflict) {
                    await ForgetChangedAccountAsync(session, response).ConfigureAwait(false);
                }

                if (response.StatusCode != HttpStatusCode.Unauthorized || rejected != null) {
                    return response;
                }

                response.Dispose();
                rejected = session;
            }
        }

        private static HttpRequestMessage CreateRequest(Session session, HttpMethod method, string path, object? body) {
            var uri = new Uri(BaseUri, path);
            if (!BaseUri.IsBaseOf(uri)) {
                throw new ArgumentException("Not a dashboard path", nameof(path));
            }

            var request = new HttpRequestMessage(method, uri);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
            request.Headers.Add("x-gs-plugin-account", session.Account);
            if (body is HubAiConsent consent) {
                request.Headers.Add("x-gs-ai-consent-version", consent.Version);
                body = null;
            }

            if (method != HttpMethod.Get && (body != null || method != HttpMethod.Delete)) {
                request.Content = JsonContent(body ?? new { });
            }

            return request;
        }

        /// <summary>Starts over when the answer says that the session belongs to another account than the data on screen.</summary>
        private async Task ForgetChangedAccountAsync(Session session, HttpResponseMessage response) {
            await response.Content.LoadIntoBufferAsync().ConfigureAwait(false);
            if (Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false)).Str("code") != "account_changed") {
                return;
            }

            await _sessionGate.WaitAsync().ConfigureAwait(false);
            try {
                // Several requests can hear of the same change.
                if (_session != session) {
                    return;
                }

                _session = null;
                _account = null;
                Profile = null;
            }
            finally {
                _sessionGate.Release();
            }

            AccountChanged?.Invoke(this, EventArgs.Empty);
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
                    new Uri(BaseUri, "session"),
                    JsonContent(new { access_token = token }),
                    cancellationToken).ConfigureAwait(false);
                var opened = Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
                if (!response.IsSuccessStatusCode || opened.Str("session_token") is not { Length: > 0 } sessionToken
                    || opened.Str("account_key") is not { Length: > 0 } account || CurrentOwner() != owner) {
                    GsLogger.Warn($"Could not open a hub session (status {(int)response.StatusCode})");
                    return null;
                }

                if (_account == null || _accountOwner != owner) {
                    (_account, _accountOwner) = (account, owner);
                }

                Profile = new HubProfile(opened.Str("profile.name"), opened.Str("profile.image"));
                return _session = new Session(owner, sessionToken, _account);
            }
            finally {
                _sessionGate.Release();
            }
        }

        private static StringContent JsonContent(object body) =>
            new(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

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
