using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace GsPlugin.Api {
    // ──────────────────────────────────────────────────────────
    // Scrobble DTOs
    // ──────────────────────────────────────────────────────────
    public class ScrobbleStartReq {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string user_id { get; set; }
        public string game_name { get; set; }
        public string game_id { get; set; }
        public string plugin_id { get; set; }
        public string external_game_id { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string source_name { get; set; }
        public object metadata { get; set; }
        public string started_at { get; set; }
    }

    // ──────────────────────────────────────────────────────────
    // v3 standard API envelope
    // ──────────────────────────────────────────────────────────
    public enum ApiOutcome {
        Success,
        Queued,
        Fail,
        Error,
    }

    /// <summary>
    /// v3 JSend envelope. Implements <see cref="IStatusCarryingResponse"/> so a 4xx
    /// body with <c>status=fail</c> (OPTED_OUT, TOKEN_INVALID, …) is returned to the
    /// caller instead of collapsing to a null envelope and the GS-PLAYNITE-PT warning.
    /// </summary>
    public class ApiResponse<T> : IStatusCarryingResponse {
        public string status { get; set; }
        public T data { get; set; }
        public string code { get; set; }
        public string message { get; set; }

        public ApiOutcome Outcome =>
            status == "success" ? ApiOutcome.Success :
            status == "queued" ? ApiOutcome.Queued :
            status == "fail" ? ApiOutcome.Fail :
                                  ApiOutcome.Error;
    }

    public class ScrobbleStartData {
        public string session_id { get; set; }
    }

    public class ScrobbleFinishData {
        public int duration_seconds { get; set; }
    }

    // Kept for pending-scrobble flush path which still reads session_id
    public class ScrobbleStartRes {
        public string session_id { get; set; }
    }

    /// <summary>
    /// A response whose <c>status</c> the server always sets, including on a rejection it wants
    /// the client to act on. Lets the HTTP layer tell a recognized business outcome apart from an
    /// arbitrary error body that merely happens to be JSON: System.Text.Json fills an unmatched
    /// shape with defaults rather than throwing, so "deserialized without error" is not on its own
    /// evidence that the payload was ever meant for this type.
    /// </summary>
    public interface IStatusCarryingResponse {
        string status { get; set; }
    }

    public class AsyncQueuedResponse : IStatusCarryingResponse {
        public bool success { get; set; }
        public string status { get; set; }
        public string queueId { get; set; }
        public string message { get; set; }
        public string timestamp { get; set; }
        public string estimatedProcessingTime { get; set; }
        public string reason { get; set; }
        public string cooldownExpiresAt { get; set; }
        public string lastSyncAt { get; set; }

        /// <summary>
        /// Set by the client, never by the server: the circuit breaker refused the request before
        /// it was sent, so the server cannot have admitted it.
        /// </summary>
        [JsonIgnore]
        internal bool NotSent { get; set; }
    }

    /// <summary>
    /// Response from GET /api/playnite/queue/status/{queueId}. Polled after a
    /// "queued" response so the client can wait for terminal worker state
    /// (completed/failed) instead of treating queue admission as completion.
    /// </summary>
    public class QueueStatusRes {
        /// <summary>
        /// The <see cref="code"/> on a 404 that confirms the job does not exist. Any other 404, such
        /// as one from a server that cannot tell a missing job from a failed lookup, proves nothing.
        /// </summary>
        internal const string JobNotFoundCode = "QUEUE_JOB_NOT_FOUND";

        public bool success { get; set; }
        public QueueStatusData data { get; set; }
        public string code { get; set; }
        [JsonIgnore]
        internal bool JobNotFound { get; set; }
    }

    public class QueueStatusData {
        public string id { get; set; }

        /// <summary>pending | processing | completed | partial | failed | retrying</summary>
        public string status { get; set; }
        public string errorMessage { get; set; }
    }

    public class ScrobbleFinishReq {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string user_id { get; set; }
        public string game_name { get; set; }
        public string game_id { get; set; }
        public string plugin_id { get; set; }
        public string external_game_id { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string source_name { get; set; }
        public object metadata { get; set; }
        public string finished_at { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string session_id { get; set; }

        /// <summary>
        /// When this session began, echoed verbatim from the start event so the
        /// finish can stand on its own.
        ///
        /// <c>session_id</c> is still the preferred key. This identifies the
        /// session when the start's response never reached us. It is compared as
        /// an exact instant, so the string sent here must be the one the start
        /// sent, never re-derived from a second clock read.
        ///
        /// Null when the start time is unknown (a finish queued by a plugin
        /// version that predated this field, or one whose start was dropped).
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string started_at { get; set; }
    }

    public class ScrobbleFinishRes { }

    // ──────────────────────────────────────────────────────────
    // Library Sync DTOs
    // ──────────────────────────────────────────────────────────

    /// <summary>
    /// Slim sync DTO sent to the v3 library sync endpoints.
    ///
    /// Game metadata (genres, themes, companies, scores, release dates, etc.)
    /// is not part of the contract, so the plugin does not send it.
    ///
    /// Fields removed vs the previous v2 GameSyncDto:
    ///   genres, platforms, developers, publishers, tags, features,
    ///   categories, series, age_ratings, regions, critic_score,
    ///   community_score, release_year, release_date.
    /// </summary>
    public class GameSyncDto {
        public string game_id { get; set; }
        public string plugin_id { get; set; }
        public string game_name { get; set; }
        public string playnite_id { get; set; }
        public long playtime_seconds { get; set; }
        public int play_count { get; set; }
        [JsonConverter(typeof(CanonicalDateTimeConverter))]
        public DateTime? last_activity { get; set; }
        public bool is_installed { get; set; }
        public string completion_status_id { get; set; }
        public string completion_status_name { get; set; }
        public int? achievement_count_unlocked { get; set; }
        public int? achievement_count_total { get; set; }
        public int? user_score { get; set; }
        [JsonConverter(typeof(CanonicalDateTimeConverter))]
        public DateTime? date_added { get; set; }
        public bool is_favorite { get; set; }
        public bool is_hidden { get; set; }
        public string source_name { get; set; }
        [JsonConverter(typeof(CanonicalDateTimeConverter))]
        public DateTime? modified { get; set; }
    }

    public class LibraryFullSyncReq {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string user_id { get; set; }
        public List<GameSyncDto> library { get; set; }
        public string[] flags { get; set; }
        public List<Services.IntegrationAccountDto> integration_accounts { get; set; }
    }

    // ──────────────────────────────────────────────────────────
    // v4 chunked full sync
    // ──────────────────────────────────────────────────────────
    public class LibraryV4FullSyncBeginReq {
        public int expected_total_items { get; set; }
        public string result_snapshot_hash { get; set; }
        public string[] flags { get; set; }
        public List<Services.IntegrationAccountDto> integration_accounts { get; set; }
    }

    public class LibraryV4ChunkReq {
        public string sync_id { get; set; }
        public int chunk_index { get; set; }
        public List<GameSyncDto> items { get; set; }
    }

    public class LibraryV4CommitReq {
        public string sync_id { get; set; }
        public string result_snapshot_hash { get; set; }
        public int chunk_count { get; set; }
        public int item_count { get; set; }
    }

    public class AchievementsV4FullSyncBeginReq {
        public int expected_total_items { get; set; }
        public string result_snapshot_hash { get; set; }
    }

    public class AchievementsV4ChunkReq {
        public string sync_id { get; set; }
        public int chunk_index { get; set; }
        public List<GameAchievementsDto> items { get; set; }
    }

    public class AchievementsV4CommitReq {
        public string sync_id { get; set; }
        public string result_snapshot_hash { get; set; }
        public int chunk_count { get; set; }
        public int item_count { get; set; }
    }

    public class V4SyncAbortReq {
        public string sync_id { get; set; }
    }

    public class V4SyncBeginRes : IStatusCarryingResponse {
        public bool success { get; set; }
        public string status { get; set; }
        public string sync_id { get; set; }
        public int max_chunk_items { get; set; }
        public string expires_at { get; set; }
        public string timestamp { get; set; }
        public string error { get; set; }
        public string reason { get; set; }
        public string message { get; set; }
    }

    public class V4SyncChunkRes : IStatusCarryingResponse {
        public bool success { get; set; }
        public string status { get; set; }
        public string sync_id { get; set; }
        public int chunk_index { get; set; }
        public int items_accepted { get; set; }
        public int max_chunk_items { get; set; }
        public string timestamp { get; set; }
        public string error { get; set; }
        public string message { get; set; }
    }

    public class LibraryDiffSyncReq {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string user_id { get; set; }
        public List<GameSyncDto> added { get; set; }
        public List<GameSyncDto> updated { get; set; }
        public List<string> removed { get; set; }

        /// <summary>Hash of the library *before* this diff (the previous synced baseline).</summary>
        public string base_snapshot_hash { get; set; }

        /// <summary>
        /// Hash of the library *after* this diff (the current full-library state).
        /// It becomes the base_snapshot_hash of the next diff, so it must cover the
        /// whole library, including games the diff itself does not mention.
        /// </summary>
        public string result_snapshot_hash { get; set; }
        public string[] flags { get; set; }
        public List<Services.IntegrationAccountDto> integration_accounts { get; set; }
    }

    // ──────────────────────────────────────────────────────────
    // Achievement DTOs
    // ──────────────────────────────────────────────────────────
    public class AchievementItemDto {
        public string name { get; set; }
        public string description { get; set; }

        // Not part of any hash recipe, but the providers disagree on DateTimeKind: SuccessStory's
        // ISO strings yield Utc, while a bare timestamp from the Playnite Achievements SQLite cache
        // yields Unspecified. Without the converter the same field reaches the server as "...Z",
        // "...+02:00" or an ambiguous "..." depending on which addon supplied it. Normalize so an
        // unlock time means one thing.
        [JsonConverter(typeof(CanonicalDateTimeConverter))]
        public DateTime? date_unlocked { get; set; }
        public bool is_unlocked { get; set; }
        public float? rarity_percent { get; set; }
    }

    public class GameAchievementsDto {
        public string playnite_id { get; set; }
        public string game_id { get; set; }
        public string plugin_id { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string source_name { get; set; }

        // The addon that supplied the achievements (AchievementReadResult.OriginTool). Not part
        // of any hash or fingerprint, so knowing it never makes a game count as changed.
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string origin_tool { get; set; }
        public List<AchievementItemDto> achievements { get; set; }
    }

    public class AchievementsFullSyncReq {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string user_id { get; set; }
        public List<GameAchievementsDto> games { get; set; }
    }

    public class AchievementsDiffSyncReq {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string user_id { get; set; }
        public List<GameAchievementsDto> changed { get; set; }
        public string base_snapshot_hash { get; set; }

        /// <summary>
        /// Hash of the achievement snapshot *after* this diff. It becomes the
        /// base_snapshot_hash of the next diff (mirrors library diff sync).
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string result_snapshot_hash { get; set; }
    }

    // ──────────────────────────────────────────────────────────
    // Install Token / Registration DTOs
    // ──────────────────────────────────────────────────────────
    public class RegisterInstallTokenReq {
        public string playnite_user_id { get; set; }
    }

    public class RegisterInstallTokenRes {
        public bool success { get; set; }
        public string token { get; set; }
        public string message { get; set; }
        public string error { get; set; }
        public string error_code { get; set; }
    }

    public class DashboardTokenRes {
        public bool success { get; set; }
        public string token { get; set; }
        public int? expires_in { get; set; }
    }

    public class DeviceLabelReq {
        public string label { get; set; }
    }

    public class DeviceLabelRes {
        public bool success { get; set; }
        public string label { get; set; }
        public string error { get; set; }
    }

    // â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€
    // Session Import DTOs
    // â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€
    public class SessionImportItem {
        public string library_item_id { get; set; }
        public string plugin_id { get; set; }
        public string external_game_id { get; set; }
        public string started_at { get; set; }
        public long duration_sec { get; set; }
        public bool hand_entered { get; set; }
    }

    public class SessionImportReq {
        public string tool { get; set; }
        public string batch_id { get; set; }
        public List<SessionImportItem> sessions { get; set; }
    }

    public class SessionImportRes {
        public bool success { get; set; }
        public int updated { get; set; }
        public int unchanged { get; set; }
        public int rejected { get; set; }

        /// <summary>Set locally from HTTP 429.</summary>
        public bool rateLimited { get; set; }
    }

    public class SessionImportRemoveReq {
        public string tool { get; set; }
    }

    public class SessionImportRemoveRes {
        public bool success { get; set; }
        public int removed { get; set; }
    }

    // ──────────────────────────────────────────────────────────
    // Allowed Plugins DTOs
    // ──────────────────────────────────────────────────────────
    public class AllowedPluginsRes {
        public int schemaVersion { get; set; }
        public bool supportsSourceAliases { get; set; }
        public List<AllowedPluginEntry> plugins { get; set; }
        public string source { get; set; }
    }

    public class AllowedPluginEntry {
        public string pluginId { get; set; }
        public string libraryName { get; set; }
        public string sourceSlug { get; set; }
        public string status { get; set; }
        public List<string> sourceAliases { get; set; }
    }

    // ──────────────────────────────────────────────────────────
    // Token Verification DTOs
    // ──────────────────────────────────────────────────────────
    public class TokenVerificationReq {
        public string token { get; set; }
        public string playniteId { get; set; }
    }

    public class TokenVerificationRes {
        public bool success { get; set; }
        public string message { get; set; }
        public string userId { get; set; }
        public string userName { get; set; }
        public string displayName { get; set; }
        public string error { get; set; }
        public string errorCode { get; set; }

        /// <summary>
        /// HTTP status the verify call came back with, filled in by <c>GsApiClient.VerifyToken</c>.
        /// The verify endpoint answers some rejections with a status and a human message but no
        /// <see cref="errorCode"/>, so the status is the only reliable way to tell an expected
        /// outcome from a fault. Never sent by the server, so it stays out of serialization.
        /// </summary>
        [JsonIgnore]
        public int statusCode { get; set; }
    }

    // ──────────────────────────────────────────────────────────
    // Account Unlinking DTOs
    // ──────────────────────────────────────────────────────────
    public class UnlinkRes {
        public bool success { get; set; }
        public string error { get; set; }
    }

    // ──────────────────────────────────────────────────────────
    // Data Deletion DTOs
    // ──────────────────────────────────────────────────────────
    public class DeleteDataReq {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string user_id { get; set; }
    }

    public class DeleteDataRes {
        public bool success { get; set; }
        public string message { get; set; }
        public bool rateLimited { get; set; }

        /// <summary>
        /// Server resolved the install as already opted out (HTTP 403). The data is
        /// already gone — the client should sync its local opt-out state rather than
        /// treat this as a retryable failure.
        /// </summary>
        [JsonIgnore]
        public bool alreadyOptedOut { get; set; }

        /// <summary>
        /// Server rejected the install token (HTTP 401). The stored token does not
        /// resolve to an install, so retrying with the same token cannot succeed —
        /// the user needs to reconnect rather than keep hitting the same wall.
        /// </summary>
        [JsonIgnore]
        public bool authFailed { get; set; }
    }

    public class OptInReq {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string user_id { get; set; }
    }

    public class OptInRes {
        public bool success { get; set; }
        public string message { get; set; }
        public bool rateLimited { get; set; }
    }

    // ──────────────────────────────────────────────────────────
    // Notification DTOs
    // ──────────────────────────────────────────────────────────
    public class PlayniteNotificationDto {
        public string id { get; set; }
        public string title { get; set; }
        public string message { get; set; }
        public string notification_type { get; set; }
        public string priority { get; set; }
        public string action_url { get; set; }
        public string action_label { get; set; }
        public string created_at { get; set; }
    }

    public class PlayniteNotificationsRes {
        public bool success { get; set; }
        public List<PlayniteNotificationDto> notifications { get; set; }
    }

    /// <summary>
    /// Per-game data for one game in this install's synced library.
    /// Mirrors GET /api/playnite/v2/game-data.
    /// </summary>
    public class GameDataDto {
        public string playnite_id { get; set; }
        public string name { get; set; }
        public long playtime_sec { get; set; }
        public long play_count { get; set; }
        public string last_activity { get; set; }
        public string completion_status_name { get; set; }
        public int? user_score { get; set; }
        public bool is_favorite { get; set; }
        public bool is_hidden { get; set; }
        public int? achievement_count_unlocked { get; set; }
        public int? achievement_count_total { get; set; }
        public string source_name { get; set; }
    }

    /// <summary>
    /// Response for GET /api/playnite/v2/game-data.
    /// <c>game</c> is null when the server has no synced record for the game,
    /// in which case <c>reason</c> explains why (e.g. "not_synced").
    /// </summary>
    public class GameDataRes {
        public bool success { get; set; }
        public GameDataDto game { get; set; }
        public string reason { get; set; }
    }

    /// <summary>Response for GET /api/playnite/v2/game-ids. Games the server does not know are left out.</summary>
    public class GameIdsRes {
        public bool success { get; set; }
        public List<GameIdDto> games { get; set; }
    }

    /// <summary>
    /// One local game. <c>game_id</c> is the exact edition and <c>canonical_game_id</c> the game all
    /// its editions belong to. Several local games can share either one.
    /// </summary>
    public class GameIdDto {
        public string playnite_id { get; set; }
        public long game_id { get; set; }
        public long canonical_game_id { get; set; }
    }
}
