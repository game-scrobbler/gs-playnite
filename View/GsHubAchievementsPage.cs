#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;

namespace GsPlugin.View {
    /// <summary>The user's achievements: by game, by rarity, by month, the rarest or all of them.</summary>
    internal static partial class GsHubPages {
        private const string AchievementsUrl = "hub/achievements";

        /// <summary>The rarest first.</summary>
        private static readonly string[] Rarities = ["ultra_rare", "rare", "uncommon", "common"];

        private static async Task<HubContent> LoadAchievementsAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var view = query.Get("view", "by_game");
            var source = query.Get("source");
            var rarity = view == "list" ? query.Get("rarity") : string.Empty;
            var sort = query.Get("sort", "unlocked_date");
            var gameSort = query.Get("gameSort", "completion");
            var bodyTask = GetAsync(hub, Url(AchievementsUrl,
                ("view", view),
                ("rarity", rarity),
                ("source", source),
                ("gameSearch", view is "list" or "by_game" ? query.Search : null),
                ("sortBy", view == "list" ? sort : null),
                ("byGameSortBy", view == "by_game" ? gameSort : null),
                ("limit", Text(PageSize)),
                ("offset", Text(query.Offset))), ct);
            var sourceTask = SourceFilterAsync(hub, query, "source", ct);
            await Task.WhenAll(bodyTask, sourceTask);
            var body = bodyTask.Result;

            // Not one on the whole account, so there is nothing to search or sort either.
            if (source.Length == 0 && body.Num("summary.totalUnlocked") is null or 0 && body.Num("summary.totalGamesWithAchievements") is null or 0) {
                var hint = GsDataManager.DataOrNull?.SyncAchievements == false
                    ? Loc.hub_achievements_start_off(Loc.sync_achievements_label())
                    : Loc.hub_achievements_start_hint();
                return new HubContent { HidesSearch = true, Blocks = { new HubStart("\uE734", Loc.hub_achievements_start(), hint, []) } };
            }

            var hidesSearch = view is not ("list" or "by_game");
            var content = view == "by_rarity" ? new HubContent { HidesSearch = true } : Paged(body, query, hidesSearch);
            content.Filters.Add(new HubFilter("view", Loc.hub_filter_show(), view, [
                new("by_game", Loc.hub_achievements_by_game()),
                new("list", Loc.hub_achievements_all()),
                new("by_rarity", Loc.hub_achievements_by_rarity()),
                new("timeline", Loc.hub_achievements_by_month()),
                new("showcase", Loc.hub_achievements_showcase())
            ]) { IsTabs = true });
            if (view == "list") {
                content.Filters.Add(new HubFilter("rarity", Loc.hub_filter_rarity(), rarity, [All, .. Rarities.Select(r => new HubOption(r, Rarity(r)))]));
                content.Filters.Add(new HubFilter("sort", Loc.hub_filter_sort(), sort, [
                    new("unlocked_date", Loc.hub_achievements_latest()),
                    new("rarity", Loc.hub_filter_rarity()),
                    new("name", Loc.hub_sort_name()),
                    new("game", Loc.hub_column_game())
                ]));
            }
            else if (view == "by_game") {
                content.Filters.Add(new HubFilter("gameSort", Loc.hub_filter_sort(), gameSort, [
                    new("completion", Loc.hub_achievements_completion()),
                    new("name", Loc.hub_sort_name()),
                    new("playtime", Loc.hub_sort_playtime())
                ]));
            }

            content.Filters.Add(sourceTask.Result);

            var summary = body.At("summary");

            // Some platforms do not say how many achievements a game has.
            var isTotalKnown = summary.At("achievementTotalKnown").ValueKind != JsonValueKind.False;
            content.Blocks.Add(new HubTiles([
                new(Loc.hub_achievements_unlocked(), HubFormat.Number(summary.Num("totalUnlocked")), isTotalKnown ? Loc.hub_achievements_of(HubFormat.Number(summary.Num("totalAchievements"))) : null),
                new(Loc.hub_achievements_games(), HubFormat.Number(summary.Num("totalGamesWithAchievements")), isTotalKnown ? Loc.hub_achievements_average(HubFormat.Percent(summary.Num("completionRate"))) : null),
                new(Loc.hub_achievements_ultra_rare(), HubFormat.Number(summary.Num("ultraRareCount")), Loc.hub_achievements_below(HubFormat.Percent(5))),
                new(Loc.hub_achievements_last(), HubFormat.Date(summary.Date("latestUnlockDate")) is { Length: > 0 } date ? date : "-")
            ]));
            if (view != "timeline") {
                content.Blocks.Add(new HubText(null, Loc.hub_achievements_legend(HubFormat.Percent(5), HubFormat.Percent(15), HubFormat.Percent(50))));
            }

