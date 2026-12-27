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
        private const int ChartDays = 14;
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

        /// <summary>
        /// Starts an AI generation. The server answers when it is done, or after 45 seconds with
        /// the time it started; the result then has to be polled for.
        /// </summary>
        private static HubAction Generate(
            IGsHubClient hub,
            HubQuery query,
            string url,
            string locale,
            Func<string, CancellationToken, Task<HubResponse>> poll) {
            HubAction? generate = null;
            generate = new HubAction(Loc.hub_generate(), async ct => {
                var response = await hub.SendAsync(HttpMethod.Post, url, new { forceRefresh = true, locale }, ct);
                if (response.Error == ConsentRequired) {
                    query.Open(Loc.hub_consent_title(), (consentHub, consent, token) => LoadConsentAsync(consentHub, consent, generate, token));
                    return null;
                }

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
            }) { IsPrimary = true };
            return generate;
        }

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
            var nextTask = TryGetAsync(hub, "hub/play-next?limit=12", ct);
            var sessionsTask = TryGetAsync(hub, "hub/sessions?limit=5", ct);
            var playingTask = TryGetAsync(hub, "hub/now-playing", ct);
            await Task.WhenAll(statsTask, nextTask, sessionsTask, playingTask);
            var stats = statsTask.Result;

            var content = new HubContent {
                Blocks = {
                    SummaryTiles(stats),
                    DailyChart(stats, DateOnly.FromDateTime(DateTime.UtcNow)),
                    new HubRows(Loc.native_dashboard_most_played(), stats.Items("playtime")
                        .OrderByDescending(g => g.Num("playtime") ?? 0)
                        .Take(ShelfSize)
                        .Select(g => new HubRow(
                            g.Str("gameTitle") ?? string.Empty,
                            Value: HubFormat.Duration(g.Num("playtime")),
                            ImageUrl: Cover(stats, g.Str("gameId")),
                            Open: OpenGame(query, g.Str("gameId"), g.Str("gameTitle")),
                            IsGame: true))
                        .ToList(), Loc.hub_empty(), HubLayout.Shelf),
                    new HubRows(Loc.hub_play_next_title(), nextTask.Result.Items("suggestions").Select(g => PlayNextRow(query, g)).ToList(), Loc.hub_empty(), HubLayout.Shelf),
                    new HubRows(Loc.hub_home_recent_sessions(), sessionsTask.Result.Items("sessions").Select(s => SessionRow(query, s)).ToList(), Loc.hub_empty()),
                    new HubBarGroup([
                        PlaytimeBars(Loc.native_dashboard_genres(), stats, "genres"),
                        PlaytimeBars(Loc.native_dashboard_by_source(), stats, "platforms", HubFormat.Platform)
                    ]),
                    new HubText(null, stats.Num("summary.totalPlaytime") > 0 ? Loc.native_dashboard_scope() : Loc.hub_home_no_playtime())
                }
            }.WithoutEmptyBlocks();
            if (NowPlaying(query, playingTask.Result) is { } playing) {
                content.Blocks.Insert(0, playing);
            }

            return content;
        }

        private static HubRows? NowPlaying(HubQuery query, JsonElement body) {
            HubRow Row(JsonElement item, string label, string? detail) => new(
                item.Str("game.title") ?? string.Empty,
                detail,
                label,
                ImageUrl: item.Str("game.coverUrl"),
                Open: OpenGame(query, item.Str("game.gameId"), item.Str("game.title")),
                IsGame: true);

            if (body.Str("status") == "playing" && body.Str("primary.game.title") != null) {
                return new HubRows(null, body.Items("others")
                    .Prepend(body.At("primary"))
                    .Select(p => Row(p, Loc.hub_session_active(), Join(HubFormat.Platform(p.Str("source")), p.Str("device"), Loc.hub_playing_since(HubFormat.DateAndTime(p.Date("startedAt"))))))
                    .ToList(), string.Empty, HubLayout.Hero);
            }

            return body.Str("lastPlayed.game.title") == null
                ? null
                : new HubRows(null, [Row(body.At("lastPlayed"), Loc.hub_sort_last_played(), HubFormat.DateAndTime(body.Date("lastPlayed.lastPlayedAt")))], string.Empty, HubLayout.Hero);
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

        private static HubRow SessionRow(HubQuery query, JsonElement session) => new(
            session.Str("gameTitle") ?? string.Empty,
            Join(HubFormat.DateAndTime(session.Date("startedAt")), HubFormat.Platform(session.Str("platform"))),
            session.Flag("isActive") ? Loc.hub_session_active() : HubFormat.Duration(session.Num("duration")),
            Open: OpenGame(query, session.Str("gameId"), session.Str("gameTitle")),
            IsGame: true);

        private static HubRow PlayNextRow(HubQuery query, JsonElement game) => new(
            game.Str("gameTitle") ?? string.Empty,
            string.Join(" · ", game.Items("reasons").Where(r => r.ValueKind == JsonValueKind.String).Select(r => r.GetString())),
            game.Num("mainStoryHours") is { } hours ? Loc.hub_main_story(HubFormat.Hours(hours)) : null,
            game.Str("coverUrl"),
            Open: OpenGame(query, game.Str("gameId"), game.Str("gameTitle")),
            IsGame: true);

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
            foreach (var day in body.Items("events").GroupBy(e => e.Date("timestamp")?.ToLocalTime().Date)) {
                content.Blocks.Add(new HubRows(day.Key?.ToString("D", CultureInfo.CurrentCulture), day.Select(e => TimelineRow(query, e)).ToList(), string.Empty));
            }

            if (content.Blocks.Count == 0) {
                content.Blocks.Add(new HubText(null, Loc.hub_empty()));
            }

            return content;
        }

        private static HubRow TimelineRow(HubQuery query, JsonElement item) {
            var title = item.Str("game.title") ?? string.Empty;
            var place = Join(HubFormat.Time(item.Date("timestamp")), HubFormat.Platform(item.Str("platform")));
            var open = OpenGame(query, item.Str("game.gameId"), title);
            return item.Str("type") switch {
                "session" => new HubRow(title, place, HubFormat.Duration(item.Num("metadata.sessionDuration")), Open: open, IsGame: true),
                "achievement_unlocked" => new HubRow(item.Str("metadata.achievementName") ?? title, Join(title, place), Loc.hub_event_achievement(), item.Str("metadata.iconUrl")),
                "game_added" => new HubRow(title, place, Loc.hub_event_game_added(), Open: open, IsGame: true),
                "first_played" => new HubRow(title, place, Loc.hub_event_first_played(), Open: open, IsGame: true),
                _ => new HubRow(title, place, Open: open, IsGame: true)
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

        private static async Task<HubContent> LoadStatsAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var period = query.Get("period", "all_time");
            var statsTask = GetAsync(hub, Url("hub/stats", ("period", period), ("source", query.Get("source"))), ct);
            var insightsTask = TryGetAsync(hub, Url("hub/insights", ("period", period), ("source", query.Get("source"))), ct);
            await Task.WhenAll(statsTask, insightsTask);
            var stats = statsTask.Result;
            var insights = insightsTask.Result;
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
                    ]) { IsTabs = true },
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
                        ], HubFormat.Number)),
                        Buckets(Loc.hub_stats_playtime_spread(), insights, "playtimeStats.distribution", "value"),
                        Buckets(Loc.hub_stats_backlog(), insights, "gameStats.backlogBreakdown", "size"),
                        new HubBars(Loc.hub_stats_release_playtime(), HubFormat.Bars(insights.Items("gameStats.releaseTimeline").Select(y => (y.Str("year"), y.Num("seconds") ?? 0)), HubFormat.Duration))
                    ]),
                    new HubRows(Loc.hub_stats_almost_done(), completion.Items("topAlmostDone").Select(g => new HubRow(
                        g.Str("gameTitle") ?? string.Empty,
                        Loc.hub_main_story(HubFormat.Hours(g.Num("mainStoryHours"))),
                        HubFormat.Percent(g.Num("completionPct")),
                        Cover(stats, g.Str("gameId")),
                        Open: OpenGame(query, g.Str("gameId"), g.Str("gameTitle")),
                        IsGame: true)).ToList(), Loc.hub_empty()),
                    new HubText(null, Loc.native_dashboard_scope())
                }
            };
            return content;
        }

        private static HubBars Buckets(string title, JsonElement body, string path, string value) =>
            new(title, HubFormat.Bars(body.Items(path).Select(b => (Bucket(b.Str("bucketKey")), b.Num(value) ?? 0)), HubFormat.Number));

        private static string? Bucket(string? key) => key switch {
            "lt1h" => Loc.hub_bucket_under(HubFormat.Hours(1)),
            "h1to10" => Loc.hub_bucket_range(HubFormat.Hours(1), HubFormat.Hours(10)),
            "h10to50" => Loc.hub_bucket_range(HubFormat.Hours(10), HubFormat.Hours(50)),
            "h50to100" => Loc.hub_bucket_range(HubFormat.Hours(50), HubFormat.Hours(100)),
            "h100plus" => Loc.hub_bucket_over(HubFormat.Hours(100)),
            "unplayed" => Loc.hub_library_unplayed(),
            "started" => Loc.hub_bucket_under(HubFormat.Hours(2)),
            "played" => Loc.hub_bucket_range(HubFormat.Hours(2), HubFormat.Hours(50)),
            "dedicated" => Loc.hub_bucket_over(HubFormat.Hours(50)),
            _ => null
        };

        private static IEnumerable<HubTile> StatsDetails(JsonElement summary) {
            yield return new(Loc.hub_stats_longest_streak(), HubFormat.Number(summary.Num("longestStreak")));
            yield return new(Loc.hub_stats_average_session(), HubFormat.Duration(summary.Num("averageSessionDuration")));
            yield return new(Loc.hub_achievements_completion(), HubFormat.Percent(summary.Num("completionRate")));
            if (summary.Num("longestSessionDurationSec") is { } longest) {
                yield return new(Loc.hub_stats_longest_session(), HubFormat.Duration(longest), summary.Str("longestSessionGameTitle"));
            }

            // 0 is Sunday, as in DayOfWeek.
            if (summary.Num("mostPlayedDayOfWeek") is >= 0 and <= 6 and var day) {
                yield return new(Loc.hub_stats_favorite_day(), CultureInfo.CurrentCulture.DateTimeFormat.GetDayName((DayOfWeek)(int)day));
            }

            if (summary.Str("oldestGameTitle") is { } oldest) {
                yield return new(Loc.hub_stats_oldest_game(), oldest, summary.Str("oldestGameAddedYear"));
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
                    new HubRows(Loc.hub_play_next_title(), nextTask.Result.Items("suggestions").Select(g => PlayNextRow(query, g)).ToList(), Loc.hub_empty(), HubLayout.Covers),
                    ai.Body.Str("data.profile_summary") is { Length: > 0 } summary
                        ? new HubText(Loc.hub_ai_picks_title(), HubFormat.PlainText(summary))
                        : new HubText(Loc.hub_ai_picks_title(), ai.IsSuccess ? Loc.hub_ai_none() : DescribeFailure(ai)),
                    new HubButtons([Generate(hub, query, AiUrl, locale, (startedAt, token) =>
                        hub.SendAsync(HttpMethod.Post, AiUrl, new { cacheOnly = true, locale, generationStartedAt = startedAt }, token))]),
                    new HubRows(null, ai.Body.Items("data.recommendations").Select(r => AiPickRow(hub, ai.Body.At("data"), r)).ToList(), string.Empty, HubLayout.Cards)
                }
            };
        }

        private static HubRow AiPickRow(IGsHubClient hub, JsonElement data, JsonElement pick) => new(
            pick.Str("title") ?? string.Empty,
            HubFormat.PlainText(pick.Str("reasoning")),
            null,
            Cover(data, pick.Str("game_db_id")),
            long.TryParse(pick.Str("game_db_id"), NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                ? [Change(hub, Loc.hub_action_wishlist(), HttpMethod.Post, "hub/lists/wishlist/items", new { gameIds = new[] { id } })]
                : null,
            IsGame: true);

        /// <summary>The server falls back to English for a language it does not write in.</summary>
        internal static string Locale() => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

        private static async Task<HubContent> LoadDossierAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var locale = Locale();
            var latestUrl = Url("hub/dossier/latest", ("locale", locale));
            var dossier = await GetAsync(hub, latestUrl, ct);
            var text = HubFormat.PlainText(dossier.Str("dossier"));
            return new HubContent {
                Blocks = {
                    new HubButtons(GsHubShell.Actions(Generate(hub, query, "hub/dossier/generate", locale, (startedAt, token) =>
                        hub.SendAsync(HttpMethod.Get, Url("hub/dossier/latest", ("locale", locale), ("generationStartedAt", startedAt)), null, token)), text.Length > 0 ? GsHubShell.Copy(text) : null)),
                    new HubText(HubFormat.Date(dossier.Date("generatedAt") ?? dossier.Date("createdAt")), text.Length > 0 ? text : Loc.hub_ai_none()),
                    new HubRows(Loc.hub_dossier_notes(), dossier.Items("boardData.notes")
                        .Where(n => !string.IsNullOrEmpty(n.Str("content")))
                        .Select(n => new HubRow(n.Str("title") ?? n.Str("gameTitle") ?? string.Empty, HubFormat.PlainText(n.Str("content")), null, n.Str("imageUrl")))
                        .ToList(), string.Empty, HubLayout.Cards)
                }
            }.WithoutEmptyBlocks();
        }

        private static async Task<HubContent> LoadRoastAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            const string RoastUrl = "hub/ai-roast-v2";
            var locale = Locale();
            var response = await hub.SendAsync(HttpMethod.Post, RoastUrl, new { cacheOnly = true, locale }, ct);
            var needsConsent = response.Error == ConsentRequired;
            var roast = needsConsent ? default : Require(response).At("data");
            return new HubContent {
                Blocks = {
                    new HubButtons([Generate(hub, query, RoastUrl, locale, (startedAt, token) =>
                        hub.SendAsync(HttpMethod.Post, RoastUrl, new { cacheOnly = true, locale, generationStartedAt = startedAt }, token))]),
                    new HubRows(HubFormat.Date(roast.Date("generatedAt")), roast.Items("findings")
                        .Select(f => (finding: f, game: f.At("related_game_ids") is { ValueKind: JsonValueKind.Array } ids && ids.GetArrayLength() > 0 ? ids[0].ToString() : null))
                        .Select(f => new HubRow(HubFormat.PlainText(f.finding.Str("finding")), ImageUrl: Cover(response.Body, f.game), IsGame: f.game != null))
                        .ToList(), needsConsent ? Loc.hub_error_ai_consent() : Loc.hub_ai_none(), HubLayout.Cards)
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
                    new HubRows(Loc.native_dashboard_most_played(), data.Items("topGames")
                        .Select(g => new HubRow(g.Str("title") ?? string.Empty, Value: HubFormat.Hours(g.Num("playtimeHours")), IsGame: true))
                        .ToList(), Loc.hub_empty(), HubLayout.Shelf),
                    new HubBarGroup([
                        Hours(Loc.native_dashboard_genres(), "topGenres", "name"),
                        Hours(Loc.native_dashboard_by_source(), "platformBreakdown", "platform", HubFormat.Platform)
                    ])
                }
            };
            if (data.Str("gamingPersonality") is { Length: > 0 } personality) {
                content.Blocks.Insert(0, new HubText(Loc.hub_wrapped_personality(), personality) { IsHeadline = true });
            }

            if (int.TryParse(year, NumberStyles.None, CultureInfo.InvariantCulture, out var number)) {
                content.Blocks.Insert(0, new HubButtons(ShareWrapped(hub, response, number).ToList()));
            }

            if (response.Str("aiNarrative") is { Length: > 0 } narrative) {
                content.Blocks.Add(new HubText(Loc.hub_wrapped_story(), HubFormat.PlainText(narrative)));
            }

            return content;
        }
    }
}
