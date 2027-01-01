#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;

namespace GsPlugin.View {
    /// <summary>The Play Report: a story, the year in figures and a recap of each month.</summary>
    internal static partial class GsHubPages {
        private const string GoalsSection = "goals";
        private const int MaxGoals = 50;
        private static readonly string[] Metrics = ["hours", "sessions", "games", "activeDays"];

        private static async Task<HubContent> LoadWrappedAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var view = query.Get("view", "story");
            var views = new HubFilter("view", Loc.hub_filter_show(), view, [
                new("story", Loc.hub_wrapped_play()),
                new("report", Loc.hub_wrapped_year()),
                new("month", Loc.hub_wrapped_month())
            ]) { IsTabs = true };
            if (view == "month") {
                return await LoadMonthAsync(hub, query, views, ct);
            }

            var response = await GetAsync(hub, Url("hub/wrapped", ("year", query.Get("year"))), ct);
            var data = response.At("data");
            var thisYear = DateTime.UtcNow.Year;
            var year = query.Get("year", response.Str("year") ?? Text(thisYear));
            var years = (response.At("availableYears") is { ValueKind: JsonValueKind.Array } list
                ? list.EnumerateArray().Select(y => y.ToString())
                : Enumerable.Range(0, 5).Select(i => Text(thisYear - i))).Append(year).Distinct().OrderDescending();
            var content = new HubContent {
                Filters = { views, new HubFilter("year", Loc.hub_filter_year(), year, years.Select(y => new HubOption(y, y)).ToList()) }
            };
            var quick = data.At("quick").ValueKind == JsonValueKind.Object ? data.At("quick") : response.At("quick");
            var isQuick = quick.ValueKind == JsonValueKind.Object;
            var slides = (isQuick ? QuickStory(query, quick, year) : YearStory(query, data, year)).ToList();

            // Without any play time there is nothing to share, but what is shared already can still be stopped.
            if ((slides.Count > 0 || response.Flag("isPublic")) && int.TryParse(year, NumberStyles.None, CultureInfo.InvariantCulture, out var number)) {
                content.Blocks.Add(new HubButtons(ShareWrapped(hub, query, response, number).ToList()));
            }

            if (view == "story") {
                // Without a game a year has only its total between introduction and end, which is no story. A quick one always has a game.
                content.Blocks.Add(slides.Count > (isQuick ? 2 : 3) ? new HubStory(Loc.hub_wrapped_title(year), slides) : new HubStart("\uE787", Loc.hub_wrapped_so_far(year), Loc.hub_wrapped_grows(), []));
                return content;
            }

            if (isQuick) {
                AddQuickReport(content, query, quick);
            }
            else {
                AddYearReport(content, query, data, year);
            }

            if (response.Str("aiNarrative") is { Length: > 0 } narrative) {
                content.Blocks.Add(new HubMarkdown(Loc.hub_wrapped_story(), narrative));
            }

            content.Blocks.Add(new HubText(null, string.Join("\n", new[] {
                isQuick ? Loc.hub_wrapped_quick() : Loc.hub_wrapped_scope(),
                (response.Date("updatedAt") ?? data.Date("generatedAt")) is { } updated ? Loc.hub_wrapped_updated(HubFormat.DateAndTime(updated)) : null
            }.OfType<string>())));
            return content.WithoutEmptyBlocks();
        }

        private static HubRow WrappedGame(HubQuery query, JsonElement game, string hours = "playtimeHours") => new(
            game.Str("title") ?? string.Empty,
            Value: game.Num(hours) is > 0 and var played ? HubFormat.Hours(played) : null,
            Open: OpenGame(query, game.Str("gameId"), game.Str("title")),
            IsGame: true);

        private static List<HubBar> WrappedBars(JsonElement data, string path, string name, int limit = 10) => HubFormat.Bars(
            data.Items(path).Select(i => (name == "platform" ? HubFormat.Platform(i.Str(name)) : i.Str(name), i.Num("playtimeHours") ?? 0)), HubFormat.Hours, limit).ToList();

        private static string Month(int month) => Loc.Culture.DateTimeFormat.GetMonthName(month);

        /// <summary>The server names months and weekdays in English.</summary>
        private static string? Localized(string? name) {
            var english = CultureInfo.InvariantCulture.DateTimeFormat;
            var month = Array.FindIndex(english.MonthNames, m => m.Length > 0 && string.Equals(m, name, StringComparison.OrdinalIgnoreCase));
            if (month >= 0) {
                return Month(month + 1);
            }

            var day = Array.FindIndex(english.DayNames, d => string.Equals(d, name, StringComparison.OrdinalIgnoreCase));
            return day >= 0 ? Loc.Culture.DateTimeFormat.DayNames[day] : name;
        }

        private static List<(int month, double hours)> Months(JsonElement data) => data.Items("monthlyPlaytime")
            .Where(m => m.Num("month") is >= 1 and <= 12)
            .Select(m => (month: (int)m.Num("month")!.Value, hours: m.Num("playtimeHours") ?? 0))
            .OrderBy(m => m.month)
            .ToList();

