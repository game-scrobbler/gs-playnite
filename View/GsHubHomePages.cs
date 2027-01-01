#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;

namespace GsPlugin.View {
    /// <summary>The first page.</summary>
    internal static partial class GsHubPages {
        private static async Task<HubContent> LoadHomeAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var source = query.Get("source");
            var statsTask = GetAsync(hub, Url("hub/stats", ("period", "all_time"), ("source", source)), ct);
            var nextTask = TryGetAsync(hub, Url("hub/play-next", ("limit", "6"), ("source", source)), ct);
            var sessionsTask = TryGetAsync(hub, Url("hub/sessions", ("limit", "8"), ("source", source)), ct);
            var recentTask = TryGetAsync(hub, Url("library", ("sort", "last_played"), ("sortDir", "desc"), ("filter", "all"), ("platform", source), ("limit", Text(ShelfSize)), ("offset", "0")), ct);
            var playingTask = hub.SendAsync(HttpMethod.Get, "hub/now-playing", null, ct);
            var queueTask = PlanningAsync(hub, QueueSection, ct);
            var layoutTask = PlanningAsync(hub, HomeSection, ct);
            var sourceTask = SourceFilterAsync(hub, query, "source", ct);
            var goalsTask = PlanningAsync(hub, GoalsSection, ct);
            await Task.WhenAll(goalsTask, statsTask, nextTask, sessionsTask, recentTask, playingTask, queueTask, layoutTask, sourceTask);

            NoteNowPlaying(playingTask.Result);
            var stats = statsTask.Result;
            var summary = stats.At("summary");
            var measure = Measure(query, stats);
            var hidden = HiddenModules(layoutTask.Result);
            var today = DateTime.UtcNow.Date;
            var isEmpty = summary.Num("totalGames") is null or 0;
            var hasPlaytime = summary.Num("totalPlaytime") > 0;

            // The figures for the goals are only needed when there are some.
            var month = DateTime.UtcNow.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            var goals = GoalsOf(goalsTask.Result, month, source);
            var progress = goals.Count == 0 ? default : Data(await TryGetAsync(hub, Url("hub/wrapped", ("month", month), ("source", source)), ct)).At("current");

            var content = new HubContent { Filters = { sourceTask.Result, MeasureFilter(measure) } };
            void Add(string? module, object? block) {
                if (block != null && (module == null || !hidden.Contains(module))) {
                    content.Blocks.Add(block);
                }
            }

            Add(null, NowPlaying(query, playingTask.Result.IsSuccess ? playingTask.Result.Body : default));
            Add(null, isEmpty ? new HubText(Loc.hub_library_none_title(), Loc.hub_library_none())
                : hasPlaytime ? Persona(stats)
                : new HubText(null, Loc.hub_home_no_playtime()));
            Add(null, new HubTiles(Explain(query, source, AllTime, HomeTiles(stats, today))));
            Add(null, Unidentified(query, stats));
            Add(null, new HubButtons(GsHubShell.Actions(Tonight(query), CustomizeHome(query), isEmpty ? null : ShareProfile(query, stats))));
            Add("continue", new HubRows(Loc.hub_home_continue(), recentTask.Result.Items("games")
                .Where(g => g.Date("lastPlayedAt") != null)
                .Select(g => new HubRow(
                    g.Str("title") ?? string.Empty,
                    Value: HubFormat.Ago(g.Date("lastPlayedAt")),
                    ImageUrl: Cover(recentTask.Result, g.Str("imageGameId") ?? g.Str("gameId")),
                    Actions: GsHubShell.Actions(QueueGame(hub, g.Str("gameId"), g.Str("title"), g.Str("slug"))),
                    Open: OpenGame(query, g.Str("gameId"), g.Str("title")),
                    IsGame: true) { Playtime = g.Num("totalPlaytime") > 0 ? HubFormat.ShortDuration(g.Num("totalPlaytime")) : null })
                .ToList(), string.Empty, HubLayout.Shelf));
            Add(null, Queue(hub, query, queueTask.Result));
            Add(null, progress.ValueKind == JsonValueKind.Object ? Goals(hub, goals, progress) : null);
            Add("continue", new HubRows(Loc.hub_play_next_title(), nextTask.Result.Items("suggestions").Select(g => PlayNextRow(hub, query, g)).ToList(), string.Empty, HubLayout.Cards));
            Add("activity", Heatmap(stats, today));
            Add("breakdowns", new HubPanels([
                Genres(stats, measure),
                new HubDonut(Loc.hub_filter_platform(), Shares(stats, "platforms", measure, HubFormat.Platform)),
                MeasureBars(Loc.hub_stats_franchises(), stats, "franchises", measure, 6),
                MeasureBars(Loc.hub_stats_modes(), stats, "gameModes", measure, 6)
            ]));
            Add(null, new HubPanels([
                .. hidden.Contains("topGames") ? [] : new object[] { TopGames(query, stats) },
                .. hidden.Contains("activity") ? [] : new object[] { new HubRows(Loc.hub_home_recent_sessions(), sessionsTask.Result.Items("sessions").Select(s => SessionRow(query, s)).ToList(), string.Empty) },
                .. hidden.Contains("completion") ? [] : new object[] { Completion(stats), AlmostDone(query, stats) },
                .. hidden.Contains("funFacts") ? [] : new object[] { new HubRows(Loc.hub_home_facts(), FunFacts(summary).ToList(), string.Empty) }
            ]));
            Add("funFacts", TimeConverter(summary.Num("totalPlaytime") ?? 0));
            Add(null, new HubText(null, Loc.native_dashboard_scope()));
            return content.WithoutEmptyBlocks();
        }

