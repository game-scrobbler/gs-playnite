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
using GsPlugin.Models;

namespace GsPlugin.View {
    /// <summary>The connected platforms and how each one is doing.</summary>
    internal static partial class GsHubPages {
        private const string AccountsUrl = "/api/accounts/connected";
        private const string PlayniteProvider = "playnite";
        private const int StaleDays = 7;
        private static readonly string[] AccountPrivacy = ["public", "friends_only", "private"];

        /// <summary>In the order to show them: what needs the user comes first.</summary>
        internal enum AccountHealth {
            Reconnect,
            Error,
            Stale,
            Paused,
            Synced,
            Connected,
            Retired
        }

        internal static AccountHealth HealthOf(JsonElement account) {
            var status = account.Str("integration.sync_status");
            var error = account.Str("integration.last_error") ?? string.Empty;
            var isPlaynite = account.Str("providerId") == PlayniteProvider;
            if (isPlaynite && status == "inactive") {
                return AccountHealth.Retired;
            }

            var isSignedOut = new[] { "token refresh failed", "invalid_grant", "expired_token", "unauthorized" }.Any(e => error.Contains(e, StringComparison.OrdinalIgnoreCase));
            if (account.Flag("integration.requires_reauth") || (status == "error" && isSignedOut)) {
                return AccountHealth.Reconnect;
            }

            return status switch {
                "error" => AccountHealth.Error,
                "paused" => AccountHealth.Paused,
                _ => account.Date("integration.last_synced_at") switch {
                    null => AccountHealth.Connected,
                    { } synced when DateTimeOffset.Now - synced > TimeSpan.FromDays(StaleDays) => AccountHealth.Stale,
                    _ => AccountHealth.Synced
                }
            };
        }

        private static string AccountName(JsonElement account) =>
            new[] { account.Str("label"), account.Str("integration.display_name"), account.Str("integration.display_user_name"), account.Str("name") }.FirstOrDefault(n => !string.IsNullOrEmpty(n))
            ?? HubFormat.Platform(account.Str("providerId"));

        private static string AccountUrl(JsonElement account) => $"/api/accounts/{Uri.EscapeDataString(account.Str("id")!)}";

        private static bool CanSync(JsonElement account, AccountHealth health) =>
            account.Str("providerId") != PlayniteProvider && health is not (AccountHealth.Reconnect or AccountHealth.Paused or AccountHealth.Retired);

        private static async Task AddAccountsAsync(HubContent content, IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var accountsTask = GetAsync(hub, AccountsUrl, ct);
            var missingTask = TryGetAsync(hub, "/api/accounts/missing-platforms", ct);
            await Task.WhenAll(accountsTask, missingTask);
            var accounts = accountsTask.Result.Items("connectedAccounts")
                .Where(a => a.Str("id") != null)
                .Select(a => (account: a, health: HealthOf(a)))
                .OrderBy(a => a.health)
                .ToList();

            var syncable = accounts.Where(a => CanSync(a.account, a.health)).Select(a => AccountUrl(a.account)).ToList();

            // One button to link this PC, instead of one on every platform.
            var isLinked = GsDataManager.IsAccountLinked;
            var connect = isLinked ? GsHubShell.Settings(Loc.hub_connect(), "accounts") : null;
            if (!isLinked) {
                content.Blocks.Add(new HubStart("\uE71B", Loc.hub_link_title(), Loc.hub_link_text(), [GsHubShell.Link()]));
            }

            if (syncable.Count > 0) {
                content.Blocks.Add(new HubButtons([SyncAll(hub, syncable) with { IsPrimary = true }]));
            }

            var attention = accounts.Count(a => a.health is AccountHealth.Reconnect or AccountHealth.Error or AccountHealth.Stale);
            if (attention > 0) {
                content.Blocks.Add(new HubText(null, Loc.hub_account_attention(HubFormat.Number(attention))));
            }

            content.Blocks.Add(new HubRows(Loc.hub_account_connected(), accounts.Select(a => AccountRow(hub, query, a.account, a.health)).ToList(), Loc.hub_account_none()));
            content.Blocks.Add(new HubRows(Loc.hub_account_more(), missingTask.Result.Items("missingPlatforms")
                .Where(p => p.Flag("available"))
                .Select(p => new HubRow(p.Str("name") ?? string.Empty, Actions: GsHubShell.Actions(connect)) { Icon = GsPlatformIcons.Find(p.Str("id")) })
                .ToList(), Loc.hub_account_all_connected()));
            content.Blocks.Add(new HubText(null, isLinked ? Loc.hub_account_connect_hint() : Loc.hub_link_first()));
            AddRows(content, Loc.hub_account_services(), [
                new HubRow(Loc.hub_import(), Loc.hub_account_services_hint(), Actions: [Go(query, Loc.hub_open_page(), Loc.hub_import(), LoadImportAsync)]) { Mark = new HubMark("\uE8B5", 0) },
                new HubRow("Twitch", Loc.hub_account_twitch(), Actions: GsHubShell.Actions(isLinked ? GsHubShell.Settings(Loc.hub_open_website(), "accounts") : null)) { Mark = new HubMark("\uE714", 6) }
            ]);
        }