        private static (string name, string text, IReadOnlyList<string> evidence) WrappedPersona(JsonElement data, string year) {
            var game = data.Items("topGames").FirstOrDefault().Str("title");
            var share = data.Num("totalPlaytimeHours") is > 0 and var total
                ? HubFormat.Percent(Math.Round((data.Items("topGames").FirstOrDefault().Num("playtimeHours") ?? 0) / total * 100))
                : string.Empty;
            var stores = data.Items("personaEvidence").FirstOrDefault(e => e.Str("kind") == "stores").Str("label");
            var next = int.TryParse(year, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? Text(number + 1) : string.Empty;
            var (name, text) = data.Str("personaId") switch {
                "spark" => (Loc.hub_archetype_spark(), Loc.hub_archetype_spark_text(year, next)),
                "devotee" when game == null => (Loc.hub_archetype_devotee(), Loc.hub_archetype_devotee_none(year)),
                "devotee" when data.Num("uniqueGamesPlayed") <= 1 => (Loc.hub_archetype_devotee(), Loc.hub_archetype_devotee_one(year, game!)),
                "devotee" => (Loc.hub_archetype_devotee(), Loc.hub_archetype_devotee_text(game!, share)),
                "timeTraveler" => (Loc.hub_archetype_time(), Loc.hub_archetype_time_text()),
                "nomad" => (Loc.hub_archetype_nomad(), stores == null ? Loc.hub_archetype_nomad_none() : Loc.hub_archetype_nomad_text(stores)),
                "nightOwl" => (Loc.hub_archetype_night(), Loc.hub_archetype_night_text()),
                "marathoner" => (Loc.hub_archetype_marathon(), Loc.hub_archetype_marathon_text()),
                "weekendWarrior" => (Loc.hub_archetype_weekend(), Loc.hub_archetype_weekend_text()),
                "trailblazer" => (Loc.hub_archetype_trail(), Loc.hub_archetype_trail_text()),
                "explorer" => (Loc.hub_archetype_explorer(), Loc.hub_archetype_explorer_text(HubFormat.Number(data.Num("uniqueGamesPlayed")))),
                "tactician" => (Loc.hub_archetype_tactician(), Loc.hub_archetype_tactician_text()),
                "brawler" => (Loc.hub_archetype_brawler(), Loc.hub_archetype_brawler_text()),
                "loreSeeker" => (Loc.hub_archetype_lore(), Loc.hub_archetype_lore_text()),
                _ => (Loc.hub_archetype_wildcard(), game == null ? Loc.hub_archetype_wildcard_none() : Loc.hub_archetype_wildcard_text(game))
            };
            var evidence = data.Items("personaEvidence").Take(2).Select(e => {
                var value = HubFormat.Percent(e.Num("value"));
                return e.Str("kind") switch {
                    "hours" => HubFormat.Hours(e.Num("value")),
                    "games" => HubFormat.Games(e.Num("value")),
                    "topGameShare" => Loc.hub_evidence_top(value, e.Str("label") ?? "#1"),
                    "genreShare" => Loc.hub_evidence_style(value),
                    "stores" => e.Str("label"),
                    "oldShare" => Loc.hub_evidence_old(value),
                    "newShare" => Loc.hub_evidence_new(value),
                    "avgSession" => Loc.hub_evidence_session(HubFormat.Hours(e.Num("value"))),
                    "nightShare" => Loc.hub_evidence_night(value),
                    "weekendShare" => Loc.hub_evidence_weekend(value),
                    _ => null
                };
            }).OfType<string>().Where(e => !text.Contains(e, StringComparison.Ordinal)).ToList();
            return (name, text, evidence);
        }

        private static string AgeText(double age) => age switch {
            < 2 => Loc.hub_age_fresh(),
            < 6 => Loc.hub_age_young(),
            < 11 => Loc.hub_age_seasoned(),
            < 20 => Loc.hub_age_old(),
            _ => Loc.hub_age_retro()
        };

        private static string? OldestGame(JsonElement age) =>
            age.Str("oldest.title") is { } oldest ? Loc.hub_age_oldest(oldest, age.Str("oldest.releaseYear") ?? string.Empty) : null;

        private static string? GemText(JsonElement gem, string year) => gem.Str("title") is not { } title ? null : gem.Num("players") switch {
            1 => Loc.hub_gem_only(title),
            > 1 and var players => Loc.hub_gem_few(HubFormat.Number(players), title, year),
            _ => Loc.hub_gem_rare(title, year)
        };

        /// <summary>How the user compares with others: a caption, the own value and the rank.</summary>
        private static List<HubRow> Standing(JsonElement data, string year) {
            var rows = data.Items("brags").Select((b, i) => {
                var value = b.Num("value");
                return new HubRow(
                    b.Str("kind") switch {
                        "hours" => Loc.hub_standing_hours(year),
                        "days" => Loc.hub_standing_days(year),
                        _ => b.Str("gameTitle") is { } game ? Loc.hub_standing_session_game(game) : Loc.hub_stats_longest_session()
                    },
                    b.Str("kind") == "days" ? HubFormat.Days(value) : HubFormat.Hours(value),
                    b.Num("topPct") is > 0 and <= 25 and var top && b.Str("kind") != "session" ? Loc.hub_standing_top(HubFormat.Percent(top)) : Loc.hub_standing_beat(HubFormat.Percent(b.Num("beatPct")))) {
                    Progress = (b.Num("beatPct") ?? 0) / 100,
                    Mark = new("\uE9D9", i)
                };
            }).ToList();
            if (data.At("topGamePeer") is var peer && peer.Num("beatPct") >= 50 && peer.Num("players") >= 20) {
                rows.Add(new HubRow(Loc.hub_standing_peer(peer.Str("title") ?? string.Empty), Loc.hub_standing_players(HubFormat.Number(peer.Num("players"))), Loc.hub_standing_beat(HubFormat.Percent(peer.Num("beatPct")))) {
                    Progress = peer.Num("beatPct") / 100,
                    Mark = new("\uE7FC", 4)
                });
            }

            return rows;
        }

        [SuppressMessage("Security", "S2245:Using pseudorandom number generators (PRNGs) is security-sensitive", Justification = "Only orders the answers of a guessing game, the same way each time.")]
        private static IEnumerable<HubSlide> YearStory(HubQuery query, JsonElement data, string year) {
            var hours = data.Num("totalPlaytimeHours") ?? 0;
            var games = data.Items("topGames").ToList();
            if (hours < 1) {
                yield break;
            }

            // The same guesses each time, so going back does not ask something else.
            var random = new Random((int)hours);
            HubQuiz? Guess(string question, IReadOnlyList<string> wrong, string right) {
                var options = wrong.Where(w => w != right).Distinct().Take(2).Append(right).ToArray();
                if (options.Length < 3) {
                    return null;
                }

                random.Shuffle(options);
                return new HubQuiz(question, options, Array.IndexOf(options, right));
            }

            // Every slide has rows of its own, because each shows other things about the same games.
            List<HubRow> Covers(int count) => games.Take(count).Select(g => WrappedGame(query, g)).ToList();

            // By name, because the order must not give away the most played game, which is asked for later.
            List<HubRow> Mixed() => Covers(5).OrderBy(r => r.Title, StringComparer.Ordinal).ToList();
            yield return new HubSlide(Loc.hub_story_intro(), Loc.hub_story_rewind()) { Scene = HubScene.Intro, Figure = year, Pictures = Mixed() };
            var rounded = Math.Round(hours);
            yield return new HubSlide(Loc.hub_story_played(), Loc.hub_story_across(HubFormat.Number(data.Num("uniqueGamesPlayed")), HubFormat.Number(data.Num("totalSessions")))) {
                Figure = HubFormat.Hours(rounded),
                Count = rounded,
                CountText = v => HubFormat.Hours(Math.Floor(v)),
                Chips = hours >= 24 ? [Loc.hub_story_full_days(HubFormat.Number(Math.Floor(hours / 24)))] : [],
                Pictures = Mixed(),
                Hue = 2,
                Quiz = Guess(Loc.hub_story_guess_hours(), [HubFormat.Hours(Math.Max(1, Math.Round(hours * 0.55))), HubFormat.Hours(Math.Round(hours * 1.7) + 1)], HubFormat.Hours(rounded))
            };
            if (games.Count > 0) {
                var quiz = Guess(Loc.hub_story_guess_game(), games.Skip(1).Select(g => g.Str("title") ?? string.Empty).ToList(), games[0].Str("title") ?? string.Empty);
                yield return new HubSlide(Loc.hub_story_top_game(), games[0].Str("title") ?? string.Empty) {
                    Scene = HubScene.Game,
                    Pictures = Covers(1),
                    Chips = TopGameChips(games[0], hours),
                    Hue = 1,
                    Quiz = quiz == null ? null : quiz with {
                        // Without a link, because choosing one is the answer.
                        Pictures = quiz.Options.Select(o => WrappedGame(query, games.First(g => (g.Str("title") ?? string.Empty) == o))).Select(r => r with { Open = null }).ToList()
                    }
                };
            }

            if (games.Count > 2) {
                yield return new HubSlide(Loc.hub_story_top_games(), string.Empty) { Scene = HubScene.Ranking, Pictures = Ranked(query, games, "playtimeHours") };
            }

            if (data.At("gameAge") is var age && age.Num("age") is { } years) {
                var right = HubFormat.Number(years);
                yield return AgeSlide(query, age, years) with {
                    Quiz = Guess(Loc.hub_age_guess(), [HubFormat.Number(years + 6), HubFormat.Number(years > 5 ? years - 4 : years + 12)], right)
                };
            }

            if (MonthsSlide(data, 2) is { } months) {
                yield return months;
            }

            yield return PersonaSlide(data, year);

            var moments = Moments(data).ToList();
            if (moments.Count > 0) {
                yield return new HubSlide(Loc.hub_story_moments(), string.Empty) { Scene = HubScene.Cards, Cards = moments, Hue = 3 };
            }

            if (WrappedBars(data, "topGenres", "name", 6) is { Count: > 1 } genres) {
                yield return new HubSlide(Loc.native_dashboard_genres(), genres[0].Name) { Scene = HubScene.Bubbles, Bars = genres, Hue = 2 };
            }

            if (WrappedSlices(data) is { Count: > 1 } platforms) {
                yield return new HubSlide(Loc.native_dashboard_by_source(), Loc.hub_story_launchers(HubFormat.Number(data.Num("launcherCount") ?? platforms.Count))) {
                    Scene = HubScene.Shares,
                    Slices = platforms,
                    Text = data.Num("outsideSteamPct") is > 0 and var outside ? Loc.hub_story_outside_steam(HubFormat.Percent(outside)) : null
                };
            }

            if (GemText(data.At("hiddenGem"), year) is { } gem) {
                yield return new HubSlide(Loc.hub_gem_title(), data.Str("hiddenGem.title") ?? string.Empty) {
                    Scene = HubScene.Game,
                    Text = gem,
                    Pictures = [WrappedGame(query, data.At("hiddenGem"))],
                    Hue = 6
                };
            }

            var standing = Standing(data, year);
            if (standing.Count > 0) {
                yield return new HubSlide(Loc.hub_standing_title(), string.Empty) { Scene = HubScene.Cards, Cards = standing, Hue = 5 };
            }

            yield return new HubSlide(Loc.hub_story_end(year), Loc.hub_story_end_text()) {
                Scene = HubScene.Outro,
                Cards = [
                    new(Loc.native_dashboard_total_playtime(), Value: HubFormat.Hours(rounded)) { Mark = new("\uE916", 0) },
                    new(Loc.native_dashboard_games_played(), Value: HubFormat.Number(data.Num("uniqueGamesPlayed"))) { Mark = new("\uE7FC", 2) },
                    new(Loc.native_dashboard_sessions(), Value: HubFormat.Number(data.Num("totalSessions"))) { Mark = new("\uE768", 1) },
                    new(Loc.hub_wrapped_personality(), Value: WrappedPersona(data, year).name) { Mark = new(PersonaGlyph(data), 4) }
                ],
                Pictures = Covers(5)
            };
        }

        private static IReadOnlyList<string> TopGameChips(JsonElement game, double hours) => new[] {
            HubFormat.Hours(game.Num("playtimeHours")),
            hours > 0 ? Loc.hub_share_of_playtime(HubFormat.Percent(Math.Round((game.Num("playtimeHours") ?? 0) / hours * 100))) : null
        }.OfType<string>().ToList();

        /// <summary>The five most played, each with its share of the first one's time.</summary>
        private static List<HubRow> Ranked(HubQuery query, IReadOnlyList<JsonElement> games, string hours) {
            var most = Math.Max(0.01, games.Take(5).Max(g => g.Num(hours) ?? 0));
            return games.Take(5).Select(g => WrappedGame(query, g, hours) with { Progress = (g.Num(hours) ?? 0) / most }).ToList();
        }

        private static HubSlide AgeSlide(HubQuery query, JsonElement age, double years) => new(Loc.hub_age_title(), AgeText(years)) {
            Figure = HubFormat.Number(years),
            Count = years,
            CountText = v => HubFormat.Number(Math.Floor(v)),
            Chips = OldestGame(age) is { } oldest ? [oldest] : [],
            Pictures = age.Str("oldest.title") != null ? [WrappedGame(query, age.At("oldest"))] : [],
            Hue = 3
        };

        /// <summary>A column for each month from the first to the last one played, or null when fewer were played than asked for.</summary>
        private static HubSlide? MonthsSlide(JsonElement data, int atLeast) {
            var months = Months(data).Where(m => m.hours > 0).GroupBy(m => m.month).ToDictionary(g => g.Key, g => g.First().hours);
            if (months.Count < atLeast) {
                return null;
            }

            var games = new Dictionary<int, List<JsonElement>>();
            foreach (var month in data.Items("monthlyGames").Where(m => m.Num("month") != null)) {
                games.TryAdd((int)month.Num("month")!.Value, month.Items("games").Where(g => g.Str("title") != null).ToList());
            }

            foreach (var month in data.Items("monthlyTopGames").Where(m => m.Num("month") != null && m.Str("title") != null)) {
                games.TryAdd((int)month.Num("month")!.Value, [month]);
            }

            var peak = months.OrderByDescending(m => m.Value).First();
            var first = months.Keys.Min();
            return new HubSlide(Loc.hub_stats_by_month(), Loc.hub_story_peak(Month(peak.Key))) {
                Scene = HubScene.Columns,
                Hue = 0,
                Cards = Enumerable.Range(first, months.Keys.Max() - first + 1).Select(month => {
                    var hours = months.GetValueOrDefault(month);
                    var played = games.GetValueOrDefault(month) ?? [];
                    return new HubRow(Loc.Culture.DateTimeFormat.GetAbbreviatedMonthName(month), string.Join("\n", played.Take(5).Select(g => g.Str("title"))), HubFormat.ShortDuration(hours * 3600), IsGame: true) {
                        // Empty, so that no cover is looked up for the name of the month.
                        CoverTitle = (hours > 0 ? played.FirstOrDefault().Str("title") : null) ?? string.Empty,
                        About = Month(month),
                        Progress = hours / peak.Value
                    };
                }).ToList()
            };
        }

        private static HubSlide PersonaSlide(JsonElement data, string year) {
            var (name, text, evidence) = WrappedPersona(data, year);
            return new HubSlide(Loc.hub_wrapped_personality(), text) { Scene = HubScene.Persona, Figure = name, Glyph = PersonaGlyph(data), Chips = evidence, Hue = 4 };
        }

        private static string PersonaGlyph(JsonElement data) => data.Str("personaId") switch {
            "spark" => "\uE945",
            "devotee" => "\uEB52",
            "timeTraveler" => "\uE81C",
            "nomad" => "\uE774",
            "nightOwl" => "\uE708",
            "marathoner" => "\uE916",
            "weekendWarrior" => "\uE706",
            "trailblazer" => "\uE7C1",
            "explorer" => "\uE707",
            "tactician" => "\uEA86",
            "brawler" => "\uE7FC",
            "loreSeeker" => "\uE82D",
            _ => "\uE8B1"
        };

        /// <summary>For an account whose platforms only report playtime since a game was bought.</summary>
        private static IEnumerable<HubSlide> QuickStory(HubQuery query, JsonElement quick, string year) {
            var games = QuickGames(quick);
            if (games.Count == 0) {
                yield break;
            }

            List<HubRow> Covers(int count) => games.Take(count).Select(g => WrappedGame(query, g, "allTimeHours")).ToList();
            yield return new HubSlide(Loc.hub_quick_intro(), Loc.hub_quick_intro_text()) { Scene = HubScene.Intro, Figure = year, Pictures = Covers(5) };
            yield return new HubSlide(Loc.hub_quick_top(), games[0].Str("title") ?? string.Empty) {
                Scene = HubScene.Game,
                Pictures = Covers(1),
                Chips = [HubFormat.Hours(games[0].Num("allTimeHours"))],
                Hue = 1
            };
            if (games.Count > 2) {
                yield return new HubSlide(Loc.hub_quick_games(), string.Empty) { Scene = HubScene.Ranking, Pictures = Ranked(query, games, "allTimeHours") };
            }

            if (quick.Num("twoWeekHours") is > 0 and var recent) {
                yield return new HubSlide(Loc.hub_quick_two_weeks(), Loc.hub_quick_two_weeks_text()) { Figure = HubFormat.Hours(recent), Hue = 2 };
            }

            if (quick.Num("libraryGameAge.age") is { } age) {
                yield return AgeSlide(query, quick.At("libraryGameAge"), age);
            }

            if (WrappedBars(quick, "libraryGenres", "name", 6) is { Count: > 1 } genres) {
                yield return new HubSlide(Loc.native_dashboard_genres(), genres[0].Name) { Scene = HubScene.Bubbles, Bars = genres, Hue = 2 };
            }

            yield return new HubSlide(Loc.hub_story_end(year), Loc.hub_wrapped_grows()) {
                Scene = HubScene.Outro,
                Cards = [new(Loc.native_dashboard_total_playtime(), Value: HubFormat.Hours(quick.Num("libraryHours"))) { Mark = new("\uE916", 0) }],
                Pictures = Covers(5)
            };
        }

        private static List<JsonElement> QuickGames(JsonElement quick) =>
            (quick.Items("libraryTopGames").Any() ? quick.Items("libraryTopGames") : quick.Items("topGames")).ToList();

        private static IEnumerable<HubRow> Moments(JsonElement data) {
            if (data.Num("longestSessionHours") is > 0 and var longest) {
                yield return new(Loc.hub_stats_longest_session(), data.Str("longestSessionGame"), HubFormat.Hours(longest)) { Mark = new("\uE916", 0) };
            }

            var trophy = data.At("rarestAchievementDetail");
            if ((trophy.Str("name") ?? data.Str("rarestAchievement")) is { Length: > 0 } name) {
                yield return new(Loc.hub_wrapped_trophy(), Join(name, trophy.Str("gameTitle")), trophy.Num("globalPercentage") is { } share ? Loc.hub_wrapped_unlocked_by(HubFormat.Percent(share)) : null) { Mark = new("\uE734", 3) };
            }

            if (data.Num("longestStreak") is > 1 and var streak) {
                yield return new(Loc.hub_stats_longest_streak(), null, HubFormat.Days(streak)) { Mark = new("\uECAD", 1) };
            }

            if (Localized(data.Str("mostActiveMonth")) is { Length: > 0 } month) {
                yield return new(Loc.hub_wrapped_busiest_month(), null, month) { Mark = new("\uE787", 2) };
            }

            if (Localized(data.Str("mostActiveDayOfWeek")) is { Length: > 0 } day) {
                yield return new(Loc.hub_stats_favorite_day(), null, day) { Mark = new("\uE706", 5) };
            }
        }

        private static void AddYearReport(HubContent content, HubQuery query, JsonElement data, string year) {
            var hours = data.Num("totalPlaytimeHours") ?? 0;
            var top = data.Items("topGames").FirstOrDefault();
            if (hours >= 1) {
                content.Blocks.Add(new HubBanner(PersonaSlide(data, year)));
            }
            else {
                content.Blocks.Add(new HubText(Loc.hub_wrapped_so_far(year), Loc.hub_wrapped_grows()));
            }

            if (top.Str("title") != null) {
                content.Blocks.Add(new HubRows(null, [new HubRow(
                    top.Str("title")!,
                    Join(HubFormat.Hours(top.Num("playtimeHours")), hours > 0 ? Loc.hub_share_of_playtime(HubFormat.Percent(Math.Round((top.Num("playtimeHours") ?? 0) / hours * 100))) : null),
                    Loc.hub_story_top_game(),
                    Open: OpenGame(query, top.Str("gameId"), top.Str("title")),
                    IsGame: true)], string.Empty, HubLayout.Hero));
            }

            var tiles = new List<HubTile> {
                new(Loc.native_dashboard_total_playtime(), HubFormat.Hours(hours)) { Mark = new("\uE916", 0) },
                new(Loc.native_dashboard_games_played(), HubFormat.Number(data.Num("uniqueGamesPlayed"))) { Mark = new("\uE7FC", 2) },
                new(Loc.native_dashboard_sessions(), HubFormat.Number(data.Num("totalSessions"))) { Mark = new("\uE768", 1) },
                new(Loc.native_dashboard_achievements(), HubFormat.Number(data.Num("achievementCount"))) { Mark = new("\uE734", 3) },
                new(Loc.hub_stats_longest_streak(), HubFormat.Number(data.Num("longestStreak"))) { Mark = new("\uECAD", 7) }
            };

            // The first import of a library says nothing about what the user bought that year.
            if (data.At("newGamesAddedReliable").ValueKind != JsonValueKind.False) {
                tiles.Add(new(Loc.hub_wrapped_new_games(), HubFormat.Number(data.Num("newGamesAdded"))) { Mark = new("\uE710", 6) });
            }

            content.Blocks.Add(new HubTiles(tiles));
            content.Blocks.Add(new HubRows(Loc.native_dashboard_most_played(), data.Items("topGames").Select(g => WrappedGame(query, g)).ToList(), string.Empty, HubLayout.Shelf));
            if (MonthsSlide(data, 1) is { } months) {
                content.Blocks.Add(new HubBanner(months with { Overline = Loc.hub_wrapped_months() }));
            }

            if (Moments(data).ToList() is { Count: > 0 } moments) {
                content.Blocks.Add(new HubBanner(new HubSlide(Loc.hub_story_moments(), string.Empty) { Scene = HubScene.Cards, Cards = moments, Hue = 3 }));
            }

            if (Standing(data, year) is { Count: > 0 } standing) {
                content.Blocks.Add(new HubBanner(new HubSlide(Loc.hub_standing_title(), string.Empty) { Scene = HubScene.Cards, Cards = standing, Hue = 5 }));
            }

            content.Blocks.Add(new HubPanels([
                new HubBars(Loc.native_dashboard_genres(), WrappedBars(data, "topGenres", "name")),
                new HubDonut(Loc.native_dashboard_by_source(), WrappedSlices(data)),
                new HubBars(Loc.hub_stats_themes(), WrappedBars(data, "topThemes", "name")),
                new HubRows(Loc.hub_wrapped_standouts(), Standouts(query, data, year).ToList(), string.Empty)
            ]));
        }

        private static List<HubSlice> WrappedSlices(JsonElement data) => data.Items("platformBreakdown")
            .Where(p => p.Num("playtimeHours") > 0)
            .OrderByDescending(p => p.Num("playtimeHours"))
            .Select(p => new HubSlice(HubFormat.Platform(p.Str("platform")), p.Num("playtimeHours")!.Value, HubFormat.Hours(p.Num("playtimeHours"))))
            .ToList();

        private static IEnumerable<HubRow> Standouts(HubQuery query, JsonElement data, string year) {
            if (GemText(data.At("hiddenGem"), year) is { } gem) {
                yield return new(Loc.hub_gem_title(), gem, IsGame: true, Open: OpenGame(query, data.Str("hiddenGem.gameId"), data.Str("hiddenGem.title"))) { CoverTitle = data.Str("hiddenGem.title") };
            }

            if (data.Num("gameAge.age") is { } age) {
                yield return new(Loc.hub_age_title(), Join(AgeText(age), OldestGame(data.At("gameAge"))), HubFormat.Number(age)) { Mark = new("\uE787", 6) };
            }
        }

        private static void AddQuickReport(HubContent content, HubQuery query, JsonElement quick) {
            content.Blocks.Add(new HubTiles([
                new(Loc.native_dashboard_total_playtime(), HubFormat.Hours(quick.Num("libraryHours"))) { Mark = new("\uE916", 0) },
                new(Loc.native_dashboard_games(), HubFormat.Number(quick.Num("libraryGameCount"))) { Mark = new("\uE8F1", 2) },
                new(Loc.hub_quick_this_year(), HubFormat.Number(quick.Num("gamesThisYear"))) { Mark = new("\uE7FC", 1) },
                new(Loc.hub_quick_achievements(), HubFormat.Number(quick.Num("achievementsThisYear"))) { Mark = new("\uE734", 3) },
                .. quick.Num("twoWeekHours") is > 0 and var recent ? [new HubTile(Loc.hub_quick_two_weeks(), HubFormat.Hours(recent)) { Mark = new("\uE787", 4) }] : Array.Empty<HubTile>()
            ]));
            if (quick.Flag("isPrivateProfile")) {
                content.Blocks.Add(new HubText(null, Loc.hub_quick_private()));
            }

            content.Blocks.Add(new HubRows(Loc.hub_quick_games(), QuickGames(quick).Select(g => WrappedGame(query, g, "allTimeHours")).ToList(), string.Empty, HubLayout.Covers));
            content.Blocks.Add(new HubPanels([
                new HubBars(Loc.native_dashboard_genres(), WrappedBars(quick, "libraryGenres", "name")),
                new HubRows(Loc.hub_story_moments(), Moments(quick).ToList(), string.Empty)
            ]));
        }

        private static async Task<HubContent> LoadMonthAsync(IGsHubClient hub, HubQuery query, HubFilter views, CancellationToken ct) {
            var now = DateTime.UtcNow;
            var month = query.Get("month", now.ToString("yyyy-MM", CultureInfo.InvariantCulture));
            var source = query.Get("source");
            var recapTask = GetAsync(hub, Url("hub/wrapped", ("month", month), ("source", source)), ct);
            var goalsTask = PlanningAsync(hub, GoalsSection, ct);
            var filterTask = SourceFilterAsync(hub, query, "source", ct);
            await Task.WhenAll(recapTask, goalsTask, filterTask);

            var recap = Data(recapTask.Result);
            var current = recap.At("current");
            var first = DateTime.TryParseExact(recap.Str("earliestMonth"), "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var earliest) ? earliest : new DateTime(now.Year, now.Month, 1);
            var months = new List<HubOption>();
            for (var m = new DateTime(now.Year, now.Month, 1); m >= first && months.Count < 120; m = m.AddMonths(-1)) {
                months.Add(new(m.ToString("yyyy-MM", CultureInfo.InvariantCulture), m.ToString("MMMM yyyy", Loc.Culture)));
            }

            if (months.All(m => m.Value != month)) {
                months.Add(new(month, month));
            }

            var content = new HubContent { Filters = { views, new HubFilter("month", Loc.hub_wrapped_month(), month, months), filterTask.Result } };
            content.Blocks.Add(new HubTiles(Metrics.Select(metric => {
                var before = recap.Num($"previous.{metric}") ?? 0;
                var change = (recap.Num($"comparisonCurrent.{metric}") ?? current.Num(metric) ?? 0) - before;
                return new HubTile(Metric(metric), Amount(metric, current.Num(metric)), Loc.hub_month_change(
                    (change > 0 ? "+" : change < 0 ? "-" : string.Empty) + Amount(metric, Math.Abs(change)), Amount(metric, before))) {
                    Mark = metric switch {
                        "hours" => new("\uE916", 0),
                        "sessions" => new("\uE768", 1),
                        "games" => new("\uE7FC", 2),
                        _ => new("\uE787", 3)
                    }
                };
            }).ToList()));
            content.Blocks.Add(new HubRows(Loc.native_dashboard_most_played(), current.Items("topGames").Take(12).Select(g => WrappedGame(query, g, "hours")).ToList(), Loc.hub_month_none(), HubLayout.Covers));
            content.Blocks.AddRange(MonthScope(query, recap, months.First(m => m.Value == month).Label));
            content.Blocks.Add(Goals(hub, GoalsOf(goalsTask.Result, month, source), current));
            content.Blocks.Add(GoalForm(hub, month, source));
            return content;
        }

        private static List<JsonElement> GoalsOf(JsonElement saved, string month, string source) =>
            saved.Items("goals").Where(g => g.Str("month") == month && (g.Str("source") ?? string.Empty) == source).ToList();

        private static HubRows Goals(IGsHubClient hub, IEnumerable<JsonElement> goals, JsonElement current) =>
            new(Loc.hub_goals(), goals.Select(g => {
                var metric = g.Str("metric") ?? "hours";
                var done = current.Num(metric) ?? 0;
                var target = g.Num("target") ?? 1;
                return new HubRow(
                    g.Str("title") ?? string.Empty,
                    done >= target ? Loc.hub_goals_reached() : Metric(metric),
                    $"{Amount(metric, done)} / {Amount(metric, target)}",
                    Actions: [Plan(hub, Loc.hub_goals_remove(), GoalsSection, value => {
                        var list = List(value, "goals");
                        if (IndexOf(list, "id", g.Str("id")!) is >= 0 and var index) {
                            list.RemoveAt(index);
                        }

                        return null;
                    })]) { Progress = done / target };
            }).ToList(), Loc.hub_goals_none());

        private static string Metric(string metric) => metric switch {
            "hours" => Loc.native_dashboard_total_playtime(),
            "sessions" => Loc.native_dashboard_sessions(),
            "games" => Loc.native_dashboard_games_played(),
            _ => Loc.hub_goals_days()
        };

        private static string Amount(string metric, double? value) => metric == "hours" ? HubFormat.Hours(value) : HubFormat.Number(value);

        private static HubForm GoalForm(IGsHubClient hub, string month, string source) {
            var title = new HubField(Loc.hub_sort_name()) { MaxLength = 100 };
            var metric = new HubField(Loc.hub_goals_metric(), "hours") { Options = Metrics.Select(m => new HubOption(m, Metric(m))).ToList() };
            var target = new HubField(Loc.hub_goals_target(), "10") { MaxLength = 8 };
            return new HubForm(Loc.hub_goals_new(), [title, metric, target], Plan(hub, Loc.hub_goals_add(), GoalsSection, value => {
                if (title.Text.Trim().Length == 0
                    || !decimal.TryParse(target.Text, NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out var amount)
                    || amount is <= 0 or > 10000
                    || (metric.Text != "hours" && amount != decimal.Floor(amount))) {
                    return Loc.hub_goals_invalid();
                }

                var list = List(value, "goals");
                if (list.Count >= MaxGoals) {
                    return Loc.hub_goals_full(Text(MaxGoals));
                }

                list.Add(new JsonObject {
                    ["id"] = Guid.NewGuid().ToString(),
                    ["title"] = title.Text.Trim(),
                    ["metric"] = metric.Text,
                    ["target"] = amount,
                    ["month"] = month,
                    ["source"] = source.Length == 0 ? null : source
                });
                return null;
            }));
        }

        private static IEnumerable<HubAction> ShareWrapped(IGsHubClient hub, HubQuery query, JsonElement wrapped, int year) {
            const string ShareUrl = "hub/wrapped";
            if (IsShared(wrapped)) {
                var link = ShareLink(wrapped);
                yield return GsHubShell.Copy(link, Loc.hub_share_copy());
                if (GsHubShell.Browse(Loc.hub_share_open(), link) is { } open) {
                    yield return open;
                }

                foreach (var action in ShareElsewhere(wrapped, year)) {
                    yield return action;
                }

                var showsName = wrapped.Flag("showName");
                yield return Change(hub, showsName ? Loc.hub_share_hide_name() : Loc.hub_share_show_name(), HttpMethod.Put, "hub/wrapped/share-name", new { showName = !showsName });
                yield return Change(hub, Loc.hub_share_stop(), HttpMethod.Delete, ShareUrl, new { year }, Loc.hub_share_stop_confirm());
            }
            else {
                yield return Change(hub, Loc.hub_share_create(), HttpMethod.Post, ShareUrl, new { year, acknowledged = true }, Loc.hub_share_create_confirm());
            }

            yield return Go(query, Loc.hub_share_save_card(), Loc.hub_share_save_card(), (_, detail, ct) => CardFormAsync(hub, detail, wrapped, year, ct));
        }

        private static async Task<HubContent> CardFormAsync(IGsHubClient hub, HubQuery query, JsonElement wrapped, int year, CancellationToken ct) {
            var data = wrapped.At("data");
            var isQuick = QuickReport(wrapped).ValueKind == JsonValueKind.Object;
            var fields = new List<HubField>();
            var format = new HubField(Loc.hub_card_format(), "landscape") { Options = [new("landscape", Loc.hub_card_landscape()), new("square", Loc.hub_card_square())] };
            var kind = new HubField(Loc.hub_card_kind(), "year") {
                Options = [
                    new("year", Loc.hub_wrapped_year()),
                    .. data.Str("personaId") != null ? [new HubOption("identity", Loc.hub_wrapped_personality())] : Array.Empty<HubOption>(),
                    .. data.Str("hiddenGem.title") != null || data.Items("brags").Any() ? [new HubOption("standouts", Loc.hub_wrapped_standouts())] : Array.Empty<HubOption>()
                ]
            };
            var games = data.Items("topGames").Where(g => g.Str("gameId") != null && g.Str("title") != null).Take(5).ToList();
            var game = new HubField(Loc.hub_story_top_game(), games.FirstOrDefault().Str("gameId") ?? string.Empty) {
                Options = games.Select(g => new HubOption(g.Str("gameId")!, g.Str("title")!)).ToList()
            };
            fields.Add(format);
            if (!isQuick) {
                fields.Add(kind);
                if (games.Count > 1) {
                    fields.Add(game);
                }
            }

            string CardUrl() => Url("hub/wrapped/card",
                ("year", Text(year)),
                ("format", format.Text),
                ("quick", isQuick ? "1" : null),
                ("kind", !isQuick && kind.Text != "year" ? kind.Text : null),
                ("goty", !isQuick && kind.Text == "year" && game.Text != games.FirstOrDefault().Str("gameId") ? game.Text : null));

            var content = new HubContent { Blocks = { new HubText(null, Loc.hub_card_hint()) } };
            if (await SharePictureAsync(hub, query, wrapped, year, ct) is { } picture) {
                content.Blocks.Add(picture);
            }

            content.Blocks.Add(new HubForm(Loc.hub_picture_card(), fields, GsHubShell.Save(hub, Loc.hub_card_save(), CardUrl, $"game-scrobbler-{year}.png")));
            content.Blocks.Add(new HubButtons([GsHubShell.CopyImage(token => hub.DownloadAsync(CardUrl(), token), Loc.hub_error_download())]));
            return content;
        }
    }
}
