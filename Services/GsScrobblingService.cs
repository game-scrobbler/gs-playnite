using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using Playnite.SDK;
using Playnite.SDK.Events;

namespace GsPlugin.Services {
    /// <summary>
    /// Service responsible for handling game scrobbling functionality.
    /// Tracks game sessions by recording start/stop events and communicating with the API.
    /// </summary>
    public class GsScrobblingService {
        private static readonly ILogger _logger = LogManager.GetLogger();
        private static readonly TimeSpan SyncRepairBackoff = TimeSpan.FromMinutes(30);
        private readonly IGsApiClient _apiClient;
        private readonly IAchievementProvider _achievementHelper;
        private readonly GsIntegrationAccountReader _integrationAccountReader;

        /// <summary>
        /// Per-game mutual exclusion plus the count of handlers currently holding it. The count
        /// exists so the entry can be retired without a handler that already took it from the map
        /// losing its exclusion: retiring on "looks uncontended" alone let a handler that had the
        /// instance but had not yet awaited it be replaced by a fresh gate, so two handlers for
        /// the same game could run at once.
        /// </summary>
        private sealed class SessionGate {
            public readonly SemaphoreSlim Semaphore = new SemaphoreSlim(1, 1);
            public int Users;
        }

        private readonly ConcurrentDictionary<string, SessionGate> _sessionGates =
            new ConcurrentDictionary<string, SessionGate>();

        /// <summary>
        /// A game whose start this process sent, held until it stops. The captured start
        /// instant travels with it so a shutdown finish can state its own session even
        /// while the start is still in flight.
        /// </summary>
        private sealed class RunningGame {
            public Playnite.SDK.Models.Game Game;
            public DateTime StartedAt;
        }

        private readonly ConcurrentDictionary<string, RunningGame> _runningGames =
            new ConcurrentDictionary<string, RunningGame>();

        /// <summary>
        /// Aborts a *full* achievement sync only. A full sync replaces the server-side baseline
        /// wholesale, so a snapshot missing a game it simply could not read would delete that
        /// game's achievements. The diff path has no such constraint and skips the unreadable
        /// game instead of failing the whole library. See SyncAchievementsDiffAsync.
        /// </summary>
        private sealed class AchievementReadUnavailableException : Exception {
            public AchievementReadUnavailableException(string providerName, Guid gameId)
                : base($"Achievement snapshot unavailable from {providerName ?? "provider"} for {gameId}; keeping the previous baseline.") { }
        }

        private AchievementReadResult ReadAchievementsForSync(Guid gameId) {
            var result = AchievementReadResult.Read(_achievementHelper, gameId);
            if (!result.IsAvailable) {
                throw new AchievementReadUnavailableException(result.ProviderName, gameId);
            }

            return result;
        }

        /// <summary>
        /// Initializes a new instance of the GsScrobblingService.
        /// </summary>
        /// <param name="apiClient">The API client for communicating with the GameScrobbler service.</param>
        /// <param name="achievementHelper">Helper for reading achievement data from the SuccessStory plugin.</param>
        /// <param name="integrationAccountReader">Reader for extracting integration account identities from library plugin configs.</param>
        public GsScrobblingService(IGsApiClient apiClient, IAchievementProvider achievementHelper, GsIntegrationAccountReader integrationAccountReader) {
            _apiClient = apiClient ?? throw new ArgumentNullException(nameof(apiClient));
            _achievementHelper = achievementHelper ?? throw new ArgumentNullException(nameof(achievementHelper));
            _integrationAccountReader = integrationAccountReader;
        }

        /// <summary>
        /// The scrobble timestamp format. Local time (not UTC) on purpose: the server
        /// stores the offset carried by "K" and reports sessions in the player's own clock.
        /// </summary>
        private const string ScrobbleTimestampFormat = "yyyy-MM-ddTHH:mm:ssK";

        /// <summary>
        /// Renders a scrobble timestamp in <see cref="ScrobbleTimestampFormat"/>, always with
        /// <see cref="CultureInfo.InvariantCulture"/>. In a custom format string "-" and ":" are the
        /// culture's date/time separator specifiers and "yyyy" renders through the culture's calendar,
        /// so under th-TH (ThaiBuddhist) the year would serialize as 2569 and under fi-FI the time as
        /// "14.47.53" - values the server cannot parse. Call sites must go through this helper rather
        /// than formatting inline, so a new one cannot silently reintroduce the bug.
        /// </summary>
        internal static string FormatScrobbleTimestamp(DateTime at) =>
            at.ToString(ScrobbleTimestampFormat, CultureInfo.InvariantCulture);

        /// <summary>
        /// Builds the session-start payload for a Playnite game. Shared by the live send and the
        /// queued-retry copy so a replayed start is byte-identical to the one that failed.
        /// <c>user_id</c> resolves at call time, matching the per-call-site evaluation it replaces.
        /// </summary>
        private static ScrobbleStartReq BuildStartReq(Playnite.SDK.Models.Game g, DateTime at) {
            return new ScrobbleStartReq {
                user_id = GsDataManager.InstallIdForBody,
                game_name = g.Name,
                game_id = g.Id.ToString(),
                plugin_id = g.PluginId.ToString(),
                external_game_id = g.GameId,
                source_name = g.Source?.Name,
                metadata = new { PluginId = g.PluginId.ToString(), SourceName = g.Source?.Name },
                started_at = FormatScrobbleTimestamp(at)
            };
        }

        /// <summary>
        /// Builds the session-finish payload for a Playnite game. Shared by the live send and the
        /// queued-retry copy. Pass a null <paramref name="sessionId"/> for the queued-start pairing
        /// path, where no server session exists yet.
        /// <paramref name="startedAt"/> is the start event's own timestamp string, passed through
        /// unchanged: the server matches it as an exact instant, so re-formatting a
        /// <see cref="DateTime"/> here would break that match. Null when unknown.
        /// </summary>
        private static ScrobbleFinishReq BuildFinishReq(Playnite.SDK.Models.Game g, string sessionId, string startedAt, DateTime at) {
            return new ScrobbleFinishReq {
                user_id = GsDataManager.InstallIdForBody,
                game_name = g.Name,
                game_id = g.Id.ToString(),
                plugin_id = g.PluginId.ToString(),
                external_game_id = g.GameId,
                source_name = g.Source?.Name,
                session_id = sessionId,
                started_at = startedAt,
                metadata = new { PluginId = g.PluginId.ToString(), SourceName = g.Source?.Name },
                finished_at = FormatScrobbleTimestamp(at)
            };
        }

        private static bool IsCurrentIdentity(string installId, int generation) =>
            GsDataManager.IsActiveIdentity(installId, generation);

        /// <summary>
        /// Forgets a game the plugin will not report on: it stopped while its source was no
        /// longer eligible, or while scrobbling was switched off. Without this both the live
        /// active-session entry and the in-memory running-game entry survive the stop, and
        /// <see cref="OnApplicationStoppedAsync"/>, which filters by neither, turns whichever
        /// one remains into a finish stamped at Playnite's exit time, reporting a session that
        /// ran until the app closed.
        /// </summary>
        /// <summary>
        /// Takes a counted reference to this game's gate, creating it if needed. Acquisition and
        /// retirement both mutate the count under the entry's own lock and retirement removes the
        /// entry inside that lock, so a caller either registers before the entry can leave the map
        /// or observes that it already has and retries against the replacement.
        /// </summary>
        /// <summary>Live gate count, so a test can assert entries are retired rather than leaked.</summary>
        internal int SessionGateCount => _sessionGates.Count;

        private SessionGate AcquireSessionGate(string gameId) {
            while (true) {
                var entry = _sessionGates.GetOrAdd(gameId, _ => new SessionGate());
                lock (entry) {
                    if (_sessionGates.TryGetValue(gameId, out var current) && ReferenceEquals(current, entry)) {
                        entry.Users++;
                        return entry;
                    }
                }
            }
        }

        /// <summary>
        /// Drops a reference and retires the gate once the last handler is done, so the map does
        /// not grow for the life of the process. The semaphore is deliberately not disposed: it is
        /// only reachable from handlers that still hold a reference, it owns no unmanaged handle
        /// (nothing here touches AvailableWaitHandle), and disposing it under a handler that had
        /// already taken it would surface as ObjectDisposedException on a live scrobble.
        /// </summary>
        private void ReleaseSessionGate(string gameId, SessionGate entry) {
            if (gameId == null || entry == null) return;
            lock (entry) {
                if (--entry.Users > 0) return;
                _sessionGates.TryRemove(gameId, out _);
            }
        }

        private void DiscardTrackedSession(string gameId) {
            _runningGames.TryRemove(gameId, out _);
            if (string.IsNullOrEmpty(gameId) || !GsDataManager.HasActiveSession(gameId)) return;
            _logger.Info($"Clearing active session for no-longer-tracked game ID: {gameId}");
            GsDataManager.MutateAndSave(d => d.RemoveActiveSession(gameId));
        }

        /// <summary>Persists the start before attempting its live send.</summary>
        public async Task OnGameStartAsync(OnGameStartingEventArgs args) {
            var at = DateTime.Now;
            PendingScrobble pending = null;
            SessionGate gate = null;

            // Declared out here so the finally can hand the gate back for disposal.
            string gameKey = null;
            var enteredGate = false;
            try {
                if (GsDataManager.IsTrackingPaused || GsDataManager.Data.Flags.Contains("no-scrobble")
                    || args?.Game == null || !GsAllowedPlugins.IsAllowed(args.Game)) return;

                var game = args.Game;
                var gameId = game.Id.ToString();
                var installId = GsDataManager.Data.InstallID;
                var generation = GsDataManager.Data.IdentityGeneration;
                pending = new PendingScrobble {
                    Type = "start",
                    StartData = BuildStartReq(game, at),
                    QueuedAt = at
                };
                GsDataManager.ClaimPendingScrobble(pending);

                // Persist the event before any await. Claims prevent the background flusher
                // from sending this same item while the live handler owns it.
                if (!GsDataManager.TryMutateIfActiveIdentity(installId, generation, d => {
                    d.PendingScrobbles.Add(pending);
                    if (!d.PendingStartGameIds.Contains(gameId)) d.PendingStartGameIds.Add(gameId);
                })) return;
                _runningGames[gameId] = new RunningGame { Game = game, StartedAt = at };

                gameKey = gameId;
                gate = AcquireSessionGate(gameId);
                await gate.Semaphore.WaitAsync();
                enteredGate = true;
                if (!IsCurrentIdentity(installId, generation)) return;
                if (GsDataManager.HasEarlierPendingScrobble(pending)) return;

                var response = await _apiClient.StartGameSession(pending.StartData);
                if (response != null) {
                    // Atomically associate an already-queued stop with the returned session,
                    // or record an active session if this game has not stopped yet.
                    GsDataManager.CompletePendingStart(pending, response.session_id);
                }
                else {
                    _logger.Warn($"Start for game {gameId} remains queued for retry.");
                }
            }
            catch (Exception ex) {
                _logger.Error(ex, "Error starting scrobble session; any persisted event remains queued.");
            }
            finally {
                if (enteredGate) gate.Semaphore.Release();
                if (pending != null) GsDataManager.ReleasePendingScrobble(pending);
                ReleaseSessionGate(gameKey, gate);
            }
        }

