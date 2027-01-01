#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using GsPlugin.Api;
using GsPlugin.Infrastructure;

namespace GsPlugin.View {
    /// <summary>A block with game covers that the dashboard looks up on disk.</summary>
    internal interface IHubCovers {
        IEnumerable<HubRow> Covers { get; }
    }

    internal sealed record HubUniverseGame(string Id, double Seconds, HubRow Row);

    internal sealed record HubUniverseGroup(string Name, IReadOnlyList<HubUniverseGame> Games, HubAction? Open) {
        public double Seconds => Games.Sum(g => g.Seconds);

        /// <summary>What can be done with all its games.</summary>
        public IReadOnlyList<HubAction> Actions { get; init; } = [];
    }

    /// <summary>The user's games around the groups they belong to. Most played first, in both lists.</summary>
    internal sealed record HubUniverse(IReadOnlyList<HubUniverseGroup> Groups, IReadOnlyList<HubUniverseGame> Games) : IHubCovers {
        public IEnumerable<HubRow> Covers => Games.Select(g => g.Row);
        public bool HasPlaytime => Games.Any(g => g.Seconds > 0);

        /// <summary>What the map leaves out, shown below it.</summary>
        public string? Note { get; init; }
    }

    internal enum HubUniverseMode {
        Space,
        Flat,
        MindMap
    }

    /// <summary>How the universe is shown. Kept until Playnite closes.</summary>
    internal sealed class HubUniverseOptions {
        internal const int MaxGames = 300;

        public static HubUniverseOptions Current { get; } = new();

        public HubUniverseMode Mode { get; set; }
        public int GameCount { get; set; } = 40;
        public int MinGroupSize { get; set; } = 1;
        public double GameSize { get; set; } = 1;
        public bool ShowsCovers { get; set; } = true;
        public bool ShowsNames { get; set; } = true;
        public bool ShowsGroups { get; set; } = true;
        public bool SizeByPlaytime { get; set; } = true;
        public bool Rotates { get; set; } = true;
    }

    /// <summary>A circle of the graph. Its position is relative to the user in the middle.</summary>
    internal sealed class HubUniverseNode {
        public string Name { get; init; }
        public HubUniverseGame? Game { get; init; }
        public HubUniverseGroup? Group { get; init; }
        public bool IsUser => Game == null && Group == null;

        /// <summary>The number of the group's color, or that of the first group of a game.</summary>
        public int Hue { get; init; }
        public double Radius { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Z { get; set; }
        public bool IsHeld { get; set; }
        public HashSet<HubUniverseNode> Neighbors { get; } = [];
        public HubAction? Open => Game != null ? Game.Row.Open : Group?.Open;

        /// <summary>What the node stands for, below its name.</summary>
        public string Detail => Game != null
            ? Game.Seconds > 0 ? HubFormat.Duration(Game.Seconds) : Loc.hub_universe_not_played()
            : Group == null ? string.Empty : string.Join(" · ", new[] {
                HubFormat.Games(Group.Games.Count),
                Group.Seconds > 0 ? HubFormat.Duration(Group.Seconds) : null
            }.OfType<string>());
    }

    /// <summary>The nodes on screen and where they are.</summary>
    internal sealed class HubUniverseLayout {
        private const double GroupDistance = 210;
        private const double GameDistance = 110;

        // Nodes further apart leave each other alone. Otherwise all of them together push a group
        // with one game, which has little to hold it, far outside the rest.
        private const double PushDistance = 400;

        private readonly List<(HubUniverseNode a, HubUniverseNode b, double length)> _springs = [];
        private readonly bool _isDeep;
        private double _heat = 40;

        private HubUniverseLayout(bool isDeep) => _isDeep = isDeep;

        public List<HubUniverseNode> Nodes { get; } = [];
        public int GameCount { get; private set; }

