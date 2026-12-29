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

        /// <summary>Shows each cover once it is known. Call on the UI thread.</summary>
        public async Task ShowAsync(IEnumerable<HubRow> rows, CancellationToken cancellationToken) {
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

            foreach (var result in response.Body.Items("results")) {
                // The web hub blurs adult covers, which is not worth copying for a thumbnail.
                if (result.Num("index") is { } index && index >= 0 && index < missing.Count
                    && result.Str("image.imageUrl") is { } url && HubRow.IsWebImage(url) && !result.Flag("image.isAdult")) {
                    var game = missing[(int)index];
                    _found[game.Key] = url;
                    Show(game, url);
                }
            }

            return true;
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
