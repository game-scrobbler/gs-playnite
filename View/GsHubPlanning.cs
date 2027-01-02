#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;

namespace GsPlugin.View {
    /// <summary>What the user plans and prefers, which the website shows too: the play queue, goals, saved views and page layout.</summary>
    internal static partial class GsHubPages {
        private const string QueueSection = "play-queue";
        private const string HomeSection = "home-modules";
        private const string PlanningPath = "planning";

        private static readonly string[] HomeModules = ["continue", "activity", "topGames", "breakdowns", "funFacts", "completion"];

        internal static string PlanningUrl(string section) => Url(PlanningPath, ("section", section));

        private static async Task<JsonElement> PlanningAsync(IGsHubClient hub, string section, CancellationToken ct) =>
            (await TryGetAsync(hub, PlanningUrl(section), ct)).At("value");

        /// <summary>Changes one entry of the plans.</summary>
        /// <param name="operation">What to change, read when the user confirms. Null when what they entered cannot be read.</param>
        /// <param name="invalid">What to say when the entry is not accepted.</param>
        /// <param name="full">What to say when there is no room for another one, with the limit.</param>
        private static HubAction Edit(IGsHubClient hub, string label, Func<object?> operation, string? confirm = null, string? done = null, Action? then = null, string? invalid = null, Func<string, string>? full = null) =>
            new(label, async ct => {
                if (operation() is not { } body) {
                    return invalid;
                }

                var response = await hub.SendAsync(HttpMethod.Post, $"{PlanningPath}/operations", body, ct);
                if (!response.IsSuccess) {
                    return response.Status switch {
                        400 when invalid != null => invalid,
                        422 when full != null && response.Body.Str("limit") is { } limit => full(limit),
                        _ => DescribeRefusal(response)
                    };
                }

                then?.Invoke();
                return null;
            }, confirm, done);

        /// <summary>Changes a whole part of the plans, starting from what is saved now so that nothing from another device is lost.</summary>
        /// <param name="edit">Changes the saved value. Returns an error to show, or null.</param>
        private static HubAction Plan(IGsHubClient hub, string label, string section, Func<JsonObject, string?> edit, string? confirm = null, Action? then = null) =>
            new(label, async ct => {
                var saved = await hub.SendAsync(HttpMethod.Get, PlanningUrl(section), null, ct);
                if (!saved.IsSuccess) {
                    return DescribeRefusal(saved);
                }

                var value = saved.Body.At("value") is { ValueKind: JsonValueKind.Object } old
                    ? JsonObject.Create(old)!
                    : new JsonObject { ["version"] = 1 };
                if (edit(value) is { } error) {
                    return error;
                }

                var response = await hub.SendAsync(HttpMethod.Put, PlanningPath, new { section, revision = (int)(saved.Body.Num("revision") ?? 0), value }, ct);
                if (!response.IsSuccess) {
                    return response.Status == 409 ? Loc.hub_error_changed_elsewhere() : DescribeRefusal(response);
                }

                then?.Invoke();
                return null;
            }, confirm);

        private static JsonArray List(JsonObject value, string name) {
            if (value[name] is not JsonArray list) {
                value[name] = list = [];
            }

            return list;
        }

