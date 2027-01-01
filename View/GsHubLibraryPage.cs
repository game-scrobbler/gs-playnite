#nullable enable annotations
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;

namespace GsPlugin.View {
    /// <summary>How many of the rows on screen are selected, updated while the user selects.</summary>
    internal sealed class HubSelection(HashSet<string> picked) : INotifyPropertyChanged {
        public event PropertyChangedEventHandler? PropertyChanged;

        public string Text => Loc.hub_select_count(HubFormat.Number(picked.Count));

        public void Update() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
    }

    /// <summary>The library, with its filters, saved views and changes to several games at once.</summary>
    internal static partial class GsHubPages {
        private const string ViewsSection = "saved-views";
        private const string SelectKey = "select";
        private const int MaxViews = 20;
        private const int MaxPicked = 200;
        private const int ChangesAtOnce = 4;

        // The filters of the extra page, which have no drop-down of their own.
        private const string GenreKey = "genre";
        private const string HoursKey = "hours";
        private const string IdleKey = "idle";
        private const string CloudKey = "cloud";
        private const string GamesKey = "games";
        private static readonly string[] ExtraFilters = [GenreKey, HoursKey, IdleKey, CloudKey, GamesKey];

        private const string StoresMerged = "merged";
        private const string StoresSeparate = "separate";
        private const string StoresDirect = "direct-only";

        /// <summary>What to do with several copies of a game, for example one from Steam and one from Playnite.</summary>
        private static string StoreDisplay => GsDataManager.DataOrNull?.LibraryStoreDisplay is { } saved && (saved is StoresSeparate or StoresDirect) ? saved : StoresMerged;

        private static bool HasCardPerStore => GsDataManager.DataOrNull?.LibraryCardPerStore == true;

        private static async Task<HubContent> LoadLibraryAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var sort = query.Get("sort", "playtime");
            var filter = query.Get("filter", "all");
            var selects = query.Get(SelectKey).Length > 0;
            var isCloud = query.Get(CloudKey).Length > 0;
            var bodyTask = GetAsync(hub, Url("library",
                ("sort", sort),
                ("sortDir", sort == "name" ? "asc" : "desc"),
                ("filter", filter),
                ("includeHidden", filter == "hidden" ? "true" : null),
                ("platform", query.Get("platform")),
                ("completionStatus", query.Get("status")),
                ("genre", query.Get(GenreKey)),
                ("maxHours", query.Get(HoursKey)),
                ("inactiveDays", query.Get(IdleKey)),
                ("gameIds", query.Get(GamesKey)),
                ("platformMergeMode", StoreDisplay == StoresMerged ? null : "separate"),
                ("streamingService", isCloud ? "geforce_now" : null),
                ("streamingCountry", isCloud ? CloudCountry : null),
                ("search", query.Search),
                ("limit", Text(PageSize)),
                ("offset", Text(query.Offset))), ct);
            var sourceTask = SourceFilterAsync(hub, query, "platform", ct);
            var listsTask = selects ? TryGetAsync(hub, "hub/lists", ct) : Task.FromResult<JsonElement>(default);
            await Task.WhenAll(bodyTask, sourceTask, listsTask);
            var body = bodyTask.Result;

            var layout = query.Get("layout", "covers");
            var content = Paged(body, query);
            content.Filters.AddRange([
                new HubFilter("filter", Loc.hub_filter_show(), filter, [
                    new("all", Loc.hub_filter_all()),
                    new("unplayed", Loc.hub_library_unplayed()),
                    new("most-played", Loc.native_dashboard_most_played()),
                    new("recently-added", Loc.hub_library_recently_added()),
                    new("favorites", Loc.hub_library_favorites()),
                    new("variants", Loc.hub_library_variants()),
                    new("hidden", Loc.hub_library_hidden())
                ]) { IsTabs = true },
                new HubFilter("status", Loc.hub_filter_status(), query.Get("status"), [All, .. StatusOptions()]),
                sourceTask.Result,
                new HubFilter("sort", Loc.hub_filter_sort(), sort, [
                    new("playtime", Loc.hub_sort_playtime()),
                    new("name", Loc.hub_sort_name()),
                    new("last_played", Loc.hub_sort_last_played()),
                    new("recently_added", Loc.hub_sort_recently_added()),
                    new("score", Loc.hub_sort_score())
                ]),
                new HubFilter("layout", Loc.hub_filter_layout(), layout, [
                    new("covers", Loc.hub_layout_covers()),
                    new("list", Loc.hub_filter_list()),
                    new("table", Loc.hub_layout_table())
                ])
            ]);
            var summary = body.At("summary");
            if (summary.Num("totalGames") is > 0 and var games) {
                content.Blocks.Add(new HubText(null, Join(
                    HubFormat.Games(games),
                    Loc.hub_library_played(HubFormat.Number(summary.Num("playedCount"))),
                    HubFormat.Duration(summary.Num("totalPlaytime")),
                    Loc.hub_library_platforms(HubFormat.Number(summary.Num("platformCount"))))));
            }

