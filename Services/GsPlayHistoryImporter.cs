using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Models;
using Playnite;

namespace GsPlugin.Services {
    /// <summary>
    /// Sends the sessions in Playnite's own play history. Only the user starts it, from settings.
    /// </summary>
    internal sealed class GsPlayHistoryImporter {
        internal const string ToolName = "history";
        internal const int MaxSessionsPerRequest = 1000;

        private readonly IGsApiClient _apiClient;
        private readonly Func<IEnumerable<Game>> _games;
        private readonly Func<IEnumerable<GameSession>> _sessions;
        private readonly Func<string, string?> _sourceName;

        // What the server took from an import that did not finish, so that the next one goes on
        // where it stopped. Belongs to one install token.
        private readonly HashSet<string> _accepted = new();
        private string? _acceptedForToken;
        private int _acceptedRejected;
        private int _acceptedKnown;

        /// <param name="sourceName">Resolves a Game.SourceId to its name.</param>
        public GsPlayHistoryImporter(
            IGsApiClient apiClient,
            Func<IEnumerable<Game>> games,
            Func<IEnumerable<GameSession>> sessions,
            Func<string, string?> sourceName) {
            _apiClient = apiClient;
            _games = games;
            _sessions = sessions;
            _sourceName = sourceName;
        }

        /// <summary>Reads what an import would send, without sending anything.</summary>
        public async Task<PlayHistory> ReadAsync() {
            var games = Snapshot(_games);
            return await Task.Run(() => Read(games, Snapshot(_sessions)));
        }

        /// <summary>
        /// Sends <paramref name="history"/>. Sending the same sessions again is safe, so an import
        /// that stopped half way is finished by starting it again, also after a restart.
        /// </summary>
        /// <param name="onProgress">Called with sent and total counts after each request.</param>
        /// <param name="shouldStop">
        /// Asked before each request. Paused tracking or another install identity stops it as well.
        /// </param>
        public async Task<PlayHistoryImportResult> SendAsync(
            PlayHistory history, Action<int, int>? onProgress = null, Func<bool>? shouldStop = null) {
            var token = GsDataManager.DataOrNull?.InstallToken;
            if (_acceptedForToken != token) {
                ForgetAccepted();
                _acceptedForToken = token;
            }

            var sessions = history.Sessions.Where(s => !_accepted.Contains(KeyOf(s))).ToList();
            var result = new PlayHistoryImportResult {
                Total = history.Sessions.Count,
                Skipped = history.Skipped,
                HandEntered = history.HandEntered,
                Sent = history.Sessions.Count - sessions.Count,
                Rejected = _acceptedRejected,
                AlreadyImported = _acceptedKnown
            };

            var batchId = Guid.NewGuid().ToString();
            foreach (var chunk in sessions.Chunk(MaxSessionsPerRequest)) {
                if (GsDataManager.IsTrackingPaused || GsDataManager.DataOrNull?.InstallToken != token || shouldStop?.Invoke() == true) {
                    return result;
                }

                var response = await _apiClient.ImportSessions(new SessionImportReq {
                    tool = ToolName,
                    batch_id = batchId,
                    sessions = chunk.ToList()
                });
                if (response is not { success: true }) {
                    result.RateLimited = response?.rateLimited ?? false;
                    return result;
                }

                result.Sent += chunk.Length;
                result.Rejected += response.rejected;
                result.AlreadyImported += response.unchanged + response.updated;
                _accepted.UnionWith(chunk.Select(KeyOf));
                _acceptedRejected = result.Rejected;
                _acceptedKnown = result.AlreadyImported;
                onProgress?.Invoke(result.Sent, result.Total);
            }

            ForgetAccepted();
            return result;
        }

        /// <summary>Takes back every session this install imported. Null when the request failed.</summary>
        public Task<SessionImportRemoveRes?> RemoveAsync() {
            ForgetAccepted();
            return _apiClient.RemoveImportedSessions(new SessionImportRemoveReq { tool = ToolName });
        }

