using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using Playnite;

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
        bool IsChat = false);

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
            new("lists", Loc.hub_tab_lists(), LoadListsAsync, "\uE8FD", HasSearch: true),
            new("achievements", Loc.hub_tab_achievements(), LoadAchievementsAsync, "\uE734", HasSearch: true),
            new("stats", Loc.hub_tab_stats(), LoadStatsAsync, "\uE9D9"),
            new("social", Loc.hub_tab_social(), LoadSocialAsync, "\uE716"),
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
                    return DescribeRefusal(response);
                }

                then?.Invoke();
                return null;
            }, confirm);

        internal static string DescribeRefusal(HubResponse response) => response.Status switch {
            401 or 403 => Loc.hub_error_not_available(),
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
            !long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out _) || string.IsNullOrEmpty(title)
                ? null
                : Go(query, title, title, (hub, detail, ct) => LoadGameAsync(hub, detail, id, ct));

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
                    .Where(a => !a.Value.Flag("isAdult"))
                    .Select(a => a.Value.Str("imageUrl"))
                    .FirstOrDefault(HubRow.IsWebImage);
        }

        private static string Join(params string?[] parts) =>
            string.Join(" · ", parts.Where(p => !string.IsNullOrEmpty(p)));

        private static async Task<HubFilter> SourceFilterAsync(IGsHubClient hub, HubQuery query, string key, CancellationToken ct) {
            var sources = await TryGetAsync(hub, "hub/library-sources", ct);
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

        private static HubContent Paged(JsonElement body, HubQuery query) => new() {
            Offset = query.Offset,
            PageSize = PageSize,
            Total = (long)(body.Num("pagination.total") ?? 0)
        };

        private static async Task<HubContent> LoadLibraryAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var sort = query.Get("sort", "playtime");
            var filter = query.Get("filter", "all");
            var body = await GetAsync(hub, Url("library",
                ("sort", sort),
                ("sortDir", sort == "name" ? "asc" : "desc"),
                ("filter", filter),
                ("includeHidden", filter == "hidden" ? "true" : null),
                ("platform", query.Get("platform")),
                ("completionStatus", query.Get("status")),
                ("search", query.Search),
                ("limit", Text(PageSize)),
                ("offset", Text(query.Offset))), ct);

            var content = Paged(body, query);
            content.Filters.Add(new HubFilter("filter", Loc.hub_filter_show(), filter, [
                new("all", Loc.hub_filter_all()),
                new("unplayed", Loc.hub_library_unplayed()),
                new("recently-added", Loc.hub_library_recently_added()),
                new("favorites", Loc.hub_library_favorites()),
                new("hidden", Loc.hub_library_hidden())
            ]) { IsTabs = true });
            content.Filters.Add(new HubFilter("status", Loc.hub_filter_status(), query.Get("status"), [
                All,
                .. new[] { "not_started", "in_progress", "beaten", "completed", "shelved", "dropped" }.Select(s => new HubOption(s, Status(s)))
            ]));
            content.Filters.Add(await SourceFilterAsync(hub, query, "platform", ct));
            content.Filters.Add(new HubFilter("sort", Loc.hub_filter_sort(), sort, [
                new("playtime", Loc.hub_sort_playtime()),
                new("name", Loc.hub_sort_name()),
                new("last_played", Loc.hub_sort_last_played()),
                new("recently_added", Loc.hub_sort_recently_added()),
                new("score", Loc.hub_sort_score())
            ]));
            var layout = query.Get("layout", "covers");
            content.Filters.Add(new HubFilter("layout", Loc.hub_filter_layout(), layout, [
                new("covers", Loc.hub_layout_covers()),
                new("list", Loc.hub_filter_list())
            ]));
            content.Blocks.Add(new HubButtons([Go(query, Loc.hub_deals(), Loc.hub_deals(), LoadDealsAsync)]));
            content.Blocks.Add(new HubRows(null, body.Items("games").Select(g => LibraryRow(hub, query, body, g)).ToList(), Loc.hub_library_empty(), layout == "covers" ? HubLayout.Covers : HubLayout.List));
            return content;
        }

        private static HubRow LibraryRow(IGsHubClient hub, HubQuery query, JsonElement body, JsonElement game) {
            var id = game.Str("gameId");
            var isFavorite = game.Flag("isFavorite");
            var isHidden = game.Flag("isHidden");

            // A copy synced through Playnite belongs to the store it is from, when that is known.
            var platforms = game.Items("platformOwnership")
                .Select(p => p.Str("subSource") is { Length: > 0 } store && store != "unknown" ? store : p.Str("source"))
                .OfType<string>()
                .Distinct()
                .Select(p => new HubPlatform(HubFormat.Platform(p), GsPlatformIcons.Find(p)))
                .ToList();
            var playtime = game.Num("totalPlaytime") > 0 ? HubFormat.Duration(game.Num("totalPlaytime")) : null;
            var lastPlayed = game.Date("lastPlayedAt") is { } played ? Loc.hub_library_last_played(HubFormat.Date(played)) : null;
            var unlocked = game.Num("achievementsUnlocked") ?? 0;
            var total = game.Num("achievementsTotal") ?? 0;

            // The server cannot change a game it has not matched to its catalog.
            IReadOnlyList<HubAction>? actions = id == null ? null : [
                Change(hub, isFavorite ? Loc.hub_action_unfavorite() : Loc.hub_action_favorite(), HttpMethod.Patch, $"hub/library/{id}/favorite", new { isFavorite = !isFavorite }),
                Change(hub, isHidden ? Loc.hub_action_unhide() : Loc.hub_action_hide(), HttpMethod.Patch, $"hub/library/{id}/hidden", new { isHidden = !isHidden })
            ];

            return new HubRow(
                game.Str("title") ?? string.Empty,
                Join(
                    isFavorite ? "★" : null,
                    string.Join(", ", platforms.Select(p => p.Name)),
                    Status(game.Str("completionStatus")),
                    total > 0 ? Loc.hub_library_achievements(HubFormat.Number(unlocked), HubFormat.Number(total)) : null,
                    lastPlayed),
                playtime ?? Loc.hub_library_not_played(),
                Cover(body, game.Str("imageGameId") ?? id),
                actions,
                OpenGame(query, id, game.Str("title")),
                true) {
                IsFavorite = isFavorite,
                Platforms = platforms,
                Badges = CoverBadges(game).ToList(),
                Playtime = playtime == null ? null : HubFormat.ShortDuration(game.Num("totalPlaytime")),
                Caption = playtime == null ? Loc.hub_library_not_played() : lastPlayed ?? string.Empty,
                About = Join(Texts(game, "genres"), Texts(game, "developers"))
            };
        }

        private static IEnumerable<HubBadge> CoverBadges(JsonElement game) {
            if (game.Flag("isHidden")) {
                yield return new HubBadge("\uED1A", null, Loc.hub_library_hidden());
            }

            if (game.Str("gameId") == null) {
                yield return new HubBadge("\uE7BA", null, Loc.hub_library_unmatched());
            }

            if (game.Str("gameTypeLabel") is { Length: > 0 } type && type != "Main Game") {
                yield return new HubBadge(null, type, type);
            }

            if (game.Str("gameStatusLabel") is { Length: > 0 } status && status != "Released") {
                yield return new HubBadge(null, status, status);
            }

            if (game.Num("variants.count") is >= 2 and var editions) {
                yield return new HubBadge("\uE81E", HubFormat.Number(editions), Loc.hub_library_editions(HubFormat.Number(editions)));
            }

            if (game.Num("igdbRating") is { } rating) {
                yield return new HubBadge("\uE734", HubFormat.Number(rating), Loc.hub_library_critics(HubFormat.Number(rating)));
            }
        }

        private static string Status(string? status) => status switch {
            "not_started" => Loc.hub_status_not_started(),
            "in_progress" => Loc.hub_status_in_progress(),
            "beaten" => Loc.hub_status_beaten(),
            "completed" => Loc.hub_status_completed(),
            "shelved" => Loc.hub_status_shelved(),
            "dropped" => Loc.hub_status_dropped(),
            _ => string.Empty
        };

        private static async Task<HubContent> LoadListsAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var lists = (await GetAsync(hub, "hub/lists", ct)).Items("lists").ToList();
            var slugs = lists.Select(l => l.Str("slug")).OfType<string>().ToList();
            if (slugs.Count == 0) {
                return new HubContent { Blocks = { new HubText(null, Loc.hub_lists_none()), new HubButtons([NewList(query)]) } };
            }

            // The selected list may have been deleted on the web since.
            var slug = slugs.Contains(query.Get("list")) ? query.Get("list") : slugs[0];
            var filter = query.Get("filter", "all");
            var sort = query.Get("sort", "default");
            var list = (await GetAsync(hub, Url($"{ListUrl(slug)}",
                ("page", Text((query.Offset / PageSize) + 1)),
                ("pageSize", Text(PageSize)),
                ("search", query.Search),
                ("filter", filter),
                ("sort", sort)), ct)).At("list");

            var content = new HubContent { Offset = query.Offset, PageSize = PageSize, Total = (long)(list.Num("total") ?? 0) };
            content.Filters.Add(new HubFilter("list", Loc.hub_filter_list(), slug,
                lists.Where(l => l.Str("slug") != null).Select(l => new HubOption(l.Str("slug")!, $"{l.Str("name")} ({HubFormat.Number(l.Num("itemCount"))})")).ToList()));
            content.Filters.Add(new HubFilter("filter", Loc.hub_filter_show(), filter, [
                new("all", Loc.hub_filter_all()),
                new("unplayed", Loc.hub_library_unplayed()),
                new("played", Loc.native_dashboard_games_played()),
                new("in_progress", Loc.hub_status_in_progress())
            ]));
            content.Filters.Add(new HubFilter("sort", Loc.hub_filter_sort(), sort, [
                new("default", Loc.hub_sort_list_order()),
                new("name", Loc.hub_sort_name()),
                new("playtime", Loc.hub_sort_playtime())
            ]));
            content.Blocks.Add(new HubButtons(GsHubShell.Actions(
                NewList(query),
                EditList(query, slugs, slug),
                list.Flag("isSmart") ? null : AddGames(query, slug),
                Go(query, Loc.hub_import(), Loc.hub_import(), LoadImportAsync))));
            content.Blocks.Add(new HubRows(list.Str("description"), list.Items("items").Select(i => ListRow(hub, query, slug, list, i)).ToList(), Loc.hub_lists_empty()));
            return content;
        }

        private static HubRow ListRow(IGsHubClient hub, HubQuery query, string slug, JsonElement list, JsonElement item) {
            var id = item.Str("gameId");

            // A smart list is computed, so a game leaves it when its status changes.
            var action = list.Flag("isSmart")
                ? Change(hub, Loc.hub_action_complete(), HttpMethod.Patch, $"hub/lists/backlog/{id}/complete", new { status = "completed" })
                : Change(hub, Loc.hub_action_remove(), HttpMethod.Delete, $"{ListUrl(slug)}/items/{id}");
            return new HubRow(
                item.Str("title") ?? string.Empty,
                item.Str("note"),
                item.Num("playtimeSec") is > 0 and var seconds ? HubFormat.Duration(seconds) : null,
                null,
                id == null ? null : [EditListItem(query, slug, list.Flag("isSmart"), item, id), action],
                OpenGame(query, id, item.Str("title")),
                true);
        }

        private static async Task<HubContent> LoadAchievementsAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var view = query.Get("view", "list");
            var rarity = query.Get("rarity");
            var body = await GetAsync(hub, Url("hub/achievements",
                ("view", view),
                ("rarity", view == "list" ? rarity : null),
                ("source", query.Get("source")),
                ("gameSearch", query.Search),
                ("limit", Text(PageSize)),
                ("offset", Text(query.Offset))), ct);

            var content = Paged(body, query);
            content.Filters.Add(new HubFilter("view", Loc.hub_filter_show(), view, [
                new("list", Loc.hub_achievements_latest()),
                new("by_game", Loc.hub_achievements_by_game()),
                new("by_rarity", Loc.hub_achievements_by_rarity()),
                new("timeline", Loc.hub_achievements_by_month()),
                new("showcase", Loc.hub_achievements_showcase())
            ]) { IsTabs = true });
            if (view == "list") {
                content.Filters.Add(new HubFilter("rarity", Loc.hub_filter_rarity(), rarity, [
                    All,
                    .. new[] { "ultra_rare", "rare", "uncommon", "common" }.Select(r => new HubOption(r, Rarity(r)))
                ]));
            }

            content.Filters.Add(await SourceFilterAsync(hub, query, "source", ct));

            var summary = body.At("summary");
            content.Blocks.Add(new HubTiles([
                new(Loc.native_dashboard_achievements(), HubFormat.Number(summary.Num("totalUnlocked"))),
                new(Loc.hub_achievements_completion(), HubFormat.Percent(summary.Num("completionRate"))),
                new(Loc.hub_achievements_ultra_rare(), HubFormat.Number(summary.Num("ultraRareCount")))
            ]));
            content.Blocks.Add(view switch {
                "by_rarity" => new HubBarGroup([new HubBars(Loc.hub_achievements_by_rarity(), HubFormat.Bars(
                    body.Items("tiers").Select(t => ((string?)Rarity(t.Str("rarity")), t.Num("count") ?? 0)), HubFormat.Number))]),
                "timeline" => new HubRows(null, body.Items("months").Select(m => new HubRow(
                    m.Str("month") ?? string.Empty,
                    m.Str("rarestName") is { } name ? Loc.hub_achievements_rarest(name) : null,
                    HubFormat.Number(m.Num("count")))).ToList(), Loc.hub_empty()),
                "by_game" => new HubRows(null, body.Items("games").Select(g => new HubRow(
                    g.Str("gameName") ?? string.Empty,
                    Join(HubFormat.Platform(g.Str("platform")), Loc.hub_library_achievements(HubFormat.Number(g.Num("unlocked")), HubFormat.Number(g.Num("total")))),
                    HubFormat.Percent(g.Num("completionPct")),
                    Cover(body, g.Str("gameId")),
                    Open: OpenGame(query, g.Str("gameId"), g.Str("gameName")),
                    IsGame: true)).ToList(), Loc.hub_empty()),
                _ => new HubRows(null, body.Items("achievements").Select(AchievementRow).ToList(), Loc.hub_empty())
            });
            return content;
        }

        private static HubRow AchievementRow(JsonElement achievement) => new(
            achievement.Str("name") ?? string.Empty,
            Join(
                achievement.Str("gameName"),
                achievement.Str("description"),
                HubFormat.Date(achievement.Date("unlockDate"))),
            achievement.Num("globalPercentage") is { } percent
                ? $"{Rarity(achievement.Str("rarity"))} ({HubFormat.Percent(percent)})"
                : Rarity(achievement.Str("rarity")),
            achievement.Str("iconUrl"));

        private static string Rarity(string? rarity) => rarity switch {
            "ultra_rare" => Loc.hub_rarity_ultra_rare(),
            "rare" => Loc.hub_rarity_rare(),
            "uncommon" => Loc.hub_rarity_uncommon(),
            "common" => Loc.hub_rarity_common(),
            _ => string.Empty
        };
    }
}