        private static HubRows? NowPlaying(HubQuery query, JsonElement body) {
            HubRow Row(JsonElement item, string label, string? detail) => new(
                item.Str("game.title") ?? string.Empty,
                detail,
                label,
                ImageUrl: GsAdultImages.Shows || !item.Flag("game.isAdult") ? item.Str("game.coverUrl") : null,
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
                : new HubRows(null, [Row(body.At("lastPlayed"), Loc.hub_sort_last_played(), HubFormat.Ago(body.Date("lastPlayed.lastPlayedAt")))], string.Empty, HubLayout.Hero);
        }

        /// <summary>The first description that fits, in the website's order.</summary>
        private static HubText Persona(JsonElement stats) {
            var summary = stats.At("summary");
            var games = summary.Num("totalGames") ?? 0;
            var played = summary.Num("totalPlayCount") ?? 0;
            var average = played > 0 ? (summary.Num("totalPlaytime") ?? 0) / 3600 / played : 0;
            var genres = stats.Items("genres").Count();
            var (name, text) = 0 switch {
                _ when average > 25 && summary.Num("totalAchievementsUnlocked") >= 50 => (Loc.hub_persona_completionist(), Loc.hub_persona_completionist_text()),
                _ when genres >= 8 && games > 50 => (Loc.hub_persona_explorer(), Loc.hub_persona_explorer_text()),
                _ when played is > 0 and <= 10 && average > 40 => (Loc.hub_persona_specialist(), Loc.hub_persona_specialist_text()),
                _ when summary.Num("currentStreak") >= 5 => (Loc.hub_persona_dedicated(), Loc.hub_persona_dedicated_text()),
                _ when games > 100 && (summary.Num("completionRate") ?? 0) < 20 => (Loc.hub_persona_collector(), Loc.hub_persona_collector_text()),
                _ when genres <= 3 && games > 30 => (Loc.hub_persona_loyalist(), Loc.hub_persona_loyalist_text()),
                _ => (Loc.hub_persona_gamer(), Loc.hub_persona_gamer_text())
            };
            return new HubText(name, text) { IsHeadline = true, Note = DailyInsight(stats) };
        }

        /// <summary>Opens the profile as an image, next to the link to the public page.</summary>
        private static HubAction ShareProfile(HubQuery query, JsonElement stats) =>
            Go(query, Loc.hub_profile_share(), Loc.hub_profile_share_title(), async (hub, _, ct) => {
                var content = new HubContent { Blocks = { ProfileCard(stats) } };
                var status = await TryGetAsync(hub, "/api/accounts/profile-status", ct);
                if (status.Flag("is_public_profile") && status.Str("public_profile_token") is { Length: > 0 } token) {
                    var link = $"{GsHubShell.Site}/p/{Uri.EscapeDataString(token)}";
                    content.Blocks.Add(new HubText(null, Loc.hub_profile_link_shows()));
                    content.Blocks.Add(new HubButtons(GsHubShell.Actions(GsHubShell.Copy(link, Loc.hub_share_copy()), GsHubShell.Browse(Loc.hub_share_open(), link))));
                }
                else if (status.ValueKind == JsonValueKind.Object) {
                    content.Blocks.Add(new HubText(Loc.hub_profile_link_off(), Loc.hub_profile_link_shows()));
                    content.Blocks.Add(new HubButtons(GsHubShell.Actions(GsHubShell.Settings(Loc.hub_profile_turn_on(), "profile"))));
                }

                return content;
            });

        private static HubProfileCard ProfileCard(JsonElement stats) {
            var summary = stats.At("summary");
            var persona = Persona(stats);

            // Others will see it, whatever the user chose to see. A game without an entry is unknown, not harmless.
            string? CoverForOthers(string? gameId) => gameId != null
                && stats.At("imageAssets").At(gameId) is { ValueKind: JsonValueKind.Object } assets
                && !assets.EnumerateObject().Any(a => a.Value.Flag("isAdult"))
                    ? Cover(stats, gameId)
                    : null;
            return new HubProfileCard(persona.Title ?? string.Empty, persona.Text, [
                new(Loc.native_dashboard_total_playtime(), HubFormat.Duration(summary.Num("totalPlaytime"))),
                new(Loc.native_dashboard_games(), HubFormat.Number(summary.Num("totalGames"))),
                new(Loc.native_dashboard_achievements(), HubFormat.Number(summary.Num("totalAchievementsUnlocked"))),
                new(Loc.native_dashboard_streak(), HubFormat.Number(summary.Num("currentStreak")))
            ], stats.Items("playtime").Where(g => g.Num("playtime") > 0).OrderByDescending(g => g.Num("playtime")).Take(3).Select(g => {
                var id = g.Str("gameId");
                var cover = CoverForOthers(id);
                return new HubRow(
                    g.Str("gameTitle") ?? string.Empty,
                    Value: HubFormat.Duration(g.Num("playtime")),
                    ImageUrl: cover,
                    IsGame: cover != null) { IsForOthers = true, GameId = long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null };
            }).ToList());
        }

        /// <summary>Another fact every day.</summary>
        private static string? DailyInsight(JsonElement stats) {
            var summary = stats.At("summary");
            var facts = new List<string>();
            var top = stats.Items("genres").OrderByDescending(g => g.Num("playtime") ?? 0).FirstOrDefault();
            if (top.Str("name") is { } genre && top.Num("playtime") > 0) {
                facts.Add(Loc.hub_insight_genre(HubFormat.Duration(top.Num("playtime")), genre));
            }

            if (summary.Num("totalPlaytime") > 0) {
                facts.Add(Loc.hub_insight_total(HubFormat.Duration(summary.Num("totalPlaytime")), HubFormat.Number(summary.Num("totalPlayCount"))));
            }

            if (summary.Num("averageSessionDuration") > 0) {
                facts.Add(Loc.hub_insight_session(HubFormat.Duration(summary.Num("averageSessionDuration"))));
            }

            if (summary.Num("currentStreak") >= 2) {
                facts.Add(Loc.hub_insight_streak(HubFormat.Number(summary.Num("currentStreak"))));
            }

            return facts.Count == 0 ? null : facts[DateTime.Now.DayOfYear % facts.Count];
        }

        private static IEnumerable<HubTile> HomeTiles(JsonElement stats, DateTime today) {
            var summary = stats.At("summary");
            var week = PlaytimeByDate(stats).Where(d => d.date > today.AddDays(-7)).Sum(d => d.seconds);
            yield return new(Loc.native_dashboard_total_playtime(), HubFormat.Duration(summary.Num("totalPlaytime")));
            yield return new(Loc.hub_period_week(), HubFormat.Duration(week));

            // Named after play counts, but totalPlayCount is the number of games with playtime.
            yield return new(Loc.native_dashboard_games(), HubFormat.Number(summary.Num("totalGames")),
                Loc.hub_tile_played(HubFormat.Number(summary.Num("totalPlayCount"))));
            yield return new(Loc.native_dashboard_sessions(), HubFormat.Number(summary.Num("totalSessions")));
            yield return new(Loc.native_dashboard_streak(), HubFormat.Number(summary.Num("currentStreak")), Loc.hub_tile_best(HubFormat.Number(summary.Num("longestStreak"))));
            yield return new(Loc.native_dashboard_achievements(), HubFormat.Number(summary.Num("totalAchievementsUnlocked")),
                summary.Num("ultraRareAchievements") is > 0 and var rare ? Loc.hub_tile_ultra_rare(HubFormat.Number(rare)) : null);
            if (summary.Num("completionRate") is > 0 and var rate) {
                yield return new(Loc.hub_achievements_completion(), HubFormat.Percent(rate));
            }

            if (stats.Num("completionStats.backlogEstimateHours") is > 0 and var backlog) {
                yield return new(Loc.hub_tile_backlog(), HubFormat.Hours(backlog), Loc.hub_tile_backlog_note());
            }

            foreach (var (label, path) in new[] { (Loc.hub_tile_genre(), "genres"), (Loc.hub_tile_franchise(), "franchises") }) {
                if (stats.Items(path).OrderByDescending(i => i.Num("playtime") ?? 0).ThenByDescending(i => i.Num("gameCount") ?? 0).FirstOrDefault().Str("name") is { } name) {
                    yield return new(label, name);
                }
            }
        }

        private static HubRows TopGames(HubQuery query, JsonElement stats) {
            var total = stats.Num("summary.totalPlaytime") ?? 0;
            var games = stats.Items("playtime").Where(g => g.Num("playtime") > 0).OrderByDescending(g => g.Num("playtime")).Take(10).ToList();
            var max = games.Count > 0 ? games[0].Num("playtime")!.Value : 0;
            return new HubRows(Loc.native_dashboard_most_played(), games.Select((g, i) => new HubRow(
                g.Str("gameTitle") ?? string.Empty,
                Join($"#{i + 1}", total > 0 ? Loc.hub_share_of_playtime(HubFormat.Percent(g.Num("playtime") / total * 100)) : null),
                HubFormat.Duration(g.Num("playtime")),
                Cover(stats, g.Str("gameId")),
                Open: OpenGame(query, g.Str("gameId"), g.Str("gameTitle")),
                IsGame: true) { Progress = g.Num("playtime") / max }).ToList(), string.Empty);
        }

        private static IEnumerable<HubRow> FunFacts(JsonElement summary) {
            if (summary.Num("longestSessionDurationSec") is > 0 and var longest) {
                yield return new(Loc.hub_stats_longest_session(), summary.Str("longestSessionGameTitle"), HubFormat.Duration(longest)) { Mark = new("\uE916", 0) };
            }

            if (summary.Str("oldestGameTitle") is { Length: > 0 } oldest) {
                yield return new(Loc.hub_stats_oldest_game(), oldest, summary.Str("oldestGameAddedYear")) { Mark = new("\uE787", 1) };
            }

            // 0 is Sunday, as in DayOfWeek.
            if (summary.Num("mostPlayedDayOfWeek") is >= 0 and <= 6 and var day) {
                yield return new(Loc.hub_stats_favorite_day(),
                    summary.Num("mostPlayedDayOfWeekPlaytimeSec") is > 0 and var seconds ? HubFormat.Duration(seconds) : null,
                    Loc.Culture.DateTimeFormat.GetDayName((DayOfWeek)(int)day)) { Mark = new("\uE706", 2) };
            }

            if (summary.Num("totalGames") is > 0 and var games && summary.Num("totalPlayCount") is { } played) {
                yield return new(Loc.hub_fact_depth(), Loc.hub_fact_depth_text(HubFormat.Number(played), HubFormat.Number(games)), HubFormat.Percent(played / games * 100)) { Mark = new("\uE8F1", 3) };
            }
        }

        private static object? TimeConverter(double seconds) {
            var hours = seconds / 3600;
            if (hours < 1.5) {
                return null;
            }

            var units = new (string name, double hours)[] {
                (Loc.hub_convert_matches(), 1.5),
                (Loc.hub_convert_films(), 2),
                (Loc.hub_convert_marathons(), 4),
                (Loc.hub_convert_flights(), 10),
                (Loc.hub_convert_moon(), 72),
                (Loc.hub_convert_years(), 8760)
            };
            return new HubTiles(units.Select(u => new HubTile(u.name, (hours / u.hours).ToString(hours / u.hours < 10 ? "0.#" : "N0", CultureInfo.CurrentCulture))).ToList()) {
                Title = Loc.hub_convert_title(HubFormat.Duration(seconds))
            };
        }

        /// <summary>The number between these two texts, when there is nothing else.</summary>
        private static int? NumberIn(string text, string before, string after) =>
            text.Length > before.Length + after.Length
            && text.StartsWith(before, StringComparison.Ordinal)
            && text.EndsWith(after, StringComparison.Ordinal)
            && int.TryParse(text[before.Length..^after.Length], NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                ? number
                : null;

        /// <summary>The reasons come in English. One without a translation is better than none.</summary>
        internal static string? Reason(string reason, bool isPlayed) {
            if (NumberIn(reason, string.Empty, "h remaining") is { } hours) {
                // For a game not played yet, this is the length its badge already shows.
                return isPlayed ? Loc.hub_reason_remaining(HubFormat.Hours(hours)) : null;
            }

            if (NumberIn(reason, "Priority ", string.Empty) is { } priority) {
                return Loc.hub_reason_priority(priority.ToString(CultureInfo.InvariantCulture));
            }

            return reason switch {
                "Currently playing" => Loc.hub_reason_playing(),
                "Started but unfinished" => Loc.hub_reason_unfinished(),
                "Revisit opportunity" => Loc.hub_reason_revisit(),
                "Never played" => Loc.hub_library_not_played(),
                "Short game" => Loc.hub_reason_short(),
                "Epic adventure" => Loc.hub_reason_epic(),
                "Matches your taste" => Loc.hub_reason_taste(),
                "Relaxing" => Loc.hub_reason_relaxing(),
                "Challenging" => Loc.hub_reason_challenging(),
                _ => reason
            };
        }

        private static HubRow PlayNextRow(IGsHubClient hub, HubQuery query, JsonElement game) => new(
            game.Str("gameTitle") ?? string.Empty,
            string.Join("\n", game.Items("reasons").Where(r => r.ValueKind == JsonValueKind.String).Select(r => Reason(r.GetString()!, game.Num("playtimeHours") is > 0)).OfType<string>()),
            null,
            GsAdultImages.Shows ? game.Str("coverUrl") : null,
            Actions: GsHubShell.Actions(QueueGame(hub, game.Str("gameId"), game.Str("gameTitle"), game.Str("slug"))),
            Open: OpenGame(query, game.Str("gameId"), game.Str("gameTitle")),
            IsGame: true) {
            FallbackCover = GsAdultImages.Shows ? null : game.Str("coverUrl"),
            Badges = new (string glyph, string? text, string tip)[] {
                ("\uE823", game.Num("mainStoryHours") is > 0 and var story ? HubFormat.Hours(story) : null, Loc.hub_game_main_story()),
                ("\uE916", game.Num("sessionMinutes") is > 0 and var minutes ? HubFormat.Duration(minutes * 60) : null, Loc.hub_stats_average_session()),
                ("\uE768", game.Num("playtimeHours") is > 0 and var played ? HubFormat.Hours(played) : null, Loc.hub_sort_playtime())
            }.Where(b => b.text != null).Select(b => new HubBadge(b.glyph, b.text, $"{b.tip}: {b.text}")).ToList()
        };
    }
}
