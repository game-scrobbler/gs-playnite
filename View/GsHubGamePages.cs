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
    /// <summary>Deals, the universe graph, saved chats and the AI terms.</summary>
    internal static partial class GsHubPages {
        internal const string ChatView = "view";
        internal const string ChatHistory = "history";
        internal const string ChatConversation = "conversation";
        internal const string ChatDeleted = "deleted";

        private const int RecentChats = 3;
        private const string ConversationsUrl = "hub/ai-chat/conversations";
        private static readonly string[] CompletionStatuses = ["not_started", "in_progress", "beaten", "completed", "shelved", "dropped"];

        internal static string ConversationUrl(string id) => $"{ConversationsUrl}/{Uri.EscapeDataString(id)}";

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
            var universe = GsHubUniverse.Read(body, group,
                (id, title) => OpenGame(query, id, title),
                members => Go(query, members.Name, members.Name, (_, _, _) => Task.FromResult(new HubContent {
                    Blocks = { new HubRows(null, members.Games.Select(g => g.Row).ToList(), Loc.hub_empty(), HubLayout.Covers) }
                })));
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
            if (universe.Groups.Count == 0) {
                content.Blocks.Add(new HubText(null, body.Items("nodes").Any(n => n.Str("type") == "game") ? Loc.hub_universe_unplayed() : Loc.hub_empty()));
                return content;
            }

            content.Blocks.Add(universe);
            content.Blocks.Add(new HubRows(Loc.hub_universe_all_groups(), universe.Groups.Select(g => new HubRow(
                g.Name,
                HubFormat.Games(g.Games.Count),
                g.Seconds > 0 ? HubFormat.Duration(g.Seconds) : null,
                Open: g.Open)).ToList(), string.Empty));
            return content;
        }

        private static async Task<HubContent> LoadConversationsAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var body = await GetAsync(hub, ConversationsUrl, ct);
            return new HubContent { Blocks = { new HubRows(null, Conversations(hub, query, body).ToList(), Loc.hub_chat_none()) } };
        }

        private static IEnumerable<HubRow> Conversations(IGsHubClient hub, HubQuery query, JsonElement body) =>
            (body.ValueKind == JsonValueKind.Array ? body.EnumerateArray() : body.Items("data")).Where(c => c.Str("conversationId") != null).Select(c => {
                var id = c.Str("conversationId")!;
                var title = c.Str("title") is { Length: > 0 } name ? name : Loc.hub_tab_chat();
                return new HubRow(
                    title,
                    Join(HubFormat.Ago(c.Date("updatedAt")), c.Num("messageCount") is > 0 and var count ? Loc.hub_chat_messages(HubFormat.Number(count)) : null),
                    Actions: [Change(hub, Loc.hub_delete(), HttpMethod.Delete, ConversationUrl(id), confirm: Loc.hub_chat_delete_confirm(title), then: () => query.Set(ChatConversation, ChatDeleted))],
                    Open: new HubAction(title, _ => {
                        query.Set(ChatView, string.Empty);
                        query.Set(ChatConversation, id);
                        return Task.FromResult<string?>(null);
                    }));
            });

        internal static async Task<IReadOnlyList<HubAction>> RecentConversationsAsync(IGsHubClient hub, HubQuery query) =>
            Conversations(hub, query, await TryGetAsync(hub, ConversationsUrl, CancellationToken.None)).Take(RecentChats).Select(c => c.Open!).ToList();

        internal static HubOption AllGames => new(string.Empty, Loc.hub_chat_all_platforms());

        internal static async Task<IReadOnlyList<HubOption>> ChatSourcesAsync(IGsHubClient hub) =>
            (await SourceFilterAsync(hub, new HubQuery(), string.Empty, CancellationToken.None)).Options.Skip(1).Prepend(AllGames).ToList();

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
            GsNetPolyfills.Random.Shuffle(topics);
            return topics.Take(4).Select(t => t[GsNetPolyfills.Random.Next(t.Count)]).ToList();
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
    }
}
