#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using GsPlugin.Infrastructure;
using GsPlugin.Models;

namespace GsPlugin.Api {
    /// <summary>One period in which a page was in front, and for how long.</summary>
    internal sealed record FeatureUseReport(string Feature, long ActiveMs);

    internal interface IGsFeatureUseClient {
        /// <summary>Whether the server takes feature use. False when it did not say so.</summary>
        Task<bool> IsFeatureUseEnabledAsync();

        /// <summary>Sends once. What fails is lost.</summary>
        Task SendFeatureUseAsync(IReadOnlyList<FeatureUseReport> reports);
    }

    /// <summary>
    /// Feature use is not worth a retry or a place in the failure budget of scrobbling and sync, so
    /// it waits for an open circuit but never counts toward one.
    /// </summary>
    public partial class GsApiClient : IGsFeatureUseClient {
        private const int MaxClientVersionLength = 50;

        private sealed class FeatureUseState {
            public bool enabled { get; set; }
        }

        async Task<bool> IGsFeatureUseClient.IsFeatureUseEnabledAsync() {
            var body = await SendFeatureUseRequestAsync(HttpMethod.Get, null).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(body)) {
                return false;
            }

            try {
                return JsonSerializer.Deserialize<FeatureUseState>(body!, _jsonOptions)?.enabled == true;
            }
            catch (JsonException ex) {
                _logger.Warn(ex, "The feature use answer could not be read");
                return false;
            }
        }

        async Task IGsFeatureUseClient.SendFeatureUseAsync(IReadOnlyList<FeatureUseReport> reports) {
            var version = GsSentry.GetPluginVersion() ?? string.Empty;
            await SendFeatureUseRequestAsync(HttpMethod.Post, new {
                clientVersion = version.Length > MaxClientVersionLength ? version.Substring(0, MaxClientVersionLength) : version,
                reports = reports.Select(r => new { feature = r.Feature, activeMs = r.ActiveMs })
            }).ConfigureAwait(false);
        }

        /// <summary>Returns the answer, or null when nothing was sent or the request failed.</summary>
        private async Task<string?> SendFeatureUseRequestAsync(HttpMethod method, object? payload) {
            var installToken = GsDataManager.DataOrNull?.InstallToken;
            if (string.IsNullOrEmpty(installToken) || _circuitBreaker.IsBlocking || !GsTelemetryConsent.HasConsent("no-posthog")) {
                return null;
            }

            try {
                using var request = new HttpRequestMessage(method, $"{_apiBaseUrl}/api/playnite/v3/feature-use");
                request.Headers.Add("x-playnite-token", installToken);
                if (payload != null) {
                    request.Content = CreateJsonContent(JsonSerializer.Serialize(payload, _jsonOptions));
                }

                using var response = await _httpClient.SendAsync(request).ConfigureAwait(false);
                if (response.IsSuccessStatusCode) {
                    return response.Content == null ? null : await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                }

                _logger.Info($"Feature use request {method} returned {(int)response.StatusCode}");
            }
            catch (Exception ex) when (GsHubClient.IsTransportFailure(ex)) {
                _logger.Info($"Feature use request {method} failed: {ex.Message}");
            }

            return null;
        }
    }
}