        private static int IndexOf(JsonArray list, string key, string value) {
            for (var i = 0; i < list.Count; i++) {
                if (list[i]?[key]?.ToString() == value) {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Null for a game without an id.</summary>
        private static HubAction? QueueGame(IGsHubClient hub, string? id, string? title, string? slug, bool isQueued = false) =>
            !long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number <= 0 || string.IsNullOrEmpty(title)
                ? null
                : isQueued
                    ? Edit(hub, Loc.hub_queue_remove(), () => new { type = "queue.remove", gameId = number })
                    : Edit(hub, Loc.hub_queue_add(), () => new { type = "queue.add", game = new { gameId = number, title, slug } }, done: Loc.hub_queue_added(title), full: Loc.hub_queue_full) with { Reloads = true };

        private static HubRows Queue(IGsHubClient hub, HubQuery query, JsonElement queue) {
            var items = queue.Items("items").Where(i => i.Num("gameId") > 0).ToList();

            HubAction Move(string label, string id, string direction) =>
                Edit(hub, label, () => new { type = "queue.move", gameId = long.Parse(id, CultureInfo.InvariantCulture), direction });

            return new HubRows(Loc.hub_queue(), items.Select((item, i) => {
                var id = item.Str("gameId")!;
                return new HubRow(
                    item.Str("title") ?? string.Empty,
                    Value: $"{i + 1}",
                    Actions: GsHubShell.Actions(
                        i > 0 ? Move("↑", id, "earlier") with { Hint = Loc.hub_move_up() } : null,
                        i < items.Count - 1 ? Move("↓", id, "later") with { Hint = Loc.hub_move_down() } : null,
                        QueueGame(hub, id, item.Str("title"), null, isQueued: true)),
                    Open: OpenGame(query, id, item.Str("title")),
                    IsGame: true);
            }).ToList(), Loc.hub_queue_empty());
        }

        /// <summary>Picks for the time and mood the user has now.</summary>
        private static HubAction Tonight(HubQuery query) => Go(query, Loc.hub_tonight(), Loc.hub_tonight(), async (hub, pick, ct) => {
            var body = await GetAsync(hub, Url("picks",
                ("limit", "6"),
                ("mood", pick.Get("mood")),
                ("availableMinutes", pick.Get("minutes")),
                ("source", query.Get("source"))), ct);
            return new HubContent {
                Filters = { TimeFilter(pick), MoodFilter(pick) },
                Blocks = {
                    new HubText(null, Loc.hub_tonight_hint()),
                    new HubRows(null, body.Items("suggestions").Select(g => PlayNextRow(hub, pick, g)).ToList(), Loc.hub_empty(), HubLayout.Cards)
                }
            };
        }) with { IsPrimary = true };

        private static HubFilter MoodFilter(HubQuery query) => new("mood", Loc.hub_filter_mood(), query.Get("mood"), [
            All,
            new("relaxing", Loc.hub_mood_relaxing()),
            new("challenging", Loc.hub_mood_challenging()),
            new("short", Loc.hub_mood_short()),
            new("long", Loc.hub_mood_long())
        ]);

        private static HubFilter TimeFilter(HubQuery query) => new("minutes", Loc.hub_filter_time(), query.Get("minutes"), [
            new(string.Empty, Loc.hub_any_time()),
            .. new[] { 30, 45, 60, 90, 120, 240 }.Select(m => new HubOption(Text(m), HubFormat.Duration(m * 60)))
        ]);

        private static HashSet<string> HiddenModules(JsonElement layout) =>
            layout.Items("hidden").Where(h => h.ValueKind == JsonValueKind.String).Select(h => h.GetString()!).ToHashSet();

        private static HubAction CustomizeHome(HubQuery query) => Go(query, Loc.hub_home_customize(), Loc.hub_home_customize(), async (hub, _, ct) => {
            var hidden = HiddenModules(await PlanningAsync(hub, HomeSection, ct));
            return new HubContent {
                Blocks = {
                    new HubText(null, Loc.hub_home_customize_hint()),
                    new HubRows(null, HomeModules.Select(module => {
                        var isShown = !hidden.Contains(module);
                        return new HubRow(ModuleName(module), Value: OnOff(isShown), Actions: [
                            Plan(hub, isShown ? Loc.hub_action_hide() : Loc.hub_filter_show(), HomeSection, value => {
                                var list = List(value, "hidden");
                                for (var i = list.Count - 1; i >= 0; i--) {
                                    if (list[i]?.ToString() == module) {
                                        list.RemoveAt(i);
                                    }
                                }

                                if (isShown) {
                                    list.Add(module);
                                }

                                return null;
                            })
                        ]);
                    }).ToList(), string.Empty)
                }
            };
        });

        private static string ModuleName(string module) => module switch {
            "continue" => Loc.hub_home_continue(),
            "activity" => Loc.hub_home_activity(),
            "topGames" => Loc.native_dashboard_most_played(),
            "breakdowns" => Loc.hub_home_breakdowns(),
            "funFacts" => Loc.hub_home_facts(),
            _ => Loc.hub_stats_completion()
        };
    }
}
