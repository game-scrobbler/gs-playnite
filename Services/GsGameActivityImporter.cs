using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using Playnite.SDK.Models;

namespace GsPlugin.Services {
    /// <summary>
    /// Imports the play sessions the GameActivity add-on recorded, when the user asks for it
    /// in settings. GameActivity keeps one file per game at
    /// {ExtensionsDataPath}/{PluginGuid}/GameActivity/{GameId}.json, written with Playnite's
    /// own game id.
    /// Only the start, the length and the game's store ids are sent. The file also holds
    /// hardware readings, which never leave the PC.
    /// </summary>
    internal sealed class GsGameActivityImporter {
        internal const string ToolName = "gameactivity";

        /// <summary>Most sessions the server accepts in one request.</summary>
        internal const int MaxSessionsPerRequest = 1000;

        private const string GameActivityId = "afbb1a0d-04a1-4d0c-9afa-c6e42ca855b4";

        private readonly string _dataPath;
        private readonly IGsApiClient _apiClient;

        // Sessions the server took during an import that did not finish, so the next one goes on
        // from there and does not spend the request limit on them again.
        private readonly HashSet<string> _accepted = new HashSet<string>();
        private string _acceptedForToken;
        private int _acceptedRejected;
        private int _acceptedKnown;

        /// <param name="dataPath">Folder with the per-game files, see <see cref="ResolveDataPath"/>.</param>
        /// <param name="apiClient">The API client the sessions are sent with.</param>
        public GsGameActivityImporter(string dataPath, IGsApiClient apiClient) {
            _dataPath = dataPath;
            _apiClient = apiClient ?? throw new ArgumentNullException(nameof(apiClient));
        }

        public static string ResolveDataPath(string extensionsDataPath) =>
            string.IsNullOrEmpty(extensionsDataPath)
                ? null
                : Path.Combine(extensionsDataPath, GameActivityId, "GameActivity");

        public bool HasData {
            get {
                try {
                    return _dataPath != null && Directory.Exists(_dataPath)
                        && Directory.EnumerateFiles(_dataPath, "*.json").Any();
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) {
                    GsLogger.Warn($"GameActivity import: could not list the data folder: {ex.Message}");
                    return false;
                }
            }
        }

        /// <summary>
        /// Reads every session and sends it. Sending the same sessions again is safe, so an
        /// import that stopped half way is finished by starting it again.
        /// </summary>
        /// <param name="games">The Playnite library.</param>
        /// <param name="onProgress">Called with sent and total counts after each request.</param>
        /// <param name="shouldStop">Asked before each request. Pausing tracking stops it as well.</param>
        public async Task<GameActivityImportResult> ImportAsync(
            IEnumerable<Game> games, Action<int, int> onProgress = null, Func<bool> shouldStop = null) {
            var names = new Dictionary<Guid, string>();
            var library = IndexLibrary(games, names);
            var result = new GameActivityImportResult();
            var sessions = await Task.Run(() => ReadSessions(library, names, result));
            result.Total = sessions.Count;

            var token = GsDataManager.DataOrNull?.InstallToken;
            if (_acceptedForToken != token) {
                ForgetAccepted();
                _acceptedForToken = token;
            }

            sessions.RemoveAll(session => _accepted.Contains(KeyOf(session)));
            result.Sent = result.Total - sessions.Count;
            result.Rejected = _acceptedRejected;
            result.AlreadyImported = _acceptedKnown;

            // Send sessions without a store id last and in their own requests, so a server
            // refusal of them cannot hold back the others.
            sessions = sessions.OrderBy(s => string.IsNullOrEmpty(s.external_game_id)).ToList();
            var firstWithoutId = sessions.FindIndex(s => string.IsNullOrEmpty(s.external_game_id));

            var batchId = Guid.NewGuid().ToString();
            for (int offset = 0; offset < sessions.Count;) {
                if (GsDataManager.IsTrackingPaused || shouldStop?.Invoke() == true) {
                    return result;
                }

                var end = firstWithoutId > offset ? firstWithoutId : sessions.Count;
                var chunk = sessions.GetRange(offset, Math.Min(MaxSessionsPerRequest, end - offset));
                var res = await _apiClient.ImportSessions(new SessionImportReq {
                    tool = ToolName,
                    batch_id = batchId,
                    sessions = chunk
                });

                if (res == null || !res.success) {
                    result.RateLimited = res?.rateLimited ?? false;
                    return result;
                }

                result.Sent += chunk.Count;
                result.Rejected += res.rejected;
                result.AlreadyImported += res.unchanged + res.updated;
                _accepted.UnionWith(chunk.Select(KeyOf));
                _acceptedRejected = result.Rejected;
                _acceptedKnown = result.AlreadyImported;
                onProgress?.Invoke(result.Sent, result.Total);
                offset += chunk.Count;
            }

            ForgetAccepted();

            return result;
        }