        private static HubRow AccountRow(IGsHubClient hub, HubQuery query, JsonElement account, AccountHealth health) {
            var provider = account.Str("providerId");
            var isPlaynite = provider == PlayniteProvider;
            var name = AccountName(account);
            return new HubRow(
                name,
                string.Join("\n", new[] {
                    Join(
                        HubFormat.Platform(provider) is var platform && platform != name ? platform : null,
                        account.Num("totalGames") is > 0 and var games ? HubFormat.Games(games) : null,
                        account.Date("integration.last_synced_at") is { } synced ? Loc.hub_account_synced(HubFormat.Ago(synced)) : Loc.hub_account_never()),
                    health switch {
                        AccountHealth.Stale => isPlaynite ? Loc.hub_account_stale_playnite() : Loc.hub_account_stale(),
                        AccountHealth.Reconnect => Loc.hub_account_reconnect_hint(),
                        _ => string.Empty
                    }
                }.Where(t => t.Length > 0)),
                health switch {
                    AccountHealth.Reconnect => Loc.hub_account_health_reconnect(),
                    AccountHealth.Error => Loc.hub_account_error(),
                    AccountHealth.Paused => Loc.hub_account_health_paused(),
                    AccountHealth.Retired => Loc.hub_account_health_retired(),
                    AccountHealth.Stale => Loc.hub_account_health_stale(),
                    AccountHealth.Synced => Loc.hub_account_health_synced(),
                    _ => Loc.hub_connected()
                },
                Actions: GsHubShell.Actions(
                    health == AccountHealth.Reconnect ? GsHubShell.Settings(Loc.hub_account_reconnect(), "accounts") : null,
                    CanSync(account, health) ? Change(hub, Loc.hub_account_sync(), HttpMethod.Post, $"{AccountUrl(account)}/sync") : null,
                    health == AccountHealth.Retired ? Change(hub, Loc.hub_account_resume(), GsNetPolyfills.Patch, $"{AccountUrl(account)}/settings", new { retired = false }) : null,
                    EditAccount(query, account, name, health))) {
                Icon = GsPlatformIcons.Find(provider),
                Badges = account.Flag("integration.is_primary") ? [new HubBadge(null, Loc.hub_account_main(), Loc.hub_account_primary())] : [],
                ValueHue = health switch {
                    AccountHealth.Reconnect or AccountHealth.Error => 7,
                    AccountHealth.Stale => 3,
                    AccountHealth.Synced => 5,
                    _ => -1
                }
            };
        }

        /// <summary>One after the other, because each one starts work on the server.</summary>
        private static HubAction SyncAll(IGsHubClient hub, IReadOnlyList<string> accounts) => new(Loc.hub_account_sync_all(), async ct => {
            var failed = 0;
            foreach (var account in accounts) {
                if (!(await hub.SendAsync(HttpMethod.Post, $"{account}/sync", null, ct)).IsSuccess) {
                    failed++;
                }
            }

            return failed == 0 ? null : Loc.hub_account_sync_some(HubFormat.Number(failed), HubFormat.Number(accounts.Count));
        }, Done: Loc.hub_account_sync_started());

        private static HubAction EditAccount(HubQuery query, JsonElement account, string name, AccountHealth health) => Go(query, Loc.hub_edit(), name, (hub, form, _) => {
            var url = AccountUrl(account);
            var provider = account.Str("providerId");
            var isPlaynite = provider == PlayniteProvider;
            var label = new HubField(isPlaynite ? Loc.hub_account_pc_name() : Loc.hub_account_label(), account.Str("label") ?? string.Empty) { MaxLength = 50 };
            var privacy = new HubField(Loc.hub_account_privacy(), account.Str("integration.privacy_level") ?? "private") {
                Options = AccountPrivacy.Select(p => new HubOption(p, p switch {
                    "public" => Loc.hub_privacy_public(),
                    "friends_only" => Loc.hub_privacy_friends(),
                    _ => Loc.hub_privacy_private()
                })).ToList()
            };

            HubField Toggle(string text, bool isOn) => new(text, isOn ? "on" : "off") { Options = [new("on", Loc.hub_on()), new("off", Loc.hub_off())] };
            var settings = account.At("integration.settings");
            var extra = provider switch {
                "steam" => new Dictionary<string, HubField> {
                    ["include_dlc"] = Toggle(Loc.hub_account_steam_dlc(), settings.Flag("include_dlc")),
                    ["track_achievements"] = Toggle(Loc.hub_account_steam_achievements(), settings.At("track_achievements").ValueKind != JsonValueKind.False)
                },
                "google" => new Dictionary<string, HubField> { ["gamerTag"] = new(Loc.hub_account_gamer_id(), settings.Str("gamerTag") ?? string.Empty) { MaxLength = 50 } },
                _ => []
            };

            var content = new HubContent {
                Blocks = {
                    new HubForm(null, [label, privacy, .. extra.Values], Submit(hub, Loc.hub_save(), GsNetPolyfills.Patch, $"{url}/settings", () => {
                        var body = new Dictionary<string, object?> { ["label"] = label.Text.Trim() is { Length: > 0 } text ? text : null, ["privacy_level"] = privacy.Text };
                        foreach (var (key, field) in extra) {
                            body[key] = field.IsChoice ? field.Text == "on" : field.Text.Trim();
                        }

                        return body;
                    }, then: form.Close))
                }
            };
            if (isPlaynite) {
                content.Blocks.Add(new HubText(null, Loc.hub_account_retire_hint()));
                content.Blocks.Add(new HubButtons([
                    health == AccountHealth.Retired
                        ? Change(hub, Loc.hub_account_resume(), GsNetPolyfills.Patch, $"{url}/settings", new { retired = false }, then: form.Close)
                        : Change(hub, Loc.hub_account_retire(), GsNetPolyfills.Patch, $"{url}/settings", new { retired = true }, confirm: Loc.hub_account_retire_confirm(name), then: form.Close)
                ]));
            }

            content.Blocks.Add(account.Flag("integration.is_primary")
                ? new HubText(null, Loc.hub_account_primary())
                : new HubButtons([
                    Change(hub, Loc.hub_disconnect(), HttpMethod.Delete, url, confirm: Loc.hub_disconnect_confirm(name), then: form.Close),
                    Change(hub, Loc.hub_disconnect_delete(), HttpMethod.Delete, $"{url}?deleteData=true", confirm: Loc.hub_disconnect_delete_confirm(name), then: form.Close)
                ]));
            return Task.FromResult(content);
        });