        /// <summary>
        /// Captures and persists the stop timestamp immediately, then waits for an earlier
        /// start of this game to resolve. A slow start cannot discard a short session's stop.
        /// </summary>
        public async Task OnGameStoppedAsync(OnGameStoppedEventArgs args) {
            var at = DateTime.Now;
            PendingScrobble pending = null;
            SessionGate gate = null;

            // Declared out here so the finally can hand the gate back for disposal.
            string gameKey = null;
            var enteredGate = false;
            try {
                if (GsDataManager.IsTrackingPaused || args?.Game == null) return;

                var game = args.Game;
                var gameId = game.Id.ToString();

                // Split out from the opt-out check: these two say "do not report this stop",
                // not "leave the session open". Returning without clearing what the start
                // recorded is what let a stopped game be finished again at Playnite's exit.
                if (GsDataManager.Data.Flags.Contains("no-scrobble") || !GsAllowedPlugins.IsAllowed(game)) {
                    DiscardTrackedSession(gameId);
                    return;
                }

                var installId = GsDataManager.Data.InstallID;
                var generation = GsDataManager.Data.IdentityGeneration;
                var startPending = GsDataManager.HasPendingStart(gameId);
                GsDataManager.TryGetActiveSession(gameId, out var sessionId);
                if (!startPending && string.IsNullOrEmpty(sessionId)) return;

                pending = new PendingScrobble {
                    Type = "finish",
                    FinishData = BuildFinishReq(game, startPending ? null : sessionId,
                        _runningGames.TryGetValue(gameId, out var running)
                            ? FormatScrobbleTimestamp(running.StartedAt)
                            : null,
                        at),
                    QueuedAt = at
                };
                GsDataManager.ClaimPendingScrobble(pending);
                if (!GsDataManager.TryMutateIfActiveIdentity(installId, generation, d => {
                    // The start may have completed between the initial snapshot and this
                    // transaction. Resolve its session here before appending the stop.
                    if (string.IsNullOrEmpty(pending.FinishData.session_id)
                        && !d.PendingScrobbles.Any(item => item.Type == "start" && item.StartData?.game_id == gameId)
                        && d.ActiveSessionsByGameId.TryGetValue(gameId, out var completedSession)) {
                        pending.FinishData.session_id = completedSession;
                    }

                    // Same resolution the shutdown path uses: the start that recorded this
                    // instant may only be visible from inside the transaction.
                    if (string.IsNullOrEmpty(pending.FinishData.started_at)) {
                        pending.FinishData.started_at = d.ResolveSessionStart(gameId);
                    }

                    d.PendingScrobbles.Add(pending);
                    d.PendingStartGameIds.Remove(gameId);

                    // The durable finish owns completion from now on. Never erase a newer
                    // session merely because it uses the same Playnite game ID.
                    if (!string.IsNullOrEmpty(pending.FinishData.session_id)
                        && d.ActiveSessionsByGameId.TryGetValue(gameId, out var current) && current == pending.FinishData.session_id) {
                        d.RemoveActiveSession(gameId);
                    }
                })) return;
                _runningGames.TryRemove(gameId, out _);

                gameKey = gameId;
                gate = AcquireSessionGate(gameId);
                await gate.Semaphore.WaitAsync();
                enteredGate = true;
                if (!IsCurrentIdentity(installId, generation)) return;
                if (GsDataManager.HasEarlierPendingScrobble(pending)) return;

                // Nothing here identifies which session to close: no server session id, and no
                // start instant to match one on. Only the queued replay can resolve it, once
                // the start ahead of it in the queue succeeds. A finish that knows when its
                // session began needs no such help: it describes the session on its own.
                if (string.IsNullOrEmpty(pending.FinishData.session_id)
                    && string.IsNullOrEmpty(pending.FinishData.started_at)) return;

                var response = await _apiClient.FinishGameSession(pending.FinishData);
                if (response != null) GsDataManager.CompletePendingScrobble(pending);
            }
            catch (Exception ex) {
                _logger.Error(ex, "Error stopping scrobble session; any persisted event remains queued.");
            }
            finally {
                if (enteredGate) gate.Semaphore.Release();
                if (pending != null) GsDataManager.ReleasePendingScrobble(pending);
                ReleaseSessionGate(gameKey, gate);
            }
        }

        /// <summary>
        /// Handles the application stopped event and cleans up any active scrobbling session(s).
        /// This ensures that if Playnite is closed while one or more games are running, each
        /// session is properly finished.
        /// </summary>
        /// <remarks>
        /// Playnite invokes this from an async-void event handler and does not wait for it to
        /// complete before tearing down the process, so any <c>await</c> here might never resume.
        /// To survive that, the finish for each session is durably queued to
        /// <see cref="PendingScrobble"/> storage (a synchronous disk write) BEFORE attempting the
        /// live network call — only removing the queued copy if the send actually completes. If
        /// the process exits mid-call, the queued finish survives and is sent on next launch.
        /// </remarks>
        public async Task OnApplicationStoppedAsync() {
            var pendingFinishes = new List<PendingScrobble>();
            try {
                if (GsDataManager.IsTrackingPaused || GsDataManager.Data.Flags.Contains("no-scrobble")) return;
                var installId = GsDataManager.Data.InstallID;
                var generation = GsDataManager.Data.IdentityGeneration;
                var at = DateTime.Now;
                var activeSessions = GsDataManager.SnapshotActiveSessions();
                foreach (var entry in activeSessions) {
                    pendingFinishes.Add(new PendingScrobble {
                        Type = "finish",
                        QueuedAt = at,
                        FinishData = new ScrobbleFinishReq {
                            user_id = GsDataManager.InstallIdForBody,
                            game_id = entry.Key,
                            session_id = entry.Value,

                            // This payload names no game, so without the start instant a
                            // session_id the server has since closed leaves it nothing exact
                            // to match on. Null only for sessions started before the plugin
                            // began recording it.
                            started_at = GsDataManager.ResolveSessionStart(entry.Key),
                            metadata = new { reason = "application_stopped" },
                            finished_at = FormatScrobbleTimestamp(at)
                        }
                    });
                }

                // Starts can still be awaiting the server during shutdown. Their durable
                // finishes pair with those queued starts on response or on the next launch.
                foreach (var entry in _runningGames.ToArray()) {
                    if (activeSessions.ContainsKey(entry.Key)) continue;
                    pendingFinishes.Add(new PendingScrobble {
                        Type = "finish",
                        QueuedAt = at,
                        FinishData = BuildFinishReq(entry.Value.Game, null,
                            FormatScrobbleTimestamp(entry.Value.StartedAt), at)
                    });
                }

                if (pendingFinishes.Count == 0) return;

                foreach (var pending in pendingFinishes) GsDataManager.ClaimPendingScrobble(pending);

                // This single durable write covers every session before the first await.
                if (!GsDataManager.QueueSessionFinishesAndClearActive(activeSessions, pendingFinishes, installId, generation)) return;
                _runningGames.Clear();
                foreach (var pending in pendingFinishes) {
                    if (!IsCurrentIdentity(installId, generation)) break;
                    if ((string.IsNullOrEmpty(pending.FinishData.session_id)
                            && string.IsNullOrEmpty(pending.FinishData.started_at))
                        || GsDataManager.HasEarlierPendingScrobble(pending)) continue;
                    try {
                        var response = await _apiClient.FinishGameSession(pending.FinishData);
                        if (response != null) GsDataManager.CompletePendingScrobble(pending);
                    }
                    catch (Exception ex) {
                        _logger.Error(ex, "Shutdown finish remains queued for retry.");
                    }
                }
            }
            catch (Exception ex) {
                _logger.Error(ex, "Error preparing shutdown scrobbles.");
            }
            finally {
                foreach (var pending in pendingFinishes) GsDataManager.ReleasePendingScrobble(pending);
            }
        }
        #region v3 Sync Methods

        /// <summary>
        /// Maps a Playnite Game to the slim v3 sync DTO.
        /// Genre/theme/company/score/release-date metadata is intentionally
        /// not mapped — see ADR-011 in gs-mono.
        /// </summary>
        private GameSyncDto MapGameToDto(Playnite.SDK.Models.Game g, bool syncAchievements) {
            var achievementCounts = syncAchievements
                ? _achievementHelper.GetCounts(g.Id)
                : null;

            // v3 slim DTO — IGDB owns genre/theme/company/score/release-date
            // metadata server-side, so we only ship identity, activity, and
            // per-user state fields. See ADR-011 in gs-mono.
            return new GameSyncDto {
                game_id = g.GameId,
                plugin_id = g.PluginId.ToString(),
                game_name = g.Name,
                playnite_id = g.Id.ToString(),
                playtime_seconds = (long)g.Playtime,
                play_count = (int)g.PlayCount,
                last_activity = g.LastActivity,
                is_installed = g.IsInstalled,
                completion_status_id = g.CompletionStatusId != Guid.Empty
                    ? g.CompletionStatusId.ToString()
                    : null,
                completion_status_name = g.CompletionStatus?.Name,
                achievement_count_unlocked = achievementCounts?.unlocked,
                achievement_count_total = achievementCounts?.total,
                user_score = g.UserScore,
                date_added = g.Added,
                is_favorite = g.Favorite,
                is_hidden = g.Hidden,
                source_name = g.Source?.Name,
                modified = g.Modified
            };
        }