            var extras = ExtraFilters.Count(k => query.Get(k).Length > 0);
            content.Blocks.Add(new HubButtons([
                LibraryFilters(query, extras),
                SavedViews(query),
                StoreSettings(query),
                new HubAction(selects ? Loc.hub_select_stop() : Loc.hub_select_start(), _ => {
                    query.Pick(SelectKey, selects ? string.Empty : "1");
                    return Task.FromResult<string?>(null);
                }),
                Go(query, Loc.hub_deals(), Loc.hub_deals(), LoadDealsAsync)
            ]));

            // Changes apply to a game, not to one of its copies.
            var items = body.Items("games").SelectMany(g => Cards(g, StoreDisplay, HasCardPerStore, splits: !selects)).ToList();
            var isFiltered = extras > 0 || filter != "all" || query.Search.Length > 0 || query.Get("status").Length > 0 || query.Get("platform").Length > 0;
            var empty = isFiltered ? Loc.hub_library_empty() : Loc.hub_library_nothing();
            if (selects) {
                AddSelection(content, hub, query, body, items, listsTask.Result);
            }
            else if (layout == "table" && items.Count > 0) {
                content.Blocks.Add(LibraryTable(query, items));
            }
            else {
                content.Blocks.Add(new HubRows(null, items.Select(g => LibraryRow(hub, query, body, g)).ToList(), empty, layout == "covers" ? HubLayout.Covers : HubLayout.List));
            }

            return content;
        }

        private static IEnumerable<HubOption> StatusOptions() => CompletionStatuses.Select(s => new HubOption(s, Status(s)));

        /// <summary>A copy synced through Playnite belongs to the store it is from, when that is known.</summary>
        private static List<string> Stores(JsonElement game) => game.Items("platformOwnership").Select(Store).OfType<string>().Distinct().ToList();

        private static string? Store(JsonElement copy) =>
            copy.Str("subSource") is { Length: > 0 } store && store != "unknown" ? store : copy.Str("source");

        private static List<JsonElement> Copies(JsonElement game) => game.Items("platformOwnership").Where(c => c.ValueKind == JsonValueKind.Object).ToList();

        /// <summary>Playnite and similar apps report copies from other stores.</summary>
        private static bool IsFromAggregator(JsonElement copy) => copy.Str("source") == "playnite" || copy.Str("subSource") != null;

        /// <summary>The entries to show for one game: one, or one for each of its copies, with the figures of that copy.</summary>
        private static IEnumerable<JsonElement> Cards(JsonElement game, string display, bool perStore, bool splits) {
            var copies = Copies(game);
            if (display == StoresDirect) {
                var direct = copies.Where(c => c.Str("subSource") == null).Select(c => c.Str("source")).ToHashSet();
                var kept = copies.Where(c => c.Str("subSource") is not { } store || (c.Str("source") == "playnite" && !direct.Contains(store))).ToList();
                if (kept.Count < copies.Count) {
                    copies = kept;
                    game = WithCopies(game, copies);
                }
            }

            if (!splits || copies.Count < 2) {
                return [game];
            }

            if (perStore) {
                return copies.Select(c => WithFigures(game, [c]));
            }

            var groups = copies.GroupBy(IsFromAggregator).OrderBy(g => g.Key).ToList();
            return display == StoresSeparate && groups.Count > 1 ? groups.Select(g => WithFigures(game, g.ToList())) : [game];
        }

