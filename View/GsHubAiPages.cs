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
    /// <summary>
    /// The AI pages. Opening one shows what was generated before. Only when there is nothing yet
    /// does it offer a <see cref="HubContent.FirstRun"/>, like the web hub.
    /// </summary>
    internal static partial class GsHubPages {
        private const string FeedbackSection = "recommendation-feedback";
        private const string Liked = "interested";
        private const string Disliked = "not_for_me";

        /// <summary>The language for written texts. They do not exist in Russian and Hindi.</summary>
        internal static string Locale() => Loc.Language is var code && code is "ru" or "hi" ? "en" : code;

        /// <summary>An empty platform is left out.</summary>
        private static Dictionary<string, object> AiBody(string source, params (string key, object value)[] values) {
            var body = new Dictionary<string, object> { ["locale"] = Locale() };
            if (source.Length > 0) {
                body["source"] = source;
            }

            foreach (var (key, value) in values) {
                body[key] = value;
            }

            return body;
        }

        /// <summary>
        /// Starts an AI generation. The answer is the result, or the time it started when it takes
        /// longer; the result then has to be polled for.
        /// </summary>
        /// <param name="source">The platform the page was loaded for, which the user may have changed since.</param>
        /// <param name="replaces">Makes a new result even if there is one. Otherwise that one is returned.</param>
        /// <param name="isAutomatic">
        /// Started by opening the page, which must not lead to the consent page. The answer can leave
        /// it to a click (needsClick). The page then shows its button.
        /// </param>
        private static HubAction Generate(
            IGsHubClient hub,
            HubQuery query,
            string source,
            string url,
            Func<string, CancellationToken, Task<HubResponse>> poll,
            bool isAgain,
            bool replaces,
            bool isAutomatic) {
            HubAction? generate = null;
            generate = new HubAction(isAgain ? Loc.hub_generate_again() : Loc.hub_generate(), async ct => {
                var body = AiBody(source, ("forceRefresh", replaces));
                if (isAutomatic) {
                    body["automatic"] = true;
                }

                var response = await hub.SendAsync(HttpMethod.Post, url, body, ct);
                if (response.Error == ConsentRequired) {
                    // The user did not ask for this, or has opened something else meanwhile.
                    if (isAutomatic || query.Current != query) {
                        return null;
                    }

                    query.Open(Loc.hub_consent_title(), (consentHub, consent, token) => LoadConsentAsync(consentHub, consent, generate, token));
                    return null;
                }

                if (!response.IsSuccess) {
                    return DescribeFailure(response);
                }

                var startedAt = response.Body.Str("startedAt");
                if (response.Body.Flag("needsClick") || !response.Body.Flag("generating") || startedAt == null) {
                    return null;
                }

                var started = response.Body.Date("startedAt");
                for (var i = 0; i < PollAttempts; i++) {
                    await Task.Delay(PollInterval, ct);
                    var latest = (await poll(startedAt, ct)).Body;
                    if (latest.Flag("generationFailed")) {
                        return Loc.hub_error_generation_failed();
                    }

                    if (Data(latest).Date("generatedAt") >= started) {
                        return null;
                    }
                }

                return Loc.hub_error_generation_slow();
            }) { IsPrimary = !isAgain, IsGeneration = true, Source = source };
            return generate;
        }

        /// <summary>
        /// Whether the answer says that nothing was generated yet. A failed or unreadable answer
        /// does not say that.
        /// </summary>
        private static bool HasNothingYet(HubResponse response) =>
            response.IsSuccess
            && response.Body.At("success").ValueKind != JsonValueKind.False
            && (response.Body.ValueKind == JsonValueKind.Null || response.Body.At("data").ValueKind == JsonValueKind.Null);

        /// <summary>
        /// Whether there is playtime to generate from. Without it, the page explains that instead of
        /// offering a button that fails. True when it is not known.
        /// </summary>
        private static async Task<bool> HasPlaytimeAsync(IGsHubClient hub, string source, CancellationToken ct) =>
            (await TryGetAsync(hub, Url("home/stats", ("period", "all_time"), ("source", source)), ct)).Num("summary.totalPlaytime") is not 0;

        /// <summary>The time a new result can be made, or null when that is now.</summary>
        private static string? NextGeneration(JsonElement result) =>
            result.Date("nextRefreshAt") is { } next && next > DateTimeOffset.Now ? Loc.hub_generate_next(HubFormat.DateAndTime(next)) : null;

        private static HubStart StartGeneration(string glyph, string title, string text, HubAction generate, string? wait) =>
            new(glyph, title, wait == null ? text : $"{text}\n{wait}", wait == null ? [generate] : []);

        private static HubStart NoPlaytime(string glyph) => new(glyph, Loc.hub_no_playtime_title(), Loc.hub_no_playtime_text(), []);

        private static string? Made(DateTimeOffset? time) => time == null ? null : Loc.hub_generated(HubFormat.DateAndTime(time));

        private static async Task<HubContent> LoadDossierAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var source = query.Get("source");
            var view = query.Get("view", "board");
            string Latest(string? startedAt) => Url("ai/dossier", ("locale", Locale()), ("source", source), ("generationStartedAt", startedAt));
            var dossierTask = hub.SendAsync(HttpMethod.Get, Latest(null), null, ct);
            var filterTask = SourceFilterAsync(hub, query, "source", ct);
            await Task.WhenAll(dossierTask, filterTask);

            var dossier = Data(Require(dossierTask.Result));
            var text = (dossier.Str("dossier") ?? string.Empty).Replace("\\n", "\n").Trim();
            var made = dossier.Date("generatedAt") ?? dossier.Date("createdAt");
            var wait = NextGeneration(dossier);
            var isNew = HasNothingYet(dossierTask.Result);
            if (isNew && !await HasPlaytimeAsync(hub, source, ct)) {
                return new HubContent { Filters = { filterTask.Result }, Blocks = { NoPlaytime("\uE8A5") } };
            }

            HubAction Run(bool isAutomatic) => Generate(hub, query, source, "ai/dossier/generate", (startedAt, token) =>
                hub.SendAsync(HttpMethod.Get, Latest(startedAt), null, token), text.Length > 0, !isNew, isAutomatic);
            var generate = Run(false);

            // Unlike the other two, this page can be read without consent.
            var startsItself = isNew && wait == null && (await TryGetAsync(hub, ConsentUrl, ct)).Flag("hasConsent");
            var content = new HubContent {
                Filters = { filterTask.Result },
                FirstRun = startsItself ? Run(true) : null
            };
            if (text.Length == 0) {
                content.Blocks.Add(StartGeneration("\uE8A5", Loc.hub_dossier_start(), Loc.hub_dossier_about(), generate, wait));
                return content;
            }

            content.Blocks.Add(new HubButtons(GsHubShell.Actions(wait == null ? generate : null, GsHubShell.Copy(HubFormat.PlainText(text), Loc.hub_dossier_copy()))));

            var notes = BoardNotes(query, dossier.At("boardData")).ToList();
            if (notes.Count > 0) {
                content.Filters.Insert(0, new HubFilter("view", Loc.hub_filter_show(), view, [
                    new("board", Loc.hub_dossier_board()),
                    new("report", Loc.hub_dossier_report())
                ]) { IsTabs = true });
            }

            content.Blocks.Add(notes.Count > 0 && view == "board"
                ? new HubBoard(
                    notes,
                    dossier.Items("boardData.connections").Select(c => (c.Str("from") ?? string.Empty, c.Str("to") ?? string.Empty)).ToList(),
                    hub.Profile?.Name ?? Loc.hub_universe_you(),
                    hub.Profile?.Image,
                    HubFormat.Date(made)) { FindShareable = token => ShareableNotesAsync(hub, dossier.At("boardData"), token) }
                : new HubPaper(Loc.hub_dossier_report(), text));
            content.Blocks.Add(new HubText(null, string.Join("\n", new[] { Made(made), wait, Loc.hub_dossier_scope() }.OfType<string>())));
            return content.WithoutEmptyBlocks();
        }

        private static async Task<Dictionary<string, string>> ShareableNotesAsync(IGsHubClient hub, JsonElement board, CancellationToken ct) {
            var notes = board.Items("notes").Where(n => n.Str("id") != null).ToList();
            var covers = await GsWebCovers.ForOthersAsync(hub, notes.Select(n => (SharedId(n), n.Str("gameTitle") ?? n.Str("title") ?? string.Empty)), ct);
            return notes.GroupBy(n => n.Str("id")!).Where(g => g.All(n => covers.ContainsKey(SharedId(n)))).ToDictionary(g => g.Key, g => covers[SharedId(g.First())]);
        }

        private static IEnumerable<HubBoardNote> BoardNotes(HubQuery query, JsonElement board) {
            var number = 0;
            foreach (var note in board.Items("notes")) {
                number++;
                if (note.Str("id") is not { } id) {
                    continue;
                }

                var game = note.Str("gameTitle");
                var text = note.Str("content") ?? string.Empty;
                var title = new[] { note.Str("title"), game }.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? Loc.hub_dossier_note(HubFormat.Number(number));
                yield return new HubBoardNote(id, title, text, note.Str("color") ?? "default", GsNetPolyfills.Clamp(note.Num("rotation") ?? 0, -12, 12),
                    note.Str("type") == "game-poster" || game != null
                        ? new HubRow(game ?? title, ImageUrl: GsAdultImages.Shows ? note.Str("imageUrl") : null, Open: OpenGame(query, note.Str("gameId"), game ?? title), IsGame: true) { FallbackCover = GsAdultImages.Shows ? null : note.Str("imageUrl") }
                        : null);
            }
        }

        private static async Task<HubContent> LoadRoastAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            const string RoastUrl = "ai/roast";
            var source = query.Get("source");
            var view = query.Get("view", "list");
            var responseTask = hub.SendAsync(HttpMethod.Post, RoastUrl, AiBody(source, ("cacheOnly", true)), ct);
            var filterTask = SourceFilterAsync(hub, query, "source", ct);
            await Task.WhenAll(responseTask, filterTask);

            var response = responseTask.Result;
            var needsConsent = response.Error == ConsentRequired;
            var roast = needsConsent ? default : Require(response).At("data");
            var findings = roast.Items("findings")
                .Select(f => (
                    text: HubFormat.PlainText(f.Str("finding")),
                    games: (f.At("related_game_ids") is { ValueKind: JsonValueKind.Array } ids ? ids.EnumerateArray().Select(i => i.ToString()) : [])
                        .Take(4)
                        .Select(id => new HubRow(string.Empty, ImageUrl: Cover(response.Body, id) ?? Cover(roast, id)))
                        .Where(r => r.HasImage)
                        .ToList()))
                .Where(f => f.text.Length > 0)
                .ToList();
            var wait = NextGeneration(roast);
            var isNew = HasNothingYet(response);
            if ((isNew || needsConsent) && !await HasPlaytimeAsync(hub, source, ct)) {
                return new HubContent { Filters = { filterTask.Result }, Blocks = { NoPlaytime("\uE945") } };
            }

            HubAction Run(bool isAutomatic) => Generate(hub, query, source, RoastUrl, (startedAt, token) =>
                hub.SendAsync(HttpMethod.Post, RoastUrl, AiBody(source, ("cacheOnly", true), ("generationStartedAt", startedAt)), token), findings.Count > 0, response.IsSuccess && !isNew, isAutomatic);
            var generate = Run(false);
            var content = new HubContent {
                Filters = { filterTask.Result },
                FirstRun = isNew && wait == null ? Run(true) : null
            };
            if (findings.Count == 0) {
                content.Blocks.Add(StartGeneration("\uE945", Loc.hub_roast_start(), needsConsent ? Loc.hub_error_ai_consent() : Loc.hub_roast_about(), generate, wait));
                return content;
            }

            content.Blocks.Add(new HubButtons(GsHubShell.Actions(wait == null ? generate : null, GsHubShell.Copy(string.Join("\n\n", findings.Select(f => f.text)), Loc.hub_roast_copy_all()))));

            content.Filters.Insert(0, new HubFilter("view", Loc.hub_filter_show(), view, [
                new("list", Loc.hub_filter_list()),
                new("slides", Loc.hub_roast_slides())
            ]) { IsTabs = true });
            content.Blocks.Add(view == "slides"
                ? new HubStory(Loc.hub_tab_roast(), findings.Select((f, i) => new HubSlide(Loc.hub_roast_number(HubFormat.Number(i + 1)), f.text) { Pictures = f.games, Hue = i }).ToList())
                : new HubRows(null, findings.Select((f, i) => new HubRow(
                    f.text,
                    ImageUrl: f.games.Count > 0 ? f.games[0].ImageUrl : null,
                    Actions: [GsHubShell.Copy(f.text)]) { Mark = f.games.Count > 0 ? null : new("\uECAD", i % HubPlotPen.HueCount) }).ToList(), string.Empty, HubLayout.Cards));
            content.Blocks.Add(new HubText(null, string.Join("\n", new[] { Made(roast.Date("generatedAt")), wait }.OfType<string>())));
            return content.WithoutEmptyBlocks();
        }

        private static async Task<HubContent> LoadRecommendationsAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            const string AiUrl = "ai/recommendations";
            var source = query.Get("source");
            var nextTask = GetAsync(hub, Url("picks", ("limit", "20"), ("mood", query.Get("mood")), ("availableMinutes", query.Get("minutes")), ("source", source)), ct);
            var aiTask = hub.SendAsync(HttpMethod.Post, AiUrl, AiBody(source, ("cacheOnly", true)), ct);
            var ratingsTask = TryGetAsync(hub, PlanningUrl(FeedbackSection), ct);
            var filterTask = SourceFilterAsync(hub, query, "source", ct);
            await Task.WhenAll(nextTask, aiTask, ratingsTask, filterTask);

            var ai = aiTask.Result;
            var data = ai.Body.At("data");
            var ratings = ratingsTask.Result;
            var entries = ratings.Items("value.entries").ToList();
            var liked = entries.Where(e => e.Str("action") == Liked).Select(e => e.Str("igdbId")).ToHashSet();
            var picks = data.Items("recommendations").OrderByDescending(p => liked.Contains(p.Str("igdb_id"))).ToList();
            var wait = NextGeneration(data);
            var isNew = HasNothingYet(ai);
            var hasPlaytime = !(isNew || ai.Error == ConsentRequired) || await HasPlaytimeAsync(hub, source, ct);
            HubAction Run(bool isAutomatic) => Generate(hub, query, source, AiUrl, (startedAt, token) =>
                hub.SendAsync(HttpMethod.Post, AiUrl, AiBody(source, ("cacheOnly", true), ("generationStartedAt", startedAt)), token), picks.Count > 0, ai.IsSuccess && !isNew, isAutomatic);
            var content = new HubContent {
                FirstRun = isNew && wait == null && hasPlaytime ? Run(true) : null,
                Filters = { filterTask.Result, MoodFilter(query), TimeFilter(query) },
                Blocks = {
                    new HubText(Loc.hub_ai_picks_title(), !hasPlaytime ? Loc.hub_no_playtime_text() : data.Str("profile_summary") is { Length: > 0 } summary
                        ? HubFormat.PlainText(summary)
                        : ai.IsSuccess ? Loc.hub_picks_about() : DescribeFailure(ai)),
                    new HubButtons(GsHubShell.Actions(
                        wait == null && hasPlaytime ? Run(false) : null,
                        entries.Count > 0 ? Go(query, Loc.hub_ratings(), Loc.hub_ratings(), LoadRatingsAsync) : null)),
                    new HubRows(null, picks.Select(r => AiPickRow(hub, query, data, r, ratings, liked.Contains(r.Str("igdb_id")))).ToList(), string.Empty, HubLayout.Cards)
                }
            };
            if (picks.Count == 0 && data.ValueKind == JsonValueKind.Object && entries.Count > liked.Count) {
                content.Blocks.Add(new HubText(null, Loc.hub_ratings_hide_all()));
            }

            if (picks.Count > 0) {
                content.Blocks.Add(new HubText(null, string.Join("\n", new[] { Made(data.Date("generatedAt")), wait }.OfType<string>())));
            }

            content.Blocks.Add(new HubRows(Loc.hub_play_next_title(), nextTask.Result.Items("suggestions").Select(g => PlayNextRow(hub, query, g)).ToList(), Loc.hub_empty(), HubLayout.Cards));
            return content.WithoutEmptyBlocks();
        }

        private static HubRow AiPickRow(IGsHubClient hub, HubQuery query, JsonElement data, JsonElement pick, JsonElement ratings, bool isLiked) {
            var title = pick.Str("title") ?? string.Empty;
            var gameId = pick.Str("game_db_id");
            var isKnown = long.TryParse(pick.Str("igdb_id"), NumberStyles.None, CultureInfo.InvariantCulture, out var igdbId);
            var cover = Cover(data, gameId);
            var isHidden = cover == null && gameId != null && data.At("imageAssets").At(gameId) is { ValueKind: JsonValueKind.Object } assets && assets.EnumerateObject().Any(a => a.Value.Flag("isAdult"));
            var related = pick.Items("related_games").Select(g => g.Str("title")).Where(t => !string.IsNullOrEmpty(t)).Take(3).ToList();
            var guess = cover == null && !isHidden && pick.Num("steam_app_id") is > 0 and var app ? $"https://cdn.akamai.steamstatic.com/steam/apps/{app:0}/library_600x900.jpg" : null;
            return new HubRow(
                title,
                string.Join("\n", new[] {
                    HubFormat.PlainText(pick.Str("reasoning")),
                    related.Count > 0 ? Loc.hub_picks_related(string.Join(", ", related)) : null
                }.Where(t => !string.IsNullOrEmpty(t))),
                null,
                cover ?? (GsAdultImages.Shows ? guess : null),
                GsHubShell.Actions(
                    long.TryParse(gameId, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                        ? Change(hub, Loc.hub_action_wishlist(), HttpMethod.Post, "lists/wishlist/items", new { gameIds = new[] { id } })
                        : null,
                    isKnown && !isLiked && Offers(ratings, Liked) ? Rate(hub, igdbId, title, Liked, null, Loc.hub_rate_interested()) : null,
                    isKnown && Offers(ratings, Disliked) ? RateDown(query, igdbId, title) : null,
                    StoreLink(pick)),
                OpenGame(query, gameId, title),
                IsGame: true) {
                Badges = Badges(pick, isLiked).ToList(),
                IsImageGuess = cover == null,
                FallbackCover = GsAdultImages.Shows ? null : guess
            };
        }

        private static IEnumerable<HubBadge> Badges(JsonElement pick, bool isLiked) {
            if (isLiked) {
                yield return new("\uE8E1", Loc.hub_rate_interested(), Loc.hub_rate_interested());
            }

            if (pick.Num("confidence") is > 0 and var confidence) {
                // Some answers have a share, others a percentage.
                yield return new("\uE9D9", HubFormat.Percent(Math.Round(confidence <= 1 ? confidence * 100 : confidence)), Loc.hub_picks_match());
            }

            foreach (var factor in pick.Items("factors").Select(f => Factor(f.ValueKind == JsonValueKind.String ? f.GetString() : null)).OfType<string>().Take(5)) {
                yield return new(null, factor, factor);
            }
        }

        private static string? Factor(string? factor) => factor switch {
            "genre_affinity" => Loc.hub_factor_genre(),
            "thematic_match" => Loc.hub_factor_theme(),
            "gameplay_similarity" => Loc.hub_factor_gameplay(),
            "narrative_depth" => Loc.hub_factor_story(),
            "art_style_affinity" => Loc.hub_factor_art(),
            "pace_match" => Loc.hub_factor_pace(),
            "developer_loyalty" => Loc.hub_factor_developer(),
            "publisher_affinity" => Loc.hub_factor_publisher(),
            "franchise_extension" => Loc.hub_factor_franchise(),
            "spiritual_successor" => Loc.hub_factor_successor(),
            "co_creator" => Loc.hub_factor_creator(),
            "session_fit" => Loc.hub_factor_session(),
            "multiplayer_match" => Loc.hub_factor_multiplayer(),
            "difficulty_match" => Loc.hub_factor_difficulty(),
            "completion_friendly" => Loc.hub_factor_completion(),
            "replay_value" => Loc.hub_factor_replay(),
            "hidden_gem" => Loc.hub_factor_gem(),
            "underexplored_genre" => Loc.hub_factor_new_genre(),
            "complementary_experience" => Loc.hub_factor_new_experience(),
            "critical_acclaim" => Loc.hub_factor_acclaimed(),
            "award_winner" => Loc.hub_factor_award(),
            _ => null
        };

        private static HubAction? StoreLink(JsonElement pick) =>
            pick.Num("steam_app_id") is > 0 and var app
                ? GsHubShell.Browse("Steam", $"https://store.steampowered.com/app/{app:0}")
                : pick.Str("slug") is { Length: > 0 } slug ? GsHubShell.Browse(Loc.hub_open_website(), $"{GsHubShell.Site}/games/{Uri.EscapeDataString(slug)}") : null;

        /// <summary>Whether a game can be rated like this. Both ways when it is not said.</summary>
        private static bool Offers(JsonElement ratings, string action) =>
            ratings.At("allowedActions").ValueKind != JsonValueKind.Array || ratings.Items("allowedActions").Any(a => a.ToString() == action);

        private static HubAction Rate(IGsHubClient hub, long igdbId, string title, string action, string? reason, string label, Action? then = null) =>
            Edit(hub, label, () => {
                var body = new Dictionary<string, object> { ["type"] = "feedback.set", ["game"] = new { igdbId, title }, ["action"] = action };
                if (reason != null) {
                    body["reason"] = reason;
                }

                return body;
            }, then: then);

        private static HubAction RateDown(HubQuery query, long igdbId, string title) =>
            Go(query, Loc.hub_rate_down(), title, (hub, detail, _) => {
                HubRow Choice(string label, string reason) => new(label, Actions: [Rate(hub, igdbId, title, Disliked, reason, Loc.hub_rate_choose(), detail.Close)]);
                return Task.FromResult(new HubContent {
                    Blocks = {
                        new HubRows(Loc.hub_rate_down_title(), [
                            Choice(Loc.hub_rate_long(), "too_long"),
                            Choice(Loc.hub_rate_style(), "wrong_style"),
                            Choice(Loc.hub_rate_played(), "already_played"),
                            Choice(Loc.hub_rate_other(), "other")
                        ], string.Empty)
                    }
                });
            });

        private static async Task<HubContent> LoadRatingsAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var ratings = await PlanningAsync(hub, FeedbackSection, ct);
            return new HubContent {
                Blocks = {
                    new HubRows(null, ratings.Items("entries").Reverse().Select(e => new HubRow(
                        e.Str("title") ?? string.Empty,
                        Join(e.Str("action") switch {
                            Liked => Loc.hub_rate_interested(),
                            "skip" or "snooze" => Loc.hub_rate_until(HubFormat.Date(e.Date("until"))),
                            _ => Loc.hub_rate_down()
                        }, HubFormat.Date(e.Date("createdAt"))),
                        Actions: e.Num("igdbId") is > 0 and var id ? [Edit(hub, Loc.hub_rate_undo(), () => new { type = "feedback.remove", igdbId = (long)id })] : null,
                        IsGame: true)).ToList(), Loc.hub_empty())
                }
            };
        }
    }
}