        /// <summary>
        /// Builds a full { playnite_id, fingerprint } map for the library, the shape the local
        /// hash index stores as its baseline.
        /// </summary>
        private static Dictionary<string, string> BuildLibraryFingerprints(List<GameSyncDto> library) {
            return library.ToDictionary(
                g => g.playnite_id,
                g => GsHashUtils.ComputeLibraryItemFingerprint(g));
        }

        /// <summary>
        /// Builds a full { playnite_id, fingerprint } map for achievements, the shape the local
        /// hash index stores as its baseline.
        /// </summary>
        private static Dictionary<string, string> BuildAchievementFingerprints(List<GameAchievementsDto> games) {
            return games.ToDictionary(
                g => g.playnite_id,
                g => GsHashUtils.ComputeAchievementGameFingerprint(g));
        }

        /// <summary>
        /// Computes the diff between the current library DTOs and the local fingerprint index.
        /// </summary>
        internal static (List<GameSyncDto> added, List<GameSyncDto> updated, List<string> removed,
            Dictionary<string, string> currentFingerprints)
            ComputeLibraryDiff(List<GameSyncDto> current, Dictionary<string, string> fingerprints) {
            var added = new List<GameSyncDto>();
            var updated = new List<GameSyncDto>();

            // Computed once here and returned so the caller can reuse it for the index upsert
            // instead of hashing every changed game a second time.
            var currentFingerprints = new Dictionary<string, string>(current.Count);

            foreach (var g in current) {
                var fp = GsHashUtils.ComputeLibraryItemFingerprint(g);
                currentFingerprints[g.playnite_id] = fp;
                if (!fingerprints.TryGetValue(g.playnite_id, out var prev) || prev != fp) {
                    if (prev == null) {
                        added.Add(g);
                    }
                    else {
                        updated.Add(g);
                    }
                }
            }

            var removed = fingerprints.Keys
                .Where(id => !currentFingerprints.ContainsKey(id))
                .ToList();

            return (added, updated, removed, currentFingerprints);
        }

        private const int V4FullSyncChunkSize = 500;
        private const int V4FullSyncMaxChunkBytes = 5 * 1024 * 1024;

        /// <summary>
        /// Splits v4 items by both the negotiated item limit and the backend's UTF-8 JSON
        /// payload limit. The backend measures JSON.stringify(items), so measuring the array
        /// rather than the enclosing request keeps this calculation aligned with its contract.
        /// System.Text.Json can escape more non-ASCII characters than JSON.stringify, which
        /// only makes this client-side calculation conservatively larger.
        /// </summary>
        internal static List<List<TItem>> CreateV4FullSyncChunks<TItem>(
            List<TItem> items,
            int negotiatedMaxChunkItems) {
            var maxChunkItems = negotiatedMaxChunkItems > 0
                ? Math.Min(negotiatedMaxChunkItems, V4FullSyncChunkSize)
                : V4FullSyncChunkSize;
            var chunks = new List<List<TItem>>();
            var current = new List<TItem>(Math.Min(maxChunkItems, items.Count));

            // Opening and closing brackets for the JSON array.
            var currentBytes = 2;

            foreach (var item in items) {
                var itemBytes = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(item));
                if (itemBytes + 2 > V4FullSyncMaxChunkBytes) {
                    throw new InvalidOperationException(
                        $"A single v4 full-sync item exceeds the {V4FullSyncMaxChunkBytes}-byte payload limit.");
                }

                var separatorBytes = current.Count == 0 ? 0 : 1;
                if (current.Count >= maxChunkItems
                    || currentBytes + separatorBytes + itemBytes > V4FullSyncMaxChunkBytes) {
                    chunks.Add(current);
                    current = new List<TItem>(Math.Min(maxChunkItems, items.Count));
                    currentBytes = 2;
                    separatorBytes = 0;
                }

                current.Add(item);
                currentBytes += separatorBytes + itemBytes;
            }

            if (current.Count > 0) {
                chunks.Add(current);
            }

            return chunks;
        }

        /// <summary>
        /// Renders a v4 begin/chunk/commit failure for the local log.
        ///
        /// A null response and a server rejection are different outages with different fixes, and
        /// interpolating <c>response?.status</c> collapsed both into the same empty <c>status=</c>.
        /// That is what a user reporting a days-long sync outage was able to send us in
        /// gs-playnite#89: three identical "commit failed: status=" lines that could not say whether
        /// the server had answered at all. A null response means the API client already logged the
        /// HTTP status and body it saw, so point the reader at that line instead of printing nothing;
        /// a response that arrived carries the server's own status/error/reason/message, so print
        /// whichever of them the server actually set.
        /// </summary>
        internal static string DescribeV4Failure(
            bool responded, string status, string error, string message, string reason) {
            if (!responded) {
                return "no usable response (see the preceding POST log line for the HTTP status and body)";
            }

            var parts = new List<string> {
                $"status={(string.IsNullOrEmpty(status) ? "(none)" : status)}"
            };
            if (!string.IsNullOrEmpty(error)) {
                parts.Add($"error={error}");
            }

            if (!string.IsNullOrEmpty(reason)) {
                parts.Add($"reason={reason}");
            }

            if (!string.IsNullOrEmpty(message)) {
                parts.Add($"message={message}");
            }

            return string.Join(", ", parts);
        }

        /// <summary>
        /// Generic v4 begin→chunk→commit upload driver shared by the library and achievement
        /// paths. On a begin/chunk failure, a rejected/failed commit, or a thrown exception it
        /// aborts the server-side session so a retry can start fresh rather than being refused
        /// until the abandoned session's TTL lapses. Never updates any local baseline itself —
        /// the caller commits baselines only after a "queued" response.
        /// </summary>
        private static async Task<(AsyncQueuedResponse Response, PendingSyncJob Intent)> UploadFullChunkedAsync<TItem>(
            string label,
            List<TItem> items,
            Func<int, Task<V4SyncBeginRes>> beginAsync,
            Func<string, int, List<TItem>, Task<V4SyncChunkRes>> chunkAsync,
            Func<string, int, Task<AsyncQueuedResponse>> commitAsync,
            Func<string, Task> abortAsync,
            Func<PendingSyncJob> prepareCommit = null) {
            string syncId = null;
            try {
                var begin = await beginAsync(items.Count);
                if (begin == null || !begin.success || begin.status != "started"
                    || string.IsNullOrEmpty(begin.sync_id)) {
                    _logger.Error($"{label} v4 begin failed: "
                        + DescribeV4Failure(begin != null, begin?.status, begin?.error, begin?.message, begin?.reason));
                    return (null, null);
                }

                syncId = begin.sync_id;
                List<List<TItem>> chunks;
                try {
                    chunks = CreateV4FullSyncChunks(items, begin.max_chunk_items);
                }
                catch (InvalidOperationException ex) {
                    _logger.Error(ex, $"{label} v4 payload cannot be split within the server limit");
                    await abortAsync(syncId);
                    return (null, null);
                }

                var chunkCount = chunks.Count;

                for (var i = 0; i < chunkCount; i++) {
                    var chunkRes = await chunkAsync(syncId, i, chunks[i]);
                    if (chunkRes == null || !chunkRes.success || chunkRes.status != "accepted") {
                        _logger.Error($"{label} v4 chunk {i + 1}/{chunkCount} failed: "
                            + DescribeV4Failure(chunkRes != null, chunkRes?.status, chunkRes?.error, chunkRes?.message, null));
                        await abortAsync(syncId);
                        return (null, null);
                    }
                }

                var intent = prepareCommit?.Invoke();
                if (prepareCommit != null && intent == null) {
                    await abortAsync(syncId);
                    return (null, null);
                }

                var commit = await commitAsync(syncId, chunkCount);
                if (commit == null || !commit.success) {
                    // A commit that never resolved (null transport failure) or that the server
                    // rejected leaves the session open; abort so the next attempt can begin anew.
                    //
                    // force-full-sync is a business outcome, not a failure: the server answers a
                    // snapshot-hash mismatch with success=false and a reason the caller acts on.
                    // Collapsing it to null here would keep the caller's recovery branch unreachable
                    // even though the body now survives the HTTP layer, so propagate it. The session
                    // is still aborted either way -- nothing was committed.
                    var isForceFullSync = commit != null && commit.status == "force-full-sync";
                    if (isForceFullSync) {
                        _logger.Warn($"{label} v4 commit rejected: force-full-sync (reason: {commit.reason})");
                    }
                    else {
                        _logger.Error($"{label} v4 commit failed: "
                            + DescribeV4Failure(commit != null, commit?.status, null, commit?.message, commit?.reason));
                    }

                    await abortAsync(syncId);
                    return (isForceFullSync || commit?.status == "fail" ? commit : null, intent);
                }

                return (commit, intent);
            }
            catch (Exception ex) {
                _logger.Error(ex, $"UploadFullChunkedAsync({label}) failed");
                if (!string.IsNullOrEmpty(syncId)) {
                    await abortAsync(syncId);
                }

                throw;
            }
        }

        /// <summary>
        /// Uploads a full library via v4 begin→chunk→commit. Aborts a failed session without
        /// changing the local hash index or LastLibraryHash.
        /// </summary>
        internal async Task<(AsyncQueuedResponse Response, PendingSyncJob Intent)> UploadLibraryFullChunkedAsync(
            List<GameSyncDto> library,
            string libraryHash,
            List<IntegrationAccountDto> integrationAccounts,
            Func<PendingSyncJob> prepareCommit = null) {
            return await UploadFullChunkedAsync(
                "Library",
                library,
                expectedCount => _apiClient.SyncLibraryFullBegin(new LibraryV4FullSyncBeginReq {
                    expected_total_items = expectedCount,
                    result_snapshot_hash = libraryHash,
                    flags = GsDataManager.Data.Flags.ToArray(),
                    integration_accounts = integrationAccounts.Count > 0 ? integrationAccounts : null
                }),
                (syncId, index, slice) => _apiClient.SyncLibraryFullChunk(new LibraryV4ChunkReq {
                    sync_id = syncId,
                    chunk_index = index,
                    items = slice
                }),
                (syncId, chunkCount) => _apiClient.SyncLibraryFullCommit(new LibraryV4CommitReq {
                    sync_id = syncId,
                    result_snapshot_hash = libraryHash,
                    chunk_count = chunkCount,
                    item_count = library.Count
                }),
                syncId => _apiClient.SyncLibraryFullAbort(syncId), prepareCommit);
        }

