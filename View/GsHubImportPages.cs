#nullable enable annotations
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;

namespace GsPlugin.View {
    /// <summary>
    /// Fills lists from other services and files. Nothing is changed before the user has seen a
    /// preview.
    /// </summary>
    internal static partial class GsHubPages {
        private const string ImportUrl = "hub/lists/integrations";
        private const string NewListTarget = "+";
        private const int PreviewRows = 200;

        /// <summary>Signing in to another service needs the browser, where the user already is signed in.</summary>
        private const string ImportPage = GsHubShell.Site + "/dashboard/hub/lists#integrations";

        private static readonly (string id, string name)[] DailyServices = [
            ("steam", "Steam"), ("gog", "GOG"), ("itad", "IsThereAnyDeal"), ("itchio", "itch.io"), ("retroachievements", "RetroAchievements")
        ];

        internal static async Task<HubContent> LoadImportAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            Task<JsonElement> Read(string path) => TryGetAsync(hub, $"{ImportUrl}/{path}", ct);
            var steamTask = Read("steam/accounts");
            var gogTask = Read("gog/accounts");
            var itadTask = Read("itad/status");
            var itchTask = Read("itchio/status");
            var retroTask = Read("retroachievements/status");
            var speedrunTask = Read("speedrun/status");
            var dailyTask = Read("automation");
            var listsTask = TryGetAsync(hub, ListsUrl, ct);
            await Task.WhenAll(steamTask, gogTask, itadTask, itchTask, retroTask, speedrunTask, dailyTask, listsTask);
            var lists = OwnLists(listsTask.Result).ToList();