        /// <summary>Selects the most played games and the groups they are in, and places them.</summary>
        public static HubUniverseLayout Create(HubUniverse universe, HubUniverseOptions options) {
            var layout = new HubUniverseLayout(options.Mode == HubUniverseMode.Space);
            var chosen = universe.Games.Take(Math.Min(options.GameCount, HubUniverseOptions.MaxGames)).ToHashSet();
            var user = new HubUniverseNode { Name = Loc.hub_universe_you(), Radius = 24 };
            layout.Nodes.Add(user);

            var games = new Dictionary<HubUniverseGame, HubUniverseNode>();
            var isByPlaytime = options.SizeByPlaytime && universe.HasPlaytime;
            var most = Math.Max(1, chosen.Select(g => g.Seconds).DefaultIfEmpty().Max());
            var groups = universe.Groups
                .Select(g => (group: g, games: g.Games.Where(chosen.Contains).ToList()))
                .Where(g => g.games.Count >= options.MinGroupSize)
                .ToList();
            var largest = Math.Max(1, groups.Select(g => g.games.Count).DefaultIfEmpty().Max());

            void Link(HubUniverseNode a, HubUniverseNode b, double length) {
                a.Neighbors.Add(b);
                b.Neighbors.Add(a);
                layout._springs.Add((a, b, length));
            }

            for (var i = 0; i < groups.Count; i++) {
                var (group, members) = groups[i];
                var node = new HubUniverseNode { Name = group.Name, Group = group with { Games = members }, Hue = i, Radius = 12 + (10 * Math.Sqrt((double)members.Count / largest)) };
                if (options.ShowsGroups) {
                    layout.Nodes.Add(node);
                    Link(user, node, GroupDistance);
                }

                foreach (var game in members) {
                    if (!games.TryGetValue(game, out var gameNode)) {
                        games[game] = gameNode = new HubUniverseNode {
                            Name = game.Row.Title,
                            Game = game,
                            Hue = i,
                            Radius = options.GameSize * (isByPlaytime ? 9 + (15 * Math.Sqrt(game.Seconds / most)) : 12)
                        };
                    }

                    if (options.ShowsGroups) {
                        Link(node, gameNode, GameDistance);
                    }
                    else if (gameNode.Neighbors.Count == 0) {
                        Link(user, gameNode, GroupDistance);
                    }
                }
            }

            layout.Nodes.AddRange(games.Values);
            layout.GameCount = games.Count;
            layout.PlaceInRings(groups.Count);
            if (options.Mode != HubUniverseMode.MindMap) {
                for (var i = 0; i < 260; i++) {
                    layout.Step();
                }
            }

            return layout;
        }

        /// <summary>Groups around the user, each with its games outside it. Also where the simulation starts.</summary>
        private void PlaceInRings(int groupCount) {
            var groups = Nodes.Where(n => n.Group != null).ToList();
            var games = Nodes.Where(n => n.Game != null).GroupBy(n => n.Hue).ToDictionary(g => g.Key, g => g.ToList());

            // Every group takes room, also one whose games are all drawn in another color.
            var total = Math.Max(1, games.Values.Sum(g => g.Count) + groupCount);
            var angle = -Math.PI / 2;
            for (var i = 0; i < groupCount; i++) {
                var own = games.GetValueOrDefault(i) ?? [];
                var sector = 2 * Math.PI * (own.Count + 1) / total;
                var middle = angle + (sector / 2);
                if (i < groups.Count) {
                    Place(groups[i], middle, 190, i);
                }

                // A narrow sector stacks its games outward instead of on top of each other.
                var perRow = Math.Max(1, (int)(sector * 340 / 58));
                for (var j = 0; j < own.Count; j++) {
                    var row = j / perRow;
                    var inRow = Math.Min(perRow, own.Count - (row * perRow));
                    Place(own[j], angle + (sector * ((j % perRow) + 0.5) / inRow), 330 + (row * 62), j);
                }

                angle += sector;
            }
        }

        private void Place(HubUniverseNode node, double angle, double distance, int index) {
            node.X = Math.Cos(angle) * distance;
            node.Y = Math.Sin(angle) * distance;
            node.Z = _isDeep ? (((index * 73) % 200) - 100) * 1.8 : 0;
        }