        private static JsonElement WithCopies(JsonElement game, IEnumerable<JsonElement> copies, Action<JsonObject>? change = null) {
            var card = JsonObject.Create(game)!;
            card["platformOwnership"] = new JsonArray(copies.Select(c => (JsonNode?)JsonObject.Create(c)).ToArray());
            change?.Invoke(card);
            return JsonSerializer.SerializeToElement(card);
        }

        private static JsonElement WithFigures(JsonElement game, IReadOnlyList<JsonElement> copies) => WithCopies(game, copies, card => {
            card["totalPlaytime"] = copies.Sum(c => Math.Max(0, c.Num("platformPlaytime") ?? 0));
            card["lastPlayedAt"] = copies.Where(c => c.Date("platformLastPlayed") != null).OrderByDescending(c => c.Date("platformLastPlayed")).FirstOrDefault().Str("platformLastPlayed");
        });

        /// <summary>Whether to say which connection a copy came through, because otherwise two entries would look the same.</summary>
        private static bool ShowsSources => StoreDisplay != StoresMerged || HasCardPerStore;

        private static string StoreNames(JsonElement game) => string.Join(", ", ShowsSources
            ? Copies(game).Select(c => Store(c) is { } store && c.Str("source") is { } source && store != source
                ? Loc.hub_stores_via(HubFormat.Platform(store), HubFormat.Platform(source))
                : HubFormat.Platform(Store(c))).Distinct()
            : Stores(game).Select(HubFormat.Platform));

        /// <summary>How the library shows several copies of a game. Kept on this PC, as the website keeps it in the browser.</summary>
        private static HubAction StoreSettings(HubQuery query) => Go(query, Loc.hub_stores(), Loc.hub_stores(), (_, _, _) => {
            var display = StoreDisplay;
            var perStore = HasCardPerStore;

            HubAction Choose(string label, Action<GsData> change) => new(label, _ => {
                GsDataManager.MutateAndSave(change);
                query.Offset = 0;
                return Task.FromResult<string?>(null);
            });

            HubRow Mode(string value, string name, string hint) => new(
                name,
                hint,
                value == display ? Loc.hub_status_current() : null,
                Actions: value == display ? null : [Choose(Loc.hub_rate_choose(), d => d.LibraryStoreDisplay = value)]);

            return Task.FromResult(new HubContent {
                Blocks = {
                    new HubRows(null, [
                        Mode(StoresMerged, Loc.hub_stores_merged(), Loc.hub_stores_merged_hint()),
                        Mode(StoresSeparate, Loc.hub_stores_separate(), Loc.hub_stores_separate_hint()),
                        Mode(StoresDirect, Loc.hub_stores_direct(), Loc.hub_stores_direct_hint())
                    ], string.Empty),
                    new HubRows(null, [
                        new HubRow(Loc.hub_stores_each(), Loc.hub_stores_each_hint(), OnOff(perStore), Actions: [
                            Choose(perStore ? Loc.hub_turn_off() : Loc.hub_turn_on(), d => d.LibraryCardPerStore = !perStore)
                        ])
                    ], string.Empty)
                }
            });
        });

        private static string AchievementCount(JsonElement game) {
            var unlocked = game.Num("achievementsUnlocked") ?? 0;
            var total = game.Num("achievementsTotal") ?? 0;
            return total > 0 ? $"{HubFormat.Number(unlocked)} / {HubFormat.Number(total)}" : unlocked > 0 ? HubFormat.Number(unlocked) : string.Empty;
        }

        private static HubTable LibraryTable(HubQuery query, IReadOnlyList<JsonElement> games) => new(null, [
            Loc.hub_column_game(),
            Loc.hub_filter_platform(),
            Loc.hub_filter_status(),
            Loc.hub_tab_achievements(),
            Loc.hub_sort_score(),
            Loc.hub_sort_last_played(),
            Loc.hub_sort_playtime()
        ], games.Select(g => new HubLine([
            new((g.Flag("isFavorite") ? "★ " : string.Empty) + g.Str("title")),
            new(StoreNames(g)),
            new(Status(g.Str("completionStatus"))),
            new(AchievementCount(g), g.Num("achievementsTotal") > 0 ? g.Num("achievementsUnlocked") / g.Num("achievementsTotal") : -1),
            new(g.Num("igdbRating") is { } rating ? HubFormat.Number(rating) : string.Empty, g.Num("igdbRating") ?? -1),
            new(HubFormat.Date(g.Date("lastPlayedAt")), g.Date("lastPlayedAt")?.ToUnixTimeSeconds() ?? 0),
            new(g.Num("totalPlaytime") > 0 ? HubFormat.Duration(g.Num("totalPlaytime")) : string.Empty, g.Num("totalPlaytime") ?? 0)
        ], OpenGame(query, g.Str("gameId"), g.Str("title")))).ToList()) { ShowsAll = true };