            IEnumerable<HubRow> Wishlists(JsonElement body, string provider) => body.Items("data.accounts")
                .Where(a => a.Str("id") != null)
                .Select(a => new HubRow(Loc.hub_import_wishlist(HubFormat.Platform(provider)), a.Str("name"), Actions: [
                    PreviewImport(hub, query, lists, _ => Task.FromResult<(object?, string?)>((new { provider, accountId = a.Str("id") }, null)))
                ]) { Icon = GsPlatformIcons.Find(provider) });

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
                    new HubText(null, Loc.hub_import_hint()),
                    new HubRows(Loc.hub_import_wishlists(), Wishlists(steamTask.Result, "steam").Concat(Wishlists(gogTask.Result, "gog")).ToList(), Loc.hub_import_no_accounts()),
                    new HubForm(Loc.hub_import_file(), [format], PreviewImport(hub, query, lists, async token => {
                        if (GsHubShell.AskOpenPath() is not { } path) {
                            return (null, Loc.hub_import_no_file());
                        }

                        try {
                            return new FileInfo(path).Length is 0 or > GsHubShell.MaxImportBytes
                                ? (null, Loc.hub_import_too_large())
                                : (new { provider = "file", format = format.Text, content = await Task.Run(() => File.ReadAllText(path), token) }, null);
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                            GsLogger.Warn($"Could not read an import file: {ex.Message}");
                            return (null, Loc.hub_import_unreadable());
                        }
                    }) with { Label = Loc.hub_import_choose() })
                }
            };

            var target = new HubOption(string.Empty, Loc.hub_import_linked_list());
            HubField Target() => new(Loc.hub_filter_list()) { Options = [target, .. lists] };
            AddService(content, hub, query, "itad", "IsThereAnyDeal", Data(itadTask.Result), Loc.hub_import_itad(), null, [
                Target(),
                Choice(Loc.hub_import_pull_removals()),
                Choice(Loc.hub_import_push_removals())
            ], fields => SyncBody(fields[0], ("applyRemoteRemovals", fields[1].Text == On), ("pushLocalRemovals", fields[2].Text == On)));
            AddService(content, hub, query, "itchio", "itch.io", Data(itchTask.Result), Loc.hub_import_itchio(), null,
                [Target()], fields => SyncBody(fields[0]));
            AddService(content, hub, query, "retroachievements", "RetroAchievements", Data(retroTask.Result), Loc.hub_import_retro(), [User(), Key()], [
                Target(),
                new HubField(Loc.hub_import_games(), "all") {
                    Options = [new("all", Loc.hub_import_all_played()), new("beaten", Loc.hub_import_beaten()), new("mastered", Loc.hub_import_mastered())]
                }
            ], fields => SyncBody(fields[0], ("filter", fields[1].Text)));
            AddService(content, hub, query, "speedrun", "Speedrun.com", Data(speedrunTask.Result), Loc.hub_import_speedrun(), [User()],
                [Target()], fields => SyncBody(fields[0]));

            var daily = Data(dailyTask.Result);
            if (daily.Items("schedules").Any() || daily.ValueKind == JsonValueKind.Object) {
                var accounts = new Dictionary<string, List<HubOption>> {
                    ["steam"] = Accounts(steamTask.Result),
                    ["gog"] = Accounts(gogTask.Result)
                };
                bool IsConnected(string id) => id switch {
                    "steam" or "gog" => accounts[id].Count > 0,
                    "itad" => Data(itadTask.Result).Flag("connected"),
                    "itchio" => Data(itchTask.Result).Flag("connected"),
                    _ => Data(retroTask.Result).Flag("connected")
                };
                content.Blocks.Add(new HubRows(Loc.hub_import_daily(), DailyServices.Select(s => {
                    var saved = daily.Items("schedules").FirstOrDefault(x => x.Str("provider") == s.id);
                    var isOn = saved.Flag("enabled");

                    // One that is on can be turned off without its service.
                    return !IsConnected(s.id) && !isOn ? null : new HubRow(
                        s.name,
                        !isOn ? Loc.hub_import_daily_hint() : Join(
                            lists.FirstOrDefault(l => l.Value == saved.Str("listSlug"))?.Label,
                            saved.Date("lastRunAt") is { } last ? Loc.hub_account_synced(HubFormat.DateAndTime(last)) : null,
                            saved.Str("lastError") is { Length: > 0 } ? Loc.hub_import_daily_failed() : null),
                        OnOff(isOn),
                        Actions: isOn
                            ? [Change(hub, Loc.hub_turn_off(), HttpMethod.Put, $"{ImportUrl}/automation/{s.id}", new { enabled = false })]
                            : [TurnOnDaily(query, s.id, s.name, lists, accounts.GetValueOrDefault(s.id))]);
                }).OfType<HubRow>().ToList(), Loc.hub_import_daily_none()));
            }

            return content;
        }

        private const string On = "on";

        private static HubField Choice(string label) => new(label, "off") { Options = [new("off", Loc.hub_off()), new(On, Loc.hub_on())] };

        private static HubField User() => new(Loc.hub_import_username()) { MaxLength = 64 };

        private static HubField Key() => new(Loc.hub_import_key()) { MaxLength = 128, IsSecret = true };

        /// <summary>Without a list, the server uses the one the service is linked to.</summary>
        private static Dictionary<string, object> SyncBody(HubField list, params (string key, object value)[] options) {
            var body = options.ToDictionary(o => o.key, o => o.value);
            if (list.Text.Length > 0) {
                body["listSlug"] = list.Text;
            }

            return body;
        }

        private static List<HubOption> Accounts(JsonElement body) =>
            body.Items("data.accounts").Where(a => a.Str("id") != null).Select(a => new HubOption(a.Str("id")!, a.Str("name") ?? a.Str("id")!)).ToList();

        private static HubAction TurnOnDaily(HubQuery query, string id, string name, IReadOnlyList<HubOption> lists, IReadOnlyList<HubOption>? accounts) =>
            Go(query, Loc.hub_turn_on(), name, (hub, form, _) => {
                var list = new HubField(Loc.hub_filter_list(), lists.Count > 0 ? lists[0].Value : string.Empty) { Options = lists };
                var account = accounts == null ? null : new HubField(Loc.hub_import_account(), accounts.Count > 0 ? accounts[0].Value : string.Empty) { Options = accounts };
                return Task.FromResult(new HubContent {
                    Blocks = {
                        new HubText(null, Loc.hub_import_daily_about()),
                        new HubForm(null, account == null ? [list] : [list, account], Submit(hub, Loc.hub_turn_on(), HttpMethod.Put, $"{ImportUrl}/automation/{id}",
                            () => account == null
                                ? new { enabled = true, listSlug = list.Text }
                                : new { enabled = true, listSlug = list.Text, accountId = account.Text }, then: form.Close))
                    }
                });
            });

        private static HubAction PreviewImport(IGsHubClient hub, HubQuery query, IReadOnlyList<HubOption> lists, Func<CancellationToken, Task<(object? body, string? error)>> read) => new(Loc.hub_import_preview(), async ct => {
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
                var found = preview.Items("lists").ToList();

                // The server picks the wishlist for a target without a list or name.
                var targets = found.Select(l => (
                    key: l.Str("key") ?? string.Empty,
                    name: l.Str("name") ?? string.Empty,
                    field: new HubField(Loc.hub_import_target(l.Str("name") ?? string.Empty)) {
                        Options = [new(string.Empty, Loc.hub_import_default()), new(NewListTarget, Loc.hub_import_new_list()), .. lists]
                    })).ToList();
                var content = new HubContent {
                    Blocks = {
                        new HubText(null, Loc.hub_import_apply_hint()),
                        new HubForm(null, targets.Select(t => t.field).ToList(), new HubAction(Loc.hub_import_apply(), async token => {
                            var applied = await hub.SendAsync(HttpMethod.Post, $"{ImportUrl}/import/apply", new {
                                previewId,
                                targets = targets.Select(t => t.field.Text switch {
                                    "" => (object)new { t.key },
                                    NewListTarget => new { t.key, t.name },
                                    var slug => new { t.key, slug }
                                }).ToArray()
                            }, token);
                            return ShowResult(applied, detail, query);
                        }))
                    }
                };
                foreach (var list in found) {
                    content.Blocks.Add(new HubRows(
                        $"{list.Str("name")}: {Loc.hub_import_matched(HubFormat.Number(list.Num("matched")), HubFormat.Number(list.Items("items").Count()))}",
                        list.Items("items").Take(PreviewRows).Select(i => new HubRow(i.Str("title") ?? string.Empty, Value: i.Str("status") switch {
                            "matched" => Loc.hub_import_found(),
                            "ambiguous" => Loc.hub_import_ambiguous(),
                            _ => Loc.hub_import_not_found()
                        })).ToList(),
                        Loc.hub_empty()));
                }

                return Task.FromResult(content);
            });
            return null;
        });

        /// <summary>Says what an import changed, on the page it was started from.</summary>
        private static string? ShowResult(HubResponse response, HubQuery preview, HubQuery start) {
            if (!response.IsSuccess) {
                return response.Status is 404 or 409 or 410 ? Loc.hub_import_expired() : DescribeRefusal(response);
            }

            var body = Data(response.Body);
            preview.Close();
            start.Open(Loc.hub_import_done(), (_, _, _) => Task.FromResult(new HubContent {
                Blocks = {
                    new HubTiles([.. new[] {
                        (Loc.hub_import_added(), body.Num("added") ?? body.Num("pulled")),
                        (Loc.hub_import_pushed(), body.Num("pushed")),
                        (Loc.hub_import_removed(), body.Num("removedLocal")),
                        (Loc.hub_import_removed_there(), body.Num("removedRemote")),
                        (Loc.hub_import_present(), body.Num("alreadyPresent")),
                        (Loc.hub_import_not_found(), (body.Num("unmapped") ?? 0) + (body.Num("ambiguous") ?? 0) + (body.Num("invalid") ?? 0))
                    }.Where(t => t.Item2 != null).Select(t => new HubTile(t.Item1, HubFormat.Number(t.Item2)))])
                }
            }));
            return null;
        }

        /// <param name="connect">What to enter to connect it. Null for one that is connected on its own website.</param>
        /// <param name="options">What to choose for a sync, which <paramref name="body"/> turns into the request.</param>
        private static void AddService(HubContent content, IGsHubClient hub, HubQuery query, string id, string name, JsonElement status, string about,
            IReadOnlyList<HubField>? connect, IReadOnlyList<HubField> options, Func<IReadOnlyList<HubField>, object> body) {
            if (!status.Flag("configured")) {
                return;
            }

            var url = $"{ImportUrl}/{id}";
            if (!status.Flag("connected")) {
                content.Blocks.Add(connect == null
                    ? new HubRows(name, [new HubRow(Loc.hub_not_connected(), about, Actions: GsHubShell.Actions(GsHubShell.Browse(Loc.hub_connect_browser(), ImportPage)))], string.Empty)
                    : new HubForm(name, connect, Submit(hub, Loc.hub_connect(), HttpMethod.Post, $"{url}/connect",
                        () => connect.Count > 1 ? new { username = connect[0].Text.Trim(), apiKey = connect[1].Text.Trim() } : new { username = connect[0].Text.Trim() })));
                return;
            }

            content.Blocks.Add(new HubRows(name, [new HubRow(
                status.Str("username") ?? Loc.hub_connected(),
                Join(about, status.Date("lastSyncedAt") is { } synced ? Loc.hub_account_synced(HubFormat.DateAndTime(synced)) : null),
                Actions: [Change(hub, Loc.hub_disconnect(), HttpMethod.Post, $"{url}/disconnect", new { }, Loc.hub_import_disconnect(name))])], string.Empty));
            content.Blocks.Add(new HubForm(null, options, new HubAction(Loc.hub_import_preview(), async ct => {
                var response = await hub.SendAsync(HttpMethod.Post, $"{url}/sync/preview", body(options), ct);
                var preview = Data(response.Body);
                if (!response.IsSuccess || preview.Str("previewId") is not { } previewId) {
                    return response.IsSuccess ? Loc.hub_error_change_failed() : DescribeRefusal(response);
                }

                query.Open(name, (_, detail, _) => Task.FromResult(new HubContent {
                    Blocks = {
                        new HubText(null, Loc.hub_import_apply_hint()),
                        new HubTiles([.. new[] {
                            (Loc.hub_import_new(), preview.Num("additions") ?? preview.Num("pullAdditions")),
                            (Loc.hub_import_to_push(), preview.Num("pushAdditions")),
                            (Loc.hub_import_to_remove(), preview.Num("pullRemovals")),
                            (Loc.hub_import_to_remove_there(), preview.Num("pushRemovals")),
                            (Loc.hub_import_present(), preview.Num("alreadyPresent")),
                            (Loc.hub_import_not_found(), (preview.Num("unmapped") ?? 0) + (preview.Num("ambiguous") ?? 0))
                        }.Where(t => t.Item2 != null).Select(t => new HubTile(t.Item1, HubFormat.Number(t.Item2)))]),
                        new HubButtons([new HubAction(Loc.hub_import_apply(), async token =>
                            ShowResult(await hub.SendAsync(HttpMethod.Post, $"{url}/sync/apply", new { previewId }, token), detail, query)) { IsPrimary = true }])
                    }
                }));
                return null;
            })));
        }
    }
}
