using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using GsPlugin.Api;
using Playnite;

namespace GsPlugin.View {
    /// <summary>
    /// The figures on the native dashboard, formatted from the synced statistics the server
    /// returns for this install's account. The web hub shows the same ones.
    /// </summary>
    internal sealed class GsNativeDashboardData {
        public const int DayCount = 14;
        public const int ListLength = 10;

        /// <summary>Height in pixels of the longest day's bar.</summary>
        internal const double MaxBarHeight = 110;

        /// <summary>
        /// One labelled row of a list. <paramref name="Share"/> is its size next to the largest
        /// row, 0 to 1. It is laid out as a proportion because a fixed width gets clipped in a
        /// narrow window, which makes different values look the same.
        /// </summary>
        public sealed record Row(string Name, string Value, double Share) {
            public GridLength Filled => new(Share, GridUnitType.Star);
            public GridLength Rest => new(1 - Share, GridUnitType.Star);
        }

        /// <summary>One day of the activity chart.</summary>
        public sealed record Day(string Label, string Value, string Tooltip, double BarHeight);

        public string TotalPlaytime { get; private init; } = string.Empty;
        public string GameCount { get; private init; } = string.Empty;
        public string PlayedCount { get; private init; } = string.Empty;
        public string SessionCount { get; private init; } = string.Empty;
        public string CurrentStreak { get; private init; } = string.Empty;
        public string AchievementCount { get; private init; } = string.Empty;
        public IReadOnlyList<Day> Days { get; private init; } = [];
        public IReadOnlyList<Row> MostPlayed { get; private init; } = [];
        public IReadOnlyList<Row> Genres { get; private init; } = [];
        public IReadOnlyList<Row> Platforms { get; private init; } = [];
        public bool HasRecentActivity { get; private init; }
        public bool HasPlayedGames { get; private init; }

        /// <param name="stats">A response that has a summary.</param>
        /// <param name="utcToday">Last day of the chart. The server groups sessions by UTC day.</param>
        public static GsNativeDashboardData FromStats(StatsRes stats, DateOnly utcToday) {
            var summary = stats.summary;
            var days = BuildDays(stats.playtimeByDate ?? [], utcToday);
            var mostPlayed = TopRows((stats.playtime ?? []).Select(g => (g.gameTitle, g.playtime)));

            return new GsNativeDashboardData {
                TotalPlaytime = FormatDuration(summary.totalPlaytime),
                GameCount = FormatNumber(summary.totalGames),
                PlayedCount = FormatNumber(summary.totalPlayCount),
                SessionCount = FormatNumber(summary.totalSessions),
                CurrentStreak = FormatNumber(summary.currentStreak),
                AchievementCount = FormatNumber(summary.totalAchievementsUnlocked),
                Days = days,
                HasRecentActivity = days.Any(d => d.BarHeight > 0),
                HasPlayedGames = mostPlayed.Count > 0,
                MostPlayed = mostPlayed,
                Genres = TopRows((stats.genres ?? []).Select(g => (g.name, g.playtime))),
                Platforms = TopRows((stats.platforms ?? []).Select(p => (PlatformName(p.name), p.playtime)))
            };
        }

        /// <summary>The server names platforms by id, such as "steam".</summary>
        internal static string PlatformName(string? id) => id?.ToLowerInvariant() switch {
            null => string.Empty,
            "gog" => "GOG",
            "playstation" => "PlayStation",
            "battlenet" => "Battle.net",
            "itch" => "itch.io",
            _ => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(id.Replace('_', ' '))
        };

        internal static string FormatDuration(long seconds) {
            if (seconds > 0 && seconds < 60) {
                return Loc.native_dashboard_under_a_minute();
            }

            var hours = seconds / 3600;
            var minutes = (seconds % 3600) / 60;
            if (hours == 0) {
                return Loc.native_dashboard_minutes(FormatNumber(minutes));
            }

            // Minutes stop meaning anything next to a three-digit number of hours.
            return minutes == 0 || hours >= 100
                ? Loc.native_dashboard_hours(FormatNumber(hours))
                : Loc.native_dashboard_hours_minutes(FormatNumber(hours), FormatNumber(minutes));
        }

        private static List<Day> BuildDays(IEnumerable<StatsDayDto> played, DateOnly utcToday) {
            var perDay = played
                .Where(d => d.date != null)
                .GroupBy(d => d.date)
                .ToDictionary(g => g.Key, g => g.Sum(d => d.playtime));

            var dates = Enumerable.Range(0, DayCount)
                .Select(i => utcToday.AddDays(i - DayCount + 1))
                .Select(date => (date, seconds: perDay.GetValueOrDefault(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))))
                .ToList();
            var max = dates.Max(d => d.seconds);

            return dates.Select(d => {
                var value = d.seconds > 0 ? FormatDuration(d.seconds) : string.Empty;
                return new Day(
                    d.date.ToString("%d", CultureInfo.CurrentCulture),

                    // Only the longest day is labelled; the others are in the tooltip.
                    d.seconds > 0 && d.seconds == max ? value : string.Empty,
                    $"{d.date.ToString("D", CultureInfo.CurrentCulture)}: {FormatDuration(d.seconds)}",
                    BarHeight(d.seconds, max));
            }).ToList();
        }

        /// <summary>The largest entries first. The server sorts breakdowns by game count instead.</summary>
        private static List<Row> TopRows(IEnumerable<(string name, long seconds)> items) {
            var list = items
                .Where(i => i.seconds > 0 && !string.IsNullOrEmpty(i.name))
                .OrderByDescending(i => i.seconds)
                .Take(ListLength)
                .ToList();
            var max = list.Count > 0 ? list.Max(i => i.seconds) : 0;
            return list
                .Select(i => new Row(i.name, FormatDuration(i.seconds), (double)i.seconds / max))
                .ToList();
        }

        /// <summary>Anything above zero stays visible, however small next to the maximum.</summary>
        private static double BarHeight(long value, long max) =>
            value <= 0 ? 0 : Math.Max(2, MaxBarHeight * value / max);

        private static string FormatNumber(long value) => value.ToString("N0", CultureInfo.CurrentCulture);
    }
}