        internal async Task<(AsyncQueuedResponse Response, PendingSyncJob Intent)> UploadAchievementsFullChunkedAsync(
            List<GameAchievementsDto> games,
            string achievementHash,
            Func<PendingSyncJob> prepareCommit = null) {
            return await UploadFullChunkedAsync(
                "Achievements",
                games,
                expectedCount => _apiClient.SyncAchievementsFullBegin(new AchievementsV4FullSyncBeginReq {
                    expected_total_items = expectedCount,
                    result_snapshot_hash = achievementHash
                }),
                (syncId, index, slice) => _apiClient.SyncAchievementsFullChunk(new AchievementsV4ChunkReq {
                    sync_id = syncId,
                    chunk_index = index,
                    items = slice
                }),
                (syncId, chunkCount) => _apiClient.SyncAchievementsFullCommit(new AchievementsV4CommitReq {
                    sync_id = syncId,
                    result_snapshot_hash = achievementHash,
                    chunk_count = chunkCount,
                    item_count = games.Count
                }),
                syncId => _apiClient.SyncAchievementsFullAbort(syncId), prepareCommit);
        }

        private enum SyncJobState {
            Ready,
            Pending,
            RetryFull,
            Error
        }

        /// <summary>Polling cadence after a sync is admitted to the queue.</summary>
        internal TimeSpan QueueStatusPollInterval { get; set; } = TimeSpan.FromSeconds(1.5);

        /// <summary>Polling budget after admission. Later syncs check the saved job once.</summary>
        internal TimeSpan QueueStatusPollBudget { get; set; } = TimeSpan.FromSeconds(8);

        private static readonly TimeSpan PendingSyncMaxAge = TimeSpan.FromHours(24);

        /// <summary>
        /// Wired to <see cref="GsLibrarySyncCoordinator.BeginAchievementScan"/>. When null, achievement
        /// uploads do not wait on library state.
        /// </summary>
        internal Func<Func<bool>> BeginAchievementScan { get; set; }

        /// <summary>
        /// True, after deferring the achievement upload, when the library moved since the scan began.
        /// Deferring leaves a marker, so the timer retries the upload once the library job is confirmed.
        /// The check runs immediately before the request, which closes the long window the scan
        /// opens; only the gap between the check and the send remains.
        /// </summary>
        private static bool LibraryMovedDuringScan(Func<bool> librarySettled, string installId, int generation) {
            if (librarySettled == null || librarySettled()) return false;

            _logger.Info("Achievement upload deferred: a library sync started or awaits confirmation.");
            DeferSyncUpload(isLibrary: false, installId, generation);
            return true;
        }

        private async Task<SyncJobState> GetSyncJobStateAsync(string label, string queueId) {
            QueueStatusRes response;
            try {
                response = await _apiClient.GetQueueStatus(queueId);
            }
            catch (Exception ex) {
                _logger.Warn(ex, $"{label}: queue status lookup failed for {queueId}");
                return SyncJobState.Pending;
            }

            var status = response?.data?.status;
            if (response?.JobNotFound == true || status == "failed" || status == "partial") {
                _logger.Warn($"{label}: queue job {queueId} returned {status ?? "not found"}: {response.data?.errorMessage}");
                return SyncJobState.RetryFull;
            }

            return response?.success == true && status == "completed" ? SyncJobState.Ready : SyncJobState.Pending;
        }

        private static PendingSyncJob GetPendingSyncJob(GsData data, bool isLibrary) =>
            isLibrary ? data.PendingLibrarySync : data.PendingAchievementSync;

        private static void SetPendingSyncJob(GsData data, bool isLibrary, PendingSyncJob job) {
            if (isLibrary) {
                data.PendingLibrarySync = job;
            }
            else {
                data.PendingAchievementSync = job;
            }
        }

        private static bool TryReplacePendingSyncJob(bool isLibrary, string installId, int generation,
            PendingSyncJob expected, PendingSyncJob replacement) {
            var updated = false;
            var saved = GsDataManager.TryMutateIfActiveIdentity(installId, generation, d => {
                if (!ReferenceEquals(GetPendingSyncJob(d, isLibrary), expected)) return;
                SetPendingSyncJob(d, isLibrary, replacement);
                updated = true;
            });
            return saved && updated;
        }

        private static PendingSyncJob PrepareSyncUpload(bool isLibrary, string installId, int generation) {
            var previous = GetPendingSyncJob(GsDataManager.Data, isLibrary);
            if (!string.IsNullOrEmpty(previous?.QueueId)) return null;

            // Persist recovery before the request that can enqueue the upload. If saving its ID
            // fails later, the next run still knows it must repair with a full sync.
            var intent = new PendingSyncJob(null, false, null);
            return TryReplacePendingSyncJob(isLibrary, installId, generation, previous, intent) ? intent : null;
        }

        /// <summary>
        /// Records that changes are owed but were never sent, so the periodic timer retries them.
        /// Replaces only nothing or this run's own intent: a repair or an admitted job outranks it.
        /// </summary>
        private static bool DeferSyncUpload(bool isLibrary, string installId, int generation, PendingSyncJob ownIntent = null) {
            var current = GetPendingSyncJob(GsDataManager.Data, isLibrary);
            if (current?.Deferred == true) return true;
            if (current != null && !ReferenceEquals(current, ownIntent)) return false;
            return TryReplacePendingSyncJob(isLibrary, installId, generation, current, PendingSyncJob.CreateDeferred());
        }

        /// <summary>The server already holds the live state, so a deferred upload has nothing left to send.</summary>
        private static void ReleaseDeferredSyncUpload(bool isLibrary, string installId, int generation) {
            var current = GetPendingSyncJob(GsDataManager.Data, isLibrary);
            if (current?.Deferred == true) {
                TryReplacePendingSyncJob(isLibrary, installId, generation, current, null);
            }
        }

        /// <summary>
        /// Returns <paramref name="result"/>, first releasing a deferred upload when the run found
        /// nothing to send. A failed index repair keeps the marker so the timer tries again.
        /// </summary>
        private static SyncLibraryResult ReleaseDeferredUnlessFailed(SyncLibraryResult result, bool isLibrary,
            string installId, int generation) {
            if (result != SyncLibraryResult.Error) {
                ReleaseDeferredSyncUpload(isLibrary, installId, generation);
            }

            return result;
        }

        private async Task<SyncJobState> ReconcilePendingSyncAsync(bool isLibrary, string installId, int generation) {
            var pending = GetPendingSyncJob(GsDataManager.Data, isLibrary);
            if (pending == null) return SyncJobState.Ready;

            // A deferral stays recorded until an upload replaces it or the run finds nothing to send.
            if (pending.Deferred) return SyncJobState.Ready;
            if (string.IsNullOrEmpty(pending.QueueId)) return SyncJobState.RetryFull;

            var label = isLibrary ? "Library sync" : "Achievement sync";
            var state = await GetSyncJobStateAsync(label, pending.QueueId);
            if (!IsCurrentIdentity(installId, generation) ||
                !ReferenceEquals(GetPendingSyncJob(GsDataManager.Data, isLibrary), pending)) {
                return SyncJobState.Error;
            }

            if (state == SyncJobState.Pending) {
                if (pending.QueuedAt.HasValue && DateTime.UtcNow - pending.QueuedAt.Value < PendingSyncMaxAge) {
                    return state;
                }

                _logger.Warn($"{label}: queue job {pending.QueueId} exceeded the confirmation window.");
            }

            // A shutdown between admission and the baseline writes can leave the submitted
            // fingerprints unavailable. A full upload repairs both local and server state.
            var retryFull = state != SyncJobState.Ready || !pending.BaselineSaved;
            var replacement = retryFull ? new PendingSyncJob(null, false, null) : null;
            if (!TryReplacePendingSyncJob(isLibrary, installId, generation, pending, replacement)) return SyncJobState.Error;

            return retryFull ? SyncJobState.RetryFull : SyncJobState.Ready;
        }

        /// <summary>
        /// Handles the "global hash is unchanged since the last sync" branch shared by every sync
        /// path. Normally that means there is nothing to send. If the local per-item index has
        /// drifted out of step with the live item count, the index is rewritten from live data
        /// instead: a self-heal that uploads nothing, since the server-side baseline is already
        /// correct (that is what the matching global hash proves).
        /// </summary>
        /// <param name="label">Sync path name used to prefix log lines.</param>
        /// <param name="indexCount">Entry count currently held in the local hash index.</param>
        /// <param name="liveCount">Item count computed from the live Playnite data.</param>
        /// <param name="replaceIndex">Rewrites the index from live data; returns false if the save failed.</param>
        private static SyncLibraryResult SkipOrRepairIndex(
            string label,
            int indexCount,
            int liveCount,
            Func<bool> replaceIndex) {
            if (indexCount == liveCount) {
                _logger.Info($"{label}: hash unchanged since last sync — skipping.");
                return SyncLibraryResult.Skipped;
            }

            _logger.Warn($"{label}: hash matches but index count ({indexCount}) != live count ({liveCount}) — " +
                "repairing local hash index.");
            if (!replaceIndex()) {
                _logger.Error($"{label}: failed to repair local hash index.");
                return SyncLibraryResult.Error;
            }

            return SyncLibraryResult.Success;
        }

