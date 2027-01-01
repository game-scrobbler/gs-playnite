using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using Playnite;

namespace GsPlugin.View {
    /// <summary>What happened when: as a list, as covers or as a calendar.</summary>
    internal static partial class GsHubPages {
        private const string SessionEvent = "session";
        private const string AchievementEvent = "achievement_unlocked";
        private const string AddedEvent = "game_added";
        private const string FirstPlayedEvent = "first_played";
        private const int MonthEvents = 1000;
        private const int MaxMonthEvents = 20 * MonthEvents;
        private const int MonthChoices = 36;

        private static async Task<HubContent> LoadTimelineAsync(IGsHubClient hub, HubQuery query, CancellationToken ct) {
            var layout = query.Get("layout", "list");
            var isCalendar = layout == "calendar";
            var thisMonth = new DateOnly(DateTime.Now.Year, DateTime.Now.Month, 1);
            var month = DateOnly.TryParseExact(query.Get("month"), "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var chosen)
                ? chosen
                : isCalendar ? thisMonth : (DateOnly?)null;
            Task<JsonElement> Read(int offset) => GetAsync(hub, Url("hub/timeline",
                ("eventTypes", query.Get("type")),
                ("source", query.Get("source")),
                ("search", query.Search),
                ("from", Instant(month)),
                ("to", Instant(month?.AddMonths(1))),
                ("limit", Text(isCalendar ? MonthEvents : PageSize)),
                ("offset", Text(offset))), ct);
            var bodyTask = Read(isCalendar ? 0 : query.Offset);
            var sourceTask = SourceFilterAsync(hub, query, "source", ct);
            await Task.WhenAll(bodyTask, sourceTask);
            var body = bodyTask.Result;
            var events = body.Items("events").ToList();
            if (isCalendar) {
                // A calendar has no pages, so a busy month is read to its end.
                var total = body.Num("pagination.total") ?? 0;
                for (var offset = MonthEvents; offset < total && offset < MaxMonthEvents; offset += MonthEvents) {
                    events.AddRange((await Read(offset)).Items("events"));
                }
            }

            var content = isCalendar ? new HubContent() : Paged(body, query);
            var months = Enumerable.Range(0, MonthChoices).Select(i => thisMonth.AddMonths(-i)).ToList();
            if (month is { } shown && !months.Contains(shown)) {
                months.Add(shown);
            }

            content.Filters.AddRange([
                new HubFilter("layout", Loc.hub_filter_layout(), layout, [
                    new("list", Loc.hub_filter_list()),
                    new("covers", Loc.hub_layout_covers()),
                    new("calendar", Loc.hub_layout_calendar())
                ]) { IsTabs = true },
                new HubFilter("type", Loc.hub_filter_show(), query.Get("type"), [
                    All,
                    new(SessionEvent, Loc.native_dashboard_sessions()),
                    new(AchievementEvent, Loc.hub_tab_achievements()),
                    new(AddedEvent, Loc.hub_event_game_added()),
                    new(FirstPlayedEvent, Loc.hub_event_first_played())
                ]),
                sourceTask.Result,
                new HubFilter("month", Loc.hub_filter_month(), month == null ? string.Empty : MonthKey(month.Value), [
                    .. isCalendar ? [] : new[] { All },
                    .. months.Select(m => new HubOption(MonthKey(m), m.ToString("Y", Loc.Culture)))
                ])
            ]);

            var days = events
                .Where(e => e.Date("timestamp") != null)
                .GroupBy(e => DateOnly.FromDateTime(e.Date("timestamp")!.Value.LocalDateTime))
                .OrderByDescending(g => g.Key)
                .Select(g => (date: g.Key, entries: DayEntries(query, g).ToList()))
                .ToList();
            if (isCalendar) {
                AddCalendar(content, query, month!.Value, days);
            }
            else if (layout == "covers") {
                content.Blocks.Add(new HubRows(null, days
                    .SelectMany(d => d.entries.Where(e => e.row.IsGame).Select(e => e.row with { Caption = Join(d.date.ToString("d", CultureInfo.CurrentCulture), e.row.Value), Badges = [] }))
                    .ToList(), Loc.hub_empty(), HubLayout.Covers));
            }
            else {
                content.Blocks.AddRange(days.Select(d => new HubRows(DayTitle(d.date), d.entries.Select(e => e.row).ToList(), string.Empty)));
                if (days.Count == 0) {
                    content.Blocks.Add(new HubText(null, Loc.hub_empty()));
                }
            }

            return content;
        }

        private static string MonthKey(DateOnly month) => month.ToString("yyyy-MM", CultureInfo.InvariantCulture);

        /// <summary>The start of a day for the user, as the server expects it.</summary>
        private static string? Instant(DateOnly? day) =>
            day?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);

