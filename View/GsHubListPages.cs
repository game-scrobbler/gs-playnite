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
    /// <summary>Everything that edits or fills a list.</summary>
    internal static partial class GsHubPages {
        internal const string ListsUrl = "hub/lists";

        private static string ListUrl(string slug) => $"{ListsUrl}/{Uri.EscapeDataString(slug)}";

        private static HubAction NewList(HubQuery query) => Go(query, Loc.hub_lists_new(), Loc.hub_lists_new(), (hub, form, _) => {
            var name = new HubField(Loc.hub_sort_name()) { MaxLength = 120 };
            var description = new HubField(Loc.hub_lists_description()) { MaxLength = 2000, IsMultiline = true };
            return Task.FromResult(new HubContent {
                Blocks = {
                    new HubForm(null, [name, description], new HubAction(Loc.hub_create(), async token => {
                        if (name.Text.Trim().Length == 0) {
                            return Loc.hub_lists_name_missing();
                        }

                        var response = await hub.SendAsync(HttpMethod.Post, ListsUrl, new { name = name.Text.Trim(), description = description.Text.Trim() }, token);
                        if (!response.IsSuccess) {
                            return DescribeRefusal(response);
                        }

                        form.Close(response.Body.Str("list.slug") is { } slug ? OpenList(query, slug, name.Text.Trim()) : null);
                        return null;
                    }))
                }
            });
        });

        private static HubAction EditList(HubQuery query, IReadOnlyList<string> slugs, string slug) => Go(query, Loc.hub_lists_edit(), Loc.hub_lists_edit(), async (hub, form, ct) => {
            var list = (await GetAsync(hub, Url(ListUrl(slug), ("page", "1"), ("pageSize", "1")), ct)).At("list");
            var content = new HubContent();
            if (!list.Flag("isSystem")) {
                var name = new HubField(Loc.hub_sort_name(), list.Str("name") ?? string.Empty) { MaxLength = 120 };
                var description = new HubField(Loc.hub_lists_description(), list.Str("description") ?? string.Empty) { MaxLength = 2000, IsMultiline = true };
                content.Blocks.Add(new HubForm(null, [name, description], Submit(hub, Loc.hub_save(), GsNetPolyfills.Patch, ListUrl(slug),
                    () => new { name = name.Text.Trim(), description = description.Text.Trim() }, then: form.Close)));
            }

            var position = slugs.ToList().IndexOf(slug);
            HubAction? Move(string label, int target) {
                if (position < 0 || target < 0 || target >= slugs.Count) {
                    return null;
                }

                var ordered = slugs.ToList();
                ordered.RemoveAt(position);
                ordered.Insert(target, slug);
                return Change(hub, label, GsNetPolyfills.Patch, $"{ListsUrl}/reorder", new { orderedSlugs = ordered }, then: form.Close);
            }

            content.Blocks.Add(new HubButtons(GsHubShell.Actions(
                Move(Loc.hub_move_up(), position - 1),
                Move(Loc.hub_move_down(), position + 1),
                list.Flag("isSystem") ? null : Change(hub, Loc.hub_delete(), HttpMethod.Delete, ListUrl(slug), confirm: Loc.hub_lists_delete_confirm(list.Str("name") ?? slug), then: form.Close))));
            return content;
        });

        private static HubAction AddGames(HubQuery query, string slug) => Go(query, Loc.hub_lists_add_game(), Loc.hub_lists_add_game(), async (hub, search, ct) => {
            if (search.Search.Length < 2) {
                return new HubContent { Blocks = { new HubText(null, Loc.hub_lists_search_hint()) } };
            }

            var found = await GetAsync(hub, Url("/api/games/search", ("q", search.Search), ("limit", "20")), ct);
            return new HubContent {
                Blocks = {
                    new HubRows(null, found.Items("suggestions").Select(g => new HubRow(
                        g.Str("title") ?? string.Empty,
                        g.Str("releaseYear"),
                        Actions: long.TryParse(g.Str("id"), NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                            ? [Change(hub, Loc.hub_add(), HttpMethod.Post, $"{ListUrl(slug)}/items", new { gameIds = new[] { id } }) with { Done = Loc.hub_lists_added(g.Str("title") ?? string.Empty) }]
                            : null,
                        Open: OpenGame(search, g.Str("id"), g.Str("title")),
                        IsGame: true)).ToList(), Loc.hub_lists_not_found())
                }
            };
        }, hasSearch: true);

        /// <summary>A game's note and place in a list, or its status in a computed one.</summary>
        private static HubAction EditListItem(HubQuery query, string slug, bool isSmart, JsonElement item, string id) => Go(query, Loc.hub_edit(), item.Str("title") ?? Loc.hub_edit(), (hub, form, _) => {
            var url = $"{ListUrl(slug)}/items/{id}";
            var content = new HubContent();
            if (isSmart) {
                content.Blocks.Add(new HubText(null, Loc.hub_lists_finish_hint()));
                content.Blocks.Add(new HubButtons(new[] { "beaten", "completed", "dropped" }
                    .Select(s => Change(hub, Status(s), GsNetPolyfills.Patch, $"{ListsUrl}/backlog/{id}/complete", new { status = s }, then: form.Close))
                    .ToList()));
                return Task.FromResult(content);
            }

            var note = new HubField(Loc.hub_lists_note(), item.Str("note") ?? string.Empty) { MaxLength = 280, IsMultiline = true };
            content.Blocks.Add(new HubForm(null, [note], Submit(hub, Loc.hub_save(), GsNetPolyfills.Patch, $"{url}/note",
                () => new { note = note.Text.Trim().Length == 0 ? null : note.Text.Trim() }, then: form.Close)));
            return Task.FromResult(content);
        });
    }
}
