#nullable enable annotations
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;

namespace GsPlugin.View {
    /// <summary>A failure whose message is meant for the user.</summary>
    internal sealed class HubException(string message) : Exception(message);

    /// <summary>
    /// A tab of the hub. <paramref name="Id"/> is the web hub's tab id, so every native page can
    /// be swapped for its web version.
    /// </summary>
    /// <param name="Icon">A character of Windows' icon font.</param>
    internal sealed record HubPage(
        string Id,
        string Title,
        HubLoader Load,
        string Icon,
        bool HasSearch = false,
        bool IsChat = false) : INotifyPropertyChanged {
        private bool _isPinned;
        private bool _hasNews;

        public event PropertyChangedEventHandler? PropertyChanged;

        // The list of tabs finds the selected one by comparing, which must not depend on its state.
        public bool Equals(HubPage? other) => Id == other?.Id;

        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Id);

        /// <summary>Kept at the top by the user.</summary>
        public bool IsPinned {
            get => _isPinned;
            set {
                _isPinned = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsPinned)));
            }
        }

        /// <summary>Has results the user has not seen yet, shown as a dot.</summary>
        public bool HasNews {
            get => _hasNews;
            set {
                _hasNews = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasNews)));
            }
        }
    }

    /// <summary>
    /// The pages of the native dashboard, in the web hub's order. All figures come from the
    /// server, never from the local library.
    ///
    /// This source is public. Only add what every user already has on the website, and leave out
    /// notes about the server.
    /// </summary>
    internal static partial class GsHubPages {
        private const int PageSize = 50;
        private const int ShelfSize = 12;
        private const string ConsentRequired = "ai_consent_required";

        /// <summary>How long to wait for an AI generation that outlives its request.</summary>
        internal static TimeSpan PollInterval = TimeSpan.FromSeconds(5);
        internal static int PollAttempts = 36;

        private static HubOption All => new(string.Empty, Loc.hub_filter_all());

        public static IReadOnlyList<HubPage> Create() => [
            new("home", Loc.hub_tab_home(), LoadHomeAsync, "\uE80F"),
            new("universe", Loc.hub_tab_universe(), LoadUniverseAsync, "\uE81E"),
            new("timeline", Loc.hub_tab_timeline(), LoadTimelineAsync, "\uE81C", HasSearch: true),
            new("wrapped", Loc.hub_tab_wrapped(), LoadWrappedAsync, "\uE787"),
            new("dossier", Loc.hub_tab_dossier(), LoadDossierAsync, "\uE8A5"),
            new("roast", Loc.hub_tab_roast(), LoadRoastAsync, "\uE945"),
            new("chat", Loc.hub_tab_chat(), LoadConversationsAsync, "\uE8BD", IsChat: true),
            new("recommendations", Loc.hub_tab_recommendations(), LoadRecommendationsAsync, "\uE82F"),
            new("library", Loc.hub_tab_library(), LoadLibraryAsync, "\uE8F1", HasSearch: true),
            new("lists", Loc.hub_tab_lists(), LoadListsAsync, "\uE8FD"),
            new("achievements", Loc.hub_tab_achievements(), LoadAchievementsAsync, "\uE734", HasSearch: true),
            new("stats", Loc.hub_tab_stats(), LoadStatsAsync, "\uE9D9"),
            new("social", Loc.hub_tab_social(), LoadSocialAsync, "\uE716", HasSearch: true),
            new("settings", Loc.hub_tab_settings(), LoadAccountAsync, "\uE77B")
        ];

        private static string Url(string path, params (string key, string? value)[] query) {
            var parts = query
                .Where(q => !string.IsNullOrEmpty(q.value))
                .Select(q => $"{q.key}={Uri.EscapeDataString(q.value!)}");
            var text = string.Join("&", parts);
            return text.Length == 0 ? path : $"{path}?{text}";
        }

        private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

        private static async Task<JsonElement> GetAsync(IGsHubClient hub, string url, CancellationToken ct) =>
            Require(await hub.SendAsync(HttpMethod.Get, url, null, ct));

        /// <summary>For a part of a page the rest can do without. Undefined when it failed.</summary>
        private static async Task<JsonElement> TryGetAsync(IGsHubClient hub, string url, CancellationToken ct) {
            var response = await hub.SendAsync(HttpMethod.Get, url, null, ct);
            return response.IsSuccess ? response.Body : default;
        }

        private static JsonElement Require(HubResponse response) =>
            response.IsSuccess ? response.Body : throw new HubException(DescribeFailure(response));

        internal static string DescribeFailure(HubResponse response) => response switch {
            { Error: ConsentRequired } => Loc.hub_error_ai_consent(),
            { Error: "library_empty" } => Loc.hub_error_library_empty(),
            { Status: 401 or 403 or 404 } => Loc.hub_error_not_available(),
            { Status: 429 } => Loc.hub_error_rate_limited(),
            _ => Loc.native_dashboard_failed()
        };

        /// <param name="then">Runs after the change succeeded, for example to leave a deleted item's page.</param>
        private static HubAction Change(IGsHubClient hub, string label, HttpMethod method, string url, object? body = null, string? confirm = null, Action? then = null) =>
            Submit(hub, label, method, url, () => body, confirm, then);

        /// <summary>Like <see cref="Change"/>, with a body that is read when the user confirms.</summary>
        private static HubAction Submit(IGsHubClient hub, string label, HttpMethod method, string url, Func<object?> body, string? confirm = null, Action? then = null) =>
            new(label, async ct => {
                var response = await hub.SendAsync(method, url, body(), ct);
                if (!response.IsSuccess) {
                    var isAddition = method == HttpMethod.Post && url.StartsWith(ListsUrl, StringComparison.Ordinal) && url.EndsWith("/items", StringComparison.Ordinal);
                    return response.Status == 404 && isAddition && GsDataManager.DataOrNull != null && !GsDataManager.IsAccountLinked
                        ? Loc.hub_lists_link_first()
                        : DescribeRefusal(response);
                }

                then?.Invoke();
                return null;
            }, confirm);

        /// <summary>False when a platform does not say how many achievements its games have, so no rate can be shown.</summary>
        private static bool IsTotalKnown(JsonElement summary) => summary.At("achievementTotalKnown").ValueKind != JsonValueKind.False;

        internal static string DescribeRefusal(HubResponse response) => response.Status switch {
            401 or 403 => Loc.hub_error_not_available(),

            // Trying again cannot help.
            404 => Loc.hub_error_change_gone(),
            429 => Loc.hub_error_rate_limited(),
            _ => Loc.hub_error_change_failed()
        };

        /// <summary>Opens a detail page.</summary>
        private static HubAction Go(HubQuery query, string label, string title, HubLoader load, bool hasSearch = false) =>
            new(label, _ => {
                query.Open(title, load, hasSearch);
                return Task.FromResult<string?>(null);
            });

        /// <summary>Opens a game's page, or null for a game without one.</summary>
        private static HubAction? OpenGame(HubQuery query, string? id, string? title) =>
            !long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var gameId) || string.IsNullOrEmpty(title)
                ? null
                : Go(query, title, title, (hub, detail, ct) => LoadGameAsync(hub, detail, id, ct)) with { GameId = gameId };

        /// <summary>Some answers are wrapped in "data".</summary>
        internal static JsonElement Data(JsonElement body) =>
            body.At("data").ValueKind == JsonValueKind.Object ? body.At("data") : body;

        private static string OnOff(bool value) => value ? Loc.hub_on() : Loc.hub_off();

        private static string? Cover(JsonElement body, string? gameId) {
            if (gameId == null) {
                return null;
            }

            var assets = body.At("imageAssets").At(gameId);
            return assets.ValueKind != JsonValueKind.Object
                ? null
                : assets.EnumerateObject()

                    // The web hub blurs these, which is not worth copying for a thumbnail.
                    .Where(a => GsAdultImages.Shows || !a.Value.Flag("isAdult"))
                    .Select(a => a.Value.Str("imageUrl"))
                    .FirstOrDefault(HubRow.IsWebImage);
        }

        private static string Join(params string?[] parts) =>
            string.Join(" · ", parts.Where(p => !string.IsNullOrEmpty(p)));

        private static async Task<HubFilter> SourceFilterAsync(IGsHubClient hub, HubQuery query, string key, CancellationToken ct) {
            var sources = await TryGetAsync(hub, "library/sources", ct);
            var options = sources.Items("sources")
                .Select(s => s.Str("source"))
                .Where(s => !string.IsNullOrEmpty(s))
                .Select(s => new HubOption(s!, HubFormat.Platform(s)));
            return new HubFilter(key, Loc.hub_filter_platform(), query.Get(key), [All, .. options]);
        }

        private static HubRow SessionRow(HubQuery query, JsonElement session) => new(
            session.Str("gameTitle") ?? string.Empty,
            Join(HubFormat.Ago(session.Date("startedAt")), HubFormat.Platform(session.Str("platform"))),
            session.Flag("isActive") ? Loc.hub_session_active() : HubFormat.Duration(session.Num("duration")),
            Open: OpenGame(query, session.Str("gameId"), session.Str("gameTitle")),
            IsGame: true);

        private static HubContent Paged(JsonElement body, HubQuery query, bool hidesSearch = false) => new() {
            HidesSearch = hidesSearch,
            Offset = query.Offset,
            PageSize = PageSize,
            Total = (long)(body.Num("pagination.total") ?? 0)
        };

        private static string Status(string? status) => status switch {
            "not_started" => Loc.hub_status_not_started(),
            "in_progress" => Loc.hub_status_in_progress(),
            "beaten" => Loc.hub_status_beaten(),
            "completed" => Loc.hub_status_completed(),
            "shelved" => Loc.hub_status_shelved(),
            "dropped" => Loc.hub_status_dropped(),
            _ => string.Empty
        };
    }
}