        /// <summary>Moves every node a little: apart from each other, and toward those it is linked to.</summary>
        public void Step() {
            var moves = new (double x, double y, double z)[Nodes.Count];
            for (var i = 0; i < Nodes.Count; i++) {
                for (var j = i + 1; j < Nodes.Count; j++) {
                    double x = Nodes[i].X - Nodes[j].X, y = Nodes[i].Y - Nodes[j].Y, z = Nodes[i].Z - Nodes[j].Z;
                    var square = (x * x) + (y * y) + (z * z);
                    if (square >= PushDistance * PushDistance) {
                        continue;
                    }

                    if (square < 0.01) {
                        // Two nodes in one place need a direction to part in.
                        x = i % 2 == 0 ? 0.5 : -0.5;
                        y = 0.5;
                        square = 0.5;
                    }

                    var push = 5200 / square * (1 - (square / (PushDistance * PushDistance)));
                    moves[i] = (moves[i].x + (x * push), moves[i].y + (y * push), moves[i].z + (z * push));
                    moves[j] = (moves[j].x - (x * push), moves[j].y - (y * push), moves[j].z - (z * push));
                }
            }

            var index = Nodes.Select((n, i) => (n, i)).ToDictionary(p => p.n, p => p.i);
            foreach (var (a, b, length) in _springs) {
                double x = b.X - a.X, y = b.Y - a.Y, z = b.Z - a.Z;
                var distance = Math.Max(1, Math.Sqrt((x * x) + (y * y) + (z * z)));
                var pull = (distance - length) / distance * 0.6;
                int i = index[a], j = index[b];
                moves[i] = (moves[i].x + (x * pull), moves[i].y + (y * pull), moves[i].z + (z * pull));
                moves[j] = (moves[j].x - (x * pull), moves[j].y - (y * pull), moves[j].z - (z * pull));
            }

            for (var i = 0; i < Nodes.Count; i++) {
                var node = Nodes[i];
                if (node.IsUser || node.IsHeld) {
                    continue;
                }

                var (x, y, z) = (moves[i].x - (node.X * 0.05), moves[i].y - (node.Y * 0.05), moves[i].z - (node.Z * 0.05));
                var size = Math.Sqrt((x * x) + (y * y) + (z * z));
                var step = size > _heat ? _heat / size : 1;
                node.X += x * step;
                node.Y += y * step;
                node.Z = _isDeep ? node.Z + (z * step) : 0;
            }

            _heat = Math.Max(1.5, _heat * 0.985);
        }

        /// <summary>Lets the nodes give way again, for as long as the user drags one.</summary>
        public void Warm() => _heat = 8;
    }

    /// <summary>Reads the server's graph.</summary>
    internal static class GsHubUniverse {
        public const string GenreKind = "genre";
        private const int SecondsPerHour = 3600;

        /// <summary>The groups of one kind with their games. A game is in each group it belongs to.</summary>
        public static HubUniverse Read(JsonElement graph, string kind, Func<string, string, HubAction?> openGame, Func<HubUniverseGroup, HubAction> openGroup) {
            var games = new Dictionary<string, HubUniverseGame>();
            var groups = new Dictionary<string, (string name, HashSet<HubUniverseGame> games)>();
            var genres = new Dictionary<string, string>();
            foreach (var node in graph.Items("nodes")) {
                if (node.Str("id") is not { } id || node.Str("label") is not { Length: > 0 } label) {
                    continue;
                }

                var type = node.Str("type");
                if (type == "game") {
                    var gameId = id.Replace("game_", string.Empty);
                    var seconds = (node.Num("timePlayed") ?? 0) * SecondsPerHour;
                    games[id] = new(gameId, seconds, new HubRow(label, Value: seconds > 0 ? HubFormat.Duration(seconds) : null, Open: openGame(gameId, label), IsGame: true));
                    if (kind == GenreKind && node.Str("genre") is { Length: > 0 } genre) {
                        genres[id] = genre;
                    }
                }
                else if (type == kind) {
                    groups[id] = (label, []);
                }
            }

            foreach (var link in graph.Items("links")) {
                foreach (var (from, to) in new[] { (link.Str("source"), link.Str("target")), (link.Str("target"), link.Str("source")) }) {
                    if (from != null && to != null && games.TryGetValue(from, out var game) && groups.TryGetValue(to, out var group)) {
                        group.games.Add(game);
                        genres.Remove(from);
                    }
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

            static IEnumerable<HubUniverseGame> MostPlayed(IEnumerable<HubUniverseGame> list) =>
                list.OrderByDescending(g => g.Seconds).ThenBy(g => g.Row.Title, StringComparer.CurrentCulture);

            return new HubUniverse(
                groups.Values
                    .Where(g => g.games.Count > 0)
                    .Select(g => new HubUniverseGroup(g.name, MostPlayed(g.games).ToList(), null))
                    .Select(g => g with { Open = openGroup(g) })
                    .OrderByDescending(g => g.Seconds)
                    .ThenByDescending(g => g.Games.Count)
                    .ToList(),
                MostPlayed(groups.Values.SelectMany(g => g.games).Distinct()).ToList());
        }
    }
}