        /// <summary>Takes back every session this install imported. Null when the request failed.</summary>
        public Task<SessionImportRemoveRes> RemoveAsync() {
            ForgetAccepted();
            return _apiClient.RemoveImportedSessions(new SessionImportRemoveReq { tool = ToolName });
        }

        private void ForgetAccepted() {
            _accepted.Clear();
            _acceptedRejected = 0;
            _acceptedKnown = 0;
        }

        private static string KeyOf(SessionImportItem session) =>
            session.library_item_id + "|" + session.started_at + "|" + session.duration_sec;

        /// <summary>
        /// Playnite's game id to the store ids the server matches on. Games from a library
        /// GameScrobbler does not track are left out. <paramref name="names"/> gets every game.
        /// </summary>
        private static Dictionary<Guid, SessionImportItem> IndexLibrary(
            IEnumerable<Game> games, Dictionary<Guid, string> names) {
            var library = new Dictionary<Guid, SessionImportItem>();
            foreach (var game in games ?? Enumerable.Empty<Game>()) {
                names[game.Id] = game.Name;
                // Manual and emulated games have no store id; library_item_id identifies them.
                if (!GsAllowedPlugins.IsAllowed(game)
                    || (string.IsNullOrEmpty(game.GameId) && game.PluginId != Guid.Empty)) {
                    continue;
                }

                library[game.Id] = new SessionImportItem {
                    library_item_id = game.Id.ToString(),
                    plugin_id = game.PluginId.ToString(),
                    external_game_id = game.GameId
                };
            }

            return library;
        }

        private List<SessionImportItem> ReadSessions(
            Dictionary<Guid, SessionImportItem> library, Dictionary<Guid, string> names,
            GameActivityImportResult result) {
            var sessions = new List<SessionImportItem>();
            if (!HasData) {
                return sessions;
            }

            foreach (var file in Directory.EnumerateFiles(_dataPath, "*.json")) {
                if (!Guid.TryParse(Path.GetFileNameWithoutExtension(file), out var gameId)) {
                    continue;
                }

                try {
                    var recorded = ReadFile(file, out var malformed, out var recordedName);
                    result.Malformed += malformed;
                    if (!library.TryGetValue(gameId, out var game)) {
                        if (recorded.Count > 0) {
                            bool inPlaynite = names.TryGetValue(gameId, out var name);
                            result.SkippedGames.Add(new SkippedImportGame {
                                Name = string.IsNullOrWhiteSpace(name) ? recordedName : name,
                                Sessions = recorded.Count,
                                InPlaynite = inPlaynite
                            });
                        }

                        continue;
                    }

                    foreach (var session in recorded) {
                        bool handEntered = IsHandEntered(session.start);
                        if (handEntered) {
                            result.HandEntered++;
                        }

                        sessions.Add(new SessionImportItem {
                            library_item_id = game.library_item_id,
                            plugin_id = game.plugin_id,
                            external_game_id = game.external_game_id,
                            started_at = session.start.ToString("o", CultureInfo.InvariantCulture),
                            duration_sec = session.seconds,
                            hand_entered = handEntered
                        });
                    }
                }
                catch (Exception ex) when (ex is JsonException || ex is IOException
                    || ex is UnauthorizedAccessException || ex is InvalidOperationException) {
                    result.UnreadableFiles++;
                    GsLogger.Warn($"GameActivity import: could not read {Path.GetFileName(file)}: {ex.Message}");
                }
            }

            return sessions;
        }