        /// <summary>
        /// Records admission before polling or writing a baseline. On timeout the saved baseline
        /// stays provisional until a later sync verifies the job. A failed local write drops
        /// the baseline and leaves the job recorded for recovery.
        /// </summary>
        private async Task<SyncLibraryResult> CommitSyncBaselineAsync(
            string label,
            bool isLibrary,
            string queueId,
            string expectedInstallId,
            int expectedGeneration,
            PendingSyncJob intent,
            Func<bool> persistIndex,
            Func<bool> invalidateIndex,
            Action<GsData> persistHashes) {
            if (string.IsNullOrEmpty(queueId)) {
                _logger.Error($"{label}: server accepted the sync but returned no job ID.");
                return SyncLibraryResult.Error;
            }

            var pending = new PendingSyncJob(queueId, false, DateTime.UtcNow);
            if (!TryReplacePendingSyncJob(isLibrary, expectedInstallId, expectedGeneration, intent, pending)) {
                _logger.Error($"{label}: could not save admitted queue job {queueId}.");
                return SyncLibraryResult.Error;
            }

            var elapsed = Stopwatch.StartNew();
            SyncJobState state;
            do {
                await Task.Delay(QueueStatusPollInterval);
                if (!IsCurrentIdentity(expectedInstallId, expectedGeneration) ||
                    !ReferenceEquals(GetPendingSyncJob(GsDataManager.Data, isLibrary), pending)) {
                    return SyncLibraryResult.Error;
                }

                state = await GetSyncJobStateAsync(label, queueId);
            } while (state == SyncJobState.Pending && elapsed.Elapsed < QueueStatusPollBudget);

            var indexWriteAttempted = false;
            var indexSaved = false;

            // The data lock fences the index write as well as the pending job and global hash.
            // Index stores read DataOrNull without taking this lock.
            var saved = GsDataManager.TryMutateIfActiveIdentity(expectedInstallId, expectedGeneration, d => {
                if (!ReferenceEquals(GetPendingSyncJob(d, isLibrary), pending)) return;
                if (state == SyncJobState.RetryFull) {
                    SetPendingSyncJob(d, isLibrary, intent);
                    return;
                }

                indexWriteAttempted = true;
                indexSaved = persistIndex();
                if (!indexSaved) return;
                persistHashes(d);
                SetPendingSyncJob(d, isLibrary,
                    state == SyncJobState.Pending ? new PendingSyncJob(queueId, true, pending.QueuedAt) : null);
            }, dataSaved => {
                // Run after any data rollback, under the same identity and pending-job fence.
                if (indexWriteAttempted && (!dataSaved || !indexSaved)) invalidateIndex();
            });
            if (state == SyncJobState.RetryFull) return SyncLibraryResult.Error;
            if (!saved || !indexSaved) {
                _logger.Error($"{label}: could not commit the local baseline for queue job {queueId}.");
                return SyncLibraryResult.Error;
            }

            if (state == SyncJobState.Pending) {
                _logger.Info($"{label}: queue job {queueId} is awaiting confirmation.");
                return SyncLibraryResult.Pending;
            }

            return SyncLibraryResult.Success;
        }

        /// <summary>
        /// Sends the full library via v4 chunked sync and writes the local hash index.
        /// </summary>
        /// <param name="playniteDatabaseGames">List of games from Playnite's database</param>
        /// <param name="bypassCooldown">When true, skip the client-side cooldown check (used when server requests force-full-sync)</param>
        public async Task<SyncLibraryResult> SyncLibraryFullAsync(
            IEnumerable<Playnite.SDK.Models.Game> playniteDatabaseGames, bool bypassCooldown = false) {
            try {
                if (GsDataManager.IsTrackingPaused) return SyncLibraryResult.Skipped;
                var installId = GsDataManager.Data.InstallID;
                var generation = GsDataManager.Data.IdentityGeneration;

                var jobState = await ReconcilePendingSyncAsync(isLibrary: true, installId, generation);
                if (jobState == SyncJobState.Pending) return SyncLibraryResult.Pending;
                if (jobState == SyncJobState.Error) return SyncLibraryResult.Error;
                var retryFull = jobState == SyncJobState.RetryFull;

                if (!bypassCooldown) {
                    var cooldownExpiry = GsDataManager.Data.SyncCooldownExpiresAt;
                    if (cooldownExpiry.HasValue && DateTime.UtcNow < cooldownExpiry.Value) {
                        _logger.Info($"Library full sync skipped: cooldown active until {cooldownExpiry.Value:O}");
                        return SyncLibraryResult.Cooldown;
                    }
                }

                _logger.Info("Starting full library sync (v4 chunked)");
                var (library, libraryHash, totalCount, _) = await BuildLibraryDtosAsync(playniteDatabaseGames);

                if (!IsCurrentIdentity(installId, generation)) return SyncLibraryResult.Error;
                var integrationAccounts = ReadIntegrationAccountsSafe();
                var accountsHash = GsHashUtils.ComputeIntegrationAccountsHash(integrationAccounts);
                var accountsChanged = accountsHash != (GsDataManager.Data.LastIntegrationAccountsHash ?? "");

                if (!retryFull && libraryHash == GsDataManager.Data.LastLibraryHash
                    && GsSyncHashIndex.HasLibraryBaseline && !accountsChanged) {
                    return ReleaseDeferredUnlessFailed(SkipOrRepairIndex(
                        "Full library sync",
                        GsSyncHashIndex.LibraryEntryCount,
                        library.Count,
                        () => GsSyncHashIndex.ReplaceLibraryIndex(BuildLibraryFingerprints(library))),
                        isLibrary: true, installId, generation);
                }

                if (GsDataManager.IsTrackingPaused) return SyncLibraryResult.Skipped;

                // Space out full repairs, including attempts interrupted during begin or staging.
                // Without this a repair that keeps failing re-uploads the whole library on every
                // five-minute tick. A successful commit clears the cooldown.
                if (retryFull && !GsDataManager.TryMutateIfActiveIdentity(installId, generation,
                    d => d.SyncCooldownExpiresAt = DateTime.UtcNow + SyncRepairBackoff)) {
                    return SyncLibraryResult.Error;
                }

                var (response, intent) = await UploadLibraryFullChunkedAsync(library, libraryHash, integrationAccounts,
                    () => PrepareSyncUpload(isLibrary: true, installId, generation));

                if (intent == null || !IsCurrentIdentity(installId, generation) ||
                    !ReferenceEquals(GetPendingSyncJob(GsDataManager.Data, isLibrary: true), intent)) {
                    return SyncLibraryResult.Error;
                }

                if (response == null) {
                    _logger.Error("Failed to queue full library sync.");
                    return SyncLibraryResult.Error;
                }

                if (response.status == "force-full-sync") {
                    if (!retryFull) TryReplacePendingSyncJob(isLibrary: true, installId, generation, intent, null);
                    _logger.Error($"Library v4 commit requested force-full-sync (reason: {response.reason}) — not committing baselines.");
                    return SyncLibraryResult.Error;
                }

                if (response.status == "skipped" || response.status == "fail") {
                    return FinishUnadmittedUpload(response, installId, generation, intent, isLibrary: true, retryFull);
                }

                if (response.success && response.status == "queued") {
                    var libCount = library.Count;
                    return await CommitSyncBaselineAsync(
                        "Full library sync", isLibrary: true,
                        response.queueId, installId, generation, intent,
                        () => GsSyncHashIndex.ReplaceLibraryIndex(BuildLibraryFingerprints(library)),
                        GsSyncHashIndex.InvalidateLibraryBaseline,
                        d => {
                            d.LastSyncAt = DateTime.UtcNow;
                            d.LastSyncGameCount = libCount;
                            d.LastLibraryHash = libraryHash;
                            d.LastIntegrationAccountsHash = accountsHash;
                            d.SyncCooldownExpiresAt = null;
                            d.LibraryBaselineInvalidationPending = false;
                        });
                }

                _logger.Error($"Unexpected response from full library sync: status={response.status}");
                return SyncLibraryResult.Error;
            }
            catch (Exception ex) {
                _logger.Error(ex, "Error in SyncLibraryFullAsync");
                GsSentry.CaptureException(ex, "SyncLibraryFullAsync: unexpected exception");
                return SyncLibraryResult.Error;
            }
        }

        /// <summary>
        /// Builds the filtered DTO list from Playnite games on a background thread.
        /// Shared by full and diff sync paths.
        /// </summary>
        private async Task<(List<GameSyncDto> library, string libraryHash, int totalCount, int filteredCount)>
            BuildLibraryDtosAsync(IEnumerable<Playnite.SDK.Models.Game> playniteDatabaseGames) {
            // Snapshot the live Playnite collection to avoid "Collection was modified" if Playnite
            // updates its database concurrently (e.g. metadata download or library import).
            List<Playnite.SDK.Models.Game> allGames;
            try {
                allGames = playniteDatabaseGames.ToList();
            }
            catch (InvalidOperationException ex) {
                _logger.Warn(ex, "Database collection modified during snapshot — retrying once");
                allGames = playniteDatabaseGames.ToList();
            }

            var syncAchievements = GsDataManager.Data.SyncAchievements;

            var (library, libraryHash, filteredCount) = await Task.Run(() => {
                var filtered = allGames
                    .Where(GsAllowedPlugins.IsAllowed)
                    .ToList();

                var dtos = filtered.Select(g => MapGameToDto(g, syncAchievements)).ToList();

                return (dtos, GsHashUtils.ComputeLibraryHash(dtos), allGames.Count - filtered.Count);
            });

            if (filteredCount > 0) {
                _logger.Info($"Filtered {filteredCount} games from unsupported plugins (sending {library.Count}/{allGames.Count})");
            }

            return (library, libraryHash, allGames.Count, filteredCount);
        }

        /// <summary>
        /// Reads integration account identities from library plugin configs.
        /// Returns an empty list on failure — never blocks sync.
        /// </summary>
        private List<IntegrationAccountDto> ReadIntegrationAccountsSafe() {
            if (_integrationAccountReader == null) {
                return new List<IntegrationAccountDto>();
            }

            try {
                var accounts = _integrationAccountReader.ReadAll();
                if (accounts.Count > 0) {
                    _logger.Info($"Discovered {accounts.Count} integration account(s): {string.Join(", ", accounts.Select(a => a.provider_id))}");
                }

                return accounts;
            }
            catch (Exception ex) {
                _logger.Warn($"Failed to read integration accounts: {ex.Message}");
                return new List<IntegrationAccountDto>();
            }
        }

