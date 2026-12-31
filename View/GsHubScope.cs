#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using Playnite;

namespace GsPlugin.View {
    /// <summary>Which games and which period a question to the chat is about.</summary>
    /// <param name="Prompt">A question to start with.</param>
    /// <param name="From">The first moment, in the ISO format.</param>
    /// <param name="To">The moment after the last one. Null until now.</param>
    internal sealed record HubChatScope(string? Title, string? Prompt = null, IReadOnlyList<long>? GameIds = null, string? Source = null, string? From = null, string? To = null) {
        /// <summary>Came with a saved conversation, so a new one starts without it.</summary>
        public bool IsSaved { get; init; }

        /// <summary>The scope a conversation was saved with, or null without one.</summary>
        public static HubChatScope? Read(JsonElement saved) {
            static string? Some(string? text) => string.IsNullOrEmpty(text) ? null : text;
            var ids = saved.At("gameIds").ValueKind == JsonValueKind.Array
                ? saved.Items("gameIds").Select(i => i.ValueKind == JsonValueKind.Number && i.TryGetInt64(out var id) ? id : 0).Where(id => id > 0).Distinct().ToList()
                : null;
            var scope = new HubChatScope(null, null, ids, Some(saved.Str("source")), Some(saved.Str("from")), Some(saved.Str("to"))) { IsSaved = true };
            return scope is { GameIds: null, Source: null, From: null, To: null } ? null : scope;
        }

        /// <summary>An empty value would be refused, so what is not set is left out.</summary>
        public Dictionary<string, object> ToBody() {
            var body = new Dictionary<string, object>();
            if (GameIds != null) {
                body["gameIds"] = GameIds;
            }

            if (!string.IsNullOrEmpty(Source)) {
                body["source"] = Source!;
            }

            if (From != null) {
                body["from"] = From;
            }

            if (To != null) {
                body["to"] = To;
            }

            return body;
        }

        /// <summary>The games, the platform and the period, for the user.</summary>
        public string Describe() => string.Join(" · ", new[] {
            GameIds == null ? null : HubFormat.Games(GameIds.Count),
            string.IsNullOrEmpty(Source) ? null : HubFormat.Platform(Source),
            From == null && To == null ? null : Loc.hub_bucket_range(Day(From, 0) ?? "…", Day(To, -1) ?? Day(DateTimeOffset.UtcNow))
        }.OfType<string>());

        /// <summary>Periods are counted in UTC, so another time zone would show the day before.</summary>
        private static string Day(DateTimeOffset time) => time.UtcDateTime.ToString("d", CultureInfo.CurrentCulture);

        private static string? Day(string? time, int milliseconds) =>
            DateTimeOffset.TryParse(time, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date) ? Day(date.AddMilliseconds(milliseconds)) : null;
    }

    /// <summary>What can be done with several games at once, such as those of a genre or a month.</summary>
    internal static partial class GsHubPages {
        private const string ChatTab = "chat";
        private const string LibraryTab = "library";
        private const string CreatedKey = "created";
        private const string CreatedNameKey = "created-name";
        private const int MaxScopeName = 100;

        /// <summary>Opens the chat for a new conversation about these games. The user sends the question.</summary>
        internal static HubAction Ask(Func<HubChatScope?> scope) {
            HubChatScope? asked = null;
            return new HubAction(Loc.hub_scope_ask(), _ => {
                asked = scope();
                return Task.FromResult<string?>(asked == null ? Loc.hub_select_missing() : null);
            }) {
                Tab = new HubTab(ChatTab, chat => {
                    chat.Scope = asked;
                    chat.Set(ChatView, string.Empty);
                    chat.Set(ChatConversation, ChatDeleted);
                })
            };
        }

        private static HubChatScope ScopeOf(string title, IReadOnlyList<long> ids, string source, string? from = null, string? to = null) =>
            new(title, Loc.hub_scope_prompt(title), ids, source.Length == 0 ? null : source, from, to);

        /// <summary>None for more games than the server takes at once.</summary>
        private static IReadOnlyList<HubAction> ScopeActions(HubQuery query, string title, IReadOnlyList<long> ids, string source, string? from = null, string? to = null) {
            if (ids.Count == 0 || ids.Count > MaxPicked) {
                return [];
            }

            return [
                Ask(() => ScopeOf(title, ids, source, from, to)),
                new HubAction(Loc.hub_scope_unplayed(), _ => Task.FromResult<string?>(null)) {
                    Tab = new HubTab(LibraryTab, library => {
                        ClearFilters(library);
                        library.Pick(SelectKey, string.Empty);
                        library.Set("filter", "unplayed", "all");
                        library.Set("platform", source);
                        library.Set(GamesKey, string.Join(",", ids));
                    })
                },
                SaveScope(query, title, ids)
            ];
        }

        /// <summary>The selection and what can be done with it. Nothing when it is empty.</summary>
        private static IEnumerable<HubRows> ScopeBlocks(HubQuery query, string title, IReadOnlyList<long> ids, string source, string? from = null, string? to = null) {
            if (ids.Count > 0) {
                yield return new HubRows(null, [new HubRow(
                    title,
                    ids.Count > MaxPicked ? Loc.hub_scope_limit(Text(MaxPicked)) : HubFormat.Games(ids.Count),
                    Actions: ScopeActions(query, title, ids, source, from, to))], string.Empty);
            }
        }