        private void ForgetAccepted() {
            _accepted.Clear();
            _acceptedRejected = 0;
            _acceptedKnown = 0;
        }

        private static string KeyOf(SessionImportItem session) =>
            $"{session.library_item_id}|{session.started_at}|{session.duration_sec}";

        /// <summary>Playnite can change its collections while they are read.</summary>
        private static List<T> Snapshot<T>(Func<IEnumerable<T>> read) {
            try {
                return read().ToList();
            }
            catch (InvalidOperationException) {
                return read().ToList();
            }
        }

        private PlayHistory Read(List<Game> games, List<GameSession> sessions) {
            // A session names its game with Playnite's ID when Playnite recorded it and with the
            // library's own ID when a library imported it. The game's list of sessions covers both.
            var bySession = new Dictionary<string, Game>();
            var byId = new Dictionary<string, Game>();
            foreach (var game in games.Where(g => !string.IsNullOrEmpty(g.Id))) {
                byId[game.Id] = game;
                foreach (var id in game.SessionIds ?? []) {
                    bySession[id] = game;
                }
            }

            var history = new PlayHistory();
            foreach (var session in sessions) {
                // Without a length it is still running or was never closed.
                if (session.Date is not { } date || session.Length == 0) {
                    continue;
                }

                var game = bySession.GetValueOrDefault(session.Id ?? "") ?? byId.GetValueOrDefault(session.GameId ?? "");
                if (game == null || string.IsNullOrEmpty(game.LibraryGameId) || !GsAllowedPlugins.IsAllowed(game)) {
                    history.Skipped++;
                    continue;
                }

                history.Sessions.Add(new SessionImportItem {
                    library_item_id = game.Id,
                    plugin_id = game.LibraryId,
                    external_game_id = game.LibraryGameId,
                    source_name = string.IsNullOrEmpty(game.SourceId) ? null : _sourceName(game.SourceId),
                    started_at = date.UtcDateTime.ToString("o", CultureInfo.InvariantCulture),
                    duration_sec = session.Length,
                    hand_entered = IsHandEntered(session, game, date)
                });
            }

            return history;
        }

        /// <summary>
        /// Playnite lets the user type a session in and does not say so. A form gives whole seconds,
        /// while a recorded start is the clock's value with its fraction. GameScrobbler shows recorded
        /// play only, so the server keeps these apart. A session that names the game with the
        /// library's own ID came from the store, which can round to seconds.
        /// </summary>
        internal static bool IsHandEntered(GameSession session, Game game, DateTimeOffset start) =>
            session.GameId == game.Id && start.Ticks % TimeSpan.TicksPerSecond == 0;
    }

    /// <summary>What an import sends.</summary>
    internal sealed class PlayHistory {
        public List<SessionImportItem> Sessions { get; } = new();

        public int Games => Sessions.Select(s => s.library_item_id).Distinct().Count();

        /// <summary>Sessions of games that left Playnite or come from a library that is not tracked.</summary>
        public int Skipped { get; set; }

        /// <summary>Of Sessions, typed in by the user.</summary>
        public int HandEntered => Sessions.Count(s => s.hand_entered);
    }

    /// <summary>What an import did, for the message in settings.</summary>
    internal sealed class PlayHistoryImportResult {
        public int Total { get; init; }

        /// <summary>Sessions the server accepted a request for. Below Total, the import stopped early.</summary>
        public int Sent { get; set; }

        public int Skipped { get; init; }

        /// <summary>Of Total, typed in by the user.</summary>
        public int HandEntered { get; init; }

        /// <summary>Of Sent, already there from an earlier import.</summary>
        public int AlreadyImported { get; set; }

        /// <summary>Of Sent, refused because the time or length cannot be right.</summary>
        public int Rejected { get; set; }

        /// <summary>The import stopped because of the hourly request limit.</summary>
        public bool RateLimited { get; set; }

        public bool Complete => Sent == Total;
    }
}
