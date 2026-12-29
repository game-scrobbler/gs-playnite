#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;

namespace GsPlugin.View {
    /// <summary>The user's lists, and the games in one.</summary>
    internal static partial class GsHubPages {
        private static async Task<HubContent> LoadListsAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var lists = (await GetAsync(hub, ListsUrl, ct)).Items("lists").Where(l => l.Str("slug") != null).ToList();
            var slugs = lists.Select(l => l.Str("slug")!).ToList();
            HubAction[] add = [NewList(query) with { IsPrimary = true }, Go(query, Loc.hub_import(), Loc.hub_import(), LoadImportAsync)];
            if (lists.Count == 0) {
                return new HubContent { Blocks = { new HubStart("\uE8FD", Loc.hub_lists_first(), Loc.hub_lists_first_hint(), add) } };
            }

            var content = new HubContent { Blocks = { new HubButtons(add) } };
            if (lists.All(l => l.Flag("isSystem"))) {
                content.Blocks.Add(new HubText(Loc.hub_lists_first(), Loc.hub_lists_first_hint()));
            }

            // Empty ones go last.
            content.Blocks.Add(new HubRows(null, lists.OrderBy(l => l.Num("itemCount") is not > 0).Select(l => {
                var slug = l.Str("slug")!;
                var name = l.Str("name") ?? slug;
                return new HubRow(
                    name,
                    string.Join("\n", new[] {
                        Join(HubFormat.Games(l.Num("itemCount")), l.Flag("isImported") ? Loc.hub_lists_imported() : null),
                        l.Str("description") is { Length: > 0 } description ? description : l.Flag("isSmart") ? Loc.hub_lists_smart() : null
                    }.Where(t => !string.IsNullOrEmpty(t))),
                    Actions: [EditList(query, slugs, slug)],
                    Open: OpenList(query, slug, name)) {
                    Mark = l.Str("kind") switch {
                        "wishlist" => new HubMark("\uEB51", 6),
                        "backlog" => new HubMark("\uE9D5", 0),
                        _ => new HubMark("\uE8FD", 2)
                    }
                };
            }).ToList(), string.Empty, HubLayout.Cards));
            return content;
        }

        private static HubAction OpenList(HubQuery query, string slug, string name) =>
            Go(query, name, name, (hub, detail, ct) => LoadListAsync(hub, detail, slug, ct), hasSearch: true);

        internal static async Task<HubContent> LoadListAsync(IGsHubClient hub, HubQuery query, string slug, CancellationToken ct) {
            var filter = query.Get("filter", "all");
            var sort = query.Get("sort", "default");
            var layout = query.Get("layout", "covers");
            var listTask = GetAsync(hub, Url(ListUrl(slug),
                ("page", Text((query.Offset / PageSize) + 1)),
                ("pageSize", Text(PageSize)),
                ("search", query.Search),
                ("filter", filter),
                ("sort", sort)), ct);
            var queueTask = PlanningAsync(hub, QueueSection, ct);
            await Task.WhenAll(listTask, queueTask);
            var list = listTask.Result.At("list");
            var isSmart = list.Flag("isSmart");
            var items = list.Items("items").ToList();
            var total = (long)(list.Num("total") ?? items.Count);
            var hasVariants = false;
            if (isSmart && list.At("sections").ValueKind == JsonValueKind.Object) {
                // A computed list comes whole, so it is narrowed down here.
                var all = list.Items("sections.not_started").Concat(list.Items("sections.in_progress")).ToList();
                hasVariants = all.Any(i => i.Num("variantCount") >= 2);
                var found = all.Where(i =>
                    (i.Str("title") ?? string.Empty).Contains(query.Search, StringComparison.CurrentCultureIgnoreCase)
                    && filter switch {
                        "unplayed" => i.Str("section") == "not_started",
                        "in_progress" => i.Str("section") == "in_progress",
                        "variants" => i.Num("variantCount") >= 2,
                        _ => true
                    });
                var sorted = (sort switch {
                    "name" => found.OrderBy(i => i.Str("title"), StringComparer.CurrentCultureIgnoreCase),
                    "playtime" => found.OrderByDescending(i => i.Num("playtimeSec") ?? 0),
                    _ => found
                }).ToList();
                total = sorted.Count;
                items = sorted.Skip(query.Offset).Take(PageSize).ToList();
            }

            var content = new HubContent { Offset = query.Offset, PageSize = PageSize, Total = total };
            content.Filters.AddRange([
                new HubFilter("filter", Loc.hub_filter_show(), filter, [
                    new("all", Loc.hub_filter_all()),
                    new("unplayed", Loc.hub_library_unplayed()),
                    isSmart ? new("in_progress", Loc.hub_status_in_progress()) : new("played", Loc.native_dashboard_games_played()),
                    .. hasVariants ? new HubOption[] { new("variants", Loc.hub_library_variants()) } : []
                ]),
                new HubFilter("sort", Loc.hub_filter_sort(), sort, [
                    new("default", Loc.hub_sort_list_order()),
                    new("name", Loc.hub_sort_name()),
                    new("playtime", Loc.hub_sort_playtime())
                ]),
                new HubFilter("layout", Loc.hub_filter_layout(), layout, [
                    new("covers", Loc.hub_layout_covers()),
                    new("list", Loc.hub_filter_list())
                ])
            ]);
            if (!isSmart) {
                content.Blocks.Add(new HubButtons([AddGames(query, slug) with { IsPrimary = true }]));
            }

            if ((isSmart ? Loc.hub_lists_smart_hint() : list.Str("description")) is { Length: > 0 } about) {
                content.Blocks.Add(new HubText(null, about));
            }

            // Only the full list in its own order has positions to change.
            var canMove = !isSmart && filter == "all" && sort == "default" && query.Search.Length == 0;
            var queued = queueTask.Result.Items("items").Select(i => i.Str("gameId")).ToHashSet();
            var isFiltered = filter != "all" || query.Search.Length > 0;
            content.Blocks.Add(new HubRows(
                null,
                items.Select((item, i) => ListRow(hub, query, slug, isSmart, item, queued, canMove && query.Offset + i > 0, canMove && query.Offset + i < total - 1)).ToList(),
                isFiltered ? Loc.hub_lists_empty() : isSmart ? Loc.hub_lists_finished() : Loc.hub_lists_nothing(),
                layout == "covers" ? HubLayout.Covers : HubLayout.List));
            return content;
        }

