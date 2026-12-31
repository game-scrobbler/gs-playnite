#nullable enable annotations
using System;
using System.Collections.Generic;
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
    /// <summary>Friends, what they play, co-op plans and Discord.</summary>
    internal static partial class GsHubPages {
        private const string SocialUrl = "hub/social";
        private const string FriendGamesUrl = "hub/social/friend-games";
        private const string ShortlistSection = "coop-shortlists";
        private const int MinParty = 2;
        private const int MaxParty = 4;
        private const int MaxShortlists = 10;
        private const int MaxShortlistGames = 100;

        private sealed record Friend(string? SteamId, string Name, string? Avatar, string? Platform, DateTimeOffset? Since, double? Shared, double? Games, string TopGames);

        private static async Task<HubContent> LoadSocialAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var view = query.Get("view", "friends");
            var content = view switch {
                "discovery" => await LoadDiscoveryAsync(hub, query, ct),
                "leaderboard" => await LoadLeaderboardAsync(hub, query, ct),
                "coop" => await LoadCoopAsync(hub, query, ct),
                "servers" => await LoadServersAsync(hub, query, ct),
                "accounts" => await LoadConnectionsAsync(hub, query, ct),
                _ => await LoadFriendsAsync(hub, query, ct)
            };
            content.Filters.Insert(0, new HubFilter("view", Loc.hub_filter_show(), view, [
                new("friends", Loc.hub_social_friends()),
                new("discovery", Loc.hub_social_discovery()),
                new("leaderboard", Loc.hub_social_leaderboard()),
                new("coop", Loc.hub_social_coop()),
                new("servers", Loc.hub_social_servers()),
                new("accounts", Loc.hub_social_accounts())
            ]) { IsTabs = true });
            return content;
        }

        private static bool Matches(string? text, HubQuery query) =>
            (text ?? string.Empty).Contains(query.Search, StringComparison.CurrentCultureIgnoreCase);

        /// <summary>For a view that is empty until an account is connected, which happens in the browser.</summary>
        private static HubStart ConnectFirst(string glyph, string title, string text, params HubAction[] others) =>
            GsDataManager.IsAccountLinked
                ? new(glyph, title, text, GsHubShell.Actions([GsHubShell.Settings(Loc.hub_connect(), "accounts") is { } connect ? connect with { IsPrimary = true } : null, .. others]))
                : new(glyph, title, Loc.hub_link_first(), [GsHubShell.Link()]);

        /// <summary>One page of a list that arrives whole.</summary>
        private static HubContent PageOf<T>(IReadOnlyList<T> all, HubQuery query, out IReadOnlyList<T> page, string? searchLabel = null) {
            page = all.Skip(query.Offset).Take(PageSize).ToList();
            return new HubContent { Offset = query.Offset, PageSize = PageSize, Total = all.Count, SearchLabel = searchLabel };
        }

        /// <summary>The friends list says since when, the shared libraries what they play. Neither has everyone.</summary>
        private static List<Friend> Friends(JsonElement social, JsonElement libraries) {
            var left = libraries.Items("friends").ToList();
            var friends = new List<Friend>();
            foreach (var item in social.Items("friends.items")) {
                var id = item.Str("platformId");
                var index = left.FindIndex(l => id != null && l.Str("steamId") == id);
                var library = index < 0 ? default : left[index];
                if (index >= 0) {
                    left.RemoveAt(index);
                }

                friends.Add(ToFriend(library, item.Str("displayName"), item.Str("avatarUrl"), item.Str("platform"), item.Date("friendSince")));
            }

            friends.AddRange(left.Select(l => ToFriend(l, null, null, "steam", null)));
            return friends.Where(f => f.Name.Length > 0).ToList();
        }

        private static Friend ToFriend(JsonElement library, string? name, string? avatar, string? platform, DateTimeOffset? since) => new(
            library.Str("steamId"),
            name ?? library.Str("displayName") ?? string.Empty,
            avatar ?? library.Str("avatarUrl"),
            platform,
            since,
            library.Num("sharedGames"),
            library.Num("totalGames"),
            string.Join(", ", library.Items("topGames").Select(g => g.Str("title")).Where(t => !string.IsNullOrEmpty(t))));

        private static async Task<HubContent> LoadFriendsAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var sort = query.Get("sort", "shared");
            var socialTask = GetAsync(hub, SocialUrl, ct);
            var librariesTask = TryGetAsync(hub, FriendGamesUrl, ct);
            var pageTask = TryGetAsync(hub, "hub/handle", ct);
            await Task.WhenAll(socialTask, librariesTask, pageTask);
            var social = socialTask.Result;
            var all = Friends(social, librariesTask.Result);
            var closest = all.Where(f => f is { SteamId: not null, Shared: > 0 }).OrderByDescending(f => f.Shared).Take(3).ToList();
            var found = (sort switch {
                "name" => all.OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase),
                "since" => all.OrderBy(f => f.Since ?? DateTimeOffset.MaxValue),
                _ => all.OrderByDescending(f => f.Shared ?? -1)
            }).Where(f => Matches(f.Name, query)).ToList();

            var refresh = Change(hub, Loc.hub_social_refresh(), HttpMethod.Post, "hub/social/refresh-friends");
            if (all.Count == 0 && social.Str("friendsError") == null) {
                return new HubContent { HidesSearch = true, Blocks = { ConnectFirst("\uE716", Loc.hub_social_friends(), Loc.hub_social_empty(), refresh) } };
            }

            var content = PageOf(found, query, out var page, Loc.hub_search_name());
            content.Filters.Add(new HubFilter("sort", Loc.hub_filter_sort(), sort, [
                new("shared", Loc.hub_social_both()),
                new("name", Loc.hub_sort_name()),
                new("since", Loc.hub_social_longest())
            ]));

            var handle = pageTask.Result.Str("handle");
            content.Blocks.Add(new HubButtons(GsHubShell.Actions(
                refresh,
                closest.Count == 0 ? null : new HubAction(Loc.hub_social_suggest(), _ => {
                    query.Set("view", "coop", "friends");
                    query.Set("shortlist", string.Empty);
                    query.Set("party", string.Join(",", closest.Select(f => f.SteamId)));
                    return Task.FromResult<string?>(null);
                }) { Hint = Loc.hub_social_suggest_hint(string.Join(", ", closest.Select(f => f.Name))) },
                handle == null
                    ? GsHubShell.Copy(GsHubShell.Site, Loc.hub_social_invite())
                    : GsHubShell.Copy($"{GsHubShell.Site}/@{Uri.EscapeDataString(handle)}", Loc.hub_social_invite_page()) with { Hint = Loc.hub_social_invite_hint() })));

            var error = social.Str("friendsError") switch {
                null => null,
                "friends_list_private" => Loc.hub_social_private(),
                "not_synced_yet" => Loc.hub_social_not_synced(),
                _ => Loc.hub_social_failed()
            };
            if (error != null) {
                content.Blocks.Add(new HubText(null, error));
            }

            if (query.Search.Length == 0 && query.Offset == 0 && all.Count > 0) {
                var longest = all.Where(f => f.Since != null).MinBy(f => f.Since);
                content.Blocks.Add(new HubTiles(new[] {
                    new HubTile(Loc.hub_social_friends(), HubFormat.Number(social.Num("friends.total") ?? all.Count)),
                    closest.Count > 0 ? new HubTile(Loc.hub_social_closest(), closest[0].Name, HubFormat.Count(closest[0].Shared, Loc.hub_social_shared_one, Loc.hub_social_shared)) : null,
                    longest == null ? null : new HubTile(Loc.hub_social_longest(), longest.Name, Loc.hub_social_since(HubFormat.Date(longest.Since)))
                }.OfType<HubTile>().ToList()));
            }

            content.Blocks.Add(new HubRows(null, page.Select(f => new HubRow(
                f.Name,
                string.Join("\n", new[] {
                    Join(
                        HubFormat.Platform(f.Platform),
                        f.Since is { } since ? Loc.hub_social_since(HubFormat.Date(since)) : null,
                        f.Since is { } start ? HubFormat.Days(Math.Floor((DateTimeOffset.Now - start).TotalDays)) : null),
                    f.TopGames
                }.Where(t => t.Length > 0)),
                f.Shared is { } shared ? HubFormat.Count(shared, Loc.hub_social_shared_one, Loc.hub_social_shared) : null,
                f.Avatar,
                Open: OpenFriend(query, f.SteamId, f.Name))).ToList(), Loc.hub_empty()));
            return content;
        }

        private static HubAction? OpenFriend(HubQuery query, string? id, string name) =>
            id == null ? null : Go(query, name, name, async (hub, detail, ct) => {
                var shown = detail.Get("show", "shared");
                var sort = detail.Get("sort", "theirs");
                var response = await hub.SendAsync(HttpMethod.Get, Url(FriendGamesUrl, ("friendSteamId", id)), null, ct);
                if (response.Status == 404) {
                    return new HubContent { HidesSearch = true, Blocks = { new HubText(null, Loc.hub_social_library_private(name)) } };
                }

                var body = Require(response);

                // The list of all games stops at a limit, so the ones in common come on their own.
                var both = body.Items("sharedGames").ToList();
                if (both.Count == 0) {
                    both = body.Items("games").Where(g => g.Flag("isShared")).ToList();
                }

                double? Theirs(JsonElement g) => g.Num("playtimeHours");
                double? Mine(JsonElement g) => g.Num("userPlaytimeHours");
                var games = (shown == "all" ? body.Items("games") : both).Where(g => Matches(g.Str("title"), detail));
                var found = (sort switch {
                    "mine" => games.OrderByDescending(Mine),
                    "name" => games.OrderBy(g => g.Str("title"), StringComparer.CurrentCultureIgnoreCase),
                    _ => games.OrderByDescending(Theirs)
                }).ToList();
                var content = PageOf(found, detail, out var page);
                content.Filters.Add(new HubFilter("show", Loc.hub_filter_show(), shown, [
                    new("shared", Loc.hub_social_both()),
                    new("all", Loc.hub_filter_all())
                ]));
                content.Filters.Add(new HubFilter("sort", Loc.hub_filter_sort(), sort, [
                    new("theirs", Loc.hub_social_their_playtime()),
                    new("mine", Loc.hub_social_my_playtime()),
                    new("name", Loc.hub_sort_name())
                ]));
                content.Blocks.Add(new HubTiles([
                    new(Loc.native_dashboard_games(), HubFormat.Number(body.Num("total"))),
                    new(Loc.hub_social_both(), HubFormat.Number(body.Num("sharedTotal") ?? both.Count))
                ]));
                content.Blocks.Add(new HubRows(null, page.Select(g => new HubRow(
                    g.Str("title") ?? string.Empty,
                    Mine(g) is { } mine ? Loc.hub_social_your_time(HubFormat.Hours(mine)) : null,
                    Theirs(g) is { } theirs ? HubFormat.Hours(theirs) : null,
                    Open: OpenGame(detail, g.Str("gameId"), g.Str("title")),
                    IsGame: true)).ToList(), Loc.hub_empty()));
                return content;
            }, hasSearch: true);

        private static async Task<HubContent> LoadDiscoveryAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var games = (await GetAsync(hub, $"{FriendGamesUrl}?view=discovery", ct)).Items("games").Where(g => Matches(g.Str("title"), query)).ToList();
            var content = PageOf(games, query, out var page);
            content.Blocks.Add(new HubText(null, Loc.hub_social_discovery_hint()));
            content.Blocks.Add(new HubRows(null, page.Select(g => new HubRow(
                g.Str("title") ?? string.Empty,
                string.Join(", ", g.Items("friendNames").Where(n => n.ValueKind == JsonValueKind.String).Select(n => n.GetString())),
                g.Num("avgPlaytimeHours") is { } hours ? Loc.hub_social_average(HubFormat.Hours(hours)) : null,
                Open: OpenGame(query, g.Str("gameId"), g.Str("title")),
                IsGame: true) {
                Badges = g.Num("friendCount") is { } count ? [new HubBadge("\uE716", HubFormat.Number(count), HubFormat.Count(count, Loc.hub_social_friend_one, Loc.hub_social_friend_count))] : []
            }).ToList(), Loc.hub_social_discovery_none()));
            return content;
        }

        private static async Task<HubContent> LoadLeaderboardAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var entries = (await GetAsync(hub, "hub/social/leaderboard", ct)).Items("entries").ToList();
            if (entries.All(e => e.Flag("isCurrentUser"))) {
                return new HubContent { HidesSearch = true, Blocks = { ConnectFirst("\uE716", Loc.hub_social_leaderboard_none(), Loc.hub_social_leaderboard_none_hint()) } };
            }

            // The rank is the place among everyone, also while searching.
            var found = entries.Select((e, i) => (entry: e, rank: i + 1)).Where(r => Matches(r.entry.Str("displayName"), query)).ToList();
            var content = PageOf(found, query, out var page, Loc.hub_search_name());
            content.Blocks.Add(new HubText(null, Loc.hub_social_leaderboard_intro()));
            content.Blocks.Add(new HubRows(null, page.Select(r => new HubRow(
                $"{HubFormat.Number(r.rank)}. {r.entry.Str("displayName")}",
                r.entry.Str("platform") is { } platform ? HubFormat.Platform(platform) : null,
                HubFormat.ShortDuration(r.entry.Num("totalPlaytimeSec")),
                r.entry.Str("avatarUrl")) {
                Badges = r.entry.Flag("isCurrentUser") ? [new HubBadge(null, Loc.hub_social_leaderboard_you(), Loc.hub_social_leaderboard_you())] : []
            }).ToList(), Loc.hub_empty()));
            return content;
        }

        private static async Task<HubContent> LoadServersAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var servers = (await GetAsync(hub, SocialUrl, ct)).Items("servers.items").Where(s => Matches(s.Str("name"), query)).ToList();
            if (servers.Count == 0 && query.Search.Length == 0) {
                return new HubContent { HidesSearch = true, Blocks = { ConnectFirst("\uE774", Loc.hub_social_servers(), Loc.hub_social_no_discord()) } };
            }

            var content = PageOf(servers, query, out var page, Loc.hub_search_name());
            content.Blocks.Add(new HubRows(null, page.Select(s => {
                var features = s.Items("features").Where(f => f.ValueKind == JsonValueKind.String).Select(f => f.GetString()).ToHashSet();
                return new HubRow(
                    s.Str("name") ?? string.Empty,
                    s.Date("joinedAt") is { } joined ? Join(Loc.hub_social_joined(HubFormat.Date(joined)), s.Num("memberSince") is { } days ? HubFormat.Days(days) : null) : null,
                    null,
                    s.Str("iconUrl")) {
                    Badges = new[] {
                        s.Flag("isOwner") ? new HubBadge(null, Loc.hub_social_owner(), Loc.hub_social_owner()) : null,
                        features.Contains("VERIFIED") ? new HubBadge(null, Loc.hub_social_verified(), Loc.hub_social_verified()) : null,
                        features.Contains("PARTNERED") ? new HubBadge(null, Loc.hub_social_partnered(), Loc.hub_social_partnered()) : null,
                        features.Contains("COMMUNITY") ? new HubBadge(null, Loc.hub_social_community(), Loc.hub_social_community()) : null
                    }.OfType<HubBadge>().ToList()
                };
            }).ToList(), Loc.hub_empty()));
            return content;
        }

        private static async Task<HubContent> LoadConnectionsAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var accounts = (await GetAsync(hub, SocialUrl, ct)).Items("linkedAccounts.items").ToList();
            if (accounts.Count == 0) {
                return new HubContent { HidesSearch = true, Blocks = { ConnectFirst("\uE71B", Loc.hub_social_accounts(), Loc.hub_social_no_discord()) } };
            }

            return new HubContent {
                HidesSearch = true,
                Blocks = {
                    new HubText(null, Loc.hub_social_accounts_hint()),
                    new HubRows(null, accounts.OrderBy(a => a.Flag("isConnectedToGs") ? 0 : a.Flag("canConnectToGs") ? 1 : 2).Select(a => {
                        var isConnected = a.Flag("isConnectedToGs");
                        var canConnect = !isConnected && a.Flag("canConnectToGs");
                        return new HubRow(
                            a.Str("connectionName") ?? string.Empty,
                            Join(HubFormat.Platform(a.Str("connectionType")), a.Flag("verified") ? Loc.hub_social_verified() : null),
                            isConnected ? Loc.hub_connected() : canConnect ? null : Loc.hub_social_unsupported(),
                            Actions: canConnect ? GsHubShell.Actions(GsHubShell.Settings(Loc.hub_connect())) : null) { Icon = GsPlatformIcons.Find(a.Str("connectionType")) };
                    }).ToList(), string.Empty)
                }
            };
        }

        /// <summary>The user selects friends; from two on, the page lists games for all of them.</summary>
        private static async Task<HubContent> LoadCoopAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var librariesTask = GetAsync(hub, FriendGamesUrl, ct);
            var savedTask = PlanningAsync(hub, ShortlistSection, ct);
            await Task.WhenAll(librariesTask, savedTask);
            var friends = librariesTask.Result.Items("friends")
                .Where(f => f.Str("steamId") != null)
                .Select(f => (id: f.Str("steamId")!, name: f.Str("displayName") ?? string.Empty, avatar: f.Str("avatarUrl")))
                .ToList();
            if (friends.Count == 0) {
                return new HubContent { HidesSearch = true, Blocks = { ConnectFirst("\uE716", Loc.hub_social_coop(), Loc.hub_social_empty()) } };
            }

            var party = Party(query);
            party.RemoveAll(id => friends.All(f => f.id != id));
            var names = friends.ToDictionary(f => f.id, f => f.name);
            var content = new HubContent { SearchLabel = Loc.hub_search_name(), Blocks = { new HubText(null, Loc.hub_coop_hint(Text(MaxParty))) } };
            if (party.Count >= MinParty) {
                await AddCoopGamesAsync(content, hub, query, party, savedTask.Result, names, ct);
            }
            else {
                AddRows(content, Loc.hub_coop_saved(), savedTask.Result.Items("shortlists").Where(s => s.Str("id") != null).Select(s => Shortlist(hub, query, s, names)));
            }

            content.Blocks.Add(new HubRows(Loc.hub_social_friends(), friends
                .Where(f => party.Contains(f.id) || Matches(f.name, query))
                .OrderByDescending(f => party.Contains(f.id))
                .Take(PageSize)
                .Select(f => new HubRow(f.name, party.Contains(f.id) ? Loc.hub_coop_selected() : null, ImageUrl: f.avatar, Actions: [
                    new(party.Contains(f.id) ? Loc.hub_action_remove() : Loc.hub_add(), _ => {
                        if (!party.Contains(f.id) && party.Count >= MaxParty) {
                            return Task.FromResult<string?>(Loc.hub_coop_full(Text(MaxParty)));
                        }

                        query.Set("shortlist", string.Empty);
                        query.Set("party", string.Join(",", party.Contains(f.id) ? party.Where(p => p != f.id) : party.Append(f.id)));
                        return Task.FromResult<string?>(null);
                    })
                ]))
                .ToList(), Loc.hub_empty()));
            return content;
        }

        private static List<string> Party(HubQuery query) => query.Get("party").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();

        private static async Task AddCoopGamesAsync(HubContent content, IGsHubClient hub, HubQuery query, List<string> party, JsonElement saved, Dictionary<string, string> names, CancellationToken ct) {
            const string Unknown = "unknown";
            var mode = query.Get("mode");
            var size = query.Get("size");
            var owned = query.Get("owned");
            content.Filters.Add(new HubFilter("mode", Loc.hub_coop_mode(), mode, [All, new("online", Loc.hub_coop_online()), new(Unknown, Loc.hub_coop_or_unknown(Loc.hub_coop_online()))]));
            content.Filters.Add(new HubFilter("size", Loc.hub_coop_size(), size, [All, new("fits", Loc.hub_coop_fits()), new(Unknown, Loc.hub_coop_or_unknown(Loc.hub_coop_fits()))]));
            content.Filters.Add(new HubFilter("owned", Loc.hub_coop_owned(), owned, [All, new("steam", Loc.hub_coop_everyone_steam())]));

            // Null means the server does not know, which is not a no.
            static bool Passes(JsonElement value, string choice) =>
                choice.Length == 0 || value.ValueKind == JsonValueKind.True || (choice == Unknown && value.ValueKind != JsonValueKind.False);

            var list = saved.Items("shortlists").FirstOrDefault(s => s.Str("id") is { } id && id == query.Get("shortlist"));
            var kept = list.Items("gameIds").Select(g => g.ToString()).ToHashSet();
            var plan = await GetAsync(hub, Url("hub/social/coop", ("friends", string.Join(",", party))), ct);
            var offered = plan.Items("games")
                .Where(g => Passes(g.At("onlineCoop"), mode) && Passes(g.At("fitsParty"), size) && (owned.Length == 0 || g.Flag("sharedSteamOwnership")))
                .ToList();
            var games = offered.Where(g => kept.Count == 0 || kept.Contains(g.Str("gameId") ?? string.Empty)).ToList();
            var choices = offered.Where(g => g.Num("gameId") > 0).ToList();
            content.Blocks.Add(new HubButtons(GsHubShell.Actions(
                choices.Count == 0 ? null : SaveShortlist(query, party, choices, games, string.Join(", ", party.Select(names.GetValueOrDefault))),
                new HubAction(Loc.hub_coop_clear(), _ => {
                    query.Set("shortlist", string.Empty);
                    query.Set("party", string.Empty);
                    return Task.FromResult<string?>(null);
                }))));
            content.Blocks.Add(new HubRows(list.Str("name") ?? Loc.hub_coop_games(HubFormat.Number(plan.Num("partySize"))), games.Take(MaxShortlistGames).Select(g => new HubRow(
                g.Str("title") ?? string.Empty,
                CoopFacts(g),
                g.Flag("fitsParty") ? Loc.hub_coop_fits() : null,
                Actions: GsHubShell.Actions(QueueGame(hub, g.Str("gameId"), g.Str("title"), g.Str("slug"))),
                Open: OpenGame(query, g.Str("gameId"), g.Str("title")),
                IsGame: true)).ToList(), Loc.hub_coop_none()));
        }

        private static string CoopFacts(JsonElement game) => Join(
            game.At("onlineCoop").ValueKind switch {
                JsonValueKind.True => Loc.hub_coop_online(),
                JsonValueKind.False => Loc.hub_coop_offline(),
                _ => Loc.hub_coop_unknown()
            },
            game.Num("maxPlayers") is { } players ? Loc.hub_coop_players(HubFormat.Number(players)) : null,
            game.Flag("sharedSteamOwnership") ? Loc.hub_coop_everyone_steam() : null);

        /// <summary>The user selects which games to keep. It starts with the ones that were on screen.</summary>
        private static HubAction SaveShortlist(HubQuery query, List<string> party, IReadOnlyList<JsonElement> games, IEnumerable<JsonElement> shown, string suggestion) {
            // Not part of the page, because searching and turning pages load it again.
            var picked = shown.Where(g => g.Num("gameId") > 0).Select(g => g.Str("gameId")!).Take(MaxShortlistGames).ToHashSet();
            var name = new HubField(Loc.hub_sort_name(), suggestion.Length > 80 ? suggestion[..80] : suggestion) { MaxLength = 80 };
            return Go(query, Loc.hub_coop_save(), Loc.hub_coop_save(), (hub, form, _) => {
                var selection = new HubSelection(picked);
                var rows = new Dictionary<string, HubRow>();

                void Mark(string id, bool isPicked) {
                    if (!isPicked) {
                        picked.Remove(id);
                    }
                    else if (picked.Count < MaxShortlistGames) {
                        picked.Add(id);
                    }

                    if (rows.TryGetValue(id, out var row)) {
                        row.IsSelected = picked.Contains(id);
                    }

                    selection.Update();
                }

                var content = PageOf(games.Where(g => Matches(g.Str("title"), form)).ToList(), form, out var page);
                foreach (var game in page) {
                    var id = game.Str("gameId")!;
                    var title = game.Str("title") ?? string.Empty;
                    rows[id] = new HubRow(title, CoopFacts(game), Open: HubAction.OnScreen(title, () => Mark(id, !picked.Contains(id))), IsGame: true) {
                        Caption = CoopFacts(game),
                        IsSelected = picked.Contains(id)
                    };
                }

                content.Blocks.AddRange([
                    new HubText(null, Loc.hub_coop_save_hint(Text(MaxShortlistGames))),
                    new HubForm(null, [name], Plan(hub, Loc.hub_save(), ShortlistSection, value => {
                        var lists = List(value, "shortlists");
                        if (name.Text.Trim().Length == 0) {
                            return Loc.hub_error_name();
                        }

                        if (picked.Count == 0) {
                            return Loc.hub_select_missing();
                        }

                        if (lists.Count >= MaxShortlists) {
                            return Loc.hub_coop_saved_full(Text(MaxShortlists));
                        }

                        lists.Add(new JsonObject {
                            ["id"] = Guid.NewGuid().ToString(),
                            ["name"] = name.Text.Trim(),
                            ["friendIds"] = new JsonArray(party.Select(p => (JsonNode)p).ToArray()),
                            ["gameIds"] = new JsonArray(games.Where(g => picked.Contains(g.Str("gameId")!)).Select(g => (JsonNode)(long)g.Num("gameId")!.Value).ToArray())
                        });
                        return null;
                    }, then: form.Close)),
                    selection,
                    new HubButtons([
                        HubAction.OnScreen(Loc.hub_select_all(), () => {
                            foreach (var id in rows.Keys) {
                                Mark(id, true);
                            }
                        }),
                        HubAction.OnScreen(Loc.hub_select_none(), () => {
                            foreach (var id in picked.ToList()) {
                                Mark(id, false);
                            }
                        })
                    ]),
                    new HubRows(null, rows.Values.ToList(), Loc.hub_empty(), HubLayout.Covers)
                ]);
                return Task.FromResult(content);
            }, hasSearch: true);
        }

        private static HubRow Shortlist(IGsHubClient hub, HubQuery query, JsonElement list, Dictionary<string, string> names) {
            var id = list.Str("id")!;
            var name = list.Str("name") ?? string.Empty;
            var party = list.Items("friendIds").Select(f => f.ToString()).ToList();
            return new HubRow(
                name,
                string.Join(", ", party.Select(names.GetValueOrDefault).Where(n => n != null)),
                HubFormat.Games(list.Items("gameIds").Count()),
                Actions: [
                    Plan(hub, Loc.hub_action_remove(), ShortlistSection, value => {
                        var lists = List(value, "shortlists");
                        if (IndexOf(lists, "id", id) is >= 0 and var index) {
                            lists.RemoveAt(index);
                        }

                        return null;
                    }, confirm: Loc.hub_coop_remove_confirm(name))
                ],
                Open: new HubAction(name, _ => {
                    query.Set("shortlist", id);
                    query.Set("party", string.Join(",", party));
                    return Task.FromResult<string?>(null);
                })) { Mark = new HubMark("\uE716", 4) };
        }
    }
}
