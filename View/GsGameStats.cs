using System;
using System.Collections.Generic;
using System.Globalization;
using GsPlugin.Api;
using GsPlugin.Infrastructure;

namespace GsPlugin.View {
    /// <summary>The message behind "Game Scrobbler stats" in a game's context menu.</summary>
    internal static class GsGameStats {
        public static string Format(string gameName, GameDataRes response) {
            // GetGameData returns null for every transport failure; a response without a game is
            // the server saying it has no record of it.
            if (response == null) {
                return Loc.game_stats_unavailable();
            }

            var data = response.game;
            if (data == null) {
                return Loc.game_stats_not_synced();
            }

            var hours = Math.Round(data.playtime_sec / 3600.0, 1).ToString("0.#", CultureInfo.CurrentCulture);
            var lines = new List<string> {
                gameName ?? string.Empty,
                string.Empty,
                Loc.game_stats_playtime(hours),
                Loc.game_stats_play_count(data.play_count.ToString(CultureInfo.CurrentCulture))
            };
            if (!string.IsNullOrEmpty(data.completion_status_name)) {
                lines.Add(Loc.game_stats_completion(data.completion_status_name));
            }

            if ((data.achievement_count_total ?? 0) > 0) {
                lines.Add(Loc.game_stats_achievements(
                    (data.achievement_count_unlocked ?? 0).ToString(CultureInfo.CurrentCulture),
                    data.achievement_count_total.Value.ToString(CultureInfo.CurrentCulture)));
            }

            return string.Join(Environment.NewLine, lines);
        }
    }
}