        /// <summary>The most played games of the selected period.</summary>
        private static IEnumerable<HubRows> TopPlayedScope(HubQuery query, JsonElement stats) =>
            ScopeBlocks(query, Loc.hub_scope_top_played(), GameIds(stats.Items("playtime").Where(g => g.Num("playtime") > 0).Select(g => g.Str("gameId"))), query.Get("source"), DaysAgo(query.Get("period", "all_time")));

        /// <summary>The games of a month, in which the server's end is no longer included.</summary>
        private static IEnumerable<HubRows> MonthScope(HubQuery query, JsonElement recap, string month) =>
            ScopeBlocks(query, Loc.hub_scope_month(month), GameIds(recap.Items("current.topGames").Select(g => g.Str("gameId"))), query.Get("source"), recap.Str("from"), recap.Str("to"));

        private static List<long> GameIds(IEnumerable<string?> ids) =>
            ids.Select(i => long.TryParse(i, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0).Where(id => id > 0).Distinct().ToList();

        private static string? DaysAgo(string period) {
            int? days = period switch { "365d" => 365, "30d" => 30, "7d" => 7, _ => null };
            return days == null ? null : DateTime.UtcNow.AddDays(-days.Value).ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        }

        /// <summary>The kind in <see cref="GsHubUniverse"/> of a breakdown in the statistics, if it has one.</summary>
        private static string? GroupKind(string breakdown) => breakdown switch {
            "genres" => GsHubUniverse.GenreKind,
            "themes" => "theme",
            "companies" => "company",
            "franchises" => "franchise",
            _ => null
        };

        private static HubContent GroupPage(HubQuery detail, string name, IReadOnlyList<HubUniverseGame> games, string source, string? from = null) {
            var content = new HubContent();
            content.Blocks.AddRange(ScopeBlocks(detail, name, GameIds(games.Select(g => g.Id)), source, from));
            content.Blocks.Add(new HubRows(null, games.Select(g => g.Row).ToList(), Loc.hub_empty(), HubLayout.Covers));
            return content;
        }

        /// <summary>The games of a genre or another group that is known only by its name.</summary>
        /// <param name="kind">One of the kinds of <see cref="GsHubUniverse"/>.</param>
        private static HubAction OpenGroup(HubQuery query, string kind, string name, string source, string? from) => Go(query, name, name, async (hub, detail, ct) => {
            var graph = (await GetAsync(hub, Url("hub/graph", ("source", source)), ct)).At("graphData");
            var group = GsHubUniverse.Read(graph, kind, (id, title) => OpenGame(detail, id, title), g => Go(detail, g.Name, g.Name, (_, _, _) => Task.FromResult(new HubContent())))
                .Groups.FirstOrDefault(g => string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase));
            return GroupPage(detail, name, group?.Games ?? [], source, from);
        });

        private static HubAction SaveScope(HubQuery query, string title, IReadOnlyList<long> ids) => Go(query, Loc.hub_scope_save(), Loc.hub_scope_save(), async (hub, form, ct) => {
            var lists = OwnLists(await GetAsync(hub, ListsUrl, ct)).ToList();
            var list = new HubField(Loc.hub_select_list(), NewListTarget) { Options = [new(NewListTarget, Loc.hub_import_new_list()), .. lists] };
            var name = new HubField(Loc.hub_scope_list_name(), form.Get(CreatedNameKey, title.Length > MaxScopeName ? title[..MaxScopeName] : title)) { MaxLength = MaxScopeName };
            return new HubContent {
                Blocks = {
                    new HubText(title, HubFormat.Games(ids.Count)),
                    new HubForm(null, [list, name], new HubAction(Loc.hub_save(), async token => {
                        var isNew = list.Text == NewListTarget;
                        var slug = isNew ? form.Get(CreatedKey) : list.Text;
                        var listName = name.Text.Trim();
                        if (isNew && listName.Length == 0) {
                            return Loc.hub_lists_name_missing();
                        }

                        if (slug.Length == 0) {
                            var response = await hub.SendAsync(HttpMethod.Post, ListsUrl, new { name = listName, description = string.Empty }, token);
                            if (!response.IsSuccess) {
                                return DescribeRefusal(response);
                            }

                            if (response.Body.Str("list.slug") is not { } created) {
                                return Loc.hub_error_change_failed();
                            }

                            // Kept, so that trying again after a failure does not make a second list.
                            slug = created;
                            form.Pick(CreatedKey, slug);
                            form.Pick(CreatedNameKey, listName);
                        }
                        else if (isNew && listName != form.Get(CreatedNameKey)) {
                            var rename = Submit(hub, string.Empty, HttpMethod.Patch, ListUrl(slug), () => new { name = listName });
                            if (await rename.Run(token) is { } refusal) {
                                return refusal;
                            }

                            form.Pick(CreatedNameKey, listName);
                        }

                        var add = Submit(hub, string.Empty, HttpMethod.Post, $"{ListUrl(slug)}/items", () => new { gameIds = ids });
                        if (await add.Run(token) is { } error) {
                            return isNew && error == Loc.hub_error_change_failed() ? Loc.hub_scope_save_retry() : error;
                        }

                        form.Close(OpenList(query, slug, isNew ? listName : lists.First(l => l.Value == slug).Label));
                        return null;
                    }))
                }
            };
        });
    }
}
