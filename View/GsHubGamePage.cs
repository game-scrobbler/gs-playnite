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
    /// <summary>One game: what the user did with it, and what is known about it.</summary>
    internal static partial class GsHubPages {
        private const string CloudCountry = "US";
        private const string CloudSite = "https://play.geforcenow.com/";
        private const int JourneyEvents = 100;

        internal static async Task<HubContent> LoadGameAsync(IGsHubClient hub, HubQuery query, string id, CancellationToken ct) {
            var stateUrl = $"game/{id}/state";
            var libraryTask = GetAsync(hub, Url("library", ("gameIds", id), ("includeHidden", "true")), ct);
            var stateTask = hub.SendAsync(HttpMethod.Get, stateUrl, null, ct);
            var detailTask = TryGetAsync(hub, $"game/{id}", ct);
            var relatedTask = TryGetAsync(hub, $"game/{id}/related", ct);
            var addOnsTask = TryGetAsync(hub, $"game/{id}/dlc", ct);
            var cloudTask = TryGetAsync(hub, Url("games/streaming", ("gameIds", id), ("country", CloudCountry)), ct);
            var journeyTask = TryGetAsync(hub, Url("home/timeline", ("eventTypes", $"{SessionEvent},{AchievementEvent},{AddedEvent}"), ("gameId", id), ("limit", Text(JourneyEvents))), ct);
            var achievementsTask = TryGetAsync(hub, Url("achievements", ("gameId", id), ("limit", "50")), ct);
            var dealsTask = TryGetAsync(hub, Url("deals", ("gameId", id)), ct);
            var queueTask = PlanningAsync(hub, QueueSection, ct);
            var listsTask = ListRowsAsync(hub, id, ct);
            await Task.WhenAll(libraryTask, stateTask, detailTask, relatedTask, addOnsTask, cloudTask, journeyTask, achievementsTask, dealsTask, queueTask, listsTask);

            var body = libraryTask.Result;
            var game = body.Items("games").FirstOrDefault();
            var detail = detailTask.Result.At("game").ValueKind == JsonValueKind.Object ? detailTask.Result.At("game") : detailTask.Result;
            var state = stateTask.Result.IsSuccess ? stateTask.Result.Body : default;

            // A failed answer does not say that the game is not in the library.
            var knowsState = stateTask.Result.IsSuccess || stateTask.Result.Status == 404;
            var title = query.Title ?? string.Empty;
            var slug = game.Str("slug") ?? detail.Str("slug");
            var content = new HubContent();
            var inLibrary = state.Flag("inLibrary");
            var isFavorite = state.Flag("isFavorite");
            var isHidden = state.Flag("isHidden");
            content.Blocks.Add(new HubRows(null, [new HubRow(
                title,
                Join(Names(game, detail, "developers"), detail.Date("releaseDate") is { } release ? HubFormat.Date(release) : null),
                Join(Status(state.Str("completionStatus")), inLibrary || !knowsState ? null : Loc.hub_game_not_owned()),
                Cover(body, game.Str("imageGameId") ?? id),
                GsHubShell.Actions(
                    inLibrary ? Change(hub, isFavorite ? Loc.hub_action_unfavorite() : Loc.hub_action_favorite(), GsNetPolyfills.Patch, $"library/{id}/favorite", new { isFavorite = !isFavorite }) : null,
                    inLibrary ? Change(hub, isHidden ? Loc.hub_action_unhide() : Loc.hub_action_hide(), GsNetPolyfills.Patch, $"library/{id}/hidden", new { isHidden = !isHidden }) : null,
                    QueueGame(hub, id, title, slug, queueTask.Result.Items("items").Any(i => i.Str("gameId") == id)),
                    slug is { Length: > 0 } ? GsHubShell.Browse(Loc.hub_game_public_page(), $"{GsHubShell.Site}/games/{Uri.EscapeDataString(slug)}") : null),
                IsGame: true) {
                GameId = long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var gameId) ? gameId : null,
                Badges = game.ValueKind == JsonValueKind.Object ? CoverBadges(game).ToList() : []
            }], string.Empty, HubLayout.Hero));
            if (!knowsState) {
                content.Blocks.Add(new HubText(null, DescribeFailure(stateTask.Result)));
            }

            content.Blocks.Add(new HubTiles(GameTiles(game, state).ToList()));
            content.Blocks.Add(new HubTiles(RatingTiles(detail).ToList()) { Title = Loc.hub_game_ratings() });
            if (inLibrary) {
                content.Blocks.Add(GameForm(hub, stateUrl, state));
            }

            var copies = game.Num("variants.count") >= 2 ? await TryGetAsync(hub, $"library/{id}/variants", ct) : default;
            content.Blocks.Add(new HubPanels([
                new HubRows(Loc.hub_game_platforms(), game.Items("platformOwnership").Select(CopyRow).ToList(), string.Empty),
                new HubRows(Loc.hub_game_editions(), copies.Items("owned").SelectMany(EditionRows).ToList(), string.Empty),
                new HubRows(Loc.hub_game_about(), GameFacts(game, detail).ToList(), string.Empty),
                new HubRows("GeForce NOW", cloudTask.Result.Items("games").SelectMany(g => g.Items("offers")).Select(CloudRow).ToList(), string.Empty),
                new HubRows(Loc.hub_tab_lists(), listsTask.Result, string.Empty),
                new HubRows(Loc.hub_deals(), dealsTask.Result.Items("deals").Select(d => DealRow(query, d, d.Str("storeName") ?? string.Empty, null) with { Open = null, IsGame = false }).ToList(), string.Empty),
                new HubRows(Loc.hub_game_add_ons(), addOnsTask.Result.Items("items").Select(i => new HubRow(i.Str("title") ?? string.Empty, i.Str("gameTypeLabel"), Open: OpenGame(query, i.Str("gameId"), i.Str("title")))).ToList(), string.Empty),
                new HubRows(Loc.hub_tab_achievements(), achievementsTask.Result.Items("achievements").Select(AchievementRow).ToList(), string.Empty)
            ]));
            content.Blocks.Add(new HubRows(Loc.hub_game_journey(), Journey(query, journeyTask.Result).ToList(), string.Empty));
            await AddRelatedAsync(content, hub, query, detail, relatedTask.Result, ct);
            return content.WithoutEmptyBlocks();
        }

        private static void AddRows(HubContent content, string title, IEnumerable<HubRow> rows) {
            var list = rows.ToList();
            if (list.Count > 0) {
                content.Blocks.Add(new HubRows(title, list, string.Empty));
            }
        }

        private static HubForm GameForm(IGsHubClient hub, string stateUrl, JsonElement state) {
            var savedStatus = state.Str("completionStatus") ?? string.Empty;
            var status = new HubField(Loc.hub_filter_status(), savedStatus) {
                Options = [new(string.Empty, Loc.hub_status_synced()), .. StatusOptions()]
            };
            var rating = new HubField(Loc.hub_game_rating(), state.Str("userRating") ?? string.Empty) {
                Options = [new(string.Empty, Loc.hub_none()), .. Enumerable.Range(1, 10).Select(r => new HubOption(Text(r), Text(r)))]
            };
            var priority = new HubField(Loc.hub_game_priority(), state.Str("backlogPriority") ?? "0") {
                Options = [new("0", Loc.hub_none()), .. Enumerable.Range(1, 5).Select(p => new HubOption(Text(p), Text(p)))]
            };
            return new HubForm(Loc.hub_game_yours(), [status, rating, priority], Submit(hub, Loc.hub_save(), GsNetPolyfills.Patch, stateUrl, () => {
                var change = new Dictionary<string, object?> {
                    ["userRating"] = int.TryParse(rating.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var stars) ? stars : (int?)null,
                    ["backlogPriority"] = int.Parse(priority.Text, CultureInfo.InvariantCulture)
                };

                // A status that is sent counts as set by hand, so send only a changed one.
                if (status.Text != savedStatus) {
                    change["completionStatus"] = status.Text.Length == 0 ? null : status.Text;
                }

                return change;
            }, then: () => savedStatus = status.Text));
        }

        private static string Texts(JsonElement element, string path, int limit = 4) =>
            string.Join(", ", element.Items(path)
                .Select(i => i.ValueKind == JsonValueKind.String ? i.GetString() : i.Str("name"))
                .Where(t => !string.IsNullOrEmpty(t))
                .Take(limit));

        /// <summary>From the library, or from the catalog for a game that is not in it.</summary>
        private static string Names(JsonElement game, JsonElement detail, string path, int limit = 4) =>
            Texts(game, path, limit) is { Length: > 0 } names ? names : Texts(detail, path, limit);

        private static IEnumerable<HubRow> GameFacts(JsonElement game, JsonElement detail) =>
            new[] {
                (Loc.hub_universe_genres(), Names(game, detail, "genres", 8)),
                (Loc.hub_stats_themes(), Names(game, detail, "themes", 8)),
                (Loc.hub_stats_modes(), Names(game, detail, "gameModes", 8)),
                (Loc.hub_game_developers(), Names(game, detail, "developers", 8)),
                (Loc.hub_game_publishers(), Names(game, detail, "publishers", 8)),
                (Loc.hub_stats_franchises(), Names(game, detail, "franchises", 8)),
                (Loc.hub_game_released_on(), Texts(game, "gamePlatforms", 20) is { Length: > 0 } devices ? devices : Texts(detail, "platforms", 20))
            }.Where(f => f.Item2.Length > 0).Select(f => new HubRow(f.Item1, f.Item2));

        private static IEnumerable<HubTile> GameTiles(JsonElement game, JsonElement state) {
            yield return new(Loc.hub_sort_playtime(), HubFormat.Duration(game.Num("totalPlaytime") ?? state.Num("totalPlaytimeSec")));
            if ((game.Num("playCount") ?? state.Num("playCount")) is > 0 and var count) {
                yield return new(Loc.hub_game_play_count(), HubFormat.Number(count));
            }

            if ((game.Date("lastPlayedAt") ?? state.Date("lastPlayedAt")) is { } played) {
                yield return new(Loc.hub_sort_last_played(), HubFormat.Ago(played));
            }

            var total = game.Num("achievementsTotal") ?? state.Num("achievementsTotal") ?? 0;
            if (total > 0) {
                yield return new(Loc.hub_tab_achievements(), $"{HubFormat.Number(game.Num("achievementsUnlocked") ?? state.Num("achievementsUnlocked"))} / {HubFormat.Number(total)}");
            }

            foreach (var (label, path) in new[] {
                (Loc.hub_game_main_story(), "mainStoryHours"),
                (Loc.hub_game_completionist(), "completionistHours"),
                (Loc.hub_game_speedrun(), "speedrunHours"),
                (Loc.hub_game_community(), "communityPlaytimeHours")
            }) {
                if (game.Num(path) is > 0 and var hours) {
                    yield return new(label, HubFormat.Hours(hours));
                }
            }
        }

        private static IEnumerable<HubTile> RatingTiles(JsonElement detail) {
            foreach (var (name, value) in new[] {
                ("IGDB", detail.Num("ratings.igdbCritic")),
                ("OpenCritic", detail.Num("opencritic.score")),
                ("Metacritic", detail.Num("ratings.metacritic"))
            }) {
                if (value > 0) {
                    yield return new(name, $"{HubFormat.Number(value)} / 100");
                }
            }

            if (detail.Num("ratings.rawgCommunity") is > 0 and var stars) {
                yield return new("RAWG", $"{stars.ToString("0.#", CultureInfo.CurrentCulture)} / 5");
            }

            if (detail.Flag("ratings.showGsCommunity") && detail.Num("ratings.gsCommunity") is { } own) {
                yield return new("Game Scrobbler", $"{own.ToString("0.#", CultureInfo.CurrentCulture)} / 10", Loc.hub_game_votes(HubFormat.Number(detail.Num("ratings.gsRatingCount"))));
            }
        }

        private static HubRow CopyRow(JsonElement copy) {
            var store = Store(copy);
            var played = copy.Num("platformPlaytime") ?? copy.Num("playtimeSec");
            return new HubRow(
                HubFormat.Platform(store),
                (copy.Date("platformLastPlayed") ?? copy.Date("lastPlayedAt")) is { } last ? Loc.hub_library_last_played(HubFormat.Date(last)) : null,
                played > 0 ? HubFormat.Duration(played) : null) { Icon = GsPlatformIcons.Find(store) };
        }

        private static IEnumerable<HubRow> EditionRows(JsonElement edition) => edition.Items("platforms").Select(copy => {
            var row = CopyRow(copy);
            return row with {
                Title = edition.Str("title") ?? row.Title,
                Detail = Join(row.Title, copy.Num("achievementsTotal") > 0 ? Loc.hub_library_achievements(HubFormat.Number(copy.Num("achievementsEarned")), HubFormat.Number(copy.Num("achievementsTotal"))) : null, row.Detail)
            };
        });

        private static HubRow CloudRow(JsonElement offer) => new(
            HubFormat.Platform(offer.Str("store")),
            Join(
                offer.Str("playType") switch {
                    "READY_TO_PLAY" => Loc.hub_cloud_ready(),
                    "INSTALL_TO_PLAY" => Loc.hub_cloud_install(),
                    _ => null
                },
                offer.Str("minimumMembershipTier")),
            Actions: offer.Str("launchUrl") is { } url && url.StartsWith(CloudSite, StringComparison.OrdinalIgnoreCase)
                ? GsHubShell.Actions(GsHubShell.Browse(Loc.hub_cloud_play(), url))
                : null);

        /// <summary>What happened with this game, a day at a time.</summary>
        private static IEnumerable<HubRow> Journey(HubQuery query, JsonElement timeline) => timeline.Items("events")
            .Where(e => e.Date("timestamp") != null)
            .GroupBy(e => e.Date("timestamp")!.Value.LocalDateTime.Date)
            .OrderByDescending(g => g.Key)
            .SelectMany(g => DayEntries(query, g).Select(e => e.row.IsGame
                ? e.row with { Title = g.Key.ToString("D", Loc.Culture), Open = null, IsGame = false, Mark = new("\uE768", e.kind) }
                : e.row with { Detail = Join(g.Key.ToString("d", CultureInfo.CurrentCulture), e.row.Detail), Open = null }));

        private static async Task AddRelatedAsync(HubContent content, IGsHubClient hub, HubQuery query, JsonElement detail, JsonElement related, CancellationToken ct) {
            var groups = new (string title, List<(string id, string title)> games)[] {
                (Loc.hub_game_similar(), Games(detail, "similarGames")),
                (Loc.hub_game_series(), Games(related, "sameFranchise")),
                (Loc.hub_game_same_developer(), Games(related, "sameDeveloper"))
            };
            var ids = groups.SelectMany(g => g.games).Select(g => long.Parse(g.id, CultureInfo.InvariantCulture)).Distinct().ToArray();
            if (ids.Length == 0) {
                return;
            }

            var check = await hub.SendAsync(HttpMethod.Post, "games/ownership", new { gameIds = ids }, ct);
            var owned = check.IsSuccess ? check.Body.Items("ownedGameIds").Select(i => i.ToString()).ToHashSet() : [];
            foreach (var (title, games) in groups) {
                content.Blocks.Add(new HubRows(title, games.Select(g => new HubRow(g.title, Open: OpenGame(query, g.id, g.title), IsGame: true) {
                    Badges = owned.Contains(g.id) ? [new HubBadge("\uE73E", Loc.hub_game_owned(), Loc.hub_game_owned())] : []
                }).ToList(), string.Empty, HubLayout.Shelf));
            }

            static List<(string id, string title)> Games(JsonElement from, string path) => from.Items(path)
                .Select(g => (id: g.Str("gameId") ?? g.Str("id") ?? string.Empty, title: g.Str("title") ?? string.Empty))
                .Where(g => g.title.Length > 0 && long.TryParse(g.id, NumberStyles.None, CultureInfo.InvariantCulture, out _))
                .Take(ShelfSize)
                .ToList();
        }
    }
}