            content.Blocks.Add(view switch {
                "by_rarity" => new HubRows(null, body.Items("tiers").Where(t => Rarities.Contains(t.Str("rarity"))).Select(t => {
                    var tier = t.Str("rarity")!;
                    return Group(hub, query, Rarity(tier), t.Num("count"), ("rarity", tier), ("sortBy", "rarity"), ("source", source)) with {
                        Progress = t.Num("count") / Math.Max(1, body.Items("tiers").Max(x => x.Num("count") ?? 0)),
                        ValueHue = RarityHue(tier)
                    };
                }).ToList(), Loc.hub_achievements_none()),
                "timeline" => new HubRows(null, body.Items("months").Where(m => m.Str("month") != null).Select(m => {
                    var month = m.Str("month")!;
                    var title = DateTime.TryParseExact(month, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date.ToString("Y", Loc.Culture) : month;
                    return Group(hub, query, title, m.Num("count"), ("month", month), ("source", source)) with {
                        Detail = m.Str("rarestName") is { } name ? Loc.hub_achievements_rarest(name) : null,
                        Progress = m.Num("count") / Math.Max(1, body.Items("months").Max(x => x.Num("count") ?? 0))
                    };
                }).ToList(), Loc.hub_achievements_none()),
                "by_game" => new HubRows(null, body.Items("games").Select(g => AchievementGame(hub, query, body, g, source)).ToList(), Loc.hub_achievements_none()),
                "showcase" => new HubRows(null, body.Items("achievements").Select((a, i) => AchievementRow(a) with {
                    Title = $"{i + 1}. {a.Str("name")}",
                    Detail = string.Join("\n", new[] { a.Str("description")?.Trim(), a.Str("gameName") }.Where(t => !string.IsNullOrEmpty(t)))
                }).ToList(), Loc.hub_achievements_none(), HubLayout.Cards),
                _ => new HubRows(null, body.Items("achievements").Select(AchievementRow).ToList(), Loc.hub_achievements_none())
            });
            return content;
        }

        private static HubRow AchievementGame(IGsHubClient hub, HubQuery query, JsonElement body, JsonElement game, string source) {
            var id = game.Str("gameId");
            var title = game.Str("gameName") ?? string.Empty;
            var isTotalKnown = game.At("totalKnown").ValueKind != JsonValueKind.False;
            var platforms = source.Length > 0
                ? [source]
                : game.Items("platforms").Where(p => p.ValueKind == JsonValueKind.String).Select(p => p.GetString()).Append(game.Str("platform")).ToList();
            var own = game.Num("gameId") > 0 ? ("gameId", id) : ("externalGameId", game.Str("externalGameId"));
            return Group(hub, query, title, null, own, ("source", source)) with {
                Detail = Join(
                    string.Join(", ", platforms.Select(HubFormat.Platform).Where(p => p.Length > 0).Distinct()),
                    isTotalKnown
                        ? Loc.hub_library_achievements(HubFormat.Number(game.Num("unlocked")), HubFormat.Number(game.Num("total")))
                        : Loc.hub_achievements_count(HubFormat.Number(game.Num("unlocked")))),
                Value = isTotalKnown ? HubFormat.Percent(game.Num("completionPct")) : null,
                Progress = isTotalKnown ? game.Num("completionPct") / 100 : null,
                ImageUrl = Cover(body, id),
                IsGame = true,
                Actions = OpenGame(query, id, title) is { } open ? [open with { Label = Loc.hub_open_game() }] : null
            };
        }

        /// <summary>A row that shows its achievements below itself, and all of them on a page of their own.</summary>
        private static HubRow Group(IGsHubClient hub, HubQuery query, string title, double? count, params (string key, string? value)[] filter) {
            async Task<JsonElement> ReadAsync(int offset, CancellationToken ct) => await GetAsync(hub, Url(AchievementsUrl,
                [("view", "list"), .. filter, ("limit", Text(PageSize)), ("offset", Text(offset))]), ct);

            var all = Go(query, Loc.hub_achievements_show_all(), title, async (_, page, ct) => {
                var body = await ReadAsync(page.Offset, ct);
                var content = Paged(body, page);
                content.Blocks.Add(new HubRows(null, body.Items("achievements").Select(AchievementRow).ToList(), Loc.hub_achievements_none()));
                return content;
            });
            return new HubRow(title, Value: count == null ? null : HubFormat.Number(count)) {
                Expand = async ct => {
                    var body = await ReadAsync(0, ct);
                    var rows = body.Items("achievements").Select(AchievementRow).ToList();
                    if (rows.Count == 0) {
                        rows.Add(new HubRow(Loc.hub_achievements_none()));
                    }
                    else if (body.Num("pagination.total") > rows.Count) {
                        rows.Add(new HubRow(Loc.hub_achievements_more(HubFormat.Number(body.Num("pagination.total") - rows.Count)), Actions: [all]));
                    }

                    return rows;
                }
            };
        }

        private static HubRow AchievementRow(JsonElement achievement) {
            var rarity = achievement.Str("rarity");
            return new HubRow(
                achievement.Str("name") ?? string.Empty,
                Join(
                    achievement.Str("gameName"),
                    achievement.Str("description")?.Trim(),
                    HubFormat.Date(achievement.Date("unlockDate"))),
                achievement.Num("globalPercentage") is { } percent
                    ? Rarity(rarity).Length > 0 ? $"{Rarity(rarity)} ({HubFormat.Percent(percent)})" : HubFormat.Percent(percent)
                    : Rarity(rarity),
                achievement.Str("iconUrl")) {
                ValueHue = RarityHue(rarity),
                Mark = HubRow.IsWebImage(achievement.Str("iconUrl")) ? null : Mark(AchievementEvent)
            };
        }

        private static string Rarity(string? rarity) => rarity switch {
            "ultra_rare" => Loc.hub_rarity_ultra_rare(),
            "rare" => Loc.hub_rarity_rare(),
            "uncommon" => Loc.hub_rarity_uncommon(),
            "common" => Loc.hub_rarity_common(),
            _ => string.Empty
        };

        /// <summary>Common ones have no color, so that the others stand out.</summary>
        private static int RarityHue(string? rarity) => rarity switch {
            "ultra_rare" => 3,
            "rare" => 6,
            "uncommon" => 2,
            _ => -1
        };
    }
}
