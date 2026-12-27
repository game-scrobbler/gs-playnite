using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using GsPlugin.Api;

namespace GsPlugin.View {
    /// <summary>Lays out the universe: groups around the center, each with its most played games outside it.</summary>
    internal static class GsHubUniverse {
        public const string GenreKind = "genre";
        private const int SecondsPerHour = 3600;
        private const int MaxLabelledGames = 30;
        private const int MaxGroups = 12;
        private const int MaxGamesPerGroup = 14;

        internal sealed record Game(string Id, string Name, double Seconds);

        internal sealed record Group(string Name, IReadOnlyList<Game> Games);

        /// <summary>The largest groups of one kind. A game is listed in each group it belongs to.</summary>
        public static IReadOnlyList<Group> Read(JsonElement graph, string kind) {
            var games = new Dictionary<string, Game>();
            var groups = new Dictionary<string, (string name, List<Game> games)>();
            var genres = new Dictionary<string, string>();
            foreach (var node in graph.Items("nodes")) {
                if (node.Str("id") is not { } id || node.Str("label") is not { Length: > 0 } label) {
                    continue;
                }

                var type = node.Str("type");
                if (type == "game") {
                    games[id] = new Game(id.Replace("game_", string.Empty), label, (node.Num("timePlayed") ?? 0) * SecondsPerHour);
                    if (kind == GenreKind && node.Str("genre") is { Length: > 0 } genre) {
                        genres[id] = genre;
                    }
                }
                else if (type == kind) {
                    groups[id] = (label, []);
                }
            }

            foreach (var link in graph.Items("links")) {
                if (link.Str("source") is { } source && link.Str("target") is { } target
                    && games.TryGetValue(source, out var game) && groups.TryGetValue(target, out var group)) {
                    group.games.Add(game);
                    genres.Remove(source);
                }
            }

            // Only genres with playtime come as groups. The other games still name their genre.
            foreach (var (id, genre) in genres) {
                var key = $"{GenreKind}_{genre}";
                if (!groups.TryGetValue(key, out var group)) {
                    groups[key] = group = (genre, []);
                }

                group.games.Add(games[id]);
            }

            return groups.Values
                .Where(g => g.games.Count > 0)
                .Select(g => new Group(g.name, g.games.OrderByDescending(i => i.Seconds).ThenBy(i => i.Name, StringComparer.CurrentCulture).ToList()))
                .OrderByDescending(g => g.Games.Sum(i => i.Seconds))
                .ThenByDescending(g => g.Games.Count)
                .Take(MaxGroups)
                .ToList();
        }

        /// <summary>Draws each game once, next to the first group that has it, with a line to every other one.</summary>
        public static HubGraph Draw(IReadOnlyList<Group> groups, Func<Game, HubAction?> openGame, Func<Group, HubAction> openGroup) {
            var center = new Point(HubGraph.Width / 2, HubGraph.Height / 2);
            var nodes = new List<HubNode>();
            var placed = new Dictionary<string, Point>();
            var links = new GeometryGroup();
            var showsNames = groups.SelectMany(g => g.Games).Select(g => g.Id).Distinct().Count() <= MaxLabelledGames;
            var sector = 2 * Math.PI / groups.Count;
            var maxGame = Math.Max(1, groups.SelectMany(g => g.Games).Max(g => g.Seconds));
            var maxGroup = Math.Max(1, groups.Max(g => g.Games.Sum(i => i.Seconds)));

            // The canvas is wider than high, so circles around the center are ellipses.
            Point At(double angle, double distance) =>
                new(center.X + (Math.Cos(angle) * distance * 1.3), center.Y + (Math.Sin(angle) * distance));

            for (var i = 0; i < groups.Count; i++) {
                var group = groups[i];
                var angle = (i * sector) - (Math.PI / 2);
                var position = At(angle, 190);
                links.Children.Add(new LineGeometry(center, position));

                var shown = group.Games.Take(MaxGamesPerGroup).ToList();
                var own = shown.Where(g => !placed.ContainsKey(g.Id)).ToList();
                for (var j = 0; j < own.Count; j++) {
                    var spread = (((j + 0.5) / own.Count) - 0.5) * sector * 0.85;
                    var point = At(angle + spread, 290 + ((j % 3) * 40));
                    placed[own[j].Id] = point;
                    nodes.Add(new HubNode(point.X, point.Y, 9 + (19 * Math.Sqrt(own[j].Seconds / maxGame)), own[j].Name,
                        $"{own[j].Name}: {HubFormat.Duration(own[j].Seconds)}", false, showsNames, openGame(own[j])));
                }

                foreach (var game in shown) {
                    links.Children.Add(new LineGeometry(position, placed[game.Id]));
                }

                var seconds = group.Games.Sum(g => g.Seconds);
                nodes.Add(new HubNode(position.X, position.Y, 24 + (30 * Math.Sqrt(seconds / maxGroup)), group.Name,
                    $"{group.Name}: {HubFormat.Duration(seconds)}, {HubFormat.Number(group.Games.Count)}", true, true, openGroup(group)));
            }

            links.Freeze();
            return new HubGraph(links, nodes);
        }
    }
}
