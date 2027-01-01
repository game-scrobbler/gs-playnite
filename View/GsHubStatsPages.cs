using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using Playnite;

namespace GsPlugin.View {
    /// <summary>Statistics, and the charts that other pages share with them.</summary>
    internal static partial class GsHubPages {
        private const string ByPlaytime = "playtime";
        private const string ByGames = "games";
        private const int MaxShares = 7;

        /// <summary>What charts count. Games until something was played, or every chart would be empty.</summary>
        private static string Measure(HubQuery query, JsonElement stats) =>
            query.Get("measure", stats.Num("summary.totalPlaytime") > 0 ? ByPlaytime : ByGames);

        /// <summary>
        /// Says that the breakdowns leave out some games of the total. A game on two platforms is
        /// in their sum twice, so the difference is the least that is missing.
        /// </summary>
        private static HubText? Unidentified(HubQuery query, JsonElement stats) {
            // The total is always for all time, the breakdowns are for the selected period.
            if (query.Get("period", "all_time") != "all_time" || query.Get("source").Length > 0 || stats.At("platforms").ValueKind != JsonValueKind.Array) {
                return null;
            }

            var counts = stats.Items("platforms").Select(p => p.Num("gameCount")).ToList();
            return !counts.Contains(null) && stats.Num("summary.totalGames") - counts.Sum() is > 0 and var missing
                ? new HubText(null, Loc.hub_games_unidentified(HubFormat.Number(missing)))
                : null;
        }

        private static HubFilter MeasureFilter(string measure) => new("measure", Loc.hub_filter_measure(), measure, [
            new(ByPlaytime, Loc.hub_sort_playtime()),
            new(ByGames, Loc.native_dashboard_games())
        ]);

        private static string Amount(double? value, string measure) =>
            measure == ByGames ? HubFormat.Games(value) : HubFormat.Duration(value);

        private static IEnumerable<(string? name, double value)> Measured(JsonElement body, string path, string measure, Func<string?, string?>? name = null) =>
            body.Items(path).Select(i => (name == null ? i.Str("name") : name(i.Str("name")), i.Num(measure == ByGames ? "gameCount" : "playtime") ?? 0));

        /// <summary>The largest entries, and the sum of all others.</summary>
        private static List<HubSlice> Shares(JsonElement body, string path, string measure, Func<string?, string?>? name = null) =>
            Shares(Measured(body, path, measure, name), v => Amount(v, measure));

        private static List<HubSlice> Shares(IEnumerable<(string? name, double value)> items, Func<double?, string> format) {
            var all = items.Where(i => i.value > 0 && !string.IsNullOrEmpty(i.name)).OrderByDescending(i => i.value).ToList();
            var shares = all.Take(MaxShares).Select(i => new HubSlice(i.name!, i.value, format(i.value))).ToList();
            if (all.Skip(MaxShares).Sum(i => i.value) is > 0 and var rest) {
                shares.Add(new HubSlice(Loc.hub_other(), rest, format(rest)));
            }

            return shares;
        }

        private static HubBars MeasureBars(string title, JsonElement body, string path, string measure, int limit = 10, Func<string?, string?>? name = null) =>
            new(title, HubFormat.Bars(Measured(body, path, measure, name), v => Amount(v, measure), limit));

        /// <summary>A profile, or bars when there are too few genres to draw one.</summary>
        private static object Genres(JsonElement stats, string measure) {
            var radar = new HubRadar(Loc.native_dashboard_genres(), Measured(stats, "genres", measure)
                .Where(g => g.value > 0 && !string.IsNullOrEmpty(g.name))
                .OrderByDescending(g => g.value)
                .Take(8)
                .Select(g => new HubSlice(g.name!, g.value, Amount(g.value, measure)))
                .ToList());
            return radar.HasData ? radar : MeasureBars(Loc.native_dashboard_genres(), stats, "genres", measure);
        }