        /// <summary>
        /// Computes library diff against snapshot and sends to v2/library/sync-diff.
        /// Falls back to full sync if the server requests it.
        /// </summary>
        public async Task<SyncLibraryResult> SyncLibraryDiffAsync(
            IEnumerable<Playnite.SDK.Models.Game> playniteDatabaseGames) {
            try {
                if (GsDataManager.IsTrackingPaused) return SyncLibraryResult.Skipped;
                var installId = GsDataManager.Data.InstallID;
                var generation = GsDataManager.Data.IdentityGeneration;

                var jobState = await ReconcilePendingSyncAsync(isLibrary: true, installId, generation);
                if (jobState == SyncJobState.Pending) return SyncLibraryResult.Pending;
                if (jobState == SyncJobState.Error) return SyncLibraryResult.Error;
                if (jobState == SyncJobState.RetryFull) return await SyncLibraryFullAsync(playniteDatabaseGames);

                var cooldownExpiry = GsDataManager.Data.LibraryDiffSyncCooldownExpiresAt;
                if (cooldownExpiry.HasValue && DateTime.UtcNow < cooldownExpiry.Value) {
                    _logger.Info($"Library diff sync skipped: cooldown active until {cooldownExpiry.Value:O}");
                    return SyncLibraryResult.Cooldown;
                }

                _logger.Info("Starting diff library sync (v2)");
                var (library, libraryHash, totalCount, _) = await BuildLibraryDtosAsync(playniteDatabaseGames);

                if (!IsCurrentIdentity(installId, generation)) return SyncLibraryResult.Error;
                var integrationAccounts = ReadIntegrationAccountsSafe();
                var accountsHash = GsHashUtils.ComputeIntegrationAccountsHash(integrationAccounts);
                var accountsChanged = accountsHash != (GsDataManager.Data.LastIntegrationAccountsHash ?? "");

                if (libraryHash == GsDataManager.Data.LastLibraryHash && !accountsChanged) {
                    return ReleaseDeferredUnlessFailed(SkipOrRepairIndex(
                        "Library diff sync",
                        GsSyncHashIndex.LibraryEntryCount,
                        library.Count,
                        () => GsSyncHashIndex.ReplaceLibraryIndex(BuildLibraryFingerprints(library))),
                        isLibrary: true, installId, generation);
                }

                var fingerprints = GsSyncHashIndex.GetLibraryFingerprints();
                var (added, updated, removed, currentFingerprints) = await Task.Run(() =>
                    ComputeLibraryDiff(library, fingerprints));

                if (!IsCurrentIdentity(installId, generation)) return SyncLibraryResult.Error;

                // If only integration accounts changed (no library diff), still send the request
                // with empty diff so the backend can process the new accounts.
                if (added.Count == 0 && updated.Count == 0 && removed.Count == 0 && !accountsChanged) {
                    _logger.Info("Library diff is empty — skipping.");
                    GsDataManager.MutateAndSave(d => d.LastLibraryHash = libraryHash);
                    ReleaseDeferredSyncUpload(isLibrary: true, installId, generation);
                    return SyncLibraryResult.Skipped;
                }

                _logger.Info($"Library diff: {added.Count} added, {updated.Count} updated, {removed.Count} removed" +
                    (accountsChanged ? " (integration accounts also changed)" : ""));

                // Re-check opt-out before sending data (user may have opted out mid-flight)
                if (GsDataManager.IsTrackingPaused) return SyncLibraryResult.Skipped;

                var intent = PrepareSyncUpload(isLibrary: true, installId, generation);
                if (intent == null) return SyncLibraryResult.Error;

                var response = await _apiClient.SyncLibraryDiff(new LibraryDiffSyncReq {
                    user_id = GsDataManager.InstallIdForBody,
                    added = added,
                    updated = updated,
                    removed = removed.ToList(),
                    base_snapshot_hash = GsDataManager.Data.LastLibraryHash ?? "",

                    // libraryHash is computed over the current (post-diff) library, so it is
                    // the exact baseline for the server to store — no DB reconstruction needed.
                    result_snapshot_hash = libraryHash,
                    flags = GsDataManager.Data.Flags.ToArray(),
                    integration_accounts = integrationAccounts.Count > 0 ? integrationAccounts : null
                });

                if (!IsCurrentIdentity(installId, generation) ||
                    !ReferenceEquals(GetPendingSyncJob(GsDataManager.Data, isLibrary: true), intent)) {
                    return SyncLibraryResult.Error;
                }

                if (response?.NotSent == true) {
                    return FinishUnsentUpload(installId, generation, intent, isLibrary: true);
                }

                if (response == null) {
                    _logger.Error("Failed to queue library diff sync.");
                    return SyncLibraryResult.Error;
                }

                // Server requests a full sync instead
                if (response.status == "force-full-sync") {
                    _logger.Info($"Server requested full sync (reason: {response.reason}). Falling back.");
                    GsSyncHashIndex.ClearLibraryIndex();
                    GsDataManager.MutateAndSave(d => {
                        d.LastLibraryHash = null;
                        d.SyncCooldownExpiresAt = null;
                    });
                    return await SyncLibraryFullAsync(playniteDatabaseGames, bypassCooldown: true);
                }

                if (response.status == "skipped" || response.status == "fail") {
                    return FinishUnadmittedUpload(response, installId, generation, intent, isLibrary: true, isDiffSync: true);
                }

                if (response.success && response.status == "queued") {
                    var libCount = library.Count;
                    return await CommitSyncBaselineAsync(
                        "Library diff sync", isLibrary: true,
                        response.queueId, installId, generation, intent,
                        () => GsSyncHashIndex.ApplyLibraryDiff(
                            added.Concat(updated).ToDictionary(
                                g => g.playnite_id,
                                g => currentFingerprints[g.playnite_id]),
                            removed),
                        GsSyncHashIndex.InvalidateLibraryBaseline,
                        d => {
                            d.LastSyncAt = DateTime.UtcNow;
                            d.LastSyncGameCount = libCount;
                            d.LastLibraryHash = libraryHash;
                            d.LastIntegrationAccountsHash = accountsHash;
                            d.LibraryDiffSyncCooldownExpiresAt = null;
                            d.LibraryBaselineInvalidationPending = false;
                        });
                }

                _logger.Error($"Unexpected response from library diff sync: status={response.status}");
                return SyncLibraryResult.Error;
            }
            catch (Exception ex) {
                _logger.Error(ex, "Error in SyncLibraryDiffAsync");
                GsSentry.CaptureException(ex, "SyncLibraryDiffAsync: unexpected exception");
                return SyncLibraryResult.Error;
            }
        }

        /// <summary>
        /// True, after logging <paramref name="skippedMessage"/>, when achievement sync is
        /// turned off or no achievement provider is installed.
        /// </summary>
        private bool AchievementSyncDisabled(string skippedMessage) {
            if (GsDataManager.Data.SyncAchievements && _achievementHelper.IsInstalled) {
                return false;
            }

            _logger.Info(skippedMessage);

            // A deferral only schedules the timer, which has nothing to do while sync is off.
            // A repair or an admitted job stays: its baseline still has to be confirmed if sync resumes.
            ReleaseDeferredSyncUpload(isLibrary: false, GsDataManager.Data.InstallID, GsDataManager.Data.IdentityGeneration);
            return true;
        }

        /// <summary>
        /// Snapshots Playnite's live game collection, retrying once if Playnite modified it
        /// mid-enumeration (a metadata download or library import running at the same time).
        /// </summary>
        private static List<Playnite.SDK.Models.Game> SnapshotGames(IEnumerable<Playnite.SDK.Models.Game> games) {
            try {
                return games.ToList();
            }
            catch (InvalidOperationException) {
                return games.ToList();
            }
        }

