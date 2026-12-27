using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using Playnite;

namespace GsPlugin.View {
    /// <summary>
    /// The figures on the native dashboard, computed from the local Playnite library. Nothing here
    /// touches the network, so the dashboard works offline and without a linked account.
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
        public IReadOnlyList<Day> Days { get; private init; } = [];
        public IReadOnlyList<Row> MostPlayed { get; private init; } = [];
        public IReadOnlyList<Row> RecentlyPlayed { get; private init; } = [];
        public IReadOnlyList<Row> Sources { get; private init; } = [];
        public bool HasRecentActivity { get; private init; }
        public bool HasPlayedGames { get; private init; }

        /// <param name="games">The games to report on, already limited to the ones the plugin syncs.</param>
        /// <param name="sessions">All sessions in the library; those of other games are ignored.</param>
        /// <param name="sourceName">Display name of a game's source, or null when it has none.</param>
        /// <param name="now">Current time, in the zone whose calendar days the chart shows.</param>
        public static GsNativeDashboardData Build(
            IReadOnlyCollection<Game> games,
            IEnumerable<GameSession> sessions,
            Func<Game, string?> sourceName,
            DateTimeOffset now) {
            var sessionIds = games.SelectMany(g => g.SessionIds ?? []).ToHashSet();
            var ownSessions = sessions.Where(s => sessionIds.Contains(s.Id)).ToList();

            // Totals cover hidden games, as synced totals do, but the lists never name one.
            var played = games.Where(g => g.PlayTime > 0).ToList();
            var listed = games.Where(g => !g.Hidden).ToList();
            var days = BuildDays(ownSessions, now);

            return new GsNativeDashboardData {
                TotalPlaytime = FormatDuration(games.Sum(g => (long)g.PlayTime)),
                GameCount = FormatNumber(games.Count),
                PlayedCount = FormatNumber(played.Count),
                SessionCount = FormatNumber(ownSessions.Count),
                Days = days,
                HasRecentActivity = days.Any(d => d.BarHeight > 0),
                HasPlayedGames = played.Count > 0,
                MostPlayed = WithBars(listed
                    .Where(g => g.PlayTime > 0)
                    .OrderByDescending(g => g.PlayTime)
                    .Take(ListLength)
                    .Select(g => (g.Name ?? string.Empty, (long)g.PlayTime))),
                RecentlyPlayed = listed
                    .Where(g => g.LastPlayedDate.HasValue)
                    .OrderByDescending(g => g.LastPlayedDate)
                    .Take(ListLength)
                    .Select(g => new Row(
                        g.Name ?? string.Empty,
                        g.LastPlayedDate!.Value.ToOffset(now.Offset).ToString("d", CultureInfo.CurrentCulture),
                        0))
                    .ToList(),
                Sources = WithBars(played
                    .GroupBy(g => sourceName(g) ?? g.LibraryId)
                    .Select(group => (name: group.Key, seconds: group.Sum(g => (long)g.PlayTime)))
                    .OrderByDescending(s => s.seconds)
                    .Take(ListLength))
            };
        }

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

        /// <summary>A session counts in full on the day it started.</summary>
        private static List<Day> BuildDays(IEnumerable<GameSession> sessions, DateTimeOffset now) {
            var perDay = sessions
                .Where(s => s.Date.HasValue)
                .GroupBy(s => s.Date!.Value.ToOffset(now.Offset).Date)
                .ToDictionary(g => g.Key, g => g.Sum(s => (long)s.Length));

            var dates = Enumerable.Range(0, DayCount)
                .Select(i => now.Date.AddDays(i - DayCount + 1))
                .Select(date => (date: date, seconds: perDay.GetValueOrDefault(date)))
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

        private static List<Row> WithBars(IEnumerable<(string name, long seconds)> items) {
            var list = items.ToList();
            var max = list.Count > 0 ? list.Max(i => i.seconds) : 0;
            return list
                .Select(i => new Row(i.name, FormatDuration(i.seconds), max > 0 ? (double)i.seconds / max : 0))
                .ToList();
        }

        /// <summary>Anything above zero stays visible, however small next to the maximum.</summary>
        private static double BarHeight(long value, long max) =>
            value <= 0 ? 0 : Math.Max(2, MaxBarHeight * value / max);

        private static string FormatNumber(long value) => value.ToString("N0", CultureInfo.CurrentCulture);
    }
}
