#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;

namespace GsPlugin.View {
    /// <summary>
    /// Asks the server for the covers that neither Playnite nor the page's own data has, for
    /// example of a console game. Uses the same lookup as the web version.
    /// </summary>
    internal sealed class GsWebCovers(IGsHubClient hub) {
        internal const string CoversPath = "/api/game-images/batch";
        private const string CoverType = "vertical_poster";

        /// <summary>The most the server takes in one request.</summary>
        private const int MaxGames = 1000;

        /// <summary>What was found, by game. A game without a cover is asked for again on the next page.</summary>
        private readonly Dictionary<string, string> _found = [];
        private bool _foundAdult;

        /// <summary>Shows each cover once it is known. Call on the UI thread.</summary>
        public async Task ShowAsync(IEnumerable<HubRow> rows, CancellationToken cancellationToken) {
            if (_foundAdult && !GsAdultImages.Shows) {
                _found.Clear();
                _foundAdult = false;
            }

            var missing = new List<IGrouping<string, HubRow>>();
            foreach (var game in rows.Where(r => r.NeedsCover).GroupBy(Key).ToList()) {
                if (_found.TryGetValue(game.Key, out var known)) {
                    Show(game, known);
                }
                else {
                    missing.Add(game);
                }
            }

            for (var start = 0; start < missing.Count; start += MaxGames) {
                if (!await AskAsync(missing.Skip(start).Take(MaxGames).ToList(), cancellationToken)) {
                    return;
                }
            }
        }

        private async Task<bool> AskAsync(List<IGrouping<string, HubRow>> missing, CancellationToken cancellationToken) {
            HubResponse response;
            try {
                // "stream" answers at once with the covers the server already has.
                response = await hub.SendAsync(HttpMethod.Post, CoversPath, new {
                    games = missing.Select(g => Describe(g.First())).ToList(),
                    imageTypes = new[] { CoverType },
                    stream = true
                }, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
                return false;
            }

            if (!response.IsSuccess) {
                return false;
            }

            var without = missing.ToDictionary(g => g.Key);
            foreach (var result in response.Body.Items("results")) {
                if (result.Num("index") is not { } index || index < 0 || index >= missing.Count) {
                    continue;
                }

                // The web hub blurs adult covers, which is not worth copying for a thumbnail.
                var game = missing[(int)index];
                var isAdult = result.Flag("image.isAdult");
                if (isAdult && !GsAdultImages.Shows) {
                    without.Remove(game.Key);
                }
                else if (result.Str("image.imageUrl") is { } url && HubRow.IsWebImage(url)) {
                    without.Remove(game.Key);
                    _foundAdult |= isAdult;
                    _found[game.Key] = url;
                    Show(game, url);
                }
            }

            foreach (var row in without.Values.SelectMany(g => g).Where(r => HubRow.IsWebImage(r.FallbackCover))) {
                row.ShowFoundCover(row.FallbackCover!);
            }

            return true;
        }

        /// <summary>
        /// The covers that others may see, by the game's id: those the server has and does not mark as
        /// adult, whatever the user chose to see. A game that is left out is unknown, not harmless.
        /// </summary>
        public static async Task<Dictionary<long, string>> ForOthersAsync(IGsHubClient hub, IEnumerable<(long id, string name)> games, CancellationToken cancellationToken) {
            var covers = new Dictionary<long, string>();
            var asked = games.Where(g => g.id > 0 && g.name.Trim().Length > 0).GroupBy(g => g.id).Select(g => g.First()).Take(MaxGames).ToList();
            if (asked.Count == 0) {
                return covers;
            }

            var response = await hub.SendAsync(HttpMethod.Post, CoversPath, new {
                games = asked.Select(g => new { g.name, gameId = g.id }).ToList(),
                imageTypes = new[] { CoverType },
                stream = true
            }, cancellationToken);
            if (!response.IsSuccess) {
                return covers;
            }

            foreach (var result in response.Body.Items("results")) {
                if (result.Num("index") is { } index && index >= 0 && index < asked.Count
                    && result.Str("image.imageUrl") is { } url && HubRow.IsWebImage(url) && !result.Flag("image.isAdult")) {
                    covers[asked[(int)index].id] = url;
                }
            }

            return covers;
        }

        private static void Show(IEnumerable<HubRow> rows, string url) {
            foreach (var row in rows) {
                row.ShowFoundCover(url);
            }
        }

        /// <summary>The game the row opens, by a click or with a button.</summary>
        private static long? IdOf(HubRow row) =>
            (row.Open?.GameId ?? row.Actions?.Select(a => a.GameId).FirstOrDefault(i => i != null)) is > 0 and var id ? id : null;

        private static string Key(HubRow row) => IdOf(row) is { } id ? $"id:{id}" : $"name:{row.Game.Trim().ToUpperInvariant()}";

        /// <summary>The server refuses an id that is null, so it is left out.</summary>
        private static Dictionary<string, object> Describe(HubRow row) {
            var game = new Dictionary<string, object> { ["name"] = row.Game };
            if (IdOf(row) is { } id) {
                game["gameId"] = id;
            }

            return game;
        }
    }
}
