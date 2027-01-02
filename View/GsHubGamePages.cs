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

        // With this many unplayed games, the map may come without some of them.
        private const int ManyUnplayedGames = 50;
        private const string ConsentUrl = "ai/consent";
        private const string ConversationsUrl = "ai/chat/conversations";
        private static readonly string[] CompletionStatuses = ["not_started", "in_progress", "beaten", "completed", "shelved", "dropped"];

        internal static string ConversationUrl(string id) => $"{ConversationsUrl}/{Uri.EscapeDataString(id)}";

        private static async Task<HubContent> LoadDealsAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var body = await GetAsync(hub, "deals?limit=50", ct);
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
            var source = query.Get("source");
            var statsTask = TryGetAsync(hub, Url("home/stats", ("period", "all_time"), ("source", source)), ct);
            var body = (await GetAsync(hub, Url("home/graph", ("source", source)), ct)).At("graphData");
            var universe = GsHubUniverse.Read(body, group,
                (id, title) => OpenGame(query, id, title),
                members => Go(query, members.Name, members.Name, (_, detail, _) => Task.FromResult(GroupPage(detail, members.Name, members.Games, source))));
            universe = universe with {
                Groups = universe.Groups.Select(g => g with { Actions = ScopeActions(query, g.Name, GameIds(g.Games.Select(m => m.Id)), source) }).ToList()
            };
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

            var unmatched = CountUnmatched(body, await statsTask);
            content.Blocks.Add(universe with { Note = unmatched > 0 ? HubFormat.Count(unmatched, Loc.hub_universe_unmatched_one, Loc.hub_universe_unmatched_count) : null });
            content.Blocks.Add(new HubRows(Loc.hub_universe_all_groups(), universe.Groups.Select(g => new HubRow(
                g.Name,
                HubFormat.Games(g.Games.Count),
                g.Seconds > 0 ? HubFormat.Duration(g.Seconds) : null,
                Open: g.Open)).ToList(), string.Empty));
            return content;
        }

        /// <summary>The games of the library that are not in the map. 0 when that is not certain.</summary>
        private static double CountUnmatched(JsonElement graph, JsonElement stats) {
            var games = graph.Items("nodes").Where(n => n.Str("type") == "game").ToList();
            return games.Count(n => n.Num("timePlayed") is null or 0) < ManyUnplayedGames && stats.Num("summary.totalGames") is { } total
                ? Math.Max(0, total - games.Count)
                : 0;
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

        /// <summary>What the library has to ask about. Assumed to be there when it is not known.</summary>
        internal sealed record ChatData(bool HasPlaytime = true, bool HasAchievements = true);

        internal static async Task<ChatData> ChatDataAsync(IGsHubClient hub) {
            var stats = await TryGetAsync(hub, Url("home/stats", ("period", "all_time")), CancellationToken.None);
            return new ChatData(stats.Num("summary.totalPlaytime") is not 0, stats.Num("summary.totalAchievementsUnlocked") is not 0);
        }

        /// <summary>Questions to start a conversation with, by topic. Leaves out those the data cannot answer.</summary>
        internal static IReadOnlyList<IReadOnlyList<string>> ChatPrompts(ChatData data) {
            static string[] If(bool has, params string[] prompts) => has ? prompts : [];
            List<IReadOnlyList<string>> topics = [
                [Loc.hub_chat_prompt_kind(), Loc.hub_chat_prompt_three_words(), Loc.hub_chat_prompt_about_me()],
                [Loc.hub_chat_prompt_impressive(), .. If(data.HasAchievements, Loc.hub_chat_prompt_rarest()), .. If(data.HasPlaytime, Loc.hub_chat_prompt_brag())],
                If(data.HasPlaytime, Loc.hub_chat_prompt_genre(), Loc.hub_chat_prompt_top_games(), Loc.hub_chat_prompt_genre_hours()),
                [Loc.hub_chat_prompt_overlooked(), Loc.hub_chat_prompt_next(), Loc.hub_chat_prompt_not_owned()],
                If(data.HasPlaytime, Loc.hub_chat_prompt_patterns(), Loc.hub_chat_prompt_finish_or_not(), Loc.hub_chat_prompt_casual()),
                [.. If(data.HasPlaytime, Loc.hub_chat_prompt_recent()), Loc.hub_chat_prompt_era()],
                [.. If(data.HasPlaytime, Loc.hub_chat_prompt_should_finish()), Loc.hub_chat_prompt_hidden_gems(), .. If(data.HasPlaytime, Loc.hub_chat_prompt_review())]
            ];
            return topics.Where(t => t.Count > 0).ToList();
        }

        /// <summary>A few questions, each about another topic.</summary>
        internal static IReadOnlyList<string> PickChatPrompts(ChatData data) => PickOnePerTopic(ChatPrompts(data)).Take(4).ToList();

        /// <summary>Replaces the shown questions that the data cannot answer. The others stay where they are.</summary>
        internal static IReadOnlyList<string> FitChatPrompts(IReadOnlyList<string> shown, ChatData data) {
            var topics = ChatPrompts(data);
            var others = new Queue<string>(PickOnePerTopic(topics.Where(t => !t.Any(shown.Contains))));
            return shown
                .Select(p => topics.Any(t => t.Contains(p)) ? p : others.Count > 0 ? others.Dequeue() : null)
                .OfType<string>()
                .ToList();
        }

        private static List<string> PickOnePerTopic(IEnumerable<IReadOnlyList<string>> topics) {
            var picked = topics.Select(t => t[GsNetPolyfills.Random.Next(t.Count)]).ToArray();
            GsNetPolyfills.Random.Shuffle(picked);
            return [.. picked];
        }

        /// <summary>The terms for the AI features. Agreeing is always the user's own click.</summary>
        /// <param name="next">What the user wanted to do, which continues once they agree.</param>
        internal static async Task<HubContent> LoadConsentAsync(IGsHubClient hub, HubQuery query, HubAction? next, CancellationToken ct) {
            var content = new HubContent();
            content.Blocks.AddRange(ConsentBlocks(hub, await ConsentAsync(hub, ct), () => query.Close(next)));
            return content;
        }

        private static Task<JsonElement> ConsentAsync(IGsHubClient hub, CancellationToken ct) => GetAsync(hub, Url(ConsentUrl, ("locale", Locale())), ct);

        /// <summary>The terms word for word, and the button to agree to exactly these or to withdraw.</summary>
        private static IEnumerable<object> ConsentBlocks(IGsHubClient hub, JsonElement consent, Action? then = null) {
            var terms = consent.At("disclosure");
            var hasTerms = new[] { "version", "title", "shareTitle", "privacyNote", "agreeLabel" }.All(t => !string.IsNullOrEmpty(terms.Str(t))) && terms.Items("shareItems").Any();
            var hasConsent = consent.Flag("hasConsent");
            if (!hasTerms && !hasConsent) {
                // Nobody can agree to a text they do not see.
                throw new HubException(Loc.native_dashboard_failed());
            }

            yield return new HubText(null, hasConsent ? Loc.hub_consent_given() : Loc.hub_consent_not_given());
            if (hasTerms) {
                yield return new HubText(terms.Str("title"), string.Join("\n\n", new[] {
                    string.Join("\n- ", terms.Items("shareItems").Select(i => i.ToString()).Prepend(terms.Str("shareTitle"))),
                    terms.Str("privacyNote"),
                    terms.Str("oneTimeNote")
                }.Where(t => !string.IsNullOrEmpty(t))));
            }

            yield return new HubButtons([hasConsent
                ? Change(hub, Loc.hub_consent_withdraw(), HttpMethod.Delete, ConsentUrl, confirm: Loc.hub_consent_withdraw_confirm())
                : new HubAction(terms.Str("agreeLabel")!, async ct => {
                    var response = await hub.SendAsync(HttpMethod.Post, ConsentUrl, new HubAiConsent(terms.Str("version")!), ct);
                    if (response.Code == "ai_consent_version_required") {
                        // The page loads again and shows the new text.
                        return null;
                    }

                    if (!response.IsSuccess) {
                        return DescribeRefusal(response);
                    }

                    then?.Invoke();
                    return null;
                }) { IsPrimary = true }]);
        }
    }
}
