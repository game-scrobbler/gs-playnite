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
    /// <summary>One game, deals, the universe graph, saved chats and the AI terms.</summary>
    internal static partial class GsHubPages {
        internal const string ChatView = "view";
        internal const string ChatHistory = "history";
        internal const string ChatConversation = "conversation";
        internal const string ChatDeleted = "deleted";

        private const string ConversationsUrl = "hub/ai-chat/conversations";
        private static readonly string[] CompletionStatuses = ["not_started", "in_progress", "beaten", "completed", "shelved", "dropped"];

        internal static string ConversationUrl(string id) => $"{ConversationsUrl}/{Uri.EscapeDataString(id)}";

        internal static async Task<HubContent> LoadGameAsync(IGsHubClient hub, HubQuery query, string id, CancellationToken ct) {
            var stateUrl = $"/api/games/by-id/{id}/user-state";
            var libraryTask = GetAsync(hub, Url("library", ("gameIds", id), ("includeHidden", "true")), ct);
            var stateTask = TryGetAsync(hub, stateUrl, ct);
            var sessionsTask = TryGetAsync(hub, Url("hub/sessions", ("gameId", id), ("limit", "10")), ct);
            var achievementsTask = TryGetAsync(hub, Url("hub/achievements", ("gameId", id), ("limit", "50")), ct);
            var dealsTask = TryGetAsync(hub, Url("hub/deals", ("gameId", id)), ct);
            var listsTask = TryGetAsync(hub, "hub/lists", ct);
            var membershipTask = TryGetAsync(hub, Url("hub/lists/membership", ("gameIds", id)), ct);
            await Task.WhenAll(libraryTask, stateTask, sessionsTask, achievementsTask, dealsTask, listsTask, membershipTask);

            var body = libraryTask.Result;
            var game = body.Items("games").FirstOrDefault();
            var state = stateTask.Result;
            var content = new HubContent();
            var inLibrary = state.Flag("inLibrary");
            var isFavorite = state.Flag("isFavorite");
            var isHidden = state.Flag("isHidden");
            content.Blocks.Add(new HubRows(null, [new HubRow(
                query.Title ?? string.Empty,
                Join(Texts(game, "developers"), Texts(game, "genres"), Texts(game, "themes")),
                Status(state.Str("completionStatus")),
                Cover(body, game.Str("imageGameId") ?? id),
                GsHubShell.Actions(
                    inLibrary ? Change(hub, isFavorite ? Loc.hub_action_unfavorite() : Loc.hub_action_favorite(), HttpMethod.Patch, $"hub/library/{id}/favorite", new { isFavorite = !isFavorite }) : null,
                    inLibrary ? Change(hub, isHidden ? Loc.hub_action_unhide() : Loc.hub_action_hide(), HttpMethod.Patch, $"hub/library/{id}/hidden", new { isHidden = !isHidden }) : null,
                    GamePage(game)),
                IsGame: true)], string.Empty, HubLayout.Hero));
            content.Blocks.Add(new HubTiles(GameTiles(game, state).ToList()));

            if (inLibrary) {
                var status = new HubField(Loc.hub_filter_status(), state.Str("completionStatus") ?? string.Empty) {
                    Options = [new(string.Empty, Loc.hub_none()), .. CompletionStatuses.Select(s => new HubOption(s, Status(s)))]
                };
                var rating = new HubField(Loc.hub_game_rating(), state.Str("userRating") ?? string.Empty) {
                    Options = [new(string.Empty, Loc.hub_none()), .. Enumerable.Range(1, 10).Select(r => new HubOption(Text(r), Text(r)))]
                };
                content.Blocks.Add(new HubForm(Loc.hub_game_yours(), [status, rating], Submit(hub, Loc.hub_save(), HttpMethod.Patch, stateUrl, () => new {
                    completionStatus = status.Text.Length == 0 ? null : status.Text,
                    userRating = int.TryParse(rating.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var stars) ? stars : (int?)null
                })));
            }

            var member = membershipTask.Result.At("membership").At(id);
            var inLists = member.ValueKind == JsonValueKind.Array
                ? member.EnumerateArray().Where(s => s.ValueKind == JsonValueKind.String).Select(s => s.GetString()).ToHashSet()
                : [];
            var lists = listsTask.Result.Items("lists")
                .Where(l => !l.Flag("isSmart") && l.Str("slug") != null)
                .Select(l => (name: l.Str("name") ?? string.Empty, slug: l.Str("slug")!))
                .Select(l => new HubRow(l.name, inLists.Contains(l.slug) ? Loc.hub_game_in_list() : null, Actions: [
                    inLists.Contains(l.slug)
                        ? Change(hub, Loc.hub_action_remove(), HttpMethod.Delete, $"{ListUrl(l.slug)}/items/{id}")
                        : Change(hub, Loc.hub_add(), HttpMethod.Post, $"{ListUrl(l.slug)}/items", new { gameIds = new[] { long.Parse(id, CultureInfo.InvariantCulture) } })
                ])).ToList();
            if (lists.Count > 0) {
                content.Blocks.Add(new HubRows(Loc.hub_tab_lists(), lists, string.Empty));
            }

            AddRows(content, Loc.hub_deals(), dealsTask.Result.Items("deals").Select(d => DealRow(query, d, d.Str("storeName") ?? string.Empty, null) with { Open = null, IsGame = false }));
            AddRows(content, Loc.hub_home_recent_sessions(), sessionsTask.Result.Items("sessions").Select(s => SessionRow(query, s) with {
                Title = HubFormat.DateAndTime(s.Date("startedAt")),
                Detail = HubFormat.Platform(s.Str("platform")),
                Open = null,
                IsGame = false
            }));
            AddRows(content, Loc.hub_tab_achievements(), achievementsTask.Result.Items("achievements").Select(AchievementRow));
            return content;
        }

        private static void AddRows(HubContent content, string title, IEnumerable<HubRow> rows) {
            var list = rows.ToList();
            if (list.Count > 0) {
                content.Blocks.Add(new HubRows(title, list, string.Empty));
            }
        }

        private static string Texts(JsonElement element, string path) =>
            string.Join(", ", element.Items(path)
                .Select(i => i.ValueKind == JsonValueKind.String ? i.GetString() : i.Str("name"))
                .Where(t => !string.IsNullOrEmpty(t))
                .Take(4));

        /// <summary>The public page, which also has related games and add-ons.</summary>
        private static HubAction? GamePage(JsonElement game) =>
            game.Str("slug") is { Length: > 0 } slug
                ? GsHubShell.Browse(Loc.hub_game_public_page(), $"{GsHubShell.Site}/games/{Uri.EscapeDataString(slug)}")
                : null;

        private static IEnumerable<HubTile> GameTiles(JsonElement game, JsonElement state) {
            yield return new(Loc.hub_sort_playtime(), HubFormat.Duration(game.Num("totalPlaytime") ?? state.Num("totalPlaytimeSec")));
            yield return new(Loc.hub_game_play_count(), HubFormat.Number(game.Num("playCount") ?? state.Num("playCount")));
            if ((game.Date("lastPlayedAt") ?? state.Date("lastPlayedAt")) is { } played) {
                yield return new(Loc.hub_sort_last_played(), HubFormat.Date(played));
            }

            var total = game.Num("achievementsTotal") ?? state.Num("achievementsTotal") ?? 0;
            if (total > 0) {
                yield return new(Loc.hub_tab_achievements(), $"{HubFormat.Number(game.Num("achievementsUnlocked") ?? state.Num("achievementsUnlocked"))} / {HubFormat.Number(total)}");
            }

            foreach (var (label, path) in new[] {
                (Loc.hub_game_main_story(), "mainStoryHours"),
                (Loc.hub_game_completionist(), "completionistHours"),
                (Loc.hub_game_community(), "communityPlaytimeHours")
            }) {
                if (game.Num(path) is > 0 and var hours) {
                    yield return new(label, HubFormat.Hours(hours));
                }
            }
        }

        private static async Task<HubContent> LoadDealsAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var body = await GetAsync(hub, "hub/deals?limit=50", ct);
            return new HubContent {
                Blocks = {
                    new HubRows(null, body.Items("deals")
                        .Select(d => DealRow(query, d, d.Str("gameTitle") ?? string.Empty, d.Str("storeName")))
                        .ToList(), Loc.hub_deals_none())
                }
            };
        }

        private static HubRow DealRow(HubQuery query, JsonElement deal, string title, string? store) => new(
            title,
            Join(store, deal.Num("regularPrice") is { } regular ? Loc.hub_deals_regular(Price(regular, deal)) : null, deal.Flag("isBestEver") ? Loc.hub_deals_best() : null),
            Join(deal.Num("discountPct") is > 0 and var off ? $"-{HubFormat.Percent(off)}" : null, deal.Num("currentPrice") is { } price ? Price(price, deal) : null),
            Actions: GsHubShell.Actions(GsHubShell.Browse(Loc.hub_deals_open(), deal.Str("storeUrl"))),
            Open: OpenGame(query, deal.Str("gameId"), deal.Str("gameTitle")),
            IsGame: true);

        private static string Price(double value, JsonElement deal) =>
            $"{value.ToString("N2", CultureInfo.CurrentCulture)} {deal.Str("currency")}".TrimEnd();

        private static async Task<HubContent> LoadUniverseAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var group = query.Get("group", GsHubUniverse.GenreKind);
            var body = (await GetAsync(hub, Url("hub/graph", ("source", query.Get("source"))), ct)).At("graphData");
            var universe = GsHubUniverse.Read(body, group);
            var content = new HubContent {
                Filters = {
                    new HubFilter("group", Loc.hub_universe_group(), group, [
                        new(GsHubUniverse.GenreKind, Loc.hub_universe_genres()),
                        new("theme", Loc.hub_stats_themes()),
                        new("company", Loc.hub_stats_companies()),
                        new("franchise", Loc.hub_stats_franchises()),
                        new("platform", Loc.hub_universe_devices()),
                        new("source", Loc.hub_universe_libraries())
                    ]) { IsTabs = true },
                    await SourceFilterAsync(hub, query, "source", ct)
                }
            };
            if (universe.Count == 0) {
                content.Blocks.Add(new HubText(null, body.Items("nodes").Any(n => n.Str("type") == "game") ? Loc.hub_universe_unplayed() : Loc.hub_empty()));
                return content;
            }

            content.Blocks.Add(new HubText(null, Loc.hub_universe_hint()));
            content.Blocks.Add(GsHubUniverse.Draw(universe,
                game => OpenGame(query, game.Id, game.Name),
                hubGroup => Go(query, hubGroup.Name, hubGroup.Name, (_, detail, _) => Task.FromResult(new HubContent {
                    Blocks = {
                        new HubRows(null, hubGroup.Games
                            .Select(g => new HubRow(g.Name, Value: HubFormat.Duration(g.Seconds), Open: OpenGame(detail, g.Id, g.Name), IsGame: true))
                            .ToList(), Loc.hub_empty(), HubLayout.Covers)
                    }
                }))));
            return content;
        }

        private static async Task<HubContent> LoadConversationsAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var body = await GetAsync(hub, ConversationsUrl, ct);
            var items = body.ValueKind == JsonValueKind.Array ? body.EnumerateArray() : body.Items("data");
            return new HubContent {
                Blocks = {
                    new HubRows(null, items.Where(c => c.Str("conversationId") != null).Select(c => {
                        var id = c.Str("conversationId")!;
                        void Show(string conversation) {
                            query.Set(ChatView, string.Empty);
                            query.Set(ChatConversation, conversation);
                        }

                        var title = c.Str("title") is { Length: > 0 } name ? name : Loc.hub_tab_chat();
                        return new HubRow(
                            title,
                            HubFormat.DateAndTime(c.Date("updatedAt")),
                            Actions: [Change(hub, Loc.hub_delete(), HttpMethod.Delete, ConversationUrl(id), confirm: Loc.hub_chat_delete_confirm(title), then: () => query.Set(ChatConversation, ChatDeleted))],
                            Open: new HubAction(title, _ => {
                                Show(id);
                                return Task.FromResult<string?>(null);
                            }));
                    }).ToList(), Loc.hub_chat_none())
                }
            };
        }

        /// <summary>Questions to start a conversation with, by topic.</summary>
        internal static IReadOnlyList<IReadOnlyList<string>> ChatPrompts() => [
            [Loc.hub_chat_prompt_kind(), Loc.hub_chat_prompt_three_words(), Loc.hub_chat_prompt_about_me()],
            [Loc.hub_chat_prompt_impressive(), Loc.hub_chat_prompt_rarest(), Loc.hub_chat_prompt_brag()],
            [Loc.hub_chat_prompt_genre(), Loc.hub_chat_prompt_top_games(), Loc.hub_chat_prompt_genre_hours()],
            [Loc.hub_chat_prompt_overlooked(), Loc.hub_chat_prompt_next(), Loc.hub_chat_prompt_not_owned()],
            [Loc.hub_chat_prompt_patterns(), Loc.hub_chat_prompt_finish_or_not(), Loc.hub_chat_prompt_casual()],
            [Loc.hub_chat_prompt_recent(), Loc.hub_chat_prompt_era()],
            [Loc.hub_chat_prompt_should_finish(), Loc.hub_chat_prompt_hidden_gems(), Loc.hub_chat_prompt_review()]
        ];

        /// <summary>A few questions, each about another topic.</summary>
        internal static IReadOnlyList<string> PickChatPrompts() {
            var topics = ChatPrompts().ToArray();
            Random.Shared.Shuffle(topics);
            return topics.Take(4).Select(t => t[Random.Shared.Next(t.Count)]).ToList();
        }

        /// <summary>The terms for the AI features. Agreeing is always the user's own click.</summary>
        /// <param name="next">What the user wanted to do, which continues once they agree.</param>
        internal static async Task<HubContent> LoadConsentAsync(IGsHubClient hub, HubQuery query, HubAction? next, CancellationToken ct) {
            var hasConsent = (await GetAsync(hub, GsHubClient.AiConsentPath, ct)).Flag("hasConsent");
            return new HubContent { Blocks = { ConsentText(), ConsentButton(hub, hasConsent, () => query.Close(next)) } };
        }

        private static HubText ConsentText() => new(Loc.hub_consent_title(), string.Join("\n\n",
            $"{Loc.hub_consent_shared()}\n- {Loc.hub_consent_shared_library()}\n- {Loc.hub_consent_shared_achievements()}\n- {Loc.hub_consent_shared_name()}",
            Loc.hub_consent_privacy(),
            Loc.hub_consent_scope()));

        private static HubButtons ConsentButton(IGsHubClient hub, bool hasConsent, Action? then = null) => new([
            hasConsent
                ? Change(hub, Loc.hub_consent_withdraw(), HttpMethod.Delete, GsHubClient.AiConsentPath, confirm: Loc.hub_consent_withdraw_confirm())
                : Change(hub, Loc.hub_consent_agree(), HttpMethod.Post, GsHubClient.AiConsentPath, then: then) with { IsPrimary = true }
        ]);

        private static IEnumerable<HubAction> ShareWrapped(IGsHubClient hub, JsonElement wrapped, int year) {
            const string ShareUrl = "hub/wrapped";
            if (wrapped.Flag("isPublic") && wrapped.Str("shareToken") is { } token) {
                var link = wrapped.Str("shortCode") is { Length: > 0 } code
                    ? $"{GsHubShell.Site}/w/{Uri.EscapeDataString(code)}"
                    : $"{GsHubShell.Site}/play-report/{Uri.EscapeDataString(token)}";
                yield return GsHubShell.Copy(link, Loc.hub_share_copy());
                if (GsHubShell.Browse(Loc.hub_share_open(), link) is { } open) {
                    yield return open;
                }

                var showsName = wrapped.Flag("showName");
                yield return Change(hub, showsName ? Loc.hub_share_hide_name() : Loc.hub_share_show_name(), HttpMethod.Put, "hub/wrapped/share-name", new { showName = !showsName });
                yield return Change(hub, Loc.hub_share_stop(), HttpMethod.Delete, ShareUrl, new { year }, Loc.hub_share_stop_confirm());
            }
            else {
                yield return Change(hub, Loc.hub_share_create(), HttpMethod.Post, ShareUrl, new { year, acknowledged = true }, Loc.hub_share_create_confirm());
            }

            yield return GsHubShell.Save(hub, Loc.hub_share_save_card(), Url("hub/wrapped/card", ("year", Text(year)), ("format", "square")), $"game-scrobbler-{year}.png");
        }
    }
}