        private static List<(DateTime start, long seconds)> ReadFile(
            string filePath, out int malformed, out string name) {
            malformed = 0;
            name = null;

            // Parse(string) only: the byte overloads are missing from older System.Text.Json
            // builds another extension may have loaded (see GsSuccessStoryHelper).
            string json;
            using (var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read,
                       FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true)) {
                json = reader.ReadToEnd();
            }

            var sessions = new List<(DateTime start, long seconds)>();
            using (var doc = JsonDocument.Parse(json)) {
                if (doc.RootElement.TryGetProperty("Name", out var recordedName)
                    && recordedName.ValueKind == JsonValueKind.String) {
                    name = recordedName.GetString();
                }

                if (!doc.RootElement.TryGetProperty("Items", out var items)
                    || items.ValueKind != JsonValueKind.Array) {
                    return sessions;
                }

                foreach (var item in items.EnumerateArray()) {
                    if (item.ValueKind != JsonValueKind.Object
                        || !item.TryGetProperty("DateSession", out var date)
                        || date.ValueKind != JsonValueKind.String
                        || !date.TryGetDateTime(out var start)) {
                        malformed++;
                        continue;
                    }

                    // A session without a length is one GameActivity never closed.
                    if (item.TryGetProperty("ElapsedSeconds", out var elapsed)
                        && elapsed.ValueKind == JsonValueKind.Number
                        && elapsed.TryGetInt64(out var seconds)
                        && seconds > 0) {
                        sessions.Add((ToUtc(start), seconds));
                    }
                }
            }

            return sessions;
        }

        /// <summary>GameActivity stores UTC. A value without a zone is UTC as well.</summary>
        private static DateTime ToUtc(DateTime value) =>
            value.Kind == DateTimeKind.Unspecified
                ? DateTime.SpecifyKind(value, DateTimeKind.Utc)
                : value.ToUniversalTime();

        /// <summary>
        /// GameActivity lets the user type a session in. Its form gives whole seconds, while a
        /// recorded start is the clock's value with its fraction, and the file has no other sign of
        /// it. GameScrobbler shows recorded play only, so the server keeps these apart.
        /// </summary>
        internal static bool IsHandEntered(DateTime start) => start.Ticks % TimeSpan.TicksPerSecond == 0;
    }

    /// <summary>What an import did, for the message in settings.</summary>
    internal sealed class GameActivityImportResult {
        /// <summary>Sessions found for games GameScrobbler tracks.</summary>
        public int Total { get; set; }

        /// <summary>Sessions the server accepted a request for. Below Total, the import stopped early.</summary>
        public int Sent { get; set; }

        /// <summary>Of Total, typed in by the user.</summary>
        public int HandEntered { get; set; }

        /// <summary>Games that left Playnite or come from a library that is not tracked.</summary>
        public List<SkippedImportGame> SkippedGames { get; } = new List<SkippedImportGame>();

        /// <summary>Of Sent, already there from an earlier import.</summary>
        public int AlreadyImported { get; set; }

        /// <summary>Of Sent, refused because the time or length cannot be right.</summary>
        public int Rejected { get; set; }

        /// <summary>Entries without a readable start. Not part of Total.</summary>
        public int Malformed { get; set; }

        public int UnreadableFiles { get; set; }

        /// <summary>The import stopped because of the hourly request limit.</summary>
        public bool RateLimited { get; set; }

        public bool Complete => Sent == Total;
    }

    /// <summary>A game whose sessions an import did not send.</summary>
    internal sealed class SkippedImportGame {
        /// <summary>Null when neither Playnite nor GameActivity knows it.</summary>
        public string Name { get; set; }

        public int Sessions { get; set; }

        /// <summary>True: its library is not tracked. False: the game is no longer in Playnite.</summary>
        public bool InPlaynite { get; set; }
    }
}
