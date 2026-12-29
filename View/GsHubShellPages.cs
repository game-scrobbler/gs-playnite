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
    /// <summary>A result of the quick search. <paramref name="Prepare"/> sets up the page before it opens.</summary>
    internal sealed record HubFind(string Title, string Kind, string Glyph, string? PageId, Action<HubQuery>? Prepare = null, HubAction? Browse = null);

    /// <summary>Which tabs have something the user has not seen yet.</summary>
    internal static class HubNews {
        /// <summary>The tabs with results of their own, and what makes them new.</summary>
        private static readonly Dictionary<string, string> Domains = new() {
            ["wrapped"] = "wrapped",
            ["achievements"] = "achievements",
            ["dossier"] = "dossier",
            ["roast"] = "roast",
            ["recommendations"] = "recommendations",
            ["lists"] = "lists",
            ["social"] = "social"
        };

        /// <summary>Goes up with a new feature on that tab, as on the website.</summary>
        private static int Version(string tab) => tab == "wrapped" ? 2 : 1;

        /// <summary>A visit counts only when it was recorded for that tab, which older records were not.</summary>
        private static bool WasOpened(JsonElement activity, string tab) {
            var seen = activity.At("seen").At(tab);
            return seen.ValueKind == JsonValueKind.Object && (tab == "settings" || seen.At("content").Str("integrations") == null);
        }

        public static bool Has(JsonElement activity, string tab) {
            if (!WasOpened(activity, tab)) {
                return false;
            }

            var seen = activity.At("seen").At(tab);
            return seen.Num("featureVersion") < Version(tab)
                || (Domains.TryGetValue(tab, out var domain)
                    && activity.At("current").Date(domain) is { } current
                    && (seen.At("content").Date(domain) is not { } before || current > before));
        }

        /// <summary>What to record for a visit, or null when there is nothing new to record.</summary>
        public static object? Visit(JsonElement activity, string tab) {
            if (activity.At("seen").ValueKind != JsonValueKind.Object || (WasOpened(activity, tab) && !Has(activity, tab))) {
                return null;
            }

            var content = new Dictionary<string, string>();
            if (Domains.TryGetValue(tab, out var domain) && activity.At("current").Str(domain) is { } current) {
                content[domain] = current;
            }

            return new { tab, featureVersion = Version(tab), content };
        }
    }

    /// <summary>What surrounds the pages: the quick search and the notifications.</summary>
    internal static partial class GsHubPages {
        internal const string TabActivityUrl = GsHubClient.TabActivityPath;
        internal const string SyncStatusUrl = "hub/sync-status";
        internal const string NotificationsUrl = "/api/v1/notifications";
        internal const string UnreadUrl = NotificationsUrl + "/unread-count";
        private const int QuickGameLimit = 8;
        private const int MinQuickSearch = 2;

        internal static IEnumerable<HubFind> FindPages(IEnumerable<HubPage> pages, string text) => pages
            .Select(p => new HubFind(p.Title, Loc.hub_find_page(), p.Icon, p.Id))
            .Concat(new[] {
                Website(Loc.hub_find_catalog(), "/games"),
                Website(Loc.hub_find_events(), "/gaming-events")
            })
            .Where(p => p.Title.Contains(text, StringComparison.CurrentCultureIgnoreCase));

        private static HubFind Website(string title, string path) =>
            new(title, Loc.hub_find_website(), "\uE8A7", null, Browse: GsHubShell.Browse(title, GsHubShell.Site + path));

        internal static async Task<IReadOnlyList<HubFind>> ReadListsAsync(IGsHubClient hub, CancellationToken ct) =>
            (await TryGetAsync(hub, ListsUrl, ct)).Items("lists").Where(l => l.Str("slug") != null).Select(l => {
                var slug = l.Str("slug")!;
                var name = l.Str("name") ?? slug;
                return new HubFind(name, Loc.hub_find_list(), "\uE8FD", "lists", query => query.Open(name, (h, q, token) => LoadListAsync(h, q, slug, token), hasSearch: true));
            }).ToList();

        internal static async Task<IReadOnlyList<HubFind>> FindGamesAsync(IGsHubClient hub, string text, CancellationToken ct) =>
            text.Length < MinQuickSearch
                ? []
                : (await TryGetAsync(hub, Url("library", ("search", text), ("limit", Text(QuickGameLimit)), ("mappedOnly", "true")), ct)).Items("games")
                    .Where(g => g.Str("gameId") != null && !string.IsNullOrEmpty(g.Str("title")))
                    .Select(g => {
                        var id = g.Str("gameId")!;
                        var title = g.Str("title")!;
                        return new HubFind(title, Loc.hub_column_game(), "\uE7FC", "library", query => query.Open(title, (h, q, token) => LoadGameAsync(h, q, id, token)));
                    }).ToList();

        internal static async Task<HubContent> LoadNotificationsAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var view = query.Get("view", "active");
            var type = query.Get("type");
            var priority = query.Get("priority");
            var isHistory = view == "history";
            var body = await GetAsync(hub, Url(isHistory ? $"{NotificationsUrl}/archived" : NotificationsUrl,
                ("notification_type", type),
                ("priority", priority),
                ("needs_attention", view == "attention" ? "true" : null),
                ("limit", isHistory ? null : Text(PageSize)),
                ("offset", isHistory ? null : Text(query.Offset))), ct);

            // The history comes whole, and without a wrapper.
            var items = (body.ValueKind == JsonValueKind.Array ? body.EnumerateArray() : body.Items("data")).Where(n => n.Str("id") != null).ToList();
            var content = isHistory
                ? PageOf(items, query, out var page)
                : new HubContent { Offset = query.Offset, PageSize = PageSize, Total = (long)(body.Num("total") ?? items.Count) };
            page = isHistory ? items.Skip(query.Offset).Take(PageSize).ToList() : items;
            content.Filters.Add(new HubFilter("view", Loc.hub_filter_show(), view, [
                new("active", Loc.hub_notifications_active()),
                new("attention", Loc.hub_notifications_attention()),
                new("history", Loc.hub_notifications_history())
            ]) { IsTabs = true });
            content.Filters.Add(new HubFilter("type", Loc.hub_notifications_type(), type, [
                All,
                new("info", Loc.hub_notifications_info()),
                new("success", Loc.hub_notifications_success()),
                new("warning", Loc.hub_notifications_warning()),
                new("error", Loc.hub_notifications_error()),
                new("announcement", Loc.hub_notifications_announcement())
            ]));
            content.Filters.Add(new HubFilter("priority", Loc.hub_notifications_priority(), priority, [
                All,
                new("low", Loc.hub_notifications_low()),
                new("normal", Loc.hub_notifications_normal()),
                new("high", Loc.hub_notifications_high()),
                new("urgent", Loc.hub_notifications_urgent())
            ]));
            if (!isHistory && page.Any(n => !n.Flag("is_read"))) {
                content.Blocks.Add(new HubButtons([Change(hub, Loc.hub_notifications_read_all(), GsNetPolyfills.Patch, $"{NotificationsUrl}/read-all")]));
            }

            content.Blocks.Add(new HubRows(null, page.Select(n => NotificationRow(hub, n, isHistory)).ToList(), Loc.hub_notifications_none()));
            return content;
        }

        private static HubRow NotificationRow(IGsHubClient hub, JsonElement item, bool isHistory) {
            var url = $"{NotificationsUrl}/{Uri.EscapeDataString(item.Str("id")!)}";
            var note = item.At("notification");
            var isRead = item.Flag("is_read");
            var needsAnswer = note.Flag("requires_acknowledge") && !item.Flag("is_acknowledged");
            var link = note.Str("action_url") is { } address && address.StartsWith("/", StringComparison.Ordinal) && !address.StartsWith("//", StringComparison.Ordinal) ? GsHubShell.Site + address : note.Str("action_url");
            return new HubRow(
                note.Str("title") ?? string.Empty,
                string.Join("\n", new[] { HubFormat.PlainText(note.Str("message")), HubFormat.Ago(item.Date("received_at")) }.Where(t => t.Length > 0)),
                isRead || isHistory ? null : Loc.hub_notifications_new(),
                Actions: GsHubShell.Actions(
                    GsHubShell.Browse(note.Str("action_label") is { Length: > 0 } label ? label : Loc.hub_open_page(), link),
                    isHistory ? null
                    : needsAnswer ? Change(hub, Loc.hub_notifications_acknowledge(), GsNetPolyfills.Patch, $"{url}/acknowledge")
                    : !isRead ? Change(hub, Loc.hub_notifications_read(), GsNetPolyfills.Patch, $"{url}/read")
                    : Change(hub, Loc.hub_notifications_dismiss(), GsNetPolyfills.Patch, $"{url}/dismiss"))) {
                ValueHue = isRead || isHistory ? -1 : 0
            };
        }
    }
}