        /// <summary>What stays after an account was disconnected, and leaving altogether.</summary>
        private static async Task AddKeptDataAsync(HubContent content, IGsHubClient hub, CancellationToken ct) {
            var kept = await TryGetAsync(hub, "/api/accounts/disconnected", ct);
            AddRows(content, Loc.hub_data_kept(), kept.Items("accounts").Where(a => a.Str("integrationId") != null).Select(a => {
                var platform = HubFormat.Platform(a.Str("providerId"));
                var name = a.Str("displayName") is { Length: > 0 } text ? text : platform;
                return new HubRow(name, Join(platform, Loc.hub_data_kept_hint()), Actions: [
                    Change(hub, Loc.hub_delete(), HttpMethod.Delete, $"/api/accounts/{Uri.EscapeDataString(a.Str("integrationId")!)}?deleteData=true", confirm: Loc.hub_data_kept_confirm(name))
                ]) { Icon = GsPlatformIcons.Find(a.Str("providerId")) };
            }));
            content.Blocks.Add(new HubText(Loc.hub_data_disconnect_all(), Loc.hub_data_disconnect_all_hint()));
            content.Blocks.Add(new HubButtons([
                Change(hub, Loc.hub_data_disconnect_all(), HttpMethod.Delete, "/api/accounts/disconnect-all", confirm: Loc.hub_data_disconnect_all_confirm())
            ]));
        }

        /// <summary>Where the user's name and picture come from.</summary>
        private static async Task AddIdentityAsync(HubContent content, IGsHubClient hub, CancellationToken ct) {
            var accountsTask = TryGetAsync(hub, AccountsUrl, ct);
            var sourcesTask = TryGetAsync(hub, "/api/accounts/identity-sources", ct);
            await Task.WhenAll(accountsTask, sourcesTask);
            var options = accountsTask.Result.Items("connectedAccounts")
                .Where(a => a.Str("providerId") != null)
                .GroupBy(a => a.Str("providerId")!)
                .Select(g => new HubOption(g.Key, HubFormat.Platform(g.Key)))
                .ToList();
            if (options.Count == 0 || sourcesTask.Result.ValueKind != JsonValueKind.Object) {
                return;
            }

            // The source in use is always an option, also when none was chosen or its account is gone.
            HubField Source(string label, string current) => new(label, current) {
                Options = options.Any(o => o.Value == current)
                    ? options
                    : [new(current, current.Length == 0 ? Loc.hub_none() : HubFormat.Platform(current)), .. options]
            };

            var nameSource = sourcesTask.Result.Str("identitySources.displayNameSource") ?? string.Empty;
            var pictureSource = sourcesTask.Result.Str("identitySources.avatarSource") ?? string.Empty;
            var name = Source(Loc.hub_profile_name_source(), nameSource);
            var picture = Source(Loc.hub_profile_picture_source(), pictureSource);
            if (name.Options!.Count < 2 && picture.Options!.Count < 2) {
                return;
            }

            content.Blocks.Add(new HubForm(Loc.hub_profile_identity(), [name, picture], new HubAction(Loc.hub_save(), async token => {
                var body = new Dictionary<string, string>();
                if (name.Text.Length > 0 && name.Text != nameSource) {
                    body["displayNameSource"] = name.Text;
                }

                if (picture.Text.Length > 0 && picture.Text != pictureSource) {
                    body["avatarSource"] = picture.Text;
                }

                if (body.Count == 0) {
                    return Loc.hub_nothing_saved();
                }

                var response = await hub.SendAsync(HttpMethod.Put, "/api/accounts/identity", body, token);
                return response.IsSuccess ? null : DescribeRefusal(response);
            })));
        }
    }
}
