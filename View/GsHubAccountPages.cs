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
    /// <summary>Friends and account settings.</summary>
    internal static partial class GsHubPages {
        private const int MaxParty = 4;
        private static readonly string[] AccountPrivacy = ["public", "friends_only", "private"];

        private static async Task<HubContent> LoadSocialAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var view = query.Get("view", "friends");
            var content = new HubContent {
                Filters = {
                    new HubFilter("view", Loc.hub_filter_show(), view, [
                        new("friends", Loc.hub_social_friends()),
                        new("leaderboard", Loc.hub_social_leaderboard()),
                        new("discovery", Loc.hub_social_discovery()),
                        new("coop", Loc.hub_social_coop()),
                        new("servers", Loc.hub_social_servers()),
                        new("accounts", Loc.hub_social_accounts())
                    ]) { IsTabs = true }
                }
            };
            if (view == "coop") {
                await AddCoopAsync(content, hub, query, ct);
                return content;
            }

            if (view == "friends") {
                content.Blocks.Add(new HubButtons([Change(hub, Loc.hub_social_refresh(), HttpMethod.Post, "hub/social/refresh-friends")]));
            }

            var rows = view switch {
                "leaderboard" => (await GetAsync(hub, "hub/social/leaderboard", ct)).Items("entries").Select((e, i) => new HubRow(
                    $"{i + 1}. {(e.Flag("isCurrentUser") ? Loc.hub_social_you(e.Str("displayName") ?? string.Empty) : e.Str("displayName"))}",
                    null,
                    HubFormat.Duration(e.Num("totalPlaytimeSec")),
                    e.Str("avatarUrl"))),
                "discovery" => (await GetAsync(hub, "hub/social/friend-games?view=discovery", ct)).Items("games").Select(g => new HubRow(
                    g.Str("title") ?? string.Empty,
                    string.Join(", ", g.Items("friendNames").Where(n => n.ValueKind == JsonValueKind.String).Select(n => n.GetString())),
                    g.Num("avgPlaytimeHours") is { } hours ? Loc.hub_social_average(HubFormat.Hours(hours)) : null,
                    Open: OpenGame(query, g.Str("gameId"), g.Str("title")),
                    IsGame: true)),
                "servers" => (await GetAsync(hub, "hub/social", ct)).Items("servers.items").Select(s => new HubRow(
                    s.Str("name") ?? string.Empty,
                    HubFormat.Date(s.Date("joinedAt")),
                    null,
                    s.Str("iconUrl"))),
                "accounts" => (await GetAsync(hub, "hub/social", ct)).Items("linkedAccounts.items").Select(a => new HubRow(
                    a.Str("connectionName") ?? string.Empty,
                    HubFormat.Platform(a.Str("connectionType")))),
                _ => (await GetAsync(hub, "hub/social/friend-games", ct)).Items("friends").Select(f => new HubRow(
                    f.Str("displayName") ?? string.Empty,
                    string.Join(", ", f.Items("topGames").Select(g => g.Str("title"))),
                    Loc.hub_social_shared(HubFormat.Number(f.Num("sharedGames"))),
                    f.Str("avatarUrl"),
                    Open: OpenFriend(query, f.Str("steamId"), f.Str("displayName"))))
            };
            content.Blocks.Add(new HubRows(null, rows.ToList(), Loc.hub_social_empty()));
            return content;
        }

        private static HubAction? OpenFriend(HubQuery query, string? id, string? name) =>
            id == null || string.IsNullOrEmpty(name) ? null : Go(query, name, name, async (hub, detail, ct) => {
                var shown = detail.Get("show", "shared");
                var body = await GetAsync(hub, Url("hub/social/friend-games", ("friendSteamId", id)), ct);
                return new HubContent {
                    Filters = {
                        new HubFilter("show", Loc.hub_filter_show(), shown, [
                            new("shared", Loc.hub_social_both()),
                            new("all", Loc.hub_filter_all())
                        ])
                    },
                    Blocks = {
                        new HubTiles([
                            new(Loc.native_dashboard_games(), HubFormat.Number(body.Num("total"))),
                            new(Loc.hub_social_both(), HubFormat.Number(body.Num("sharedTotal") ?? body.Num("sharedGames")))
                        ]),
                        new HubRows(null, body.Items("games").Where(g => shown == "all" || g.Flag("isShared")).Select(g => new HubRow(
                            g.Str("title") ?? string.Empty,
                            g.Num("userPlaytimeHours") is { } mine ? Loc.hub_social_your_time(HubFormat.Hours(mine)) : null,
                            g.Num("playtimeHours") is { } theirs ? HubFormat.Hours(theirs) : null,
                            Open: OpenGame(detail, g.Str("gameId"), g.Str("title")),
                            IsGame: true)).ToList(), Loc.hub_empty())
                    }
                };
            });

        /// <summary>The user selects friends; from two on, the page lists games for all of them.</summary>
        private static async Task AddCoopAsync(HubContent content, IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var party = query.Get("party").Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
            var friends = (await GetAsync(hub, "hub/social/friend-games", ct)).Items("friends")
                .Where(f => f.Str("steamId") != null)
                .Select(f => (id: f.Str("steamId")!, name: f.Str("displayName") ?? string.Empty, avatar: f.Str("avatarUrl")))
                .ToList();
            party.RemoveAll(id => friends.All(f => f.id != id));

            HubAction Toggle(string id) => new(party.Contains(id) ? Loc.hub_action_remove() : Loc.hub_add(), _ => {
                if (!party.Contains(id) && party.Count >= MaxParty) {
                    return Task.FromResult<string?>(Loc.hub_coop_full(Text(MaxParty)));
                }

                query.Set("party", string.Join(",", party.Contains(id) ? party.Where(p => p != id) : party.Append(id)));
                return Task.FromResult<string?>(null);
            });

            content.Blocks.Add(new HubText(null, Loc.hub_coop_hint(Text(MaxParty))));
            if (party.Count >= 2) {
                var plan = await GetAsync(hub, Url("hub/social/coop", ("friends", string.Join(",", party))), ct);
                content.Blocks.Add(new HubRows(Loc.hub_coop_games(HubFormat.Number(plan.Num("partySize"))), plan.Items("games").Select(g => new HubRow(
                    g.Str("title") ?? string.Empty,
                    Join(g.Flag("onlineCoop") ? Loc.hub_coop_online() : null, g.Num("maxPlayers") is { } players ? Loc.hub_coop_players(HubFormat.Number(players)) : null),
                    g.Flag("fitsParty") ? Loc.hub_coop_fits() : null,
                    Open: OpenGame(query, g.Str("gameId"), g.Str("title")),
                    IsGame: true)).ToList(), Loc.hub_coop_none()));
            }

            content.Blocks.Add(new HubRows(Loc.hub_social_friends(), friends
                .OrderByDescending(f => party.Contains(f.id))
                .Select(f => new HubRow(f.name, party.Contains(f.id) ? Loc.hub_coop_selected() : null, ImageUrl: f.avatar, Actions: [Toggle(f.id)]))
                .ToList(), Loc.hub_social_empty()));
        }

        private static async Task<HubContent> LoadAccountAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var section = query.Get("section", "accounts");
            var content = new HubContent {
                Filters = {
                    new HubFilter("section", Loc.hub_filter_show(), section, [
                        new("accounts", Loc.hub_account_connected()),
                        new("profile", Loc.hub_account_public_page()),
                        new("playing", Loc.hub_account_now_playing()),
                        new("ai", Loc.hub_account_ai()),
                        new("data", Loc.hub_account_data())
                    ]) { IsTabs = true }
                }
            };
            await (section switch {
                "profile" => AddPublicPageAsync(content, hub, ct),
                "playing" => AddNowPlayingSharingAsync(content, hub, ct),
                "ai" => AddAiAsync(content, hub, ct),
                "data" => AddDataAsync(content, hub, ct),
                _ => AddAccountsAsync(content, hub, query, ct)
            });
            return content;
        }

        private static async Task AddAccountsAsync(HubContent content, IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var accountsTask = GetAsync(hub, "/api/accounts/connected", ct);
            var missingTask = TryGetAsync(hub, "/api/accounts/missing-platforms", ct);
            await Task.WhenAll(accountsTask, missingTask);

            content.Blocks.Add(new HubRows(Loc.hub_account_connected(), accountsTask.Result.Items("connectedAccounts").Where(a => a.Str("id") != null).Select(a => {
                var name = a.Str("label") ?? a.Str("integration.display_name") ?? a.Str("name") ?? string.Empty;
                return new HubRow(
                    name,
                    Join(
                        HubFormat.Platform(a.Str("providerId")),
                        a.Str("integration.sync_status") == "error" ? Loc.hub_account_error() : null,
                        a.Date("integration.last_synced_at") is { } synced ? Loc.hub_account_synced(HubFormat.DateAndTime(synced)) : null),
                    Actions: [
                        Change(hub, Loc.hub_account_sync(), HttpMethod.Post, $"/api/accounts/{Uri.EscapeDataString(a.Str("id")!)}/sync"),
                        EditAccount(query, a, name)
                    ]) { Icon = GsPlatformIcons.Find(a.Str("providerId")) };
            }).ToList(), Loc.hub_account_none()));

            var settingsPage = GsHubShell.Browse(Loc.hub_connect(), $"{GsHubShell.Site}/dashboard/hub/settings");
            content.Blocks.Add(new HubRows(Loc.hub_account_more(), missingTask.Result.Items("missingPlatforms")
                .Where(p => p.Flag("available"))
                .Select(p => new HubRow(p.Str("name") ?? string.Empty, Actions: GsHubShell.Actions(settingsPage)) { Icon = GsPlatformIcons.Find(p.Str("id")) })
                .ToList(), Loc.hub_account_all_connected()));
            content.Blocks.Add(new HubText(null, Loc.hub_account_connect_hint()));
        }

        private static HubAction EditAccount(HubQuery query, JsonElement account, string name) => Go(query, Loc.hub_edit(), name, (hub, form, _) => {
            var url = $"/api/accounts/{Uri.EscapeDataString(account.Str("id")!)}";
            var label = new HubField(Loc.hub_account_label(), account.Str("label") ?? string.Empty) { MaxLength = 50 };
            var privacy = new HubField(Loc.hub_account_privacy(), account.Str("integration.privacy_level") ?? "private") {
                Options = AccountPrivacy.Select(p => new HubOption(p, p switch {
                    "public" => Loc.hub_privacy_public(),
                    "friends_only" => Loc.hub_privacy_friends(),
                    _ => Loc.hub_privacy_private()
                })).ToList()
            };
            return Task.FromResult(new HubContent {
                Blocks = {
                    new HubForm(null, [label, privacy], Submit(hub, Loc.hub_save(), HttpMethod.Patch, $"{url}/settings",
                        () => new { label = label.Text.Trim().Length == 0 ? null : label.Text.Trim(), privacy_level = privacy.Text }, then: form.Close)),
                    account.Flag("integration.is_primary")
                        ? new HubText(null, Loc.hub_account_primary())
                        : new HubButtons([
                            Change(hub, Loc.hub_disconnect(), HttpMethod.Delete, url, confirm: Loc.hub_disconnect_confirm(name), then: form.Close),
                            Change(hub, Loc.hub_disconnect_delete(), HttpMethod.Delete, $"{url}?deleteData=true", confirm: Loc.hub_disconnect_delete_confirm(name), then: form.Close)
                        ])
                }
            });
        });

        private static async Task AddPublicPageAsync(HubContent content, IGsHubClient hub, CancellationToken ct) {
            const string HandleUrl = "hub/handle";
            const string SectionsUrl = "hub/public-profile-sections";
            var stateTask = GetAsync(hub, HandleUrl, ct);
            var sectionsTask = TryGetAsync(hub, SectionsUrl, ct);
            await Task.WhenAll(stateTask, sectionsTask);

            var current = stateTask.Result.Str("handle");
            if (stateTask.Result.Flag("canClaim") || current != null) {
                var handle = new HubField(Loc.hub_profile_handle(), current ?? string.Empty) { MaxLength = 40 };
                content.Blocks.Add(new HubForm(Loc.hub_profile_handle_title(), [handle], new HubAction(Loc.hub_save(), async token => {
                    var response = await hub.SendAsync(HttpMethod.Put, HandleUrl, new { handle = handle.Text.Trim() }, token);
                    return response.IsSuccess ? null : response.Body.Str("code") switch {
                        "taken" => Loc.hub_profile_taken(),
                        "too_many_changes" => Loc.hub_error_rate_limited(),
                        "too_short" or "too_long" => Loc.hub_profile_length(response.Body.Str("minLength") ?? "?", response.Body.Str("maxLength") ?? "?"),
                        "invalid_characters" or "reserved" => Loc.hub_profile_invalid(),
                        _ => DescribeRefusal(response)
                    };
                }, current == null ? null : Loc.hub_profile_change_confirm(current))));
            }

            if (current != null) {
                var link = $"{GsHubShell.Site}/@{Uri.EscapeDataString(current)}";
                content.Blocks.Add(new HubButtons(GsHubShell.Actions(
                    GsHubShell.Copy(link, Loc.hub_share_copy()),
                    GsHubShell.Browse(Loc.hub_share_open(), link),
                    Change(hub, Loc.hub_profile_release(), HttpMethod.Delete, HandleUrl, confirm: Loc.hub_profile_release_confirm(current)))));
            }

            var sections = sectionsTask.Result;
            if (!sections.Flag("enabled")) {
                content.Blocks.Add(new HubText(null, Loc.hub_profile_off()));
                if (GsHubShell.Browse(Loc.hub_profile_turn_on(), $"{GsHubShell.Site}/dashboard/hub/settings") is { } open) {
                    content.Blocks.Add(new HubButtons([open]));
                }

                return;
            }

            content.Blocks.Add(new HubRows(Loc.hub_profile_sections(), new (string key, string label)[] {
                ("library", Loc.hub_tab_library()),
                ("playtime", Loc.hub_sort_playtime()),
                ("achievements", Loc.hub_tab_achievements()),
                ("sessions", Loc.native_dashboard_sessions()),
                ("nowPlaying", Loc.hub_session_active()),
                ("indexing", Loc.hub_profile_indexing())
            }.Select(s => Switch(hub, s.label, sections.Flag(s.key), SectionsUrl, on => new Dictionary<string, bool> { [s.key] = on })).ToList(), string.Empty));
        }

        private static HubRow Switch(IGsHubClient hub, string label, bool isOn, string url, Func<bool, object> body, string? detail = null) =>
            new(label, detail, OnOff(isOn), Actions: [Change(hub, isOn ? Loc.hub_turn_off() : Loc.hub_turn_on(), HttpMethod.Put, url, body(!isOn))]);

        private static async Task AddNowPlayingSharingAsync(HubContent content, IGsHubClient hub, CancellationToken ct) {
            const string SharingUrl = "hub/now-playing/sharing";
            var state = await GetAsync(hub, SharingUrl, ct);
            content.Blocks.Add(new HubRows(null, [
                Switch(hub, Loc.hub_playing_share(), state.Flag("enabled"), SharingUrl, on => new { enabled = on }, Loc.hub_playing_share_hint())
            ], string.Empty));
            if (state.Str("token") is not { Length: > 0 } token) {
                return;
            }

            var link = $"https://api.gamescrobbler.com/api/v1/public/now-playing/{Uri.EscapeDataString(token)}";
            content.Blocks.Add(new HubButtons([
                GsHubShell.Copy($"{link}.png", Loc.hub_playing_copy_image()),
                GsHubShell.Copy($"[![Game Scrobbler]({link}.svg)]({GsHubShell.Site})", Loc.hub_playing_copy_markdown()),
                Change(hub, Loc.hub_playing_rotate(), HttpMethod.Post, $"{SharingUrl}/rotate", confirm: Loc.hub_playing_rotate_confirm())
            ]));
        }

        private static async Task AddAiAsync(HubContent content, IGsHubClient hub, CancellationToken ct) {
            var hasConsent = (await GetAsync(hub, GsHubClient.AiConsentPath, ct)).Flag("hasConsent");
            content.Blocks.Add(new HubText(null, hasConsent ? Loc.hub_consent_given() : Loc.hub_consent_not_given()));
            content.Blocks.Add(ConsentText());
            content.Blocks.Add(ConsentButton(hub, hasConsent));
        }

        private static async Task AddDataAsync(HubContent content, IGsHubClient hub, CancellationToken ct) {
            const string SteamUrl = "hub/steam-wishlist-history";
            const string GogUrl = "hub/gog-wishlist-history";
            var steamTask = hub.SendAsync(HttpMethod.Get, SteamUrl, null, ct);
            var gogTask = hub.SendAsync(HttpMethod.Get, GogUrl, null, ct);
            await Task.WhenAll(steamTask, gogTask);
            AddRows(content, Loc.hub_data_wishlist(), new[] { (name: "Steam", url: SteamUrl, response: steamTask.Result), (name: "GOG", url: GogUrl, response: gogTask.Result) }
                .Where(s => s.response.IsSuccess)
                .Select(s => Switch(hub, s.name, s.response.Body.Flag("enabled"), s.url, on => new { enabled = on }, Loc.hub_data_wishlist_hint())));
            content.Blocks.Add(new HubText(Loc.hub_data_export(), Loc.hub_data_export_hint()));
            content.Blocks.Add(new HubButtons([
                GsHubShell.Save(hub, Loc.hub_data_export_save(), () => "/api/accounts/export", "game-scrobbler-data.json")
            ]));
            content.Blocks.Add(new HubText(null, Loc.hub_data_delete_hint()));
        }
    }
}