        /// <summary>
        /// Sends all per-achievement data to v2/achievements/sync-full and writes the achievement snapshot.
        /// </summary>
        /// <param name="playniteDatabaseGames">List of games from Playnite's database</param>
        /// <param name="bypassCooldown">When true, skip the client-side cooldown check (used when server requests force-full-sync)</param>
        public async Task<SyncLibraryResult> SyncAchievementsFullAsync(
            IEnumerable<Playnite.SDK.Models.Game> playniteDatabaseGames, bool bypassCooldown = false) {
            try {
                if (GsDataManager.IsTrackingPaused) return SyncLibraryResult.Skipped;
                var installId = GsDataManager.Data.InstallID;
                var generation = GsDataManager.Data.IdentityGeneration;

                if (AchievementSyncDisabled("Achievement sync skipped: disabled or no achievement provider installed.")) {
                    return SyncLibraryResult.Skipped;
                }

                var jobState = await ReconcilePendingSyncAsync(isLibrary: false, installId, generation);
                if (jobState == SyncJobState.Pending) return SyncLibraryResult.Pending;
                if (jobState == SyncJobState.Error) return SyncLibraryResult.Error;
                var retryFull = jobState == SyncJobState.RetryFull;
                if (!bypassCooldown && GsDataManager.Data.AchievementSyncCooldownExpiresAt > DateTime.UtcNow) {
                    return SyncLibraryResult.Cooldown;
                }

                _logger.Info("Starting full achievements sync (v4 chunked)");
                var librarySettled = BeginAchievementScan?.Invoke();
                var allGames = SnapshotGames(playniteDatabaseGames);

                var games = await Task.Run(() => {
                    return allGames
                        .Where(GsAllowedPlugins.IsAllowed)
                        .Select(g => {
                            var achievements = ReadAchievementsForSync(g.Id).Achievements;
                            if (achievements == null || achievements.Count == 0)
                                return null;

                            // Deduplicate by achievement name — last entry wins.
                            // Achievement providers may return duplicates; matches diff sync behavior.
                            var dedupedByName = new Dictionary<string, AchievementItemDto>();
                            foreach (var a in achievements) {
                                dedupedByName[a.Name ?? ""] = new AchievementItemDto {
                                    // See the diff-sync site: "" not null, so the C# and JS sort
                                    // orders agree on empty achievement names.
                                    name = a.Name ?? "",
                                    description = a.Description,
                                    date_unlocked = a.DateUnlocked,
                                    is_unlocked = a.IsUnlocked,
                                    rarity_percent = a.RarityPercent
                                };
                            }

                            return new GameAchievementsDto {
                                playnite_id = g.Id.ToString(),
                                game_id = g.GameId,
                                plugin_id = g.PluginId.ToString(),
                                source_name = g.Source?.Name,
                                achievements = dedupedByName.Values.ToList()
                            };
                        })
                        .Where(x => x != null)
                        .ToList();
                });

                if (!IsCurrentIdentity(installId, generation)) return SyncLibraryResult.Error;
                var achHash = GsHashUtils.ComputeAchievementHash(games);

                // Nothing to upload is a local outcome, not a request. Without this an install
                // whose games have no recorded achievements (a new install, or a library with
                // none that track any) opened a v4 session with expected_total_items = 0 and
                // committed zero chunks on every sync. If the server declines an empty full sync,
                // no baseline is ever written, the hash shortcut below never engages, and the call
                // repeats forever. Fenced through the identity check, which is what the earlier
                // unfenced version of this branch was missing.
                //
                // Restricted to an install that has never synced achievements. "Empty" is also what
                // a library reports after its last tracked game is removed, and taking the local
                // shortcut there would record a baseline the server never agreed to: it would keep
                // serving the achievements it already holds while every later run repeated this
                // same local-only branch. With a prior baseline the empty snapshot has to go up and
                // be acknowledged, which the normal path below does.
                var hasPriorBaseline = GsSyncHashIndex.HasAchievementsBaseline
                    || !string.IsNullOrEmpty(GsDataManager.Data.LastAchievementHash);
                if (!retryFull && games.Count == 0 && !hasPriorBaseline) {
                    if (LibraryMovedDuringScan(librarySettled, installId, generation)) return SyncLibraryResult.InFlight;

                    _logger.Info("No games with achievements found; setting empty baseline locally.");
                    var baselineSaved = false;
                    var committed = GsDataManager.TryMutateIfActiveIdentity(installId, generation, d => {
                        baselineSaved = GsSyncHashIndex.ReplaceAchievementIndex(new Dictionary<string, string>());
                        if (baselineSaved) d.LastAchievementHash = achHash;
                    });
                    if (!committed || !baselineSaved) {
                        _logger.Error("Failed to persist empty achievements baseline.");
                        return SyncLibraryResult.Error;
                    }

                    ReleaseDeferredSyncUpload(isLibrary: false, installId, generation);
                    return SyncLibraryResult.Skipped;
                }

                if (!retryFull && achHash == GsDataManager.Data.LastAchievementHash && GsSyncHashIndex.HasAchievementsBaseline) {
                    if (LibraryMovedDuringScan(librarySettled, installId, generation)) return SyncLibraryResult.InFlight;

                    return ReleaseDeferredUnlessFailed(SkipOrRepairIndex(
                        "Full achievements sync",
                        GsSyncHashIndex.AchievementEntryCount,
                        games.Count,
                        () => GsSyncHashIndex.ReplaceAchievementIndex(BuildAchievementFingerprints(games))),
                        isLibrary: false, installId, generation);
                }

                _logger.Info($"Sending full achievements for {games.Count} games.");

                if (GsDataManager.IsTrackingPaused) return SyncLibraryResult.Skipped;
                if (LibraryMovedDuringScan(librarySettled, installId, generation)) return SyncLibraryResult.InFlight;

                // Space out full repairs, including attempts interrupted during begin or staging.
                var cooldownBeforeRepair = GsDataManager.Data.AchievementSyncCooldownExpiresAt;
                if (retryFull && !GsDataManager.TryMutateIfActiveIdentity(installId, generation,
                    d => d.AchievementSyncCooldownExpiresAt = DateTime.UtcNow + SyncRepairBackoff)) {
                    return SyncLibraryResult.Error;
                }

                // Staging the chunks takes long enough for a library sync to start, so check again
                // right before the commit that admits the upload.
                var (response, intent) = await UploadAchievementsFullChunkedAsync(games, achHash, () =>
                    LibraryMovedDuringScan(librarySettled, installId, generation)
                        ? null
                        : PrepareSyncUpload(isLibrary: false, installId, generation));

                // The check only ever turns false (a started library sync stays counted), so asking
                // again identifies an upload that was abandoned for the library rather than failed.
                if (intent == null && librarySettled != null && !librarySettled()) {
                    DeferSyncUpload(isLibrary: false, installId, generation);

                    // Nothing was rejected, so the repair should run as soon as the library settles.
                    if (retryFull) {
                        GsDataManager.TryMutateIfActiveIdentity(installId, generation,
                            d => d.AchievementSyncCooldownExpiresAt = cooldownBeforeRepair);
                    }

                    return SyncLibraryResult.InFlight;
                }

                if (intent == null || !IsCurrentIdentity(installId, generation) ||
                    !ReferenceEquals(GetPendingSyncJob(GsDataManager.Data, isLibrary: false), intent)) {
                    return SyncLibraryResult.Error;
                }

                if (response == null) {
                    _logger.Error("Failed to queue full achievements sync.");
                    return SyncLibraryResult.Error;
                }

                if (response.status == "force-full-sync" || response.status == "skipped" || response.status == "fail") {
                    return FinishUnadmittedUpload(response, installId, generation, intent, isLibrary: false, retryFull);
                }

                if (response.success && response.status == "queued") {
                    return await CommitSyncBaselineAsync(
                        "Full achievements sync", isLibrary: false,
                        response.queueId, installId, generation, intent,
                        () => GsSyncHashIndex.ReplaceAchievementIndex(BuildAchievementFingerprints(games)),
                        GsSyncHashIndex.InvalidateAchievementBaseline,
                        d => {
                            d.LastAchievementHash = achHash;
                            d.AchievementSyncCooldownExpiresAt = null;
                            d.AchievementBaselineInvalidationPending = false;
                        });
                }

                _logger.Error($"Unexpected response from full achievements sync: status={response.status}");
                return SyncLibraryResult.Error;
            }
            catch (AchievementReadUnavailableException ex) {
                _logger.Warn(ex.Message);
                return SyncLibraryResult.Error;
            }
            catch (Exception ex) {
                _logger.Error(ex, "Error in SyncAchievementsFullAsync");
                GsSentry.CaptureException(ex, "SyncAchievementsFullAsync: unexpected exception");
                return SyncLibraryResult.Error;
            }
        }