        private static HubHeatmap Heatmap(JsonElement stats, DateOnly today) =>
            new(Loc.hub_home_activity(), stats.Items("playtimeByDate")
                .Select(d => (ok: DateOnly.TryParseExact(d.Str("date"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date), date, item: d))
                .Where(d => d.ok && d.item.Num("playtime") > 0)
                .GroupBy(d => d.date)
                .ToDictionary(g => g.Key, g => (g.Sum(d => d.item.Num("playtime") ?? 0), Join(
                    HubFormat.Duration(g.Sum(d => d.item.Num("playtime") ?? 0)),
                    g.First().item.Str("topGame") ?? g.First().item.Str("topGame.gameTitle")))), today);

        /// <summary>The server groups sessions by UTC day.</summary>
        private static IEnumerable<(DateOnly date, double seconds)> PlaytimeByDate(JsonElement stats) {
            foreach (var day in stats.Items("playtimeByDate")) {
                if (DateOnly.TryParseExact(day.Str("date"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) {
                    yield return (date, day.Num("playtime") ?? 0);
                }
            }
        }

        private static HubChart DailyChart(JsonElement stats, DateOnly today, int days) {
            var perDay = PlaytimeByDate(stats).GroupBy(d => d.date).ToDictionary(g => g.Key, g => g.Sum(d => d.seconds));
            var columns = Enumerable.Range(0, days)
                .Select(i => today.AddDays(i - days + 1))
                .Select(d => (d.ToString("%d", CultureInfo.CurrentCulture), d.ToString("D", Loc.Culture), perDay.GetValueOrDefault(d)))
                .ToList();
            return new HubChart(Loc.hub_stats_by_day(), HubFormat.Columns(columns, HubFormat.Duration), Loc.native_dashboard_no_activity());
        }

        /// <summary>One column for every year from the first to the last.</summary>
        private static HubChart Years(string title, IEnumerable<(string? year, double value)> items, Func<double?, string> format) {
            var perYear = items
                .Select(i => (ok: int.TryParse(i.year, NumberStyles.None, CultureInfo.InvariantCulture, out var year), year, i.value))
                .Where(i => i.ok && i.value > 0 && i.year is > 1950 and < 2100)
                .GroupBy(i => i.year)
                .ToDictionary(g => g.Key, g => g.Sum(i => i.value));
            if (perYear.Count == 0) {
                return new HubChart(title, [], Loc.hub_empty());
            }

            var first = perYear.Keys.Min();
            var count = perYear.Keys.Max() - first + 1;
            var every = count <= 10 ? 1 : count <= 25 ? 5 : 10;
            return new HubChart(title, HubFormat.Columns(Enumerable.Range(first, count)
                .Select(y => (y % every == 0 ? Text(y) : string.Empty, Text(y), perYear.GetValueOrDefault(y)))
                .ToList(), format), Loc.hub_empty());
        }

        private static HubStack Completion(JsonElement stats) {
            var tiers = stats.At("completionStats.completionTiers");
            return new HubStack(Loc.hub_stats_completion(), new[] {
                (Loc.hub_status_not_started(), "notStarted"),
                (Loc.hub_status_in_progress(), "inProgress"),
                (Loc.hub_stats_halfway(), "halfway"),
                (Loc.hub_status_beaten(), "beaten"),
                (Loc.hub_stats_overplayed(), "overplayed")
            }.Select(t => new HubSlice(t.Item1, tiers.Num(t.Item2) ?? 0, HubFormat.Games(tiers.Num(t.Item2)))).ToList());
        }

        private static HubRows AlmostDone(HubQuery query, JsonElement stats) =>
            new(Loc.hub_stats_almost_done(), stats.Items("completionStats.topAlmostDone").Select(g => new HubRow(
                g.Str("gameTitle") ?? string.Empty,
                Join(g.Num("userHours") is { } hours ? HubFormat.Hours(hours) : null, Loc.hub_main_story(HubFormat.Hours(g.Num("mainStoryHours")))),
                HubFormat.Percent(g.Num("completionPct")),
                Cover(stats, g.Str("gameId")),
                Open: OpenGame(query, g.Str("gameId"), g.Str("gameTitle")),
                IsGame: true) { Progress = (g.Num("completionPct") ?? 0) / 100 }).ToList(), Loc.hub_empty());

        private static string? TimeZone() =>
            TimeZoneInfo.Local.HasIanaId ? TimeZoneInfo.Local.Id : TimeZoneInfo.TryConvertWindowsIdToIanaId(TimeZoneInfo.Local.Id, out var id) ? id : null;

        private static async Task<HubContent> LoadStatsAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var view = query.Get("view", "overview");
            var period = query.Get("period", "all_time");
            var source = query.Get("source");
            var content = new HubContent {
                Offset = query.Offset,
                PageSize = PageSize,
                Total = 0
            };
            var views = new HubFilter("view", Loc.hub_filter_show(), view, [
                new("overview", Loc.hub_stats_overview()),
                new("charts", Loc.hub_stats_charts()),
                new("tables", Loc.hub_stats_tables()),
                new("sessions", Loc.native_dashboard_sessions())
            ]) { IsTabs = true };
            var periods = new HubFilter("period", Loc.hub_filter_period(), period, [
                new("all_time", Loc.hub_period_all()),
                new("365d", Loc.hub_period_year()),
                new("30d", Loc.hub_period_month()),
                new("7d", Loc.hub_period_week())
            ]);
            var sources = await SourceFilterAsync(hub, query, "source", ct);
            if (view == "sessions") {
                return await LoadSessionsAsync(hub, query, [views, periods, sources], period, source, ct);
            }

            content.Filters.AddRange([views, periods, sources]);
            if (view == "charts") {
                AddCharts(content, await GetAsync(hub, Url("hub/insights", ("period", period), ("source", source), ("tz", TimeZone())), ct));
                return content.WithoutEmptyBlocks();
            }

            var stats = await GetAsync(hub, Url("hub/stats", ("period", period), ("source", source)), ct);
            var measure = Measure(query, stats);
            if (Unidentified(query, stats) is { } note) {
                content.Blocks.Add(note);
            }

            if (view == "tables") {
                AddTables(content, query, stats);
                return content.WithoutEmptyBlocks();
            }

            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var matches = MatchCoverage(stats);
            content.Filters.Add(MeasureFilter(measure));
            content.Blocks.AddRange([
                new HubTiles(Explain(query, source, period, SummaryTiles(stats).Concat(StatsDetails(stats.At("summary"))))),
                period switch { "7d" => DailyChart(stats, today, 7), "30d" => DailyChart(stats, today, 30), _ => Heatmap(stats, today) },
                new HubPanels([
                    Genres(stats, measure),
                    new HubDonut(Loc.hub_filter_platform(), Shares(stats, "platforms", measure, HubFormat.Platform)),
                    Completion(stats),
                    AlmostDone(query, stats),
                    TopGames(query, stats),
                    MeasureBars(Loc.hub_stats_themes(), stats, "themes", measure),
                    new HubRadar(Loc.hub_stats_modes(), Radar(stats, "gameModes", measure)),
                    new HubRadar(Loc.hub_stats_perspectives(), Radar(stats, "playerPerspectives", measure)),
                    MeasureBars(Loc.hub_stats_companies(), stats, "companies", measure),
                    MeasureBars(Loc.hub_stats_franchises(), stats, "franchises", measure),
                    MeasureBars(Loc.hub_stats_engines(), stats, "engines", measure),
                    Years(Loc.hub_stats_release_years(), stats.Items("gamesByReleaseYear").Select(y => (y.Str("year"), y.Num("count") ?? 0)), v => HubFormat.Games(v)),
                    Years(Loc.hub_stats_achievement_years(), stats.Items("achievementsByYear").Select(y => (y.Str("year"), y.Num("count") ?? 0)), HubFormat.Number)
                ]),
                .. TopPlayedScope(query, stats),
                matches with { Tiles = Explain(query, source, period, matches.Tiles) },
                new HubText(null, Loc.native_dashboard_scope())
            ]);
            return content.WithoutEmptyBlocks();
        }

        /// <summary>How many of the sessions Overwolf recorded have match details, and where it found the games.</summary>
        private static HubTiles MatchCoverage(JsonElement stats) {
            var sessions = stats.Num("summary.gepTotalSessions") ?? 0;
            var matches = stats.Num("summary.gepEnrichedSessions") ?? 0;
            if (sessions <= 0 || matches <= 0) {
                return new HubTiles([]);
            }

            var sources = stats.At("detectionSources") is { ValueKind: JsonValueKind.Object } counts
                ? counts.EnumerateObject().Where(s => s.Value.ValueKind == JsonValueKind.Number).Select(s => (name: s.Name, games: s.Value.GetDouble())).ToList()
                : [];
            return new HubTiles([
                new(Loc.hub_stats_matches_share(), HubFormat.Percent(Math.Round(matches / sessions * 100)), Loc.hub_stats_matches_count(HubFormat.Number(matches), HubFormat.Number(sessions))),
                .. sources.Where(s => s.games > 0).OrderByDescending(s => s.games).Select(s => new HubTile(HubFormat.Platform(s.name), HubFormat.Games(s.games)))
            ]) { Title = Loc.hub_stats_matches() };
        }

        private static List<HubSlice> Radar(JsonElement stats, string path, string measure) => Measured(stats, path, measure)
            .Where(g => g.value > 0 && !string.IsNullOrEmpty(g.name))
            .OrderByDescending(g => g.value)
            .Take(8)
            .Select(g => new HubSlice(g.name!, g.value, Amount(g.value, measure)))
            .ToList();

        private static void AddCharts(HubContent content, JsonElement insights) {
            static string Month(string? value, string format) =>
                DateOnly.TryParseExact(value?.Length >= 7 ? value[..7] + "-01" : value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var month)
                    ? month.ToString(format, Loc.Culture)
                    : value ?? string.Empty;

            var months = insights.Items("sessionStats.monthlyActivity").ToList();
            var earlier = months.Select(m => m.Num("priorYearSeconds") ?? 0).ToList();
            var progress = insights.Items("achievementStats.progressOverTime").ToList();
            var sessionLengths = insights.Items("sessionStats.sessionLengthDistribution")
                .Select(b => (SessionLength(b.Str("bucketKey")) ?? string.Empty, SessionLength(b.Str("bucketKey")) ?? string.Empty, b.Num("count") ?? 0))
                .ToList();
            content.Blocks.AddRange([
                new HubLines(Loc.hub_stats_by_month(), months.Select(m => (Month(m.Str("month"), "MMM"), Month(m.Str("month"), "Y"))).ToList(), [
                    new(Loc.hub_stats_this_year(), months.Select(m => m.Num("seconds") ?? 0).ToList()),
                    .. earlier.Any(s => s > 0) ? new HubSeries[] { new(Loc.hub_stats_year_before(), earlier, IsReference: true) } : []
                ], HubFormat.ShortDuration),
                new HubPanels([
                    new HubTreemap(Loc.hub_stats_genre_share(), Shares(insights.Items("genreStats.genreBreakdown").Select(g => (g.Str("genre"), g.Num("seconds") ?? 0)), HubFormat.ShortDuration)),
                    new HubDonut(Loc.native_dashboard_by_source(), Shares(insights.Items("playtimeStats.platformBreakdown").Select(p => ((string?)HubFormat.Platform(p.Str("name")), p.Num("seconds") ?? 0)), HubFormat.Duration)),
                    new HubChart(Loc.hub_stats_session_lengths(), HubFormat.Columns(sessionLengths, HubFormat.Number), Loc.hub_empty()),
                    Buckets(Loc.hub_stats_playtime_spread(), insights, "playtimeStats.distribution", "value"),
                    Buckets(Loc.hub_stats_backlog(), insights, "gameStats.backlogBreakdown", "size"),
                    Years(Loc.hub_stats_release_playtime(), insights.Items("gameStats.releaseTimeline").Select(y => (y.Str("year"), y.Num("seconds") ?? 0)), HubFormat.Duration),
                    new HubBars(Loc.hub_stats_completion_rates(), HubFormat.Bars(insights.Items("gameStats.completionRates").Select(g => (g.Str("name"), g.Num("completion") ?? 0)), HubFormat.Percent)),
                    new HubLines(Loc.hub_stats_achievement_progress(), progress.Select(p => (Month(p.Str("date"), "MMM"), Month(p.Str("date"), "Y"))).ToList(), [
                        new(Loc.native_dashboard_achievements(), progress.Select(p => p.Num("unlocked") ?? 0).ToList())
                    ], HubFormat.Number),
                    new HubBubbles(Loc.hub_stats_achievement_rarity(), insights.Items("achievementStats.rarityDistribution").Select(r => new HubBubble(
                        Math.Clamp((r.Num("rarity") ?? 0) / 100, 0, 1),
                        Math.Clamp((r.Num("recency") ?? 0) / 100, 0, 1),
                        r.Num("count") ?? 0,
                        Loc.hub_stats_rarity_point(HubFormat.Number(r.Num("count")), HubFormat.Percent(r.Num("rarity"))))).ToList(),
                        Loc.hub_stats_rarity_axis(), Loc.hub_stats_recency_axis())
                ])
            ]);
            if (content.Blocks.All(b => b is HubPlotData { HasData: false } or HubPanels)) {
                content.Blocks.Add(new HubText(null, Loc.hub_stats_charts_hint()));
            }
        }

        private static void AddTables(HubContent content, HubQuery query, JsonElement stats) {
            var totalTime = stats.Num("summary.totalPlaytime") ?? 0;
            var totalGames = stats.Num("summary.totalGames") ?? 0;
            var games = stats.Items("playtime").Where(g => g.Num("playtime") > 0).ToList();
            content.Blocks.Add(new HubTable(Loc.native_dashboard_most_played(), [Loc.hub_column_game(), Loc.hub_sort_playtime(), Loc.hub_column_share()], games.Select(g => new HubLine([
                new(g.Str("gameTitle") ?? string.Empty),
                new(HubFormat.Duration(g.Num("playtime")), g.Num("playtime")),
                Share(g.Num("playtime"), totalTime)
            ], OpenGame(query, g.Str("gameId"), g.Str("gameTitle")))).ToList()));
            content.Blocks.AddRange(TopPlayedScope(query, stats));
            content.Blocks.Add(new HubPanels(new (string title, string path)[] {
                (Loc.hub_filter_platform(), "platforms"),
                (Loc.hub_universe_genres(), "genres"),
                (Loc.hub_stats_themes(), "themes"),
                (Loc.hub_stats_companies(), "companies"),
                (Loc.hub_stats_franchises(), "franchises"),
                (Loc.hub_stats_modes(), "gameModes"),
                (Loc.hub_stats_perspectives(), "playerPerspectives"),
                (Loc.hub_stats_engines(), "engines")
            }.Select(t => (object)new HubTable(t.title, [Loc.hub_sort_name(), Loc.native_dashboard_games(), Loc.hub_column_of_games(), Loc.hub_sort_playtime()], stats.Items(t.path)
                .Where(i => !string.IsNullOrEmpty(i.Str("name")))
                .Select(i => new HubLine([
                    new((t.path == "platforms" ? HubFormat.Platform(i.Str("name")) : i.Str("name"))!),
                    new(HubFormat.Number(i.Num("gameCount")), i.Num("gameCount") ?? 0),
                    Share(i.Num("gameCount"), totalGames),
                    new(HubFormat.Duration(i.Num("playtime")), i.Num("playtime") ?? 0)
                ], GroupKind(t.path) is { } kind ? OpenGroup(query, kind, i.Str("name")!, query.Get("source"), DaysAgo(query.Get("period", "all_time"))) : null)).ToList())).ToList()));
        }

        private static HubCell Share(double? value, double total) =>
            total > 0 ? new(HubFormat.Percent((value ?? 0) / total * 100), value ?? 0) : new(string.Empty, 0);

        private static async Task<HubContent> LoadSessionsAsync(IGsHubClient hub, HubQuery query, IEnumerable<HubFilter> filters, string period, string source, CancellationToken ct) {
            int? days = period switch { "365d" => 365, "30d" => 30, "7d" => 7, _ => null };
            var body = await GetAsync(hub, Url("hub/sessions",
                ("source", source),
                ("from", days == null ? null : DateTime.UtcNow.Date.AddDays(-days.Value).ToString("O", CultureInfo.InvariantCulture)),
                ("limit", Text(PageSize)),
                ("offset", Text(query.Offset))), ct);
            var sessions = body.Items("sessions").ToList();
            var content = new HubContent {
                Offset = query.Offset,
                PageSize = PageSize,
                Total = (long)(body.Num("pagination.total") ?? body.Num("total") ?? 0)
            };
            content.Filters.AddRange(filters);
            content.Blocks.Add(new HubRows(null, sessions.Select(s => new HubRow(
                s.Str("gameTitle") ?? string.Empty,
                Join(
                    s.Date("startedAt") is { } start ? start.ToLocalTime().ToString("D", Loc.Culture) : null,
                    s.Date("endedAt") is { } end ? Loc.hub_bucket_range(HubFormat.Time(s.Date("startedAt")), HubFormat.Time(end)) : HubFormat.Time(s.Date("startedAt")),
                    HubFormat.Platform(s.Str("source") ?? s.Str("platform"))),
                s.Flag("isActive") ? Loc.hub_session_active() : HubFormat.Duration(s.Num("duration")),
                Open: OpenGame(query, s.Str("gameId"), s.Str("gameTitle")),
                IsGame: true)).ToList(), Loc.hub_stats_no_sessions()));
            return content;
        }

        private static HubTile[] SummaryTiles(JsonElement stats) {
            var summary = stats.At("summary");
            return [
                new(Loc.native_dashboard_total_playtime(), HubFormat.Duration(summary.Num("totalPlaytime"))),
                new(Loc.native_dashboard_games(), HubFormat.Number(summary.Num("totalGames"))),
                new(Loc.native_dashboard_games_played(), HubFormat.Number(summary.Num("totalPlayCount"))),
                new(Loc.native_dashboard_sessions(), HubFormat.Number(summary.Num("totalSessions"))),
                new(Loc.native_dashboard_streak(), HubFormat.Number(summary.Num("currentStreak"))),
                new(Loc.native_dashboard_achievements(), HubFormat.Number(summary.Num("totalAchievementsUnlocked")),
                    summary.Num("totalAchievements") is > 0 and var total && summary.At("achievementTotalKnown").ValueKind != JsonValueKind.False ? Loc.hub_tile_of(HubFormat.Number(total)) : null)
            ];
        }

        private static HubBars Buckets(string title, JsonElement body, string path, string value) {
            var items = body.Items(path).Select(b => (name: Bucket(b.Str("bucketKey")), value: b.Num(value) ?? 0)).Where(b => b.name != null).ToList();
            var max = items.Count > 0 ? items.Max(b => b.value) : 0;
            return new(title, max > 0 ? items.Select(b => new HubBar(b.name!, HubFormat.Games(b.value), b.value / max)).ToList() : []);
        }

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

        private static string? SessionLength(string? key) => key switch {
            "lt30m" => Loc.hub_bucket_under(HubFormat.Duration(1800)),
            "m30to1h" => Loc.hub_bucket_range(HubFormat.Duration(1800), HubFormat.Hours(1)),
            "h1to2" => Loc.hub_bucket_range(HubFormat.Hours(1), HubFormat.Hours(2)),
            "h2to4" => Loc.hub_bucket_range(HubFormat.Hours(2), HubFormat.Hours(4)),
            "h4plus" => Loc.hub_bucket_over(HubFormat.Hours(4)),
            _ => null
        };

        private static IEnumerable<HubTile> StatsDetails(JsonElement summary) {
            yield return new(Loc.hub_stats_longest_streak(), HubFormat.Number(summary.Num("longestStreak")));
            yield return new(Loc.hub_stats_average_session(), HubFormat.Duration(summary.Num("averageSessionDuration")));
            yield return new(Loc.hub_achievements_completion(), HubFormat.Percent(summary.Num("completionRate")));
            yield return new(Loc.hub_achievements_ultra_rare(), HubFormat.Number(summary.Num("ultraRareAchievements")));
            if (summary.Num("longestSessionDurationSec") is { } longest) {
                yield return new(Loc.hub_stats_longest_session(), HubFormat.Duration(longest), summary.Str("longestSessionGameTitle"));
            }

            // 0 is Sunday, as in DayOfWeek.
            if (summary.Num("mostPlayedDayOfWeek") is >= 0 and <= 6 and var day) {
                yield return new(Loc.hub_stats_favorite_day(), Loc.Culture.DateTimeFormat.GetDayName((DayOfWeek)(int)day));
            }

            if (summary.Str("oldestGameTitle") is { } oldest) {
                yield return new(Loc.hub_stats_oldest_game(), oldest, summary.Str("oldestGameAddedYear"));
            }
        }
    }
}