        private static HubRow ListRow(IGsHubClient hub, HubQuery query, string slug, bool isSmart, JsonElement item, HashSet<string?> queued, bool canMoveUp, bool canMoveDown) {
            var id = item.Str("gameId");
            var title = item.Str("title") ?? string.Empty;
            var playtime = item.Num("playtimeSec") is > 0 and var seconds ? HubFormat.Duration(seconds) : null;
            var editions = item.Num("variantCount") is >= 2 and var count ? HubFormat.Number(count) : null;

            HubAction Move(string label, string direction) =>
                Change(hub, label, GsNetPolyfills.Patch, $"{ListUrl(slug)}/items/reorder", new { gameId = item.Num("gameId"), direction });

            return new HubRow(
                title,
                Join(
                    item.Str("note"),
                    isSmart ? Status(item.Str("section")) : null,
                    editions == null ? null : Loc.hub_library_editions(editions),
                    item.Flag("isImported") ? Loc.hub_lists_imported() : null),
                playtime,
                Actions: id == null ? null : GsHubShell.Actions(
                    EditListItem(query, slug, isSmart, item, id),

                    // A smart list is computed, so a game leaves it when its status changes.
                    isSmart
                        ? Change(hub, Loc.hub_action_complete(), GsNetPolyfills.Patch, $"{ListsUrl}/backlog/{id}/complete", new { status = "completed" })
                        : Change(hub, Loc.hub_action_remove(), HttpMethod.Delete, $"{ListUrl(slug)}/items/{id}"),
                    QueueGame(hub, id, title, item.Str("slug"), queued.Contains(id)),
                    canMoveUp ? Move(Loc.hub_move_up(), "earlier") : null,
                    canMoveDown ? Move(Loc.hub_move_down(), "later") : null,
                    item.Str("igdbSlug") is { Length: > 0 } name ? GsHubShell.Browse(Loc.hub_lists_backloggd(), $"https://backloggd.com/games/{Uri.EscapeDataString(name)}/") : null),
                Open: OpenGame(query, id, title),
                IsGame: true) {
                Badges = editions == null ? [] : [new HubBadge("\uE81E", editions, Loc.hub_library_editions(editions))],
                Playtime = playtime == null ? null : HubFormat.ShortDuration(item.Num("playtimeSec")),
                Caption = item.Str("note") ?? playtime ?? string.Empty
            };
        }
    }
}