        private static HubRow LibraryRow(IGsHubClient hub, HubQuery query, JsonElement body, JsonElement game) {
            var id = game.Str("gameId");
            var title = game.Str("title") ?? string.Empty;
            var isFavorite = game.Flag("isFavorite");
            var isHidden = game.Flag("isHidden");
            var logos = Stores(game).Concat(ShowsSources ? Copies(game).Where(IsFromAggregator).Select(c => c.Str("source")).OfType<string>() : []).Distinct();
            var playtime = game.Num("totalPlaytime") > 0 ? HubFormat.Duration(game.Num("totalPlaytime")) : null;
            var lastPlayed = game.Date("lastPlayedAt") is { } played ? Loc.hub_library_last_played(HubFormat.Date(played)) : null;
            var unlocked = game.Num("achievementsUnlocked") ?? 0;
            var total = game.Num("achievementsTotal") ?? 0;

            // The server cannot change a game it has not matched to its catalog.
            var actions = id == null ? null : GsHubShell.Actions(
                Change(hub, isFavorite ? Loc.hub_action_unfavorite() : Loc.hub_action_favorite(), GsNetPolyfills.Patch, $"hub/library/{id}/favorite", new { isFavorite = !isFavorite }),
                Change(hub, isHidden ? Loc.hub_action_unhide() : Loc.hub_action_hide(), GsNetPolyfills.Patch, $"hub/library/{id}/hidden", new { isHidden = !isHidden }),
                QueueGame(hub, id, title, game.Str("slug")),
                SetStatus(query, id, title, game.Str("completionStatus")),
                Go(query, Loc.hub_action_lists(), title, async (_, _, ct) => new HubContent { Blocks = { new HubRows(Loc.hub_tab_lists(), await ListRowsAsync(hub, id, ct), Loc.hub_lists_none()) } }));

            return new HubRow(
                title,
                Join(
                    isFavorite ? "★" : null,
                    StoreNames(game),
                    Status(game.Str("completionStatus")),
                    total > 0 ? Loc.hub_library_achievements(HubFormat.Number(unlocked), HubFormat.Number(total)) : null,
                    lastPlayed),
                playtime ?? Loc.hub_library_not_played(),
                Cover(body, game.Str("imageGameId") ?? id),
                actions,
                OpenGame(query, id, game.Str("title")),
                true) {
                IsFavorite = isFavorite,
                Platforms = logos.Select(p => new HubPlatform(HubFormat.Platform(p), GsPlatformIcons.Find(p))).ToList(),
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

        private static HubAction SetStatus(HubQuery query, string id, string title, string? current) =>
            Go(query, Loc.hub_action_status(), title, (hub, detail, _) => Task.FromResult(new HubContent {
                Blocks = {
                    new HubRows(Loc.hub_filter_status(), StatusOptions().Select(s => new HubRow(
                        s.Label,
                        s.Value == current ? Loc.hub_status_current() : null,
                        Actions: s.Value == current ? null : [Change(hub, Loc.hub_rate_choose(), GsNetPolyfills.Patch, $"/api/games/by-id/{id}/user-state", new { completionStatus = s.Value }, then: detail.Close)])).ToList(), string.Empty)
                }
            }));

        /// <summary>The user's lists, to add a game to or remove it from.</summary>
        private static async Task<List<HubRow>> ListRowsAsync(IGsHubClient hub, string id, CancellationToken ct) {
            var listsTask = TryGetAsync(hub, "hub/lists", ct);
            var membershipTask = TryGetAsync(hub, Url("hub/lists/membership", ("gameIds", id)), ct);
            await Task.WhenAll(listsTask, membershipTask);
            var member = membershipTask.Result.At("membership").At(id);
            var inLists = member.ValueKind == JsonValueKind.Array
                ? member.EnumerateArray().Where(s => s.ValueKind == JsonValueKind.String).Select(s => s.GetString()).ToHashSet()
                : [];
            return OwnLists(listsTask.Result)
                .Select(l => new HubRow(l.Label, inLists.Contains(l.Value) ? Loc.hub_game_in_list() : null, Actions: [
                    inLists.Contains(l.Value)
                        ? Change(hub, Loc.hub_action_remove(), HttpMethod.Delete, $"{ListUrl(l.Value)}/items/{id}")
                        : Change(hub, Loc.hub_add(), HttpMethod.Post, $"{ListUrl(l.Value)}/items", new { gameIds = new[] { long.Parse(id, CultureInfo.InvariantCulture) } })
                ])).ToList();
        }

        /// <summary>The lists the user fills, unlike the computed ones.</summary>
        private static IEnumerable<HubOption> OwnLists(JsonElement lists) => lists.Items("lists")
            .Where(l => !l.Flag("isSmart") && l.Str("slug") != null)
            .Select(l => new HubOption(l.Str("slug")!, l.Str("name") ?? string.Empty));

        private static void AddSelection(HubContent content, IGsHubClient hub, HubQuery query, JsonElement body, IReadOnlyList<JsonElement> games, JsonElement lists) {
            var selection = new HubSelection(query.Picked);
            var rows = new Dictionary<string, HubRow>();

            void Mark(string id, bool isPicked) {
                if (isPicked && query.Picked.Count < MaxPicked) {
                    query.Picked.Add(id);
                }
                else if (!isPicked) {
                    query.Picked.Remove(id);
                }

                if (rows.TryGetValue(id, out var row)) {
                    row.IsSelected = query.Picked.Contains(id);
                }

                selection.Update();
            }

            foreach (var game in games) {
                var row = LibraryRow(hub, query, body, game);
                if (game.Str("gameId") is not { } id) {
                    continue;
                }

                rows[id] = row with { Actions = null, Open = HubAction.OnScreen(row.Title, () => Mark(id, !query.Picked.Contains(id))), IsSelected = query.Picked.Contains(id) };
            }

            var what = new HubField(Loc.hub_select_action(), "favorite") {
                Options = [new("favorite", Loc.hub_action_favorite()), new("hide", Loc.hub_action_hide()), new("list", Loc.hub_action_lists()), .. StatusOptions()]
            };
            var options = OwnLists(lists).ToList();
            var list = new HubField(Loc.hub_select_list(), options.FirstOrDefault()?.Value ?? string.Empty) { Options = options };
            content.Blocks.Add(selection);
            content.Blocks.Add(new HubButtons([
                HubAction.OnScreen(Loc.hub_select_all(), () => {
                    foreach (var id in rows.Keys) {
                        Mark(id, true);
                    }
                }),
                HubAction.OnScreen(Loc.hub_select_none(), () => {
                    foreach (var id in query.Picked.ToList()) {
                        Mark(id, false);
                    }
                }),
                Ask(() => query.Picked.Count == 0 ? null : ScopeOf(Loc.hub_tab_library(), GameIds(query.Picked), query.Get("platform")))
            ]));
            content.Blocks.Add(new HubForm(null, [what, list], new HubAction(Loc.hub_select_apply(), async ct => {
                var ids = query.Picked.ToList();
                if (ids.Count == 0) {
                    return Loc.hub_select_missing();
                }

                if (what.Text == "list") {
                    if (list.Text.Length == 0) {
                        return Loc.hub_lists_none();
                    }

                    var response = await hub.SendAsync(HttpMethod.Post, $"{ListUrl(list.Text)}/items", new { gameIds = ids.Select(i => long.Parse(i, CultureInfo.InvariantCulture)).ToArray() }, ct);
                    if (!response.IsSuccess) {
                        return DescribeRefusal(response);
                    }

                    query.Picked.ExceptWith(ids);
                    return null;
                }

                object patch = what.Text switch {
                    "favorite" => new { isFavorite = true },
                    "hide" => new { isHidden = true },
                    _ => new { completionStatus = what.Text }
                };
                var changed = 0;
                foreach (var some in ids.Chunk(ChangesAtOnce)) {
                    var responses = await Task.WhenAll(some.Select(async id => (id, response: await hub.SendAsync(GsNetPolyfills.Patch, $"/api/games/by-id/{id}/user-state", patch, ct))));
                    foreach (var (id, _) in responses.Where(r => r.response.IsSuccess)) {
                        Mark(id, false);
                        changed++;
                    }
                }

                // What failed stays selected, to try again. The selection itself can change meanwhile, so it is not what is counted.
                return changed == ids.Count ? null : Loc.hub_select_failed(HubFormat.Number(changed), HubFormat.Number(ids.Count - changed));
            })));
            content.Blocks.Add(new HubRows(null, rows.Values.ToList(), Loc.hub_library_empty(), HubLayout.Covers));
        }

        private static HubAction LibraryFilters(HubQuery query, int active) {
            var label = active > 0 ? Loc.hub_filters_active(HubFormat.Number(active)) : Loc.hub_filters();
            return Go(query, label, Loc.hub_filters(), (_, detail, _) => {
                var genre = new HubField(Loc.hub_filters_genre(), query.Get(GenreKey)) { MaxLength = 80 };
                var hours = new HubField(Loc.hub_filters_hours(), Display(query.Get(HoursKey))) { MaxLength = 6 };
                var idle = new HubField(Loc.hub_filters_idle(), query.Get(IdleKey)) { MaxLength = 4 };
                var cloud = new HubField(Loc.hub_filters_cloud(), query.Get(CloudKey)) { Options = [All, new("1", "GeForce NOW")] };
                return Task.FromResult(new HubContent {
                    Blocks = {
                        new HubForm(null, [genre, hours, idle, cloud], new HubAction(Loc.hub_filters_apply(), _ => {
                            double limit = 0;
                            var days = 0;
                            if ((hours.Text.Trim().Length > 0 && (!double.TryParse(hours.Text, NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out limit) || limit is <= 0 or > 1000))
                                || (idle.Text.Trim().Length > 0 && (!int.TryParse(idle.Text, NumberStyles.None, CultureInfo.CurrentCulture, out days) || days is < 1 or > 3650))) {
                                return Task.FromResult<string?>(Loc.hub_filters_invalid());
                            }

                            query.Set(GenreKey, genre.Text.Trim());
                            query.Set(HoursKey, limit > 0 ? limit.ToString(CultureInfo.InvariantCulture) : string.Empty);
                            query.Set(IdleKey, days > 0 ? Text(days) : string.Empty);
                            query.Set(CloudKey, cloud.Text);
                            detail.Close();
                            return Task.FromResult<string?>(null);
                        })),
                        new HubText(null, Loc.hub_filters_hint()),
                        new HubButtons([new HubAction(Loc.hub_filters_clear(), _ => {
                            ClearFilters(query);
                            detail.Close();
                            return Task.FromResult<string?>(null);
                        })])
                    }
                });
            });
        }

        private static string Display(string number) =>
            double.TryParse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ? value.ToString("0.##", CultureInfo.CurrentCulture) : string.Empty;

        private static void ClearFilters(HubQuery query) {
            foreach (var key in ExtraFilters.Concat(["status", "platform"])) {
                query.Set(key, string.Empty);
            }

            query.Set("filter", "all", "all");
            query.Search = string.Empty;
        }

        /// <summary>Combinations of filters under a name, which the website shows too.</summary>
        private static HubAction SavedViews(HubQuery query) => Go(query, Loc.hub_views(), Loc.hub_views(), async (hub, detail, ct) => {
            var views = (await PlanningAsync(hub, ViewsSection, ct)).Items("views").Where(v => v.Str("id") != null).ToList();
            var name = new HubField(Loc.hub_sort_name()) { MaxLength = 60 };
            return new HubContent {
                Blocks = {
                    new HubRows(null, views.Select(v => new HubRow(
                        v.Str("name") ?? string.Empty,
                        Describe(v.At("criteria")),
                        Actions: [
                            new HubAction(Loc.hub_views_apply(), _ => {
                                ShowView(query, v.At("criteria"));
                                detail.Close();
                                return Task.FromResult<string?>(null);
                            }) { IsPrimary = true },
                            Plan(hub, Loc.hub_delete(), ViewsSection, value => {
                                var list = List(value, "views");
                                if (IndexOf(list, "id", v.Str("id")!) is >= 0 and var index) {
                                    list.RemoveAt(index);
                                }

                                return null;
                            }, confirm: Loc.hub_views_delete_confirm(v.Str("name") ?? string.Empty))
                        ])).ToList(), Loc.hub_views_none()),
                    new HubForm(Loc.hub_views_new(), [name], Plan(hub, Loc.hub_save(), ViewsSection, value => {
                        if (name.Text.Trim().Length == 0) {
                            return Loc.hub_lists_name_missing();
                        }

                        var list = List(value, "views");
                        if (list.Count >= MaxViews) {
                            return Loc.hub_views_full(Text(MaxViews));
                        }

                        list.Add(new JsonObject { ["id"] = Guid.NewGuid().ToString(), ["name"] = name.Text.Trim(), ["criteria"] = Criteria(query) });
                        return null;
                    })),
                    new HubText(null, Loc.hub_views_hint())
                }
            };
        });

        private static JsonObject Criteria(HubQuery query) {
            static JsonNode? Optional(string text) => text.Length == 0 ? null : JsonValue.Create(text);
            static JsonNode? Number(string text) => double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) ? JsonValue.Create(number) : null;
            var criteria = new JsonObject {
                ["filter"] = query.Get("filter", "all"),
                ["sort"] = query.Get("sort", "playtime").Replace('_', '-'),
                ["search"] = query.Search,
                ["source"] = Optional(query.Get("platform")),
                ["genre"] = query.Get(GenreKey),
                ["maxHours"] = Number(query.Get(HoursKey)),
                ["inactiveDays"] = Number(query.Get(IdleKey)),
                ["completionStatus"] = Optional(query.Get("status"))
            };
            if (query.Get(GamesKey) is { Length: > 0 } games) {
                criteria["gameIds"] = new JsonArray(games.Split(',').Select(g => (JsonNode?)JsonValue.Create(long.Parse(g, CultureInfo.InvariantCulture))).ToArray());
            }

            return criteria;
        }

        private static void ShowView(HubQuery query, JsonElement criteria) {
            ClearFilters(query);
            query.Set("filter", criteria.Str("filter") ?? "all", "all");
            query.Set("sort", (criteria.Str("sort") ?? "playtime").Replace('-', '_'), "playtime");
            query.Set("platform", criteria.Str("source") ?? string.Empty);
            query.Set("status", criteria.Str("completionStatus") ?? string.Empty);
            query.Set(GenreKey, criteria.Str("genre") ?? string.Empty);
            query.Set(HoursKey, criteria.Num("maxHours")?.ToString(CultureInfo.InvariantCulture) ?? string.Empty);
            query.Set(IdleKey, criteria.Num("inactiveDays")?.ToString(CultureInfo.InvariantCulture) ?? string.Empty);
            query.Set(GamesKey, string.Join(",", criteria.Items("gameIds").Select(i => i.ToString()).Where(i => long.TryParse(i, NumberStyles.None, CultureInfo.InvariantCulture, out _))));
            query.Search = criteria.Str("search") ?? string.Empty;
            query.Offset = 0;
        }

        private static string Describe(JsonElement criteria) => Join(
            criteria.Str("filter") switch {
                "unplayed" => Loc.hub_library_unplayed(),
                "most-played" => Loc.native_dashboard_most_played(),
                "recently-added" => Loc.hub_library_recently_added(),
                "favorites" => Loc.hub_library_favorites(),
                "variants" => Loc.hub_library_variants(),
                "hidden" => Loc.hub_library_hidden(),
                _ => Loc.hub_filter_all()
            },
            HubFormat.Platform(criteria.Str("source")),
            Status(criteria.Str("completionStatus")),
            criteria.Str("genre"),
            criteria.Num("maxHours") is { } hours ? $"{Loc.hub_filters_hours()}: {HubFormat.Number(hours)}" : null,
            criteria.Num("inactiveDays") is { } days ? $"{Loc.hub_filters_idle()}: {HubFormat.Number(days)}" : null,
            criteria.Items("gameIds").Count() is > 0 and var count ? HubFormat.Games(count) : null,
            criteria.Str("search"));
    }
}
