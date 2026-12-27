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
    /// be swapped for its web version. A page without <paramref name="Load"/> exists only there.
    /// </summary>
    internal sealed record HubPage(
        string Id,
        string Title,
        Func<IGsHubClient, HubQuery, CancellationToken, Task<HubContent>>? Load,
        bool HasSearch = false,
        bool IsChat = false);

    /// <summary>
    /// The pages of the native dashboard, in the web hub's order. Each one reads the endpoints of
    /// the web hub's tab with the same id and turns the answer into blocks. All figures come from
    /// the server, never from the local library.
    /// </summary>
    internal static class GsHubPages {
        private const int PageSize = 50;
        private const int ChartDays = 14;

        /// <summary>How long to wait for an AI generation that outlives its request.</summary>
        internal static TimeSpan PollInterval = TimeSpan.FromSeconds(5);
        internal static int PollAttempts = 36;

        private static HubOption All => new(string.Empty, Loc.hub_filter_all());

        public static IReadOnlyList<HubPage> Create() => [
            new("home", Loc.hub_tab_home(), LoadHomeAsync),
            new("universe", Loc.hub_tab_universe(), null),
            new("timeline", Loc.hub_tab_timeline(), LoadTimelineAsync, HasSearch: true),
            new("wrapped", Loc.hub_tab_wrapped(), LoadWrappedAsync),
            new("dossier", Loc.hub_tab_dossier(), LoadDossierAsync),
            new("roast", Loc.hub_tab_roast(), LoadRoastAsync),
            new("chat", Loc.hub_tab_chat(), null, IsChat: true),
            new("recommendations", Loc.hub_tab_recommendations(), LoadRecommendationsAsync),
            new("library", Loc.hub_tab_library(), LoadLibraryAsync, HasSearch: true),
            new("lists", Loc.hub_tab_lists(), LoadListsAsync, HasSearch: true),
            new("achievements", Loc.hub_tab_achievements(), LoadAchievementsAsync, HasSearch: true),
            new("stats", Loc.hub_tab_stats(), LoadStatsAsync),
            new("atlas", Loc.hub_tab_atlas(), LoadAtlasAsync),
            new("social", Loc.hub_tab_social(), LoadSocialAsync),
            new("settings", Loc.hub_tab_settings(), null)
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
            { Error: "ai_consent_required" } => Loc.hub_error_ai_consent(),
            { Error: "library_empty" } => Loc.hub_error_library_empty(),
            { Status: 429 } => Loc.hub_error_rate_limited(),
            _ => Loc.native_dashboard_failed()
        };

        private static HubAction Change(IGsHubClient hub, string label, HttpMethod method, string url, object? body = null) =>
            new(label, async ct => {
                var response = await hub.SendAsync(method, url, body, ct);
                return response.IsSuccess ? null : Loc.hub_error_change_failed();
            });

        /// <summary>
        /// Starts an AI generation. The server answers when it is done, or after 45 seconds with
        /// the time it started; the result then has to be polled for.
        /// </summary>
        private static HubAction Generate(
            IGsHubClient hub,
            string url,
            string locale,
            Func<string, CancellationToken, Task<HubResponse>> poll) =>
            new(Loc.hub_generate(), async ct => {
                var response = await hub.SendAsync(HttpMethod.Post, url, new { forceRefresh = true, locale }, ct);
                if (!response.IsSuccess) {
                    return DescribeFailure(response);
                }

                var startedAt = response.Body.Str("startedAt");
                if (!response.Body.Flag("generating") || startedAt == null) {
                    return null;
                }

                var started = response.Body.Date("startedAt");
                for (var i = 0; i < PollAttempts; i++) {
                    await Task.Delay(PollInterval, ct);
                    var body = (await poll(startedAt, ct)).Body;
                    if (body.Flag("generationFailed")) {
                        return Loc.hub_error_generation_failed();
                    }

                    var result = body.At("data").ValueKind == JsonValueKind.Object ? body.At("data") : body;
                    if (result.Date("generatedAt") >= started) {
                        return null;
                    }
                }

                return Loc.hub_error_generation_slow();
            });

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

        private static HubBars PlaytimeBars(string title, JsonElement body, string path, Func<string?, string?>? name = null) =>
            new(title, HubFormat.Bars(
                body.Items(path).Select(i => (name == null ? i.Str("name") : name(i.Str("name")), i.Num("playtime") ?? 0)),
                HubFormat.Duration));

        private static HubChart DailyChart(JsonElement stats, DateOnly utcToday) {
            var perDay = PlaytimeByDate(stats).ToDictionary(d => d.date, d => d.seconds);
            var days = Enumerable.Range(0, ChartDays)
                .Select(i => utcToday.AddDays(i - ChartDays + 1))
                .Select(d => (d.ToString("%d", CultureInfo.CurrentCulture), d.ToString("D", CultureInfo.CurrentCulture), perDay.GetValueOrDefault(d)))
                .ToList();
            return new HubChart(Loc.native_dashboard_activity(), HubFormat.Columns(days, HubFormat.Duration), Loc.native_dashboard_no_activity());
        }

        private static HubChart MonthlyChart(JsonElement stats, DateOnly utcToday) {
            var perMonth = PlaytimeByDate(stats)
                .GroupBy(d => new DateOnly(d.date.Year, d.date.Month, 1))
                .ToDictionary(g => g.Key, g => g.Sum(d => d.seconds));
            var thisMonth = new DateOnly(utcToday.Year, utcToday.Month, 1);
            var months = Enumerable.Range(-11, 12)
                .Select(thisMonth.AddMonths)
                .Select(m => (m.ToString("MMM", CultureInfo.CurrentCulture), m.ToString("Y", CultureInfo.CurrentCulture), perMonth.GetValueOrDefault(m)))
                .ToList();
            return new HubChart(Loc.hub_stats_by_month(), HubFormat.Columns(months, HubFormat.Duration), Loc.hub_empty());
        }

        /// <summary>The server groups sessions by UTC day.</summary>
        private static IEnumerable<(DateOnly date, double seconds)> PlaytimeByDate(JsonElement stats) {
            foreach (var day in stats.Items("playtimeByDate")) {
                if (DateOnly.TryParseExact(day.Str("date"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) {
                    yield return (date, day.Num("playtime") ?? 0);
                }
            }
        }

        private static async Task<HubFilter> SourceFilterAsync(IGsHubClient hub, HubQuery query, string key, CancellationToken ct) {
            var sources = await TryGetAsync(hub, "hub/library-sources", ct);
            var options = sources.Items("sources")
                .Select(s => s.Str("source"))
                .Where(s => !string.IsNullOrEmpty(s))
                .Select(s => new HubOption(s!, HubFormat.Platform(s)));
            return new HubFilter(key, Loc.hub_filter_platform(), query.Get(key), [All, .. options]);
        }

        private static async Task<HubContent> LoadHomeAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var statsTask = GetAsync(hub, "hub/stats?period=all_time", ct);
            var nextTask = TryGetAsync(hub, "hub/play-next?limit=5", ct);
            var sessionsTask = TryGetAsync(hub, "hub/sessions?limit=5", ct);
            await Task.WhenAll(statsTask, nextTask, sessionsTask);
            var stats = statsTask.Result;

            return new HubContent {
                Blocks = {
                    SummaryTiles(stats),
                    DailyChart(stats, DateOnly.FromDateTime(DateTime.UtcNow)),
                    new HubBarGroup([
                        new HubBars(Loc.native_dashboard_most_played(), MostPlayed(stats)),
                        PlaytimeBars(Loc.native_dashboard_genres(), stats, "genres"),
                        PlaytimeBars(Loc.native_dashboard_by_source(), stats, "platforms", HubFormat.Platform)
                    ]),
                    new HubRows(Loc.hub_home_recent_sessions(), sessionsTask.Result.Items("sessions").Select(SessionRow).ToList(), Loc.hub_empty()),
                    new HubRows(Loc.hub_play_next_title(), nextTask.Result.Items("suggestions").Select(PlayNextRow).ToList(), Loc.hub_empty()),
                    new HubText(null, Loc.native_dashboard_scope())
                }
            };
        }

        private static HubTiles SummaryTiles(JsonElement stats) {
            var summary = stats.At("summary");
            return new HubTiles([
                new(Loc.native_dashboard_total_playtime(), HubFormat.Duration(summary.Num("totalPlaytime"))),
                new(Loc.native_dashboard_games(), HubFormat.Number(summary.Num("totalGames"))),

                // Named after play counts, but it is the number of games with playtime.
                new(Loc.native_dashboard_games_played(), HubFormat.Number(summary.Num("totalPlayCount"))),
                new(Loc.native_dashboard_sessions(), HubFormat.Number(summary.Num("totalSessions"))),
                new(Loc.native_dashboard_streak(), HubFormat.Number(summary.Num("currentStreak"))),
                new(Loc.native_dashboard_achievements(), HubFormat.Number(summary.Num("totalAchievementsUnlocked")))
            ]);
        }

        private static IReadOnlyList<HubBar> MostPlayed(JsonElement stats) =>
            HubFormat.Bars(stats.Items("playtime").Select(g => (g.Str("gameTitle"), g.Num("playtime") ?? 0)), HubFormat.Duration);

        private static HubRow SessionRow(JsonElement session) => new(
            session.Str("gameTitle") ?? string.Empty,
            Join(HubFormat.DateAndTime(session.Date("startedAt")), HubFormat.Platform(session.Str("platform"))),
            session.Flag("isActive") ? Loc.hub_session_active() : HubFormat.Duration(session.Num("duration")));

        private static HubRow PlayNextRow(JsonElement game) => new(
            game.Str("gameTitle") ?? string.Empty,
            string.Join(" · ", game.Items("reasons").Where(r => r.ValueKind == JsonValueKind.String).Select(r => r.GetString())),
            game.Num("mainStoryHours") is { } hours ? Loc.hub_main_story(HubFormat.Hours(hours)) : null,
            game.Str("coverUrl"));

        private static async Task<HubContent> LoadTimelineAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var body = await GetAsync(hub, Url("hub/timeline",
                ("eventTypes", query.Get("type")),
                ("source", query.Get("source")),
                ("search", query.Search),
                ("limit", Text(PageSize)),
                ("offset", Text(query.Offset))), ct);

            var content = Paged(body, query);
            content.Filters.Add(new HubFilter("type", Loc.hub_filter_show(), query.Get("type"), [
                All,
                new("session", Loc.native_dashboard_sessions()),
                new("achievement_unlocked", Loc.hub_tab_achievements()),
                new("game_added", Loc.hub_event_game_added()),
                new("first_played", Loc.hub_event_first_played())
            ]));
            content.Filters.Add(await SourceFilterAsync(hub, query, "source", ct));
            content.Blocks.Add(new HubRows(null, body.Items("events").Select(TimelineRow).ToList(), Loc.hub_empty()));
            return content;
        }

        private static HubRow TimelineRow(JsonElement item) {
            var title = item.Str("game.title") ?? string.Empty;
            var place = Join(HubFormat.DateAndTime(item.Date("timestamp")), HubFormat.Platform(item.Str("platform")));
            return item.Str("type") switch {
                "session" => new HubRow(title, place, HubFormat.Duration(item.Num("metadata.sessionDuration"))),
                "achievement_unlocked" => new HubRow(item.Str("metadata.achievementName") ?? title, Join(title, place), Loc.hub_event_achievement(), item.Str("metadata.iconUrl")),
                "game_added" => new HubRow(title, place, Loc.hub_event_game_added()),
                "first_played" => new HubRow(title, place, Loc.hub_event_first_played()),
                _ => new HubRow(title, place)
            };
        }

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
            ]));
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
            content.Blocks.Add(new HubRows(null, body.Items("games").Select(g => LibraryRow(hub, body, g)).ToList(), Loc.hub_library_empty()));
            return content;
        }

        private static HubRow LibraryRow(IGsHubClient hub, JsonElement body, JsonElement game) {
            var id = game.Str("gameId");
            var isFavorite = game.Flag("isFavorite");
            var isHidden = game.Flag("isHidden");
            var platforms = game.Items("platformOwnership")
                .Select(p => HubFormat.Platform(p.Str("subSource") ?? p.Str("source")))
                .Distinct();
            var unlocked = game.Num("achievementsUnlocked") ?? 0;
            var total = game.Num("achievementsTotal") ?? 0;

            // The server cannot change a game it has not matched to its catalog.
            IReadOnlyList<HubAction>? actions = id == null ? null : [
                Change(hub, isFavorite ? Loc.hub_action_unfavorite() : Loc.hub_action_favorite(), HttpMethod.Patch, $"hub/library/{id}/favorite", new { isFavorite = !isFavorite }),
                Change(hub, isHidden ? Loc.hub_action_unhide() : Loc.hub_action_hide(), HttpMethod.Patch, $"hub/library/{id}/hidden", new { isHidden = !isHidden })
            ];

            return new HubRow(
                (isFavorite ? "★ " : string.Empty) + game.Str("title"),
                Join(
                    string.Join(", ", platforms),
                    Status(game.Str("completionStatus")),
                    total > 0 ? Loc.hub_library_achievements(HubFormat.Number(unlocked), HubFormat.Number(total)) : null,
                    game.Date("lastPlayedAt") is { } played ? Loc.hub_library_last_played(HubFormat.Date(played)) : null),
                HubFormat.Duration(game.Num("totalPlaytime")),
                Cover(body, game.Str("imageGameId") ?? id),
                actions);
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
                return new HubContent { Blocks = { new HubText(null, Loc.hub_lists_none()) } };
            }

            // The selected list may have been deleted on the web since.
            var slug = slugs.Contains(query.Get("list")) ? query.Get("list") : slugs[0];
            var filter = query.Get("filter", "all");
            var sort = query.Get("sort", "default");
            var list = (await GetAsync(hub, Url($"hub/lists/{Uri.EscapeDataString(slug)}",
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
            content.Blocks.Add(new HubRows(list.Str("description"), list.Items("items").Select(i => ListRow(hub, slug, list, i)).ToList(), Loc.hub_lists_empty()));
            return content;
        }

        private static HubRow ListRow(IGsHubClient hub, string slug, JsonElement list, JsonElement item) {
            var id = item.Str("gameId");

            // A smart list is computed, so a game leaves it when its status changes.
            var action = list.Flag("isSmart")
                ? Change(hub, Loc.hub_action_complete(), HttpMethod.Patch, $"hub/lists/backlog/{id}/complete", new { status = "completed" })
                : Change(hub, Loc.hub_action_remove(), HttpMethod.Delete, $"hub/lists/{Uri.EscapeDataString(slug)}/items/{id}");
            return new HubRow(
                item.Str("title") ?? string.Empty,
                item.Str("note"),
                item.Num("playtimeSec") is > 0 and var seconds ? HubFormat.Duration(seconds) : null,
                null,
                id == null ? null : [action]);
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
            ]));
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
                    Cover(body, g.Str("gameId")))).ToList(), Loc.hub_empty()),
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

        private static async Task<HubContent> LoadStatsAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var period = query.Get("period", "all_time");
            var stats = await GetAsync(hub, Url("hub/stats", ("period", period), ("source", query.Get("source"))), ct);
            var summary = stats.At("summary");
            var completion = stats.At("completionStats");
            var today = DateOnly.FromDateTime(DateTime.UtcNow);

            var content = new HubContent {
                Filters = {
                    new HubFilter("period", Loc.hub_filter_period(), period, [
                        new("all_time", Loc.hub_period_all()),
                        new("365d", Loc.hub_period_year()),
                        new("30d", Loc.hub_period_month()),
                        new("7d", Loc.hub_period_week())
                    ]),
                    await SourceFilterAsync(hub, query, "source", ct)
                },
                Blocks = {
                    SummaryTiles(stats),
                    new HubTiles(StatsDetails(summary).ToList()),
                    period is "7d" or "30d" ? DailyChart(stats, today) : MonthlyChart(stats, today),
                    new HubBarGroup([
                        new HubBars(Loc.native_dashboard_most_played(), MostPlayed(stats)),
                        PlaytimeBars(Loc.native_dashboard_genres(), stats, "genres"),
                        PlaytimeBars(Loc.native_dashboard_by_source(), stats, "platforms", HubFormat.Platform),
                        PlaytimeBars(Loc.hub_stats_themes(), stats, "themes"),
                        PlaytimeBars(Loc.hub_stats_companies(), stats, "companies"),
                        PlaytimeBars(Loc.hub_stats_franchises(), stats, "franchises"),
                        PlaytimeBars(Loc.hub_stats_modes(), stats, "gameModes"),
                        PlaytimeBars(Loc.hub_stats_perspectives(), stats, "playerPerspectives"),
                        PlaytimeBars(Loc.hub_stats_engines(), stats, "engines"),
                        new HubBars(Loc.hub_stats_release_years(), HubFormat.Bars(stats.Items("gamesByReleaseYear").Select(y => (y.Str("year"), y.Num("count") ?? 0)), HubFormat.Number)),
                        new HubBars(Loc.hub_stats_achievement_years(), HubFormat.Bars(stats.Items("achievementsByYear").Select(y => (y.Str("year"), y.Num("count") ?? 0)), HubFormat.Number)),
                        new HubBars(Loc.hub_stats_completion(), HubFormat.Bars([
                            (Loc.hub_status_not_started(), completion.Num("completionTiers.notStarted") ?? 0),
                            (Loc.hub_status_in_progress(), completion.Num("completionTiers.inProgress") ?? 0),
                            (Loc.hub_stats_halfway(), completion.Num("completionTiers.halfway") ?? 0),
                            (Loc.hub_status_beaten(), completion.Num("completionTiers.beaten") ?? 0),
                            (Loc.hub_stats_overplayed(), completion.Num("completionTiers.overplayed") ?? 0)
                        ], HubFormat.Number))
                    ]),
                    new HubRows(Loc.hub_stats_almost_done(), completion.Items("topAlmostDone").Select(g => new HubRow(
                        g.Str("gameTitle") ?? string.Empty,
                        Loc.hub_main_story(HubFormat.Hours(g.Num("mainStoryHours"))),
                        HubFormat.Percent(g.Num("completionPct")),
                        Cover(stats, g.Str("gameId")))).ToList(), Loc.hub_empty()),
                    new HubText(null, Loc.native_dashboard_scope())
                }
            };
            return content;
        }

        private static IEnumerable<HubTile> StatsDetails(JsonElement summary) {
            yield return new(Loc.hub_stats_longest_streak(), HubFormat.Number(summary.Num("longestStreak")));
            yield return new(Loc.hub_stats_average_session(), HubFormat.Duration(summary.Num("averageSessionDuration")));
            yield return new(Loc.hub_achievements_completion(), HubFormat.Percent(summary.Num("completionRate")));
            if (summary.Num("longestSessionDurationSec") is { } longest) {
                yield return new(Loc.hub_stats_longest_session(), Join(HubFormat.Duration(longest), summary.Str("longestSessionGameTitle")));
            }

            // 0 is Sunday, as in DayOfWeek.
            if (summary.Num("mostPlayedDayOfWeek") is >= 0 and <= 6 and var day) {
                yield return new(Loc.hub_stats_favorite_day(), CultureInfo.CurrentCulture.DateTimeFormat.GetDayName((DayOfWeek)(int)day));
            }

            if (summary.Str("oldestGameTitle") is { } oldest) {
                yield return new(Loc.hub_stats_oldest_game(), Join(oldest, summary.Str("oldestGameAddedYear")));
            }
        }

        private static async Task<HubContent> LoadRecommendationsAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            const string AiUrl = "hub/ai-recommendations";
            var locale = Locale();
            var nextTask = GetAsync(hub, Url("hub/play-next", ("limit", "20"), ("mood", query.Get("mood")), ("availableMinutes", query.Get("minutes"))), ct);
            var aiTask = hub.SendAsync(HttpMethod.Post, AiUrl, new { cacheOnly = true, locale }, ct);
            await Task.WhenAll(nextTask, aiTask);
            var ai = aiTask.Result;

            return new HubContent {
                Filters = {
                    new HubFilter("mood", Loc.hub_filter_mood(), query.Get("mood"), [
                        All,
                        new("relaxing", Loc.hub_mood_relaxing()),
                        new("challenging", Loc.hub_mood_challenging()),
                        new("short", Loc.hub_mood_short()),
                        new("long", Loc.hub_mood_long())
                    ]),
                    new HubFilter("minutes", Loc.hub_filter_time(), query.Get("minutes"), [
                        All,
                        .. new[] { 30, 60, 120, 240 }.Select(m => new HubOption(Text(m), HubFormat.Duration(m * 60)))
                    ])
                },
                Blocks = {
                    new HubRows(Loc.hub_play_next_title(), nextTask.Result.Items("suggestions").Select(PlayNextRow).ToList(), Loc.hub_empty()),
                    ai.Body.Str("data.profile_summary") is { Length: > 0 } summary
                        ? new HubText(Loc.hub_ai_picks_title(), HubFormat.PlainText(summary))
                        : new HubText(Loc.hub_ai_picks_title(), ai.IsSuccess ? Loc.hub_ai_none() : DescribeFailure(ai)),
                    new HubButtons([Generate(hub, AiUrl, locale, (startedAt, token) =>
                        hub.SendAsync(HttpMethod.Post, AiUrl, new { cacheOnly = true, locale, generationStartedAt = startedAt }, token))]),
                    new HubRows(null, ai.Body.Items("data.recommendations").Select(r => AiPickRow(hub, r)).ToList(), string.Empty)
                }
            };
        }

        private static HubRow AiPickRow(IGsHubClient hub, JsonElement pick) => new(
            pick.Str("title") ?? string.Empty,
            HubFormat.PlainText(pick.Str("reasoning")),
            null,
            null,
            long.TryParse(pick.Str("game_db_id"), NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                ? [Change(hub, Loc.hub_action_wishlist(), HttpMethod.Post, "hub/lists/wishlist/items", new { gameIds = new[] { id } })]
                : null);

        /// <summary>The server falls back to English for a language it does not write in.</summary>
        internal static string Locale() => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

        private static async Task<HubContent> LoadDossierAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var locale = Locale();
            var latestUrl = Url("hub/dossier/latest", ("locale", locale));
            var dossier = await GetAsync(hub, latestUrl, ct);
            var text = HubFormat.PlainText(dossier.Str("dossier"));
            return new HubContent {
                Blocks = {
                    new HubButtons([Generate(hub, "hub/dossier/generate", locale, (startedAt, token) =>
                        hub.SendAsync(HttpMethod.Get, Url("hub/dossier/latest", ("locale", locale), ("generationStartedAt", startedAt)), null, token))]),
                    new HubText(HubFormat.Date(dossier.Date("generatedAt") ?? dossier.Date("createdAt")), text.Length > 0 ? text : Loc.hub_ai_none()),
                    new HubRows(Loc.hub_dossier_notes(), dossier.Items("boardData.notes")
                        .Where(n => !string.IsNullOrEmpty(n.Str("content")))
                        .Select(n => new HubRow(n.Str("title") ?? n.Str("gameTitle") ?? string.Empty, HubFormat.PlainText(n.Str("content")), null, n.Str("imageUrl")))
                        .ToList(), Loc.hub_empty())
                }
            };
        }

        private static async Task<HubContent> LoadRoastAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            const string RoastUrl = "hub/ai-roast-v2";
            var locale = Locale();
            var roast = Require(await hub.SendAsync(HttpMethod.Post, RoastUrl, new { cacheOnly = true, locale }, ct)).At("data");
            return new HubContent {
                Blocks = {
                    new HubButtons([Generate(hub, RoastUrl, locale, (startedAt, token) =>
                        hub.SendAsync(HttpMethod.Post, RoastUrl, new { cacheOnly = true, locale, generationStartedAt = startedAt }, token))]),
                    new HubRows(HubFormat.Date(roast.Date("generatedAt")), roast.Items("findings")
                        .Select(f => new HubRow(HubFormat.PlainText(f.Str("finding"))))
                        .ToList(), Loc.hub_ai_none())
                }
            };
        }

        private static async Task<HubContent> LoadWrappedAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var response = await GetAsync(hub, Url("hub/wrapped", ("year", query.Get("year"))), ct);
            var data = response.At("data");
            var thisYear = DateTime.UtcNow.Year;
            var year = query.Get("year", response.Str("year") ?? Text(thisYear));
            var months = data.Items("monthlyPlaytime")
                .Where(m => m.Num("month") is >= 1 and <= 12)
                .Select(m => (month: (int)m.Num("month")!.Value, seconds: (m.Num("playtimeHours") ?? 0) * 3600))
                .Select(m => (
                    CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedMonthName(m.month),
                    CultureInfo.CurrentCulture.DateTimeFormat.GetMonthName(m.month),
                    m.seconds))
                .ToList();

            HubBars Hours(string title, string path, string name, Func<string?, string?>? format = null) =>
                new(title, HubFormat.Bars(data.Items(path).Select(i => (format == null ? i.Str(name) : format(i.Str(name)), i.Num("playtimeHours") ?? 0)), HubFormat.Hours));

            var content = new HubContent {
                Filters = {
                    new HubFilter("year", Loc.hub_filter_year(), year,
                        Enumerable.Range(0, 5).Select(i => Text(thisYear - i)).Append(year).Distinct().Select(y => new HubOption(y, y)).ToList())
                },
                Blocks = {
                    new HubTiles([
                        new(Loc.native_dashboard_total_playtime(), HubFormat.Hours(data.Num("totalPlaytimeHours"))),
                        new(Loc.native_dashboard_games_played(), HubFormat.Number(data.Num("uniqueGamesPlayed"))),
                        new(Loc.native_dashboard_sessions(), HubFormat.Number(data.Num("totalSessions"))),
                        new(Loc.hub_wrapped_new_games(), HubFormat.Number(data.Num("newGamesAdded"))),
                        new(Loc.hub_stats_longest_streak(), HubFormat.Number(data.Num("longestStreak"))),
                        new(Loc.native_dashboard_achievements(), HubFormat.Number(data.Num("achievementCount")))
                    ]),
                    new HubChart(Loc.hub_stats_by_month(), HubFormat.Columns(months, HubFormat.Duration), Loc.hub_empty()),
                    new HubBarGroup([
                        Hours(Loc.native_dashboard_most_played(), "topGames", "title"),
                        Hours(Loc.native_dashboard_genres(), "topGenres", "name"),
                        Hours(Loc.native_dashboard_by_source(), "platformBreakdown", "platform", HubFormat.Platform)
                    ])
                }
            };
            if (data.Str("gamingPersonality") is { Length: > 0 } personality) {
                content.Blocks.Insert(0, new HubText(Loc.hub_wrapped_personality(), personality));
            }

            if (response.Str("aiNarrative") is { Length: > 0 } narrative) {
                content.Blocks.Add(new HubText(Loc.hub_wrapped_story(), HubFormat.PlainText(narrative)));
            }

            return content;
        }

        private static async Task<HubContent> LoadAtlasAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var placesTask = GetAsync(hub, "hub/atlas/places", ct);
            var periodsTask = GetAsync(hub, "hub/atlas/periods", ct);
            await Task.WhenAll(placesTask, periodsTask);

            static HubBars Places(string title, JsonElement body, string path, string name) =>
                new(title, HubFormat.Bars(body.Items(path).Select(p => (p.Str(name), p.Num("totalPlaytimeSec") ?? 0)), HubFormat.Duration, 25));

            var content = new HubContent {
                Blocks = {
                    new HubBarGroup([
                        Places(Loc.hub_atlas_countries(), placesTask.Result, "real", "countryName"),
                        Places(Loc.hub_atlas_worlds(), placesTask.Result, "fictional", "fictionalWorld"),
                        Places(Loc.hub_atlas_eras(), periodsTask.Result, "periods", "eraLabel")
                    ])
                }
            };
            if (placesTask.Result.Num("pendingEnrichmentCount") is > 0 and var pending) {
                content.Blocks.Add(new HubText(null, Loc.hub_atlas_pending(HubFormat.Number(pending))));
            }

            return content;
        }

        private static async Task<HubContent> LoadSocialAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var view = query.Get("view", "friends");
            var content = new HubContent {
                Filters = {
                    new HubFilter("view", Loc.hub_filter_show(), view, [
                        new("friends", Loc.hub_social_friends()),
                        new("leaderboard", Loc.hub_social_leaderboard()),
                        new("discovery", Loc.hub_social_discovery()),
                        new("servers", Loc.hub_social_servers()),
                        new("accounts", Loc.hub_social_accounts())
                    ])
                }
            };
            var rows = view switch {
                "leaderboard" => (await GetAsync(hub, "hub/social/leaderboard", ct)).Items("entries").Select((e, i) => new HubRow(
                    $"{i + 1}. {(e.Flag("isCurrentUser") ? Loc.hub_social_you(e.Str("displayName") ?? string.Empty) : e.Str("displayName"))}",
                    null,
                    HubFormat.Duration(e.Num("totalPlaytimeSec")),
                    e.Str("avatarUrl"))),
                "discovery" => (await GetAsync(hub, "hub/social/friend-games?view=discovery", ct)).Items("games").Select(g => new HubRow(
                    g.Str("title") ?? string.Empty,
                    string.Join(", ", g.Items("friendNames").Where(n => n.ValueKind == JsonValueKind.String).Select(n => n.GetString())),
                    g.Num("avgPlaytimeHours") is { } hours ? Loc.hub_social_average(HubFormat.Hours(hours)) : null)),
                "servers" => (await GetAsync(hub, "hub/social", ct)).Items("servers.items").Select(s => new HubRow(
                    s.Str("name") ?? string.Empty,
                    HubFormat.Date(s.Date("joinedAt")),
                    null,
                    s.Str("iconUrl"))),
                "accounts" => (await GetAsync(hub, "hub/social", ct)).Items("linkedAccounts.items").Select(a => new HubRow(
                    a.Str("connectionName") ?? string.Empty,
                    HubFormat.Platform(a.Str("connectionType")))),
                _ => await LoadFriendsAsync(hub, ct)
            };
            content.Blocks.Add(new HubRows(null, rows.ToList(), Loc.hub_social_empty()));
            return content;
        }

        /// <summary>Steam and Xbox friends are separate requests, and an account can lack either.</summary>
        private static async Task<IEnumerable<HubRow>> LoadFriendsAsync(IGsHubClient hub, CancellationToken ct) {
            var steamTask = GetAsync(hub, "hub/social/friend-games", ct);
            var xboxTask = TryGetAsync(hub, "hub/social/friend-games?platform=xbox", ct);
            await Task.WhenAll(steamTask, xboxTask);
            return steamTask.Result.Items("friends").Select(f => (friend: f, platform: "Steam"))
                .Concat(xboxTask.Result.Items("friends").Select(f => (friend: f, platform: "Xbox")))
                .Select(f => new HubRow(
                    f.friend.Str("displayName") ?? string.Empty,
                    Join(f.platform, string.Join(", ", f.friend.Items("topGames").Select(g => g.Str("title")))),
                    Loc.hub_social_shared(HubFormat.Number(f.friend.Num("sharedGames"))),
                    f.friend.Str("avatarUrl")));
        }
    }
}
