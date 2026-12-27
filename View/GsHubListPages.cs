using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using Playnite;

namespace GsPlugin.View {
    /// <summary>Everything that edits or fills a list.</summary>
    internal static partial class GsHubPages {
        private const string ListsUrl = "hub/lists";
        private const string ImportUrl = "hub/lists/integrations";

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

                        form.Close();
                        if (response.Body.Str("list.slug") is { } slug) {
                            query.Set("list", slug);
                        }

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
                content.Blocks.Add(new HubForm(null, [name, description], Submit(hub, Loc.hub_save(), HttpMethod.Patch, ListUrl(slug),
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
                return Change(hub, label, HttpMethod.Patch, $"{ListsUrl}/reorder", new { orderedSlugs = ordered }, then: form.Close);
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
                            : null)).ToList(), Loc.hub_lists_not_found())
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
                    .Select(s => Change(hub, Status(s), HttpMethod.Patch, $"{ListsUrl}/backlog/{id}/complete", new { status = s }, then: form.Close))
                    .ToList()));
                return Task.FromResult(content);
            }

            var note = new HubField(Loc.hub_lists_note(), item.Str("note") ?? string.Empty) { MaxLength = 280, IsMultiline = true };
            content.Blocks.Add(new HubForm(null, [note], Submit(hub, Loc.hub_save(), HttpMethod.Patch, $"{url}/note",
                () => new { note = note.Text.Trim().Length == 0 ? null : note.Text.Trim() }, then: form.Close)));
            var gameId = long.Parse(id, CultureInfo.InvariantCulture);
            content.Blocks.Add(new HubButtons([
                Change(hub, Loc.hub_move_up(), HttpMethod.Patch, $"{ListUrl(slug)}/items/reorder", new { gameId, direction = "earlier" }, then: form.Close),
                Change(hub, Loc.hub_move_down(), HttpMethod.Patch, $"{ListUrl(slug)}/items/reorder", new { gameId, direction = "later" }, then: form.Close)
            ]));
            return Task.FromResult(content);
        });

        private static async Task<HubContent> LoadImportAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var steamTask = TryGetAsync(hub, $"{ImportUrl}/steam/accounts", ct);
            var gogTask = TryGetAsync(hub, $"{ImportUrl}/gog/accounts", ct);
            var retroTask = TryGetAsync(hub, $"{ImportUrl}/retroachievements/status", ct);
            var speedrunTask = TryGetAsync(hub, $"{ImportUrl}/speedrun/status", ct);
            await Task.WhenAll(steamTask, gogTask, retroTask, speedrunTask);

            IEnumerable<HubRow> Wishlists(JsonElement body, string provider) => body.Items("data.accounts")
                .Where(a => a.Str("id") != null)
                .Select(a => new HubRow(Loc.hub_import_wishlist(HubFormat.Platform(provider)), a.Str("name"), Actions: [
                    PreviewImport(hub, query, _ => Task.FromResult<(object?, string?)>((new { provider, accountId = a.Str("id") }, null)))
                ]));

            var format = new HubField(Loc.hub_import_format(), "generic") {
                Options = [
                    new("generic", Loc.hub_import_generic()),
                    new("grouvee", "Grouvee"),
                    new("backloggery", "Backloggery"),
                    new("infinite_backlog", "Infinite Backlog")
                ]
            };
            var content = new HubContent {
                Blocks = {
                    new HubRows(Loc.hub_import_wishlists(), Wishlists(steamTask.Result, "steam").Concat(Wishlists(gogTask.Result, "gog")).ToList(), Loc.hub_import_no_accounts()),
                    new HubForm(Loc.hub_import_file(), [format], PreviewImport(hub, query, async token => {
                        if (GsHubShell.AskOpenPath() is not { } path) {
                            return (null, Loc.hub_import_no_file());
                        }

                        try {
                            return new FileInfo(path).Length is 0 or > GsHubShell.MaxImportBytes
                                ? (null, Loc.hub_import_too_large())
                                : (new { provider = "file", format = format.Text, content = await File.ReadAllTextAsync(path, token) }, null);
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                            GsLogger.Warn($"Could not read an import file: {ex.Message}");
                            return (null, Loc.hub_import_unreadable());
                        }
                    }) with { Label = Loc.hub_import_choose() })
                }
            };
            AddService(content, hub, query, "retroachievements", "RetroAchievements", Data(retroTask.Result), needsKey: true);
            AddService(content, hub, query, "speedrun", "Speedrun.com", Data(speedrunTask.Result), needsKey: false);
            return content;
        }

        private static HubAction PreviewImport(IGsHubClient hub, HubQuery query, Func<CancellationToken, Task<(object? body, string? error)>> read) => new(Loc.hub_import_preview(), async ct => {
            var (body, error) = await read(ct);
            if (body == null) {
                return error;
            }

            var response = await hub.SendAsync(HttpMethod.Post, $"{ImportUrl}/import/preview", body, ct);
            var preview = Data(response.Body);
            if (!response.IsSuccess || preview.Str("previewId") is not { } previewId) {
                return response.IsSuccess ? Loc.hub_error_change_failed() : DescribeRefusal(response);
            }

            query.Open(Loc.hub_import_preview(), (_, detail, _) => {
                var lists = preview.Items("lists").ToList();
                var content = new HubContent {
                    Blocks = {
                        new HubButtons([Change(hub, Loc.hub_import_apply(), HttpMethod.Post, $"{ImportUrl}/import/apply", new { previewId }, then: () => {
                            detail.Close();
                            query.Close();
                        })]),
                        new HubText(null, Loc.hub_import_apply_hint())
                    }
                };
                foreach (var list in lists) {
                    content.Blocks.Add(new HubRows(
                        $"{list.Str("name")}: {Loc.hub_import_matched(HubFormat.Number(list.Num("matched")), HubFormat.Number(list.Items("items").Count()))}",
                        list.Items("items").Take(200).Select(i => new HubRow(i.Str("title") ?? string.Empty, Value: i.Str("status") == "matched" ? Loc.hub_import_found() : Loc.hub_import_not_found())).ToList(),
                        Loc.hub_empty()));
                }

                return Task.FromResult(content);
            });
            return null;
        });

        /// <summary>A service that is connected with a user name, and a key where it needs one.</summary>
        private static void AddService(HubContent content, IGsHubClient hub, HubQuery query, string id, string name, JsonElement status, bool needsKey) {
            if (!status.Flag("configured")) {
                return;
            }

            var url = $"{ImportUrl}/{id}";
            if (!status.Flag("connected")) {
                var user = new HubField(Loc.hub_import_username()) { MaxLength = 64 };
                var key = new HubField(Loc.hub_import_key()) { MaxLength = 128, IsSecret = true };
                content.Blocks.Add(new HubForm(name, needsKey ? [user, key] : [user], Submit(hub, Loc.hub_connect(), HttpMethod.Post, $"{url}/connect",
                    () => needsKey ? new { username = user.Text.Trim(), apiKey = key.Text.Trim() } : new { username = user.Text.Trim() })));
                return;
            }

            var preview = new HubAction(Loc.hub_import_preview(), async ct => {
                var response = await hub.SendAsync(HttpMethod.Post, $"{url}/sync/preview", new { }, ct);
                var body = Data(response.Body);
                if (!response.IsSuccess || body.Str("previewId") is not { } previewId) {
                    return response.IsSuccess ? Loc.hub_error_change_failed() : DescribeRefusal(response);
                }

                query.Open(name, (_, detail, _) => Task.FromResult(new HubContent {
                    Blocks = {
                        new HubTiles([
                            new(Loc.hub_import_new(), HubFormat.Number(body.Num("additions"))),
                            new(Loc.hub_import_present(), HubFormat.Number(body.Num("alreadyPresent"))),
                            new(Loc.hub_import_not_found(), HubFormat.Number((body.Num("unmapped") ?? 0) + (body.Num("ambiguous") ?? 0)))
                        ]),
                        new HubButtons([Change(hub, Loc.hub_import_apply(), HttpMethod.Post, $"{url}/sync/apply", new { previewId }, then: detail.Close)])
                    }
                }));
                return null;
            });
            content.Blocks.Add(new HubRows(name, [new HubRow(
                status.Str("username") ?? name,
                status.Date("lastSyncedAt") is { } synced ? Loc.hub_account_synced(HubFormat.DateAndTime(synced)) : null,
                Actions: [preview, Change(hub, Loc.hub_disconnect(), HttpMethod.Post, $"{url}/disconnect", new { }, Loc.hub_disconnect_confirm(name))])], string.Empty));
        }
    }
}
