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
using Playnite;

namespace GsPlugin.View {
    /// <summary>Where the figures on Home and Stats come from and how fresh they are.</summary>
    internal static partial class GsHubPages {
        private const string AllTime = "all_time";
        private const string SupportAddress = "support@gamescrobbler.com";

        /// <summary>Gives every figure that has an explanation a button that opens it.</summary>
        private static List<HubTile> Explain(HubQuery query, string source, string period, IEnumerable<HubTile> tiles) =>
            tiles.Select(tile => Explanation(tile.Label, period == AllTime) is not { } text ? tile : tile with {
                Info = Go(query, Loc.hub_metric_open(tile.Label), tile.Label, (hub, detail, ct) => LoadMetricAsync(hub, detail, tile, text, source, period, ct))
            }).ToList();

        /// <summary>In paragraphs. Null for a figure that explains itself.</summary>
        private static string? Explanation(string label, bool isAllTime) => new (string label, string[] text, string? period)[] {
            (Loc.native_dashboard_total_playtime(), [Loc.hub_metric_lifetime(), Loc.hub_metric_merge()], Loc.hub_metric_playtime_period()),
            (Loc.hub_period_week(), [Loc.hub_metric_week()], null),
            (Loc.native_dashboard_games(), [Loc.hub_metric_games(), Loc.hub_metric_merge()], Loc.hub_metric_all_time()),
            (Loc.native_dashboard_games_played(), [isAllTime ? Loc.hub_metric_played() : Loc.hub_metric_played_period(), Loc.hub_metric_merge()], null),
            (Loc.native_dashboard_sessions(), [Loc.hub_metric_sessions()], Loc.hub_metric_in_period()),
            (Loc.native_dashboard_streak(), [Loc.hub_metric_streak()], Loc.hub_metric_all_time()),
            (Loc.hub_stats_longest_streak(), [Loc.hub_metric_streak()], Loc.hub_metric_all_time()),
            (Loc.native_dashboard_achievements(), [Loc.hub_metric_achievements()], Loc.hub_metric_achievements_period()),
            (Loc.hub_achievements_completion(), [Loc.hub_metric_completion(), Loc.hub_metric_achievements()], Loc.hub_metric_completion_period()),
            (Loc.hub_achievements_ultra_rare(), [Loc.hub_metric_ultra_rare()], Loc.hub_metric_in_period()),
            (Loc.hub_stats_average_session(), [Loc.hub_metric_session_length()], Loc.hub_metric_in_period()),
            (Loc.hub_stats_longest_session(), [Loc.hub_metric_session_length()], Loc.hub_metric_all_time()),
            (Loc.hub_stats_favorite_day(), [Loc.hub_metric_favorite_day()], Loc.hub_metric_all_time()),
            (Loc.hub_stats_oldest_game(), [Loc.hub_metric_oldest_game()], Loc.hub_metric_all_time()),
            (Loc.hub_stats_matches_share(), [Loc.hub_metric_matches()], Loc.hub_metric_all_time()),
            (Loc.hub_tile_backlog(), [Loc.hub_metric_backlog()], null),
            (Loc.hub_tile_genre(), [Loc.hub_metric_top()], null),
            (Loc.hub_tile_franchise(), [Loc.hub_metric_top()], null)
        }.Where(e => e.label == label)
            .Select(e => string.Join("\n\n", e.text.Concat(new[] { isAllTime ? null : e.period, Loc.hub_metric_hidden() }.OfType<string>())))
            .FirstOrDefault();

        private static async Task<HubContent> LoadMetricAsync(IGsHubClient hub, HubQuery detail, HubTile tile, string text, string source, string period, CancellationToken ct) {
            var response = await hub.SendAsync(HttpMethod.Get, AccountsUrl, null, ct);
            var content = new HubContent {
                Blocks = {
                    new HubTiles([tile with { Info = null }]),
                    new HubText(null, source.Length == 0 ? text : $"{text}\n\n{Loc.hub_metric_source()}")
                }
            };
            if (response.IsSuccess) {
                content.Blocks.Add(new HubRows(Loc.hub_metric_freshness(), Freshness(hub, detail, response.Body, source), Loc.hub_account_none()));
            }
            else {
                content.Blocks.Add(new HubText(Loc.hub_metric_freshness(), DescribeFailure(response)));
            }

            var question = new HubField(Loc.hub_metric_question()) { MaxLength = 1500, IsMultiline = true };
            content.Blocks.Add(new HubText(Loc.hub_metric_report(), Loc.hub_metric_report_hint(SupportAddress)));
            content.Blocks.Add(new HubForm(null, [question], new HubAction(Loc.hub_metric_report_copy(), token =>
                question.Text.Trim() is { Length: > 0 } written
                    ? GsHubShell.Copy(Report(tile, source, period, written)).Run(token)
                    : Task.FromResult<string?>(Loc.hub_metric_report_empty()), Done: Loc.hub_copied())));
            return content;
        }

        /// <summary>The accounts behind the figure: those of the selected platform, or all of them.</summary>
        private static List<HubRow> Freshness(IGsHubClient hub, HubQuery detail, JsonElement body, string source) {
            var accounts = body.Items("connectedAccounts").Where(a => a.Str("id") != null).ToList();
            var selected = accounts.Where(a => string.Equals(a.Str("providerId"), source, StringComparison.OrdinalIgnoreCase)).ToList();
            return (selected.Count > 0 ? selected : accounts)
                .Select(a => (account: a, health: HealthOf(a)))
                .OrderBy(a => a.health)
                .Select(a => AccountRow(hub, detail, a.account, a.health) with { Actions = null })
                .ToList();
        }

        /// <summary>For support, so not translated.</summary>
        private static string Report(HubTile tile, string source, string period, string question) => string.Join("\n",
            "GameScrobbler data question",
            $"Metric: {tile.Label}",
            $"Value: {tile.Value}",
            $"Platform: {(source.Length == 0 ? "all" : source)}",
            $"Period: {period}",
            string.Empty,
            question);
    }
}