        private static string DayTitle(DateOnly date) => (DateOnly.FromDateTime(DateTime.Now).DayNumber - date.DayNumber) switch {
            0 => Loc.hub_day_today(date.ToString("D", Loc.Culture)),
            1 => Loc.hub_day_yesterday(date.ToString("D", Loc.Culture)),
            _ => date.ToString("D", Loc.Culture)
        };

        private static void AddCalendar(HubContent content, HubQuery query, DateOnly month, IReadOnlyList<(DateOnly date, List<(string text, int kind, HubRow row)> entries)> days) {
            HubAction Month(string label, DateOnly target) => new(label, _ => {
                query.Set("month", MonthKey(target));
                query.Set("day", string.Empty);
                return Task.FromResult<string?>(null);
            });

            var today = DateOnly.FromDateTime(DateTime.Now);
            DateOnly? selected = DateOnly.TryParseExact(query.Get("day"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) && day.Year == month.Year && day.Month == month.Month ? day : null;
            var next = month.AddMonths(1);
            content.Blocks.Add(new HubButtons(GsHubShell.Actions(
                Month(month.AddMonths(-1).ToString("Y", Loc.Culture), month.AddMonths(-1)),
                next <= today ? Month(next.ToString("Y", Loc.Culture), next) : null)));
            content.Blocks.Add(new HubMonth(
                month,
                days.ToDictionary(d => d.date, d => (IReadOnlyList<HubDayItem>)d.entries.Select(e => new HubDayItem(e.text, e.kind)).ToList()),
                today,
                selected,
                date => new HubAction(DayTitle(date), _ => {
                    query.Set("day", date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                    return Task.FromResult<string?>(null);
                })));
            if (selected is { } shown) {
                content.Blocks.Insert(content.Blocks.Count - 1, new HubRows(DayTitle(shown), days.FirstOrDefault(d => d.date == shown).entries?.Select(e => e.row).ToList() ?? [], Loc.hub_empty()));
            }
        }

        /// <summary>One entry for a game and day, one for all games added that day, and every achievement.</summary>
        private static IEnumerable<(string text, int kind, HubRow row)> DayEntries(HubQuery query, IEnumerable<JsonElement> events) {
            var all = events.OrderByDescending(e => e.Date("timestamp")).ToList();
            var games = all.Where(e => e.Str("type") != AchievementEvent)

                // Editions of a game have other ids but the same title.
                .GroupBy(e => (e.Str("game.title") ?? string.Empty).Trim(), StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            var added = games.Where(g => g.All(e => e.Str("type") == AddedEvent)).ToList();
            var entries = new List<(DateTimeOffset? time, string text, int kind, HubRow row)>();
            if (added.Count > 1) {
                var text = HubFormat.Count(added.Count, Loc.hub_event_game_added_one, Loc.hub_event_games_added);
                var rows = added.Select(g => GameEntry(query, g.ToList()).row).ToList();
                entries.Add((added[0].First().Date("timestamp"), text, KindHue(AddedEvent), new HubRow(text, string.Join(", ", added.Take(4).Select(g => g.Key)) + (added.Count > 4 ? ", ..." : string.Empty)) {
                    Mark = Mark(AddedEvent),
                    Expand = _ => Task.FromResult<IReadOnlyList<HubRow>>(rows)
                }));
            }

            foreach (var game in games.Where(g => added.Count <= 1 || !added.Contains(g))) {
                var (kind, row) = GameEntry(query, game.ToList());
                entries.Add((game.First().Date("timestamp"), row.Title, kind, row));
            }

            entries.AddRange(all.Where(e => e.Str("type") == AchievementEvent).Select(e => {
                var name = e.Str("metadata.achievementName") ?? e.Str("game.title") ?? string.Empty;
                return (e.Date("timestamp"), name, KindHue(AchievementEvent), new HubRow(
                    name,
                    Join(e.Str("game.title"), HubFormat.Time(e.Date("timestamp")), HubFormat.Platform(e.Str("platform"))),
                    Loc.hub_event_achievement(),
                    e.Str("metadata.iconUrl"),
                    Open: OpenGame(query, e.Str("game.gameId"), e.Str("game.title")) is { } open ? open with { Label = name } : null) {
                    ValueHue = KindHue(AchievementEvent),
                    Mark = HubRow.IsWebImage(e.Str("metadata.iconUrl")) ? null : Mark(AchievementEvent)
                });
            }));
            return entries.OrderByDescending(e => e.time).Select(e => (e.text, e.kind, e.row));
        }

        private static (int kind, HubRow row) GameEntry(HubQuery query, IReadOnlyList<JsonElement> events) {
            var title = events[0].Str("game.title") ?? string.Empty;
            var sessions = events.Where(e => e.Str("type") == SessionEvent).ToList();
            var first = events.Any(e => e.Str("type") == FirstPlayedEvent);
            var isAdded = events.Any(e => e.Str("type") == AddedEvent);
            var kind = first ? FirstPlayedEvent : sessions.Count > 0 ? SessionEvent : AddedEvent;
            var time = events.Count == 1 && events[0].Date("metadata.estimatedUntil") is { } until
                ? Loc.hub_event_between(HubFormat.Time(events[0].Date("timestamp")), HubFormat.Time(until))
                : HubFormat.Time(events[0].Date("timestamp"));
            var seconds = sessions.Sum(s => s.Num("metadata.sessionDuration") ?? 0);
            var matches = sessions.Select(s => (session: s, facts: MatchFacts(MatchOf(s)))).Where(m => m.facts.Count > 0).ToList();
            var details = sessions.Count == 1
                ? matches.SelectMany(m => m.facts).ToList()
                : matches.Select(m => new HubRow(HubFormat.Time(m.session.Date("timestamp")), null, m.session.Num("metadata.sessionDuration") is > 0 and var played ? HubFormat.Duration(played) : null) {
                    Badges = MatchBadges(MatchOf(m.session)),
                    Expand = _ => Task.FromResult<IReadOnlyList<HubRow>>(m.facts)
                }).ToList();
            return (KindHue(kind), new HubRow(
                title,
                Join(
                    time,
                    string.Join(", ", events.Select(e => HubFormat.Platform(e.Str("metadata.source") ?? e.Str("platform"))).Where(p => p.Length > 0).Distinct()),
                    sessions.Count > 1 ? HubFormat.Count(sessions.Count, Loc.hub_event_session_one, Loc.hub_event_sessions) : null,
                    first ? Loc.hub_event_first_played() : null,
                    isAdded && kind != AddedEvent ? Loc.hub_event_game_added() : null),
                seconds > 0 ? HubFormat.Duration(seconds) : kind == AddedEvent ? Loc.hub_event_game_added() : kind == FirstPlayedEvent ? Loc.hub_event_first_played() : null,
                Open: OpenGame(query, events[0].Str("game.gameId"), title),
                IsGame: true) {
                ValueHue = KindHue(kind),
                Badges = sessions.Count == 1 ? MatchBadges(MatchOf(sessions[0])) : [],
                Expand = details.Count == 0 ? null : _ => Task.FromResult<IReadOnlyList<HubRow>>(details)
            });
        }

        /// <summary>What Overwolf recorded about the match in a session. Undefined for most sessions.</summary>
        private static JsonElement MatchOf(JsonElement session) =>
            session.Flag("metadata.gepEnriched") ? session.At("metadata.matchData") : default;

        private static bool HasScore(JsonElement match) => (match.Num("kills") ?? match.Num("deaths") ?? match.Num("assists")) != null;

        private static string Outcome(JsonElement match) => match.Str("outcome")?.Trim().ToLowerInvariant() switch {
            null => string.Empty,
            "victory" => Loc.hub_match_victory(),
            "defeat" => Loc.hub_match_defeat(),
            "draw" => Loc.hub_match_draw(),
            var other => Loc.Culture.TextInfo.ToTitleCase(other)
        };

        private static List<HubBadge> MatchBadges(JsonElement match) {
            var badges = new List<HubBadge>();
            if (HasScore(match)) {
                badges.Add(new HubBadge(
                    null,
                    $"{HubFormat.Number(match.Num("kills"))} / {HubFormat.Number(match.Num("deaths"))} / {HubFormat.Number(match.Num("assists"))}",
                    $"{Loc.hub_match_kills()} / {Loc.hub_match_deaths()} / {Loc.hub_match_assists()}"));
            }

            if (Outcome(match) is { Length: > 0 } outcome) {
                badges.Add(new HubBadge(null, outcome, outcome));
            }

            if (match.Str("map") is { Length: > 0 } map) {
                badges.Add(new HubBadge("\uE707", map, Loc.hub_match_map()));
            }
            else if (match.Str("character") is { Length: > 0 } character) {
                badges.Add(new HubBadge("\uE77B", character, Loc.hub_match_character()));
            }

            return badges;
        }

        private static List<HubRow> MatchFacts(JsonElement match) {
            var kills = match.Num("kills") ?? 0;
            var deaths = match.Num("deaths") ?? 0;
            var facts = new List<(string name, string? value)>();
            if (HasScore(match)) {
                facts.AddRange([
                    (Loc.hub_match_kills(), HubFormat.Number(kills)),
                    (Loc.hub_match_deaths(), HubFormat.Number(deaths)),
                    (Loc.hub_match_assists(), HubFormat.Number(match.Num("assists"))),
                    (Loc.hub_match_ratio(), deaths > 0 ? (kills / deaths).ToString("0.00", CultureInfo.CurrentCulture) : kills > 0 ? "\u221E" : "0")
                ]);
            }

            facts.AddRange([
                (Loc.hub_match_outcome(), Outcome(match)),
                (Loc.hub_match_mode(), Join(match.Str("game_mode"), match.Flag("is_ranked") ? Loc.hub_match_ranked() : null)),
                (Loc.hub_match_map(), match.Str("map")),
                (Loc.hub_match_character(), match.Str("character")),
                (Loc.hub_match_rounds(), match.Num("rounds_played") is > 0 and var rounds ? HubFormat.Number(rounds) : null),
                (Loc.hub_match_id(), match.Str("match_id"))
            ]);
            return facts.Where(f => !string.IsNullOrEmpty(f.value)).Select(f => new HubRow(f.name, null, f.value)).ToList();
        }

        private static int KindHue(string type) => type switch {
            SessionEvent => 0,
            AddedEvent => 2,
            AchievementEvent => 3,
            _ => 6
        };

        private static HubMark Mark(string type) => new(type switch {
            AddedEvent => "\uE710",
            AchievementEvent => "\uE734",
            _ => "\uE768"
        }, KindHue(type));
    }
}
