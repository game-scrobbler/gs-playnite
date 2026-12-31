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
    /// <summary>Account settings.</summary>
    internal static partial class GsHubPages {
        internal const string NavigationSection = "navigation";
        private const int MaxPinnedTabs = 6;

        private static async Task<HubContent> LoadAccountAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var section = query.Get("section", "accounts");
            var content = new HubContent {
                Filters = {
                    new HubFilter("section", Loc.hub_filter_show(), section, [
                        new("accounts", Loc.hub_account_connected()),
                        new("profile", Loc.hub_account_public_page()),
                        new("layout", Loc.hub_account_layout()),
                        new("playing", Loc.hub_account_now_playing()),
                        new("ai", Loc.hub_account_ai()),
                        new("data", Loc.hub_account_data())
                    ]) { IsTabs = true }
                },
                Blocks = {
                    new HubText(null, section switch {
                        "profile" => Loc.hub_account_about_profile(),
                        "layout" => Loc.hub_account_about_layout(),
                        "playing" => Loc.hub_account_about_playing(),
                        "ai" => Loc.hub_account_about_ai(),
                        "data" => Loc.hub_account_about_data(),
                        _ => Loc.hub_account_about()
                    })
                }
            };
            await (section switch {
                "profile" => AddPublicPageAsync(content, hub, ct),
                "layout" => AddLayoutAsync(content, hub, query, ct),
                "playing" => AddNowPlayingSharingAsync(content, hub, ct),
                "ai" => AddAiAsync(content, hub, ct),
                "data" => AddDataAsync(content, hub, ct),
                _ => AddAccountsAsync(content, hub, query, ct)
            });
            return content;
        }

        private static async Task AddPublicPageAsync(HubContent content, IGsHubClient hub, CancellationToken ct) {
            await AddIdentityAsync(content, hub, ct);
            const string HandleUrl = "hub/handle";
            const string SectionsUrl = "hub/public-profile-sections";
            var stateTask = GetAsync(hub, HandleUrl, ct);
            var sectionsTask = TryGetAsync(hub, SectionsUrl, ct);
            await Task.WhenAll(stateTask, sectionsTask);

            var current = stateTask.Result.Str("handle");
            if (stateTask.Result.Flag("canClaim") || current != null) {
                var handle = new HubField(Loc.hub_profile_handle(), current ?? string.Empty) { MaxLength = 40 };
                content.Blocks.Add(new HubForm(Loc.hub_profile_handle_title(), [handle], new HubAction(Loc.hub_save(), async token => {
                    var text = handle.Text.Trim();
                    if (text.Length == 0 || text == current) {
                        return Loc.hub_nothing_saved();
                    }

                    var response = await hub.SendAsync(HttpMethod.Put, HandleUrl, new { handle = text }, token);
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
                content.Blocks.Add(new HubButtons(GsHubShell.Actions(GsHubShell.Settings(Loc.hub_profile_turn_on(), "profile"))));
                AddEmail(content);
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
            content.Blocks.Add(new HubButtons(GsHubShell.Actions(GsHubShell.Settings(Loc.hub_profile_turn_off(), "profile"))));
            AddEmail(content);
        }

        private static void AddEmail(HubContent content) {
            content.Blocks.Add(new HubText(Loc.hub_account_email(), Loc.hub_account_email_hint()));
            content.Blocks.Add(new HubButtons(GsHubShell.Actions(GsHubShell.Settings(Loc.hub_open_website(), "email"))));
        }

        /// <summary>The tabs the user keeps at the top, on every device.</summary>
        private static async Task AddLayoutAsync(HubContent content, IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var pinned = PinnedTabs(await PlanningAsync(hub, NavigationSection, ct));
            content.Blocks.Add(new HubButtons([CustomizeHome(query) with { Label = Loc.hub_account_layout_home() }]));
            content.Blocks.Add(new HubRows(Loc.hub_pinned(), Create().Select(page => {
                var isPinned = pinned.Contains(page.Id);
                return new HubRow(page.Title, Value: isPinned ? Loc.hub_pinned_yes() : null, Actions: [
                    Plan(hub, isPinned ? Loc.hub_unpin() : Loc.hub_pin(), NavigationSection, value => {
                        var tabs = List(value, "pinned");
                        for (var i = tabs.Count - 1; i >= 0; i--) {
                            if (tabs[i]?.ToString() == page.Id) {
                                tabs.RemoveAt(i);
                            }
                        }

                        if (!isPinned) {
                            if (tabs.Count >= MaxPinnedTabs) {
                                return Loc.hub_pinned_full(Text(MaxPinnedTabs));
                            }

                            tabs.Add(page.Id);
                        }

                        return null;
                    }) with { ChangesTabs = true }
                ]) { Mark = new HubMark(page.Icon, isPinned ? 0 : 2) };
            }).ToList(), string.Empty));
        }

        internal static List<string> PinnedTabs(JsonElement navigation) =>
            navigation.Items("pinned").Where(p => p.ValueKind == JsonValueKind.String).Select(p => p.GetString()!).Take(MaxPinnedTabs).ToList();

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
            content.Blocks.Add(new HubText(Loc.hub_account_apps(), Loc.hub_account_apps_hint()));
            content.Blocks.Add(new HubButtons(GsHubShell.Actions(GsHubShell.Settings(Loc.hub_open_website(), "authorized-apps"))));
        }

        private static async Task AddDataAsync(HubContent content, IGsHubClient hub, CancellationToken ct) {
            const string SteamUrl = "hub/steam-wishlist-history";
            const string GogUrl = "hub/gog-wishlist-history";
            var steamTask = hub.SendAsync(HttpMethod.Get, SteamUrl, null, ct);
            var gogTask = hub.SendAsync(HttpMethod.Get, GogUrl, null, ct);
            await Task.WhenAll(steamTask, gogTask);
            AddRows(content, Loc.hub_data_wishlist(), new[] { (name: "Steam", url: SteamUrl, account: "hasSteamAccount", response: steamTask.Result), (name: "GOG", url: GogUrl, account: "hasGogAccount", response: gogTask.Result) }
                .Where(s => s.response.IsSuccess && s.response.Body.At(s.account).ValueKind != JsonValueKind.False)
                .Select(s => Switch(hub, s.name, s.response.Body.Flag("enabled"), s.url, on => new { enabled = on }, Loc.hub_data_wishlist_hint())));
            content.Blocks.Add(new HubText(Loc.hub_data_export(), Loc.hub_data_export_hint()));
            content.Blocks.Add(new HubButtons([
                GsHubShell.Save(hub, Loc.hub_data_export_save(), () => "/api/accounts/export", "game-scrobbler-data.json")
            ]));
            await AddKeptDataAsync(content, hub, ct);
            content.Blocks.Add(new HubText(Loc.hub_data_delete(), Loc.hub_data_delete_hint()));
        }
    }
}
