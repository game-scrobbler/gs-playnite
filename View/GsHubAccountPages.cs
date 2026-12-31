#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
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
        private const string NowPlayingView = "playing";
        private const int MaxPinnedTabs = 6;

        /// <summary>The account that cannot share what it is playing, as the last answer said.</summary>
        private static HubAccount? _withoutNowPlaying;
        private static bool HasNowPlaying => _withoutNowPlaying == null || _withoutNowPlaying != HubAccount.Current;

        private static void NoteNowPlaying(HubResponse response) {
            if (response.Status == 403) {
                _withoutNowPlaying = HubAccount.Current;
            }
            else if (response.IsSuccess) {
                _withoutNowPlaying = null;
            }
        }

        private static async Task<HubContent> LoadAccountAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var section = query.Get("section", "accounts");
            if (section == NowPlayingView && !HasNowPlaying) {
                section = "accounts";
            }

            var content = new HubContent {
                Filters = {
                    new HubFilter("section", Loc.hub_filter_show(), section, [
                        new("accounts", Loc.hub_account_connected()),
                        new("profile", Loc.hub_account_public_page()),
                        new("layout", Loc.hub_account_layout()),
                        .. HasNowPlaying ? new HubOption[] { new(NowPlayingView, Loc.hub_account_now_playing()) } : [],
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
                "playing" => AddNowPlayingSharingAsync(content, hub, query, ct),
                "ai" => AddAiAsync(content, hub, ct),
                "data" => AddDataAsync(content, hub, ct),
                _ => AddAccountsAsync(content, hub, query, ct)
            });
            return content;
        }

        private static async Task AddPublicPageAsync(HubContent content, IGsHubClient hub, CancellationToken ct) {
            var emailTask = TryGetAsync(hub, "/api/accounts/email", ct);
            var profileTask = TryGetAsync(hub, "/api/accounts/profile-status", ct);
            await AddIdentityAsync(content, hub, ct);
            const string HandleUrl = "hub/handle";
            const string SectionsUrl = "hub/public-profile-sections";
            var stateTask = GetAsync(hub, HandleUrl, ct);
            var sectionsTask = TryGetAsync(hub, SectionsUrl, ct);
            await Task.WhenAll(stateTask, sectionsTask, emailTask, profileTask);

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
                content.Blocks.Add(new HubText(null, $"{Loc.hub_profile_off()} {Loc.hub_profile_effect()}"));
                if (profileTask.Result.At("can_enable").ValueKind == JsonValueKind.False) {
                    content.Blocks.Add(new HubText(null, Loc.hub_profile_web_account()));
                }

                content.Blocks.Add(new HubButtons(GsHubShell.Actions(GsHubShell.Settings(Loc.hub_profile_turn_on(), "profile"))));
                AddEmail(content, emailTask.Result);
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
            content.Blocks.Add(new HubText(null, Loc.hub_profile_effect()));
            content.Blocks.Add(new HubButtons(GsHubShell.Actions(GsHubShell.Settings(Loc.hub_profile_turn_off(), "profile"))));
            AddEmail(content, emailTask.Result);
        }

        private static void AddEmail(HubContent content, JsonElement email) {
            var state = email.Flag("eligible") ? email.Str("state") : null;
            var address = state is "verified" or "unverified" ? email.Str("email") : null;
            content.Blocks.Add(address == null && state != "placeholder"
                ? new HubText(Loc.hub_account_email(), Loc.hub_account_email_hint())
                : new HubRows(Loc.hub_account_email(), [
                    new HubRow(address ?? Loc.hub_account_email_none(), Loc.hub_account_email_hint(), state switch {
                        "verified" => Loc.hub_account_email_verified(),
                        "unverified" => Loc.hub_account_email_unverified(),
                        _ => null
                    })
                ], string.Empty));
            content.Blocks.Add(new HubButtons(GsHubShell.Actions(GsHubShell.Settings(Loc.hub_open_website(), "email"))));
        }

        /// <summary>The tabs the user keeps at the top, on every device.</summary>
        private static async Task AddLayoutAsync(HubContent content, IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var preferencesTask = TryGetAsync(hub, GsAdultImages.PreferencesUrl, ct);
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
            var preferences = await preferencesTask;
            if (preferences.ValueKind == JsonValueKind.Object) {
                var isOn = GsAdultImages.IsOn(preferences);
                AddRows(content, Loc.hub_account_content(), [
                    new HubRow(Loc.hub_adult_images(), Loc.hub_adult_images_hint(), OnOff(isOn), Actions: [GsAdultImages.Change(hub, !isOn)])
                ]);
            }
        }

        internal static List<string> PinnedTabs(JsonElement navigation) =>
            navigation.Items("pinned").Where(p => p.ValueKind == JsonValueKind.String).Select(p => p.GetString()!).Take(MaxPinnedTabs).ToList();

        private static HubRow Switch(IGsHubClient hub, string label, bool isOn, string url, Func<bool, object> body, string? detail = null) =>
            new(label, detail, OnOff(isOn), Actions: [Change(hub, isOn ? Loc.hub_turn_off() : Loc.hub_turn_on(), HttpMethod.Put, url, body(!isOn))]);

        private static async Task AddNowPlayingSharingAsync(HubContent content, IGsHubClient hub, HubQuery query, CancellationToken ct) {
            const string SharingUrl = "hub/now-playing/sharing";
            var response = await hub.SendAsync(HttpMethod.Get, SharingUrl, null, ct);
            NoteNowPlaying(response);
            var state = Require(response);
            content.Blocks.Add(new HubRows(null, [
                Switch(hub, Loc.hub_playing_share(), state.Flag("enabled"), SharingUrl, on => new { enabled = on }, Loc.hub_playing_share_hint())
            ], string.Empty));
            if (state.Str("token") is not { Length: > 0 } token) {
                return;
            }

            var theme = query.Get("embedTheme", "dark");
            var layout = query.Get("embedLayout", "card");
            content.Filters.Add(new HubFilter("embedTheme", Loc.hub_playing_theme(), theme, [
                new("dark", Loc.theme_dark()),
                new("light", Loc.theme_light()),
                new("transparent", Loc.hub_playing_transparent())
            ]));
            content.Filters.Add(new HubFilter("embedLayout", Loc.hub_account_layout(), layout, [
                new("card", Loc.hub_playing_card()),
                new("compact", Loc.hub_playing_compact())
            ]));

            // As on the website, so that both copy the same.
            var link = $"https://api.gamescrobbler.com/api/v1/public/now-playing/{Uri.EscapeDataString(token)}";
            var look = Url(string.Empty, ("theme", theme), ("layout", layout), ("lang", Locale() is var language && language != "en" ? language : null));
            var (width, height) = layout == "compact" ? (320, 40) : (400, 120);
            var alt = Loc.hub_session_active();
            content.Blocks.Add(new HubButtons([
                GsHubShell.Copy($"{link}.png{look}", Loc.hub_playing_copy_image()),
                GsHubShell.Copy($"[![{alt}]({link}.svg{look})]({GsHubShell.Site})", Loc.hub_playing_copy_markdown()),
                GsHubShell.Copy($"<img src=\"{WebUtility.HtmlEncode($"{link}.svg{look}")}\" alt=\"{WebUtility.HtmlEncode(alt)}\" width=\"{width}\" height=\"{height}\" />", Loc.hub_playing_copy_html()),
                GsHubShell.Copy($"[img]{link}.png{look}[/img]", Loc.hub_playing_copy_bbcode()),
                GsHubShell.Copy(link, Loc.hub_playing_copy_json()),
                Change(hub, Loc.hub_playing_rotate(), HttpMethod.Post, $"{SharingUrl}/rotate", confirm: Loc.hub_playing_rotate_confirm())
            ]));
        }

        private static async Task AddAiAsync(HubContent content, IGsHubClient hub, CancellationToken ct) {
            var appsTask = hub.SendAsync(HttpMethod.Get, "/api/developer/grants", null, ct);
            var hasConsent = (await GetAsync(hub, GsHubClient.AiConsentPath, ct)).Flag("hasConsent");
            content.Blocks.Add(new HubText(null, hasConsent ? Loc.hub_consent_given() : Loc.hub_consent_not_given()));
            content.Blocks.Add(ConsentText());
            content.Blocks.Add(ConsentButton(hub, hasConsent));
            AddApps(content, await appsTask);
            content.Blocks.Add(new HubButtons(GsHubShell.Actions(GsHubShell.Settings(Loc.hub_open_website(), "authorized-apps"))));
        }

        private static void AddApps(HubContent content, HubResponse response) {
            if (!response.IsSuccess || response.Body.At("grants").ValueKind != JsonValueKind.Array) {
                content.Blocks.Add(new HubText(Loc.hub_account_apps(), response.Status is 401 or 403 or 404 ? Loc.hub_account_apps_hint() : $"{Loc.hub_account_apps_failed()} {Loc.hub_account_apps_hint()}"));
                return;
            }

            content.Blocks.Add(new HubRows(Loc.hub_account_apps(), response.Body.Items("grants").Select(app => new HubRow(
                app.Str("appName") ?? app.Str("clientId") ?? string.Empty,
                string.Join("\n", new[] {
                    Join(
                        app.Date("lastUsedAt") is { } used ? Loc.hub_account_apps_used(HubFormat.Ago(used)) : Loc.hub_account_apps_unused(),
                        app.Flag("stayConnected") ? Loc.hub_account_apps_stay() : Loc.hub_account_apps_leave()),
                    string.Join(", ", app.Items("scopes").Where(s => s.ValueKind == JsonValueKind.String).Select(s => s.GetString()))
                }.Where(t => t.Length > 0)),
                app.Flag("verified") ? Loc.hub_account_apps_verified() : null) { Mark = new HubMark("\uE71D", 1) }).ToList(), Loc.hub_account_apps_none()));
            content.Blocks.Add(new HubText(null, Loc.hub_account_apps_end()));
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