        /// <summary>
        /// Computes achievement diff against snapshot and sends to v2/achievements/sync-diff.
        /// Falls back to full sync if the server requests it.
        /// </summary>
        public async Task<SyncLibraryResult> SyncAchievementsDiffAsync(
            IEnumerable<Playnite.SDK.Models.Game> playniteDatabaseGames) {
            try {
                if (GsDataManager.IsTrackingPaused) return SyncLibraryResult.Skipped;
                var installId = GsDataManager.Data.InstallID;
                var generation = GsDataManager.Data.IdentityGeneration;

                if (AchievementSyncDisabled("Achievement diff sync skipped: disabled or no achievement provider installed.")) {
                    return SyncLibraryResult.Skipped;
                }

                var jobState = await ReconcilePendingSyncAsync(isLibrary: false, installId, generation);
                if (jobState == SyncJobState.Pending) return SyncLibraryResult.Pending;
                if (jobState == SyncJobState.Error) return SyncLibraryResult.Error;
                if (GsDataManager.Data.AchievementSyncCooldownExpiresAt > DateTime.UtcNow) {
                    return SyncLibraryResult.Cooldown;
                }

                if (jobState == SyncJobState.RetryFull) return await SyncAchievementsFullAsync(playniteDatabaseGames);

                _logger.Info("Starting diff achievements sync (v2)");
                var librarySettled = BeginAchievementScan?.Invoke();
                var allGames = SnapshotGames(playniteDatabaseGames);

                var achievementFingerprints = GsSyncHashIndex.GetAchievementFingerprints();

                if (_achievementHelper is GsAchievementAggregator agg) {
                    var installed = agg.GetInstalledProviders();
                    _logger.Info($"Achievement providers installed: {installed.Count} — " +
                        string.Join(", ", installed.Select(p =>
                            $"{p.ProviderName} (v{p.GetVersion() ?? "?"}, " +
                            $"{(p.IsPluginLoaded ? "plugin loaded" : "data-only")})")));

                    // A data-only provider (data directory present but plugin not loaded)
                    // means the addon was uninstalled/disabled while its cache lingered.
                    // The aggregator now deprioritizes it, but flag it so stale-data reports
                    // are diagnosable from the log alone. See issue #66.
                    var stale = installed.Where(p => !p.IsPluginLoaded).ToList();
                    if (stale.Count > 0) {
                        _logger.Warn("Achievement diag: data-only provider(s) with no loaded plugin — " +
                            $"data may be stale: {string.Join(", ", stale.Select(p => p.ProviderName))}");
                    }
                }

                _logger.Info($"Achievement diff: {allGames.Count} total games, " +
                    $"index has {achievementFingerprints.Count} entries");

                var (changed, clearedIds, liveWithAchievements, changedFingerprints, unreadableCount) = await Task.Run(() => {
                    var result = new List<GameAchievementsDto>();
                    var live = new List<GameAchievementsDto>();
                    var currentGameIds = new HashSet<string>();

                    // Fingerprints for changed games that still have achievements — reused below
                    // for the index upsert so we don't hash each changed game a second time.
                    var changedFps = new Dictionary<string, string>();
                    int filteredCount = 0;
                    int nullCount = 0;
                    int withDataCount = 0;
                    int unavailableCount = 0;

                    foreach (var g in allGames) {
                        if (!GsAllowedPlugins.IsAllowed(g))
                            continue;

                        filteredCount++;
                        var playniteId = g.Id.ToString();

                        // Record it and carry on rather than throwing out of the loop, which used
                        // to discard every read already done. Marking the game current keeps it out
                        // of the cleared set below, so nothing here can delete achievements the
                        // plugin merely failed to read. The count is checked after the scan: a diff
                        // that omits a game the server still holds cannot be uploaded, because its
                        // result hash would not describe the server's snapshot.
                        var read = AchievementReadResult.Read(_achievementHelper, g.Id);
                        if (!read.IsAvailable) {
                            unavailableCount++;
                            currentGameIds.Add(playniteId);
                            continue;
                        }

                        var achievements = read.Achievements;
                        var sourceProvider = read.ProviderName;

                        if (achievements == null || achievements.Count == 0) {
                            nullCount++;
                            if (nullCount <= 3) {
                                _logger.Debug($"Achievement diag: game '{g.Name}' (plugin={g.PluginId}) returned no achievements");
                            }
                        }
                        else {
                            withDataCount++;
                            if (withDataCount == 1) {
                                _logger.Info($"Achievement diag: first hit from '{sourceProvider ?? "unknown"}' — " +
                                    $"game '{g.Name}' has {achievements.Count} achievements");
                            }
                        }

                        if ((achievements == null || achievements.Count == 0)
                            && achievementFingerprints.ContainsKey(playniteId)) {
                            currentGameIds.Add(playniteId);
                            result.Add(new GameAchievementsDto {
                                playnite_id = playniteId,
                                game_id = g.GameId,
                                plugin_id = g.PluginId.ToString(),
                                source_name = g.Source?.Name,
                                achievements = new List<AchievementItemDto>()
                            });
                            continue;
                        }

                        if (achievements == null || achievements.Count == 0)
                            continue;

                        currentGameIds.Add(playniteId);

                        var dedupedByName = new Dictionary<string, AchievementItemDto>();
                        foreach (var a in achievements) {
                            dedupedByName[a.Name ?? ""] = new AchievementItemDto {
                                // "" not null: the hash joins names with string.Join, which renders a
                                // null as "", but JS Array.sort coerces null via ToString to the
                                // literal "null" and orders it among the n's. Same characters, different
                                // order, different digest -- a permanent hash mismatch. Normalizing here
                                // leaves the C# digest unchanged and makes both sides agree.
                                name = a.Name ?? "",
                                description = a.Description,
                                date_unlocked = a.DateUnlocked,
                                is_unlocked = a.IsUnlocked,
                                rarity_percent = a.RarityPercent
                            };
                        }

                        var dto = new GameAchievementsDto {
                            playnite_id = playniteId,
                            game_id = g.GameId,
                            plugin_id = g.PluginId.ToString(),
                            source_name = g.Source?.Name,
                            achievements = dedupedByName.Values.ToList()
                        };
                        live.Add(dto);

                        var fp = GsHashUtils.ComputeAchievementGameFingerprint(dto);
                        if (!achievementFingerprints.TryGetValue(playniteId, out var prevFp) || prevFp != fp) {
                            result.Add(dto);
                            changedFps[playniteId] = fp;
                        }
                    }

                    _logger.Info($"Achievement diff scan: {filteredCount} eligible games, " +
                        $"{withDataCount} with data, {nullCount} with no data, " +
                        $"{unavailableCount} unreadable (diff deferred), " +
                        $"{result.Count} changed");

                    var cleared = achievementFingerprints.Keys
                        .Where(id => !currentGameIds.Contains(id))
                        .ToList();

                    return (result, cleared, live, changedFps, unavailableCount);
                });

                if (!IsCurrentIdentity(installId, generation)) return SyncLibraryResult.Error;

                // Skipping the unreadable game keeps its achievements on the server, but the
                // result hash is computed from the games we could read, so it describes a snapshot
                // the server does not have. The server stores that value as its next baseline, and
                // the following diff then fails snapshot-hash validation and forces a full sync.
                // Defer the whole diff instead: both baselines stay put and the next run, once the
                // file is readable again, sends a diff whose hash matches what the server holds.
                if (unreadableCount > 0) {
                    _logger.Warn($"Achievement diff deferred: {unreadableCount} game(s) unreadable, " +
                        "so the result hash would not describe the server's snapshot.");

                    // An unreadable game can hold changes even when the readable entries match.
                    DeferSyncUpload(isLibrary: false, installId, generation);
                    return SyncLibraryResult.Skipped;
                }

                if (changed.Count == 0 && clearedIds.Count == 0) {
                    if (LibraryMovedDuringScan(librarySettled, installId, generation)) return SyncLibraryResult.InFlight;

                    _logger.Info("Achievement diff is empty — skipping.");
                    ReleaseDeferredSyncUpload(isLibrary: false, installId, generation);
                    return SyncLibraryResult.Skipped;
                }

                foreach (var clearedId in clearedIds) {
                    changed.Add(new GameAchievementsDto {
                        playnite_id = clearedId,
                        achievements = new List<AchievementItemDto>()
                    });
                }

                _logger.Info($"Achievement diff: {changed.Count} games total ({clearedIds.Count} cleared).");

                if (GsDataManager.IsTrackingPaused) return SyncLibraryResult.Skipped;

                var upsertedFingerprints = changedFingerprints;
                var allCleared = changed
                    .Where(g => g.achievements == null || g.achievements.Count == 0)
                    .Select(g => g.playnite_id)
                    .Concat(clearedIds)
                    .Distinct()
                    .ToList();

                var resultAchievementHash = GsHashUtils.ComputeAchievementHash(liveWithAchievements);

                if (LibraryMovedDuringScan(librarySettled, installId, generation)) return SyncLibraryResult.InFlight;
                var intent = PrepareSyncUpload(isLibrary: false, installId, generation);
                if (intent == null) return SyncLibraryResult.Error;

                var response = await _apiClient.SyncAchievementsDiff(new AchievementsDiffSyncReq {
                    user_id = GsDataManager.InstallIdForBody,
                    changed = changed,
                    base_snapshot_hash = GsDataManager.Data.LastAchievementHash ?? "",
                    result_snapshot_hash = resultAchievementHash
                });

                if (!IsCurrentIdentity(installId, generation) ||
                    !ReferenceEquals(GetPendingSyncJob(GsDataManager.Data, isLibrary: false), intent)) {
                    return SyncLibraryResult.Error;
                }

                if (response?.NotSent == true) {
                    return FinishUnsentUpload(installId, generation, intent, isLibrary: false);
                }

                if (response == null) {
                    _logger.Error("Failed to queue achievements diff sync.");
                    return SyncLibraryResult.Error;
                }

                if (response.status == "force-full-sync") {
                    _logger.Info($"Server requested full achievement sync (reason: {response.reason}). Falling back.");
                    GsSyncHashIndex.ClearAchievementIndex();
                    GsDataManager.MutateAndSave(d => d.LastAchievementHash = null);
                    return await SyncAchievementsFullAsync(playniteDatabaseGames, bypassCooldown: true);
                }

                if (response.status == "skipped" || response.status == "fail") {
                    return FinishUnadmittedUpload(response, installId, generation, intent, isLibrary: false);
                }

                if (response.success && response.status == "queued") {
                    return await CommitSyncBaselineAsync(
                        "Achievement diff sync", isLibrary: false,
                        response.queueId, installId, generation, intent,
                        () => GsSyncHashIndex.ApplyAchievementDiff(upsertedFingerprints, allCleared),
                        GsSyncHashIndex.InvalidateAchievementBaseline,
                        d => {
                            d.LastAchievementHash = resultAchievementHash;
                            d.AchievementBaselineInvalidationPending = false;
                        });
                }

                _logger.Error($"Unexpected response from achievements diff sync: status={response.status}");
                return SyncLibraryResult.Error;
            }
            catch (Exception ex) {
                _logger.Error(ex, "Error in SyncAchievementsDiffAsync");
                GsSentry.CaptureException(ex, "SyncAchievementsDiffAsync: unexpected exception");
                return SyncLibraryResult.Error;
            }
        }

        /// <summary>
        /// The circuit breaker refused the request before it left, so nothing can have been
        /// admitted. Treating the intent as uncertain would turn the next attempt into a full
        /// upload. Defer the changes instead so the next attempt reuses the saved baseline.
        /// </summary>
        private static SyncLibraryResult FinishUnsentUpload(string installId, int generation, PendingSyncJob intent, bool isLibrary) {
            _logger.Warn($"{(isLibrary ? "Library" : "Achievement")} diff was not sent: the circuit breaker is open.");
            DeferSyncUpload(isLibrary, installId, generation, intent);
            return SyncLibraryResult.Error;
        }

        /// <summary>
        /// Releases the upload intent when the server confirms no admission. A cooldown leaves the
        /// changes deferred. An existing repair stays scheduled and observes the server's cooldown
        /// before trying again.
        /// </summary>
        private static SyncLibraryResult FinishUnadmittedUpload(AsyncQueuedResponse response, string installId,
            int generation, PendingSyncJob intent, bool isLibrary, bool retryFull = false, bool isDiffSync = false) {
            var hasCooldown = response.status == "skipped" && response.reason?.StartsWith("cooldown_", StringComparison.Ordinal) == true;
            DateTime? expiresAt = null;
            if (hasCooldown && !string.IsNullOrEmpty(response.cooldownExpiresAt)
                && DateTime.TryParse(response.cooldownExpiresAt, CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.RoundtripKind, out var parsed)) {
                expiresAt = parsed.ToUniversalTime();
            }

            var updated = false;
            var saved = GsDataManager.TryMutateIfActiveIdentity(installId, generation, d => {
                if (!ReferenceEquals(GetPendingSyncJob(d, isLibrary), intent)) return;

                // A cooldown postpones the changes rather than rejecting them. Keep them scheduled,
                // or nothing retries them once the cooldown ends.
                if (!retryFull) SetPendingSyncJob(d, isLibrary, hasCooldown ? PendingSyncJob.CreateDeferred() : null);
                if (expiresAt.HasValue) {
                    if (!isLibrary) d.AchievementSyncCooldownExpiresAt = expiresAt;
                    else if (isDiffSync) d.LibraryDiffSyncCooldownExpiresAt = expiresAt;
                    else d.SyncCooldownExpiresAt = expiresAt;
                }

                updated = true;
            });
            if (!saved || !updated) return SyncLibraryResult.Error;

            if (hasCooldown) {
                _logger.Info($"Sync skipped by server cooldown. Expires: {expiresAt?.ToString("O") ?? "unknown"}");
                return SyncLibraryResult.Cooldown;
            }

            _logger.Warn($"{(isLibrary ? "Library" : "Achievement")} sync was not admitted: status={response.status}, reason={response.reason}");
            return SyncLibraryResult.Error;
        }

        #endregion
    }
}
