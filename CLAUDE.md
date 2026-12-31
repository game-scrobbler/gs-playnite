# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

**Read [AGENTS.md](AGENTS.md) first.** It is the single source of the team's working rules for every agent and tool: start from an `agent-ready` issue, one issue / one branch / one draft PR, the session-end status comment, the AI disclosure line on every post, stop-and-ask before merge or release, the guarded merge command (`node scripts/merge-pr.mjs`), and the commit rules. This file is the repository map; do not copy those rules here.

## Overview

Game Scrobbler is a Playnite plugin that tracks game sessions and provides statistics visualization. It's the official Playnite plugin for GameScrobbler. It's built as a .NET Framework 4.6.2 C# project using the Playnite SDK.

## Build & Development Commands

- **Build solution**: `MSBuild.exe GsPlugin.sln -p:Configuration=Release -restore`
- **Restore NuGet packages**: `nuget restore GsPlugin.sln`
- **Format code**: `powershell -ExecutionPolicy Bypass -File scripts/format-code.ps1`. Do not call `dotnet format GsPlugin.sln` directly: the solution's old-style WPF `.csproj` can only be loaded through a .NET Framework build host (`BuildHost-net472`) that the repo-pinned .NET 8 SDK does not ship, so the bare command dies with "The build host could not be found". `scripts/format-sdk.ps1` picks the newest installed SDK that has one and leaves the SDK pin alone.
- **Verify formatting**: same script; the pre-commit hook runs it for staged `.cs` files.
- **Run all tests**: `dotnet test GsPlugin.Tests/GsPlugin.Tests.csproj --configuration Release --no-build --verbosity normal` (build with MSBuild first)
- **Run a single test**: `dotnet test GsPlugin.Tests/GsPlugin.Tests.csproj --configuration Release --no-build --filter "FullyQualifiedName~ClassName.MethodName"`
- **Setup git hooks**: `powershell -ExecutionPolicy Bypass -File scripts/setup-hooks.ps1`
- **Manual formatting**: `powershell -ExecutionPolicy Bypass -File scripts/format-code.ps1`
- **Pack plugin**: `Playnite\Toolbox.exe pack "bin\Release" "PackingOutput"`

## Architecture Overview

### Project Structure
```
GsPlugin.cs              # Entry point (namespace: GsPlugin)
│
├── Api/                 # namespace: GsPlugin.Api
│   ├── Dtos.cs              # All API request/response DTOs (namespace-level, not nested)
│   ├── CanonicalDateTimeConverter.cs # Serializes hashed DateTime fields exactly as they were hashed
│   ├── GsApiClient.cs       # HTTP API client
│   ├── IGsApiClient.cs      # API client interface
│   ├── GsHubClient.cs       # Session client for the web hub's routes (native dashboard)
│   └── GsCircuitBreaker.cs  # Circuit breaker with exponential backoff
│
├── Services/            # namespace: GsPlugin.Services
│   ├── GsScrobblingService.cs       # Game session tracking and library/achievement sync
│   ├── SyncLibraryResult.cs         # Library sync outcome enum
│   ├── GsHashUtils.cs               # SHA-256 snapshot hash recipes shared with the server
│   ├── GsAllowedPlugins.cs          # Allowed library plugins and source names (IsAllowed)
│   ├── GsIntegrationAccountReader.cs # Reads account identity from built-in library plugin configs
│   ├── IAchievementProvider.cs      # Achievement provider interfaces, read result, PluginVersionHelper
│   ├── AchievementProviderBase.cs   # Shared provider base (plugin id, IsInstalled, GetVersion, safe-read wrappers)
│   ├── GsAchievementChangeMonitor.cs # Syncs when an achievement addon has written new data
│   ├── GsAchievementAggregator.cs   # Multi-provider achievement aggregation
│   ├── GsSuccessStoryHelper.cs      # SuccessStory addon integration (direct JSON file reads)
│   ├── GsPlayniteAchievementsHelper.cs # Playnite Achievements addon integration (direct SQLite reads)
│   ├── GsGameActivityImporter.cs    # User-started import of GameActivity sessions (direct JSON file reads)
│   ├── GsAccountLinkingService.cs   # Account linking operations
│   ├── GsNotificationService.cs     # Server notification fetch and display
│   ├── GsUriHandler.cs              # Deep link processing
│   ├── GsUpdateChecker.cs           # Plugin update checking
│   └── GsOptBackIn.cs               # Shared opt-back-in helper (settings + dashboard)
│
├── Models/              # namespace: GsPlugin.Models
│   ├── GsData.cs            # Persistent data (GsDataManager, GsTime, PendingScrobble)
│   ├── GsSyncHashIndex.cs   # Static facade over the two hash index stores (library, achievements)
│   ├── GsHashIndexStore.cs  # Per-half index store instance (load/migrate/save/replace/diff/clear)
│   ├── GsSnapshot.cs        # Legacy fat snapshot POCO types (deserialized once by GsSyncHashIndex during migration; no manager)
│   └── GsPluginSettings.cs  # Settings data model
│
├── Infrastructure/      # namespace: GsPlugin.Infrastructure
│   ├── GsAtomicFile.cs      # Shared temp recovery + atomic JSON replace/retry helpers
│   ├── GsLocalization.cs    # XAML resource string lookup helper
│   ├── Loc.cs, Loc.Texts.cs # Typed text accessors (one method per key) for the native dashboard
│   ├── GsNetPolyfills.cs    # Newer .NET APIs the native dashboard code uses, for net462
│   ├── GsLogger.cs          # Logging wrapper
│   ├── GsPlayniteHelper.cs  # Trusted-host URL check, add-ons dialog
│   ├── GsTaskExtensions.cs  # LogFaults() fire-and-forget fault observer
│   ├── GsTelemetryConsent.cs # Consent gate + HTTP handler that drops post-withdrawal batches
│   ├── GsAssemblyIdentity.cs # Public-key-token comparison for the AssemblyResolve handler
│   ├── GsPostHog.cs         # PostHog product analytics
│   └── GsSentry.cs          # Sentry error tracking
│
├── View/                # namespace: GsPlugin.View
│   ├── GsPluginSettingsView.xaml/.cs # Settings UI
│   ├── GsPluginSettingsViewModel.cs  # Settings view model (namespace GsPlugin.Models, despite the folder)
│   ├── GsConverters.cs               # StringToVisibilityConverter for binding-driven visibility
│   ├── GsDashboardSurface.cs         # Decides which dashboard to show (web, native, opted out)
│   ├── GsDashboardHost.cs            # Control that shows that dashboard and swaps it when the answer changes
│   ├── GsNativeDashboardView.*       # Native WPF dashboard (.Shell: frame around the pages, .Chat, .Generation: AI runs)
│   ├── GsHubPages.cs                 # The native hub's tabs and their loaders; GsHub*Page(s).cs hold the pages (partial)
│   ├── GsHubBlocks.cs, GsHubControls.cs, GsHubCharts.cs, GsHubLayout.cs # What pages are built from
│   ├── GsHubBoard.cs, GsHubStory.cs, GsHubScene.cs, GsHubUniverse*.cs # Evidence board, story player, layouts of its slides and page banners, Universe map
│   ├── GsHubPlanning.cs, GsHubShell.cs # Server-saved play queue and Home layout; clipboard, browser and file dialogs
│   ├── GsLocalCovers.cs, GsWebCovers.cs, GsWebImages.cs, GsPlatformIcons.cs # Covers Playnite already has; the server's for the rest; loading web images; platform logos as vector shapes
│   ├── GsLocalGames.cs, GsPlaynite.cs # Play, install and show a dashboard game in Playnite
│   ├── GsGameStats.cs                # Text of the game menu's stats entry
│   ├── OptedOutView.xaml/.cs         # Native opted-out dashboard (no WebView2)
│   └── MySidebarView.xaml/.cs        # Sidebar with WebView2
│
├── Localization/        # {locale}.xaml string dictionaries, one per supported locale (12)
├── scripts/             # PowerShell build/dev scripts
├── hooks/               # Git hook scripts
├── GsPlugin.Tests/      # xUnit test project (net462)
└── Properties/          # AssemblyInfo.cs
```

### Service Dependency Graph
```
GsPlugin (entry point, IDisposable)
├── GsScrobblingService → GsApiClient → GsCircuitBreaker
│                       → GsAchievementAggregator → GsSuccessStoryHelper (JSON file reads)
│                       │                         → GsPlayniteAchievementsHelper (SQLite reads)
│                       → GsSyncHashIndex (per-item fingerprint baselines for diffs)
├── GsAccountLinkingService → GsApiClient
├── GsNotificationService → GsApiClient (fire-and-forget background)
├── GsUriHandler → GsAccountLinkingService
├── GsUpdateChecker
└── All services use GsDataManager for persistent state
```

### Library & Achievement Sync (v4 chunked full + v3/v2 diff)
- **Full sync (current plugin):** begin → chunk (≤500 items) → commit against `/api/playnite/v4/{library|achievements}/sync-full/*`. Never calls monolithic `/v3/library/sync-full` or `/v2/achievements/sync-full`.
- **Diff sync:** still `POST /v3/library/sync-diff` and `POST /v2/achievements/sync-diff`. Diffs compare live DTOs against the local fingerprint index (`GsSyncHashIndex`), not fat game/achievement snapshots.
- **Local baselines:** `gs_library_hashes.json` / `gs_achievement_hashes.json` store `{ playnite_id → fingerprint }` only. Library fingerprint = `playtime|play_count|normalized_last_activity|metadata_hash`. The local achievement fingerprint hashes each sorted `name + unlock state + rounded rarity` tuple, so rarity-only changes and same-count unlock swaps are detected. Global `LastLibraryHash` / `LastAchievementHash` in `gs_data.json` remain the server `result_snapshot_hash` / `base_snapshot_hash` values (recipes in `GsHashUtils`, unchanged); do not substitute the richer local achievement recipe for this server contract.
- **Hashed values must serialize exactly as hashed.** `result_snapshot_hash` can only be recomputed from the payload, so anything feeding the hash has to go on the wire in its hashed form. `GameSyncDto`'s three date fields carry `[JsonConverter(typeof(CanonicalDateTimeConverter))]` for this reason: System.Text.Json preserves `DateTimeKind` and would otherwise emit `2025-02-19T14:51:26.897-08:00` for a value hashed as `2025-02-19T22:51:26Z`, leaving the recipient to infer a normalization the payload never states. Never add a `DateTime` to a hashed DTO without the converter, and land any recipe change in `GsPlugin.Tests/Fixtures/playnite-hash-vectors.json`, whose twin in the backend repo asserts the same digests.
- **Permanent rejections are not retried.** `PostSyncRequestAsync` passes `isPermanent` to the circuit breaker so a 4xx (other than 408/429) returns immediately and does not count toward the failure threshold. Retrying cannot change the answer, and letting it trip the breaker takes scrobbles down with it. Such a response still marks the service responsive, so it resolves a HalfOpen probe rather than leaving the breaker mid-probe.
- **v4 failures say which kind they are.** `UploadFullChunkedAsync` renders every begin/chunk/commit failure through `DescribeV4Failure`, because interpolating `response?.status` collapsed a response that never arrived and a response the server rejected into the same empty `status=`. A null response reports "no usable response" and defers to the HTTP status and truncated body that `PostJsonAsync` already logged; a response that arrived prints whichever of the server's `status`/`error`/`reason`/`message` it actually set. See gs-playnite#89, where three identical `Library v4 commit failed: status=` lines were the entire record of a days-long outage.
- **Commit order:** Save a full-recovery marker before sending a diff or committing a staged full upload. A definite rejection releases the marker for a new library upload. An existing repair remains scheduled through cooldown. Persist the queue job ID on admission, then poll before saving the per-item index and global hash. A job still pending at the end of the poll keeps a provisional baseline and the job ID. Check the saved job on later syncs and on the five-minute timer. Completion confirms a saved baseline. Failed, partial, and missing jobs, jobs unconfirmed for 24 hours, and uploads interrupted before the queue ID or baseline could be saved require a full sync.
- All four upload paths use `CommitSyncBaselineAsync`. Both full and diff entry points use `ReconcilePendingSyncAsync`. The install identity and the pending record fence updates to the index, global hash, and pending state. If the per-item index or global data write fails, the post-persistence callback invalidates that half after any rollback and before releasing the identity lock. It clears the in-memory index and removes the compact file and legacy snapshot. If deletion is blocked, the corresponding `*BaselineInvalidationPending` flag makes the next initialization start that half empty and retry cleanup. The recorded queue job still has an unsaved baseline, so reconciliation schedules a full upload once the job settles or expires.
- **Deferred uploads are not repairs.** A `PendingSyncJob` with `Deferred` set means changes are owed and the server definitely admitted nothing: a cooldown turned the upload away, or the circuit breaker refused a diff before sending it (`AsyncQueuedResponse.NotSent`, set only by `PostQueuedDiffAsync` when no attempt left). It reconciles as ready, so the retry is an ordinary diff against the saved baseline, and it exists only so the five-minute timer retries. A run that finds nothing to send releases it. A null diff response still means "may have been admitted" and keeps the full-recovery marker.
- **Only a confirmed 404 abandons a queue job.** `GetQueueStatus` reports `JobNotFound` only when the 404 body carries `code: "QUEUE_JOB_NOT_FOUND"`. Any other 404 does not confirm that the job is gone, so it leaves the job pending until the 24-hour window, rather than triggering a second full upload while the original is still queued.
- **Achievement uploads wait for a settled library.** `GsLibrarySyncCoordinator.BeginAchievementScan` is called when an achievement scan starts; right before the diff request, and again before a full upload's begin and commit, the returned check fails if a library sync started since, one is running, or `PendingLibrarySync` is set. The upload is then deferred (`InFlight`), because the scan may hold games whose library job has not been confirmed.
- **Migration:** `GsSyncHashIndex.Initialize` parses the shipped legacy `gs_snapshot.json` at most once, and only when a compact file is missing or contains invalid JSON. A blocked compact read leaves that half empty for this launch and preserves the compact file and legacy snapshot for a later attempt. The other half can still migrate. Each half that migrated or needs its generation discarded attempts its write independently of the other half's outcome, and the legacy file is deleted once every half is durable in a valid compact file (including on a later launch with nothing left to migrate, so a file retained after a failed write is cleaned up) or by `ClearAll`, which also removes a leftover `.tmp` and returns false when it cannot. Every delete of a compact or legacy file removes its `.tmp` first (`GsAtomicFile.TryDeleteWithTemp`), because `RecoverTemp` would promote a surviving `.tmp` once the final file is gone. A legacy file that cannot be read, or a half that throws while being derived from it, keeps the file for a later initialization to retry; a half that started empty is never written just to re-stamp its generation, since an empty compact file would let the next launch delete that unread legacy file.
- **Crash recovery:** `GsAtomicFile` promotes a surviving `.tmp` when the destination is missing and performs JSON replacement with bounded retries for transient Windows file locks. Both `GsDataManager` and `GsSyncHashIndex` use it. See **Atomic File Writes** for the retry budget and why it is the size it is.
- **Self-heal:** if global hash matches but index entry count ≠ live allowed count → rewrite index from live (no re-upload). On `force-full-sync` from diff → clear index + global hash → chunked full with `bypassCooldown`.

### Install Token Authentication
- `GsPlugin.OnApplicationStarted()` starts `EnsureInstallTokenAsync()` in parallel with refresh/update work, then awaits it before the first v4 sync because v4 is strictly token-authenticated.
- `EnsureInstallTokenAsync()` retries up to 3 times with exponential backoff (2 s, 4 s) for transient network errors; a non-null result (success or known error code) breaks the loop immediately.
- Each install registers with the server via `/api/playnite/v2/register`, receiving a per-install token stored in `GsData.InstallToken`.
- Authenticated write calls use the shared `PostJsonAsync()` path, which adds the `x-playnite-token` header when `InstallToken` is present. `RequestDeleteMyData()` and `GetDashboardToken()` also attach this header explicitly.
- v4 full-sync DTOs carry no body identity; begin requests require `InstallToken`, sent as `x-playnite-token`. Older request DTOs still use `InstallIdForBody`.
- If registration cannot produce a token, the v4 client fails closed before opening a sync session; it must never fall back to `user_id`.
- Pending scrobble DTOs still keep whatever `user_id` they were queued with, so old queued items can replay without depending on the current `InstallIdForBody` value.
- If `/v2/register` returns `PLAYNITE_TOKEN_ALREADY_REGISTERED`, the plugin treats the local token as lost, rotates to a fresh `InstallID`, clears identity-bound state, resets the hash index, and immediately re-registers under the new identity.
- `RotateInstallId()` clears token, linked user, sessions, pending scrobbles, sync hashes, cooldowns, and integration-account hashes before calling `GsSyncHashIndex.Reset()`.
- `SetInstallTokenIfActive()` atomically checks opt-out status before persisting the token, preventing races with `PerformOptOut()`.
- Deletion requests require a valid `InstallToken`, sent in the `x-playnite-token` header. No `user_id` is sent in the body. `DeleteDataRes.rateLimited` is set when the server returns HTTP 429.
- `GetDashboardToken()` sends a POST request with a dashboard context object (`plugin_version`, flags, preferences) in the body. Send this context in the body, never as URL query params. If the token fetch fails for a registered install, the dashboard fails closed instead of falling back to `user_id`.
- `IdentityGeneration` is incremented on fresh-install `InstallID` creation, on `RotateInstallId()`, and on `PerformOptOut()`. `GsSyncHashIndex` stamps this generation into the hash-index files and discards indexes whose generation no longer matches current data.

### Server Notifications
- `GsNotificationService` fetches notifications from `GET /api/playnite/v2/notifications` at startup and displays them in Playnite's native notification tray.
- Runs as fire-and-forget via `FetchNotificationsAfterTokenAsync()` which awaits `EnsureInstallTokenAsync()` first, ensuring the install token is available before fetching. Never blocks the startup critical path.
- Auth: `x-playnite-token` header only, with no `user_id`/`install_id` fallback.
- `GetNotifications()` in `GsApiClient` intentionally bypasses the shared circuit breaker so notification failures cannot affect core sync/scrobble paths.
- UI thread safety: notifications are collected on the background thread, then marshaled onto `Application.Current.Dispatcher.Invoke()` for `Notifications.Add()` calls. The dispatcher invoke is wrapped in try/catch so a dispatcher fault does not surface as a false Sentry error.
- `GsDataManager.GetShownNotificationIds()` returns a lock-protected snapshot; `RecordShownNotifications()` atomically appends and persists under `_lock`, preventing cross-thread races with concurrent startup writes.
- `ShownNotificationIds` is capped at 100 entries and cleared on `RotateInstallId()` alongside other identity-bound state.
- Action URL handling: `gs://settings` opens plugin settings via `OpenPluginSettings(Id)`, `gs://addons` opens the add-ons dialog, site-relative paths (starting with `/` and not `//`, no control chars/whitespace or `\`) resolve against `https://gamescrobbler.com`, and `https://` URLs are opened in the browser only for trusted hosts (`gamescrobbler.com`, `playnite.link`). Plain `http://`, untrusted hosts, and malformed paths are rejected with a warning log.
- Two user-facing settings (`ShowUpdateNotifications`, `ShowImportantNotifications`) control whether update and server notifications appear. Both default to `true` and are synced to `GsData` via `GsPluginSettingsViewModel.EndEdit()` and `LoadExistingSettings()`.

### Pending Scrobble Flush
- Starts and stops are persisted before waiting for HTTP. Per-game gates serialize live requests. Each gate is reference counted and retired only when its last handler releases it, so the map does not grow for the life of the process without a handler that already took a gate losing its exclusion to a fresh one. The semaphore is deliberately never disposed: it owns no unmanaged handle, and disposing it under a handler that had already taken it would surface as an ObjectDisposedException on a live scrobble. Process-local queue claims prevent replay from duplicating live requests. `PeekPendingScrobbles()` blocks only the games that actually hold a claim, not the whole queue: ordering is per game, and cutting the queue at the first claimed item stalled every other game behind one in-flight request. Claims disappear on restart.
- Successful starts atomically attach their session ID to the matching queued finish, stopping at the next start for that game. Accepted starts without a session ID retain the pending marker when no finish exists. Finish completion clears only a matching active session. Failed queue writes roll back local transitions.
- Shutdown persists all active and pending-start finishes in one identity-checked write before the first network await.
- `_flushInFlight` Interlocked guard prevents concurrent flush invocations (circuit recovery + periodic timer + startup can overlap).
- The flush, scrobble and sync service methods check `GsDataManager.IsTrackingPaused`, not just `IsOptedOut`, even though `GsPlugin`'s handlers, startup and timer already do. The circuit breaker's recovery callback calls `FlushPendingScrobblesAsync` directly, with no plugin-level gate, so the paused-until-restart state after an opt-back-in has to hold at the service layer too.
- Failed items stay queued. Only a rejection increments `FlushAttempts`: a `fail` envelope, or a request that cannot be built. No connection, a timeout, 408, 429, 5xx and an unreadable answer do not count, so an offline PC never loses a session. A blocked circuit consumes no attempt; an expired open circuit permits a recovery probe.
- After a failed send, the pass skips that game's other items and continues with other games; recently failed games go last in the next pass. An item that left the queue during the pass (unlink) is not sent.
- An item is dropped after five rejections. Dropping a start also drops its paired finish before the next same-game start, unless that finish names its session or start time.
- A periodic 5-minute timer (`_pendingFlushTimer`) retries queued scrobbles independently of circuit breaker recovery. Disposed in `Dispose()`.

### Startup Flow
- Plugin allowlist refresh (`GsAllowedPlugins.RefreshAsync`) and update check (`CheckForUpdateAsync`) run in parallel via `Task.WhenAll`, since they are independent network calls.
- Pending scrobble flush is fire-and-forget so library sync starts immediately; the periodic timer catches remaining items.
- First-run detection: when `LastSyncAt` is null and `InstallToken` is empty, progress notifications guide the user through initial setup, followed by an actionable link notification (`gs-first-run-link`, opening `https://gamescrobbler.com/link`) for unlinked installs; it is dismissed automatically once `LinkingStatusChanged` reports a linked account.
- `startup_completed` PostHog event captures elapsed time and sync result for startup performance tracking.

### Allowed Library Sources
- `GsAllowedPlugins.IsAllowed(Game)` is the single predicate for deciding whether a Playnite game can sync, scrobble, or contribute achievement counts.
- Official Playnite library plugin GUIDs are accepted directly after `GsAllowedPlugins.RefreshAsync` loads the allowlist.
- OSS/forked library plugins can still sync when `Game.Source.Name` contains a recognized supported source fragment such as `GOG OSS`, `Legendary`, `Epic Games`, or `Amazon Games`.
- `Guid.Empty` plugin IDs are always rejected. They represent manual/custom games and should not be sent.
- Keep DTOs source-aware: send the raw `plugin_id` plus `source_name = g.Source?.Name`. Do not map fork GUIDs to official plugin IDs in the client.

### Sidebar Dashboard
- **Two dashboards, chosen in settings** (`UseNativeDashboard`, default true = native): the web hub (`MySidebarView`) and `GsNativeDashboardView`, a WPF version of the same tabs. `GsDashboardSurface.CurrentKind` decides, `GsPlugin.CreateDashboardSurface(kind)` is the single factory, and `GsDashboardHost` is the control Playnite gets for the sidebar, a theme and the Extensions window. Paused installs always get `OptedOutView` (native WPF, no WebView2, no network). The choice stays on the machine; it is not in the dashboard token context.
- The sidebar host is one cached instance that lives until `GsPlugin.Dispose()`, so the user finds the page they left and a running AI result survives visiting another view. Theme and window hosts dispose their content on `Unloaded`. The host also rebuilds content that reports `IsDisposed`, which `MySidebarView` does after its own `Unloaded`.
- The native dashboard shows server data, never figures computed from the local library. Game covers are the one exception: `GsLocalCovers` finds the file Playnite already has by Playnite ID (from `GsLocalGames`, so without a request of its own) and else by title, the page's own image link is downloaded only without one, and `GsWebCovers` asks the server for what is still missing, with one request after a page is shown, and one when a row is expanded, because its rows are only read then. Do not add cover requests to single pages. Load every web image with `GsWebImages`: a `BitmapImage` with a web address looks up the server's name on the UI thread, and a slow lookup freezes Playnite.
- **Playing, installing and showing a game from the native dashboard** goes through `GsLocalGames`. `GET /v2/game-ids` says which Playnite entries a server game is; never match by title here, because it would start the wrong game. The page does not wait for the answer: `HubRow.ShowLocalActions` adds the actions to rows already on screen, so their bindings are `OneWay`. The entry is looked up again on every click, and nothing starts while any entry of the game is running. Without the endpoint the dashboard just has no such buttons. `GsPlaynite` holds every Playnite call, and `GsLocalGames` is the same on `playnite11`.
- **Native hub session** (`Api/GsHubClient.cs`): kept in memory only, tied to the install ID, identity generation and linked user, and renewed once when it expires. A change is only sent when the session's account is known. Nothing is sent while `IsTrackingPaused`. `GsHubPages` reads every response field as optional.
- **This repository is public.** Client code, comments, docs, commits and PR text name only features that are already released to users, and never describe how the server works inside. Anything unreleased stays in the web dashboard, where the server decides who sees it.
- **Native AI pages** start their first generation by themselves, like the web hub: only when the read succeeded with nothing stored, the user has given AI consent and the page is on screen (`HubContent.FirstRun`). Generating costs money, so it happens at most once per page, platform, language and account while the dashboard is open, even after a failure, and never replaces a stored result. Such a run sends `automatic: true`, and the server may answer `needsClick` instead of starting it: the page then shows its button, without an error. A clicked run never sends it. Everything else needs a click, and Chat never starts by itself.
- **Unlinked PC:** Home shows the full link banner; every other tab only the "Link this PC" button below the tabs. The web version of a tab shows neither, because the site has its own message. Whatever needs the website's settings goes through `GsHubShell.Settings`, which offers linking first, because those settings belong to an account. `HubContent.WithoutLinks` removes that offer from page content, so a page never shows it twice. The view records additions the user makes to their own lists as seen (`ListWatch`), so they do not put a dot on Lists.
- An AI page with nothing stored and no playtime says what it needs, and neither starts nor offers a generation (`HasPlaytimeAsync`; an unknown playtime counts as some).
- The AI consent text (`hub_consent_*`) and the version sent with it in `GsHubClient` belong together: change both or neither.
- A tab's web version inside the native dashboard hides the site's own header and sidebar (`MySidebarView.HideSiteMenuScript`), because the native menu is next to it. The full web dashboard keeps them. The site's account settings menu stays, moved up to where the header was, without its link back to the hub. This relies on the site's class names; if those change, the menus are only shown twice again, or a gap returns.
- `GsHubPages.Create()` lists the tabs in the web hub's order. A page opened from another one goes through `HubQuery.Open` and gets a Back button. A change that cannot be undone sets `HubAction.Confirm`.
- Playnite 10's default Fullscreen theme lacks several brushes the default Desktop theme has (`TextBrushDarker`, `NormalBrush` and others). `GsDashboardHost.AddMissingBrushes` fills them from ones it does have, and swaps `TextBrushDark`, which there means muted text instead of text on an accent color; add a brush there before using a new one in the native views.
- On .NET Framework a `ComboBox` raises `SelectionChanged` while `SelectedValue` still has the old value. Read `SelectedItem` in the handler.
- The same code exists for Playnite 11 on the `playnite11` line. Carry a fix over to the other one. Here it needs `#nullable enable annotations`, C# 12 (`LangVersion`) and `GsNetPolyfills`, because the target is still net462.
- `MySidebarView(IGsApiClient apiClient, string userDataFolder = null, Action openSettings = null)`. Plugin version and flags are sent server-side via the dashboard token POST body. `userDataFolder` is a private WebView2 profile inside the plugin's data folder; the default profile is derived from the host process and shared with every other extension hosting a WebView2, which would expose the dashboard's authenticated cookies and the `access_token` in its URL history. If that profile cannot be created the view fails closed and shows an error instead of silently using the shared one. If the user opts out while the WebView is already open, the hub is torn down and replaced with `OptedOutView`.
- Dashboard URL passes only `theme` as a query param (cosmetic, needed for instant rendering); all other context is tamper-proof via the token.
- Auto-refreshes the dashboard token when the sidebar becomes visible after 8+ minutes (tokens have a 10-minute TTL).
- Subscribes to `GsAccountLinkingService.LinkingStatusChanged` to immediately reload the Hub with a fresh dashboard token when account linking or unlinking succeeds (no restart required).
- Handles `gs:refresh-token` postMessage from the frontend for manual retry when the session expires.

### Theme Integration (Desktop & Fullscreen)
- The dashboard is exposed as a theme-embeddable custom element so it works in **Fullscreen mode**, which has no sidebar. The sidebar (`GetSidebarItems`) and the Extensions menu (`GetMainMenuItems`) are Desktop-only surfaces.
- Registered in the `GsPlugin` constructor via `AddCustomElementSupport(SourceName = "GameScrobbler", ElementList = ["Dashboard"])`. Theme developers embed it with `<ContentControl x:Name="GameScrobbler_Dashboard" />` in either a Desktop or Fullscreen theme.
- `GsPlugin.GetGameViewControl(GetGameViewControlArgs)` returns a new `GsDashboardHost` when `args.Name == "Dashboard"`; returns `null` for unknown names or unreadable plugin data. Opted-out installs still get the native opted-out panel so a theme slot is never a blank hole. `args.Mode` distinguishes `Desktop`/`Fullscreen` if mode-specific controls are ever needed.
- The returned host disposes its content on `Unloaded`, so Playnite creating/destroying it on theme reloads or view changes is safe.

### Menus and Search
- `GetGameMenuItems` adds the game stats entry for one selected game (`GetGameData`, text from `GsGameStats`), and `GetSearchGlobalCommands` offers opening the dashboard and syncing. Entries that send data are left out while `IsTrackingPaused`.

### Achievement Provider Architecture
Achievement data comes from two optional addons via an aggregator pattern:
- `IAchievementProvider`: common interface (`GetCounts`, `GetAchievements`, `IsInstalled`)
- `IReliableAchievementProvider.ReadAchievements` reports successful reads (including confirmed empty results) separately from unavailable data. The aggregator preserves failures from the preferred provider rather than substituting a possibly staler fallback. The two sync paths then differ deliberately: **full** sync aborts, because it replaces the server-side baseline wholesale and a snapshot missing a game it could not read would delete that game's achievements; **diff** sync records the unreadable game and keeps scanning, marking it current so nothing can delete achievements the plugin merely failed to read, then defers the whole upload. Deferring is required, not optional: the result hash is built from the games that were readable, so uploading it would hand the server a baseline describing a snapshot it does not have and the next diff would fail hash validation. Deferring costs one sync cycle; a partial diff costs a forced full sync.
- `AchievementProviderBase`: abstract base both providers derive from. Owns the plugin `Guid`, `IsPluginLoaded`, `IsInstalled` (delegating to an abstract `HasLocalData`), the single `GetVersion()` implementation, and the `SafeRead`/`SafeReadValue` wrappers that log and return null on failure. Subclasses contain only their real read logic. `LogPrefix` is derived from `GetType().Name`, so each provider keeps its own log prefix without duplicating the literal.
- `GsAchievementChangeMonitor` syncs when an addon writes new data, which usually happens after a game closes and raises no Playnite event. Once a minute it compares the providers' `GetDataStamp()` (file sizes and write times) and syncs when the stamp changed and then stayed the same for one check. A sync that failed without leaving a pending record is repeated, with pauses that double up to an hour, because the server can also refuse the data for good. Do not replace it with a `FileSystemWatcher`: our own SQLite reads touch the database's side files and could trigger it.
- A full achievement sync with nothing to send commits an empty baseline locally, without a network round trip, only on an install that has never synced achievements. With a prior baseline "empty" means the tracked games went away, so the empty snapshot has to be uploaded and acknowledged; committing locally would leave the server serving achievements it was never told to drop.
- `GsSuccessStoryHelper`: reads SuccessStory's per-game JSON files from `{ExtensionsDataPath}/{pluginGuid}/SuccessStory/{gameId}.json` (priority 1)
- `GsPlayniteAchievementsHelper`: reads Playnite Achievements' SQLite database at `{ExtensionsDataPath}/{pluginGuid}/achievement_cache.db` via `System.Data.SQLite` in read-only mode (priority 2)
- `GsAchievementAggregator`: iterates providers in order; first with data wins. Skips `(0, 0)` results to allow fallback.
- `PluginVersionHelper` (in `IAchievementProvider.cs`): reads version from `extension.yaml` next to the plugin DLL; shared by both providers for `GetVersion()`.
- `IsInstalled` checks data directory/file existence on disk, not plugin presence in `_api.Addons.Plugins`.
- `System.Data.SQLite.Core` NuGet package ships native `SQLite.Interop.dll` (x86/x64) via build targets.

### GameActivity Session Import
- `GsGameActivityImporter` reads GameActivity's per-game files from `{ExtensionsDataPath}/{pluginGuid}/GameActivity/{gameId}.json` and posts them to `POST /api/playnite/v2/session-import`, 1,000 per request. It runs only from the button in settings, never on its own.
- Send only the start, the length, the game and store ids and the `hand_entered` flag. The files also hold hardware readings (`ItemsDetails`); those never leave the PC.
- A start without a sub-second part was typed in by the user (`hand_entered`). The server stores it and never shows it, because GameScrobbler counts recorded play only.
- Sending a session again adds nothing. A stopped import goes on after the last accepted request, as long as Playnite stays open. "Remove imported sessions" calls `/v2/session-import/remove`.
- Only one import, removal or data deletion runs at a time. The view model holds that state, because Playnite replaces the settings object on cancel. A deletion stops a running import before its next request and waits for it.

### Settings UI & Localization
- All user-facing strings are localized via XAML resource dictionaries in `Localization/` and accessed from C# via `GsLocalization.Get()`/`Format()` in `Infrastructure/GsLocalization.cs`.
- Playnite auto-discovers locale files by naming convention (`Localization/{locale}.xaml`). The `en_US.xaml` is the fallback; locale-specific files override it.
- Supported locales: `en_US` (English, default), `ru_RU` (Russian), `pt_BR` (Portuguese), `de_DE` (German), `fr_FR` (French), `zh_CN` (Chinese Simplified), `hi_IN` (Hindi), `es_ES` (Spanish), `it_IT` (Italian), `nl_NL` (Dutch), `pl_PL` (Polish), `tr_TR` (Turkish).
- The native dashboard uses `Loc.some_name(args)` from `Loc.Texts.cs`; the key is `LOCGsPlugin` plus the name in Pascal case. Adding a text means adding the key to every locale file and one line to `Loc.Texts.cs`. `TranslatedTextTests` checks that every method has a key, that the argument count matches, and that all languages use the same placeholders.
- `Loc` shows English from the shipped `en_US.xaml` when Playnite has no text for a key. Use `Loc.Culture` for month and day names so that they match the text around them, and `CultureInfo.CurrentCulture` for numbers and short dates.
- All locale files must have the same set of keys. When adding a new key, add it to **all 12 files**. `LocalizationKeyParityTests` enforces this: it fails with the missing/extra key names per locale, and also rejects duplicate keys within a file.
- `GsLocalization.Get(key, fallback)` looks up from `Application.Current.Resources`; returns the fallback when no WPF app is running (e.g., in tests). `GsLocalization.Format(key, fallback, args)` wraps `string.Format()` on the resolved template.
- For format strings with English pluralization (e.g., elapsed time), the code-behind fallback uses inline plural logic so tests see `"5 minutes ago"` while the XAML template is used at runtime for non-English locales (e.g., `"{0} мин. назад"`).
- Settings view uses localized strings from `Localization/en_US.xaml` resource dictionary, organized into card-based sections.
- `GsDataManager.DiagnosticsStateChanged` event fires (outside the lock) when install-token or pending-scrobble state changes; the settings UI subscribes for live status updates.
- `GsPluginSettingsViewModel` exposes diagnostic properties: `IsInstallTokenActive`, `PendingScrobbleCount`, `HasPendingScrobbles`.
- Optional user-editable `DeviceLabel` (max 50 trimmed chars, never auto-populated from `Environment.MachineName`) is stored in `GsPluginSettings` / `GsData` (preserved across `ClearIdentityBoundState`) and synced to `POST /api/playnite/v2/device-label` on `EndEdit()` when changed while tracking is active and an `InstallToken` is present.

### Test Project
- **GsPlugin.Tests/**: xUnit test project (SDK-style .csproj, net462)
- Test classes: `GsDashboardTests` and its siblings `GsDashboardAccountTests`, `GsDashboardAiTests`, `GsDashboardLaunchTests`, `GsDashboardLibraryTests`, `GsDashboardListsTests`, `GsDashboardShellTests` (native dashboard), `GsHubClientTests`, `GsGameStatsTests`, `TranslatedTextTests`, `AccountLinkingConcurrencyTests`, `AccountLinkingResponseTests`, `AccountLinkingUxTests`, `AchievementItemTests`, `AssemblyResolveDriftTests`, `CultureInvarianceTests`, `ExpectedLinkingRejectionTests`, `GsAchievementAggregatorTests`, `GsAchievementChangeMonitorTests`, `GsAllowedPluginsTests`, `GsApiClientHttpTests`, `GsApiClientValidationTests`, `GsAssemblyIdentityTests`, `GsAtomicFileRetryTests`, `GsCircuitBreakerTests`, `GsDataManagerTests`, `GsDataRecoveryTests`, `GsDataTests`, `GsFlushAndPairingTests`, `GsMetadataHashTests`, `GsOptBackInTests`, `GsPendingScrobbleStateTests`, `GsPluginSettingsViewModelTests`, `GsScrobblingServiceHashTests`, `GsScrobblingServiceReliabilityTests`, `GsSelfContainedFinishTests`, `GsSyncHashIndexTests`, `GsTelemetryTests`, `GsTimeTests`, `GsV4ChunkedSyncClientTests`, `HashContractTests`, `LinkingResultTests`, `LocalizationKeyParityTests`, `PlayniteAchievementsSqliteTests`, `ScrobbleStartFailureTests`, `SuccessStoryFileReaderTests`, `ValidateTokenTests`. Class names, not file names: `AchievementProviderTests.cs` holds `AchievementItemTests` and `GsAchievementAggregatorTests`, `GsSyncHashIndexTests.cs` holds both `GsSyncHashIndexTests` (migration, fingerprint, clearing) and `GsV4ChunkedSyncClientTests` (the v4 begin/chunk/commit/abort driver and its failure rendering), and `AccountLinkingResponseTests.cs` holds both `AccountLinkingResponseTests` and `ExpectedLinkingRejectionTests`.
- **Parallelization is already disabled** assembly-wide (`[assembly: CollectionBehavior(DisableTestParallelization = true)]` in `AssemblyInfo.cs`), and the classes that mutate the static singletons additionally share the `StaticManagerTests` collection (`DisableParallelization = true`). Tests run sequentially, so a flake is not a race between collections.
- A flake that lands on a *different, unrelated* test each full run, and passes when that test is run alone, is environmental rather than ordering: the suite's thousands of real disk writes mean any assertion about persisted state can lose a race with an antivirus or indexer scan. That was the cause of exactly this symptom, fixed by widening the `GsAtomicFile` retry budget. Do not chase it by relaxing assertions.
- To hunt a rare one, drive the real code out of `bin/Release` by reflection in a standalone loop of thousands of iterations. A full-suite loop cannot find a 1-in-1000 event in reasonable time: 15 consecutive full runs stayed green while the underlying defect was still present.
- `TempPluginDir` is the shared temp-directory fixture (`Create`, `CreateWithDataManager`, `CreateWithHashIndex`, `CreateWithDataManagerAndHashIndex`). Use it instead of hand-rolling `Path.GetTempPath()` setup so directories are always cleaned up. The factory variants exist because `GsDataManager` and `GsSyncHashIndex` are static singletons and several tests deliberately depend on ambient identity generation rather than re-initializing.
- `GsDataManagerTests` and `GsDataTests` include coverage for install-token persistence, `IdentityGeneration`, `RotateInstallId()`, `SetInstallTokenIfActive()`, `InstallIdForBody`, opt-out token clearing, and `RecordShownNotifications()`/`GetShownNotificationIds()` thread-safe notification state.

## Build Environment

- Targets .NET Framework 4.6.2 (old-style .csproj, which requires Visual Studio MSBuild, not `dotnet build`)
- XAML code-gen (WPF `PresentationBuildTasks`) requires the full `MSBuild.exe` from VS Build Tools or a full VS install; `dotnet msbuild` does **not** generate `.g.cs` files for old-style WPF projects, so View code-behind will fail to compile without it
- **Keep the checkout path short when building.** The WPF markup compiler runs on .NET Framework and cannot open files past 260 characters, even with Windows long paths enabled (`LongPathsEnabled=1` did not help). It fails as `MC1000: Unknown build error, 'Could not load file or assembly '...\packages\Microsoft.Extensions.DependencyInjection.Abstractions.8.0.2\lib\net462\...dll' or one of its dependencies. The system cannot find the file specified.'`, which reads like a missing restore although the file is there. The deepest restored package file is 151 characters below the repo root, so keep the root under about 100. A worktree in a Claude Code session scratchpad (`%TEMP%\claude\<project>\<session>\scratchpad\...`, 127 characters) fails; `C:\tmp\<name>` builds. Only building is affected.
- Test project uses SDK-style .csproj and can be built/run with `dotnet test`
- API endpoints: All builds (Debug and Release) use the production URL `api.gamescrobbler.com`
- When upgrading NuGet packages, only upgrade to versions that explicitly ship a `net462` (or `net461`/`net45`) lib folder. Do not rely on netstandard2.0 fallbacks for core runtime packages.
- `dotnet format` runs through `scripts/format-sdk.ps1`, which requires a **GA** .NET 10 SDK. Roslyn's .NET Framework build host resolves MSBuild through MSBuildLocator, which picks the highest-versioned VS instance; older or prerelease SDKs fail there with a `TypeInitializationException` on `Microsoft.Build.Shared.XMakeElements`. The script's `major >= 10` check passes for a `10.0.100-rc` that still fails, so confirm the SDK is GA before blaming the repo.
- If VS-hosted MSBuild fails in several unrelated ways at once (`MSB4276` for `Microsoft.NET.Sdk`, `CS0012` netstandard errors from the WPF temp project), check `vswhere -all -prerelease -format json` for `isComplete: false` first. An interrupted VS install leaves packages marked selected with their files missing, which is enough for MSBuildLocator to select that instance and not enough for it to work. `vs_installer repair` is the fix; adding the missing component is a no-op because it is already selected.
- **Clean the Release output before packing.** `MSBuild -t:Clean` only removes outputs of the current configuration, so a `net10.0-windows` directory left in `bin/Release` by Playnite 11 branch work survives it, and `Toolbox.exe pack` puts the whole thing in the `.pext`: a second `GsPlugin.dll` of a different version and target framework, plus `extension.toml` and `.ftl` locale files. It added 4.67 MB to a 7.74 MB package when this was last hit. CI never sees it because it checks out fresh.

## Important Notes

### Thread-Safe Data Mutations
- Use `GsDataManager.MutateAndSave(d => { ... })` instead of directly modifying `GsDataManager.Data` fields followed by `GsDataManager.Save()`. The `MutateAndSave` method acquires the lock, executes the action, and persists atomically, preventing concurrent threads from interleaving mutations.
- Direct field access via `GsDataManager.Data` is still available for reads, but all write-then-save sequences should use `MutateAndSave`. Identity-bound asynchronous completions use `TryMutateIfActiveIdentity`; its persistence failure restores the prior state.
- Initialization retries transient read failures (contended handles only, since a `JsonException` reparses identical bytes and is therefore not retried) and re-attempts `.tmp` recovery on each attempt. It throws if existing data remains unreadable. Only a missing file creates a fresh installation; an unreadable one is never overwritten, because consent lives in it.
- `GsPlugin`'s constructor catches that throw and enters an inert mode (`_dataUnavailable`): the extension still constructs, every event handler and UI entry point returns early, no services are built, nothing is sent, and a Playnite notification names the file so the user can repair or move it. Letting the exception escape the constructor left the extension unloadable, with settings, opt-out and "Delete My Data" all unreachable.
- `GsDataManager.IsActiveIdentity(installId, generation)` is the single definition of "is this response still for the live install". `TryMutateIfActiveIdentity`, `QueueSessionFinishesAndClearActive`, the scrobbling service's post-await rechecks and the account-linking service all resolve to it; do not re-derive the predicate.
- `IsTrackingPaused` reads `OptedOut` and `PendingRestartAfterOptIn` without the lock, because telemetry consent and UI code call it, and `GsSentry`/`GsPostHog` call it while holding their own `LifecycleLock`: taking `_lock` there would wait behind durable saves and add a `LifecycleLock` → `_lock` ordering that one future call under `_lock` could turn into a deadlock. A lock-free read of two fields can be torn, and no single write order protects both an opt-in and its rollback, so `PerformOptIn` and `PerformOptOut` change the pair between `BeginPauseTransition()` and `EndPauseTransition()` (under the lock, end in a `finally`). The getter reports paused while a transition is open or if one completed during the read. Any new code that changes either flag must use the same bracket.
- Saves are buffered by default. `SaveInternal(durable: true)` forces a physical disk flush and is reserved for state replay cannot rebuild: opt-out, opt-in, install-token storage, install-ID rotation, fresh-install creation, and `CompletePendingStart`. That last one qualifies because it removes the queued start and records the active session in its place, and startup replays `PendingScrobbles` without ever reconstructing `ActiveSessionsByGameId`. Routine queue mutations must not pay a hardware commit while holding the process-wide data lock.

### Atomic File Writes
- `GsAtomicFile.WithRetry` gives a transient Windows sharing violation six attempts, backing off 20, 40, 80, 160, 320 ms (~620 ms). Both the temp-file open and the `File.Replace` go through it.
- The budget is not arbitrary and must not be trimmed. At the previous three attempts over 75 ms, driving the shipped `WriteJson` through "a save forced to fail, then the save that has to succeed" lost the race 4 times in 4000 with `Unable to remove the file to be replaced`. `GsAtomicFileRetryTests` pins it: one test asserts a lower bound on elapsed time through the real writer, the rest exercise `WithRetry` against an injected operation.
- Test the retry against an injected operation, never by timing a real file handle. A timed version of that test passed against the old 75 ms policy while taking 600 ms, because which of the two threads wins a given moment is not something a test can schedule.
- Only `IOException` is retried. Anything else is a real fault and must surface on the first attempt.
- The final attempt's exception propagates by design, so `GsDataManager.PersistMutation` can roll the mutation back. Note that `MutateAndSave` and `Save` discard `SaveInternal`'s bool, so a genuinely failed write leaves memory and disk diverged with only a Sentry report. The retry budget narrows that window; it does not close it.

### Sentry Issue Identity
- A `CaptureMessage` string is the issue's identity. Never interpolate a game name, a server-supplied message, an install ID or any other per-user value into it: each distinct value becomes its own Sentry issue, which hides the real rate of the one failure mode. This has been fixed twice, for the scrobble-start path (`ScrobbleStartFailure`) and for account linking (`GsAccountLinkingService.LinkingFailureMessage`).
- Use a constant message plus an explicit `fingerprint`, and put the variable context in `extras` or a breadcrumb.
- An expected outcome is not an issue. A rejection that reflects the user's own state gets a breadcrumb, not a capture: expired/invalid link tokens, and the verify endpoint's 409 "already linked to another account" (`GsAccountLinkingService.IsExpectedLinkingRejection`). That 409 carries no `errorCode`, so `TokenVerificationRes.statusCode` (filled in by the client, `[JsonIgnore]`, never sent by the server) is the only reliable discriminator.
- A transient failure the queue replays is not an issue either. Scrobble start and finish both keep transport, timeout, 408, 429 and 5xx local (start leaves a breadcrumb), because the request was persisted first and the pending flush retries it. Capturing them regressed GS-PLAYNITE-PT on sessions that synced five minutes later. A received error status outranks the failure kind in `ScrobbleStartFailure.IsTransient`: the status is recorded before the body read, so a 403 whose body read throws is still a permanent rejection and still reported. `HttpCallDiagnostics.ClassifyException` counts only network exceptions as `transport`; anything else the POST helper catches is `exception` and stays reportable, so this skip cannot hide a plugin fault.

### API DTOs
- All API request/response DTOs live in `Api/Dtos.cs` at namespace level (`GsPlugin.Api`), not nested inside `GsApiClient`. Reference them directly (e.g., `new ScrobbleStartReq { ... }`), with no `GsApiClient.` prefix.

### Code Formatting
All code must be formatted before commits, via `powershell -ExecutionPolicy Bypass -File scripts/format-code.ps1`. Do not invoke `dotnet format` directly; see **Build & Development Commands** for why the bare command cannot load this solution. The pre-commit hook runs the same script over staged `.cs` files and fails if anything is unformatted.

### Git Hooks
Hook scripts in `hooks/` are installed to `.git/hooks/` via `scripts/setup-hooks.ps1`:
- **pre-commit**: Verifies code formatting on staged `.cs` files
- **commit-msg**: Validates conventional commit message format (`feat|fix|docs|style|refactor|perf|test|build|ci|chore|revert`, no `wip`), a header of at most 72 characters, and no em/en dashes (U+2014, U+2013) in the message. Covered by `scripts/commit-msg.Tests.ps1`.
- **pre-push**: Refuses a push to `main` of this repository, and builds the plugin (not the tests) into `obj/pre-push` when the pushed commits change its sources. Works from `main` and `playnite11` worktrees. Covered by `scripts/pre-push.Tests.ps1`.

Git does not install hooks on clone: run the setup script once per clone, and again when a file in `hooks/` changes.

**Never use `--no-verify` when pushing or committing**, and never get around a hook another way (`core.hooksPath`, editing the hook files). Git hooks enforce formatting and commit message standards; bypassing them is not allowed. See AGENTS.md.

The repository registers no agent-tool hooks, because it is public and a hook would run the script of whichever branch is checked out. `scripts/merge-pr.mjs` (Node.js) is the guarded merge, see AGENTS.md. CI runs its `node:test` suite in `build.yml`. To run it locally, first run `npm ci --prefix scripts --ignore-scripts` (the merge guard test reads the workflows with the `yaml` package). The script itself needs Node and an installed GitHub CLI signed in with `gh auth login`, because it reads and merges through `gh api`.

### Pull Request Titles
- **PR titles are plain English, without a conventional-commit prefix** ("Fail the highlights job when a release has no Highlights", not `fix(release): ...`). Commits keep the prefix; the commit-msg hook enforces it, and release-please builds the changelog and version bump from the commits alone.
- Why: PRs land as merge commits, and every merge-commit setting GitHub allows puts the PR title in the merge commit (`MERGE_MESSAGE`+`PR_TITLE` in the body, the only other combinations as the subject). release-please's `splitMessages` (src/commit.ts) splits a message at any blank line followed by `type(scope):`, so a prefixed title becomes a second entry under the merge commit's SHA, next to the PR's own commit with the same subject. That was the duplicate in every release from 2.8.0 to 2.9.1. A plain title does not match, so the merge commit is skipped ("commit could not be parsed" in the release-please log is expected for merges).
- The release-highlights job removes any duplicate that a prefixed title still produces (see **Release Highlights**), but only in CHANGELOG.md: the GitHub release page is built from the release PR's description, which keeps it.

### Playnite Plugin Hosting Constraints
- Playnite loads plugins in its own AppDomain and **ignores plugin-level `app.config` binding redirects**. Assembly version mismatches must be resolved at runtime via the `AppDomain.CurrentDomain.AssemblyResolve` handler in `GsPlugin`'s static constructor.
- When upgrading a NuGet package version, the plugin's dependencies (e.g., Sentry) may still reference the old assembly version. The `AssemblyResolve` handler in `GsPlugin.cs` resolves only DLLs shipped in the plugin output directory and refuses Playnite assemblies; never broaden it into a process-wide arbitrary loader because all extensions share the AppDomain.
- `GsAssemblyIdentity.CanServe` decides that handler's version policy: same major is served, across a major only the identities in `KnownCrossMajorReferences` (what our own package set declares, e.g. Sentry 6.1.0 asking for System.Text.Json 8.0.0.5 against the 10.0.0.16 we ship). Refusing those is what made 2.8.3 unloadable. `ResolveEventArgs.RequestingAssembly` cannot be used to tell our own dependency apart from a foreign one: it is null for every bind that matters, verified against the real DLLs. `AssemblyResolveDriftTests` reads the actual build output, so a package upgrade that introduces new skew fails the tests instead of shipping an extension that cannot load; when it fails, add the identity it names or realign the package versions.
- After building, the extension folder in `%APPDATA%\Playnite\Extensions\<plugin-guid>\` must contain the updated DLLs. Stale DLLs from a previous version will cause `FileNotFoundException` at runtime.
- `GsSentry` methods (`CaptureException`, `CaptureMessage`, `AddBreadcrumb`) use `GsDataManager.DataOrNull` instead of `GsDataManager.Data` to avoid a circular crash when called during `GsDataManager.Initialize()` before `_data` is assigned.
- All `SentrySdk` calls are wrapped in try/catch so the plugin continues working if the Sentry SDK is unavailable (e.g., expired account). `GsApiClient` similarly falls back to a plain `HttpClient` if `SentryHttpMessageHandler` throws.
- `MaxBreadcrumbs` is capped at 50 (default 100) to reduce per-session memory overhead.
- Continuous profiling and failed-request capture are disabled to avoid background-worker shutdown hangs and cross-extension `HttpStatusCodeRange` version conflicts. Trace sampling is 10% when telemetry is enabled.
- Telemetry starts after saved preferences are loaded. Settings save and deletion reconcile SDK lifetimes; opt-back-in does not, because `HasConsent` stays false while `PendingRestartAfterOptIn` is set. Consent handlers check every outgoing batch, including automatic sessions; a retired SDK lifetime stays revoked even after preferences are re-enabled. `PerformOptIn` returns false and restores `OptedOut` if the durable save fails.
- `GsSentry.EnsureGlobalExceptionHandlers()` installs the `AppDomain.UnhandledException` and `TaskScheduler.UnobservedTaskException` handlers unconditionally from `ApplyPreferences()`, *before* the consent branch. They are crash-safety, not telemetry (the unobserved-task handler calls `SetObserved()` on plugin-origin faults, and only those: the event is process-wide, so observing another extension's fault would override whatever escalation its owner configured), so a privacy preference must not decide whether they exist. The consent gate still decides whether anything is reported.
- Plugin disposal calls `GsSentry.Shutdown()`, which disposes only its owned initialization handle with a two-second shutdown timeout. It does not globally flush or close another addon's newer hub. `GsSentry.ReleaseGlobalExceptionHandlers()` detaches the handlers, and only disposal calls it.

### Playnite SDK Type Gotchas
- `Game.Playtime` and `Game.PlayCount` are `ulong`: cast explicitly to `long`/`int` when assigning to DTO fields (no implicit conversion).
- `Game.CompletionStatusId` defaults to `Guid.Empty` (not `null`) when unset, so guard with `g.CompletionStatusId != Guid.Empty` before calling `.ToString()`.
- `Game.CompletionStatus` is a user-defined named object (not an enum) with a `.Name` string property; access null-safely (`g.CompletionStatus?.Name`).
- Adding a new `.cs` file requires a `<Compile Include="Folder\FileName.cs" />` entry in `GsPlugin.csproj` (old-style non-SDK project, so files are not auto-included). Place files in the appropriate namespace folder (`Api/`, `Services/`, `Models/`, `Infrastructure/`, `View/`).
- New `.cs` files written with LF line endings will fail the formatting check; run `scripts/format-code.ps1` to auto-correct to CRLF.

### Release Highlights (User-Facing Changelog)
- Playnite shows users the `Changelog` entries from `installer_manifest.yaml`, not CHANGELOG.md. CHANGELOG.md stays technical (for developers); the Playnite-facing text is curated separately.
- `.github/workflows/release-highlights.yml` runs on pushes to release-please branches (`release-please--**`): `scripts/generate-release-highlights.ps1` calls the Anthropic API (repo secret `ANTHROPIC_API_KEY`, model `claude-sonnet-5`) with the commits and diff since the last release tag, and inserts a `### Highlights` section under the new version heading in CHANGELOG.md, committed back to the release PR.
- Highlights are reviewed/edited in the release PR like any other change: edit the bullets there before merging to change what users see in Playnite.
- The script is idempotent (no-ops when `### Highlights` already exists for the version, which also stops the job's own commit from re-triggering it in a loop) and best-effort: missing API key, API failure, or bad output warns and exits 0.
- **A release without Highlights fails the job.** The workflow's last step, `scripts/assert-release-highlights.ps1`, fails when the version's CHANGELOG entry has no `### Highlights` bullet, which is how an API failure, exhausted credit or unusable answer becomes a failed check on the release PR. The ruleset on `main` does not require it, so GitHub would merge, but `scripts/merge-pr.mjs` refuses while a failed check is on the PR's head; a release PR with no highlights check at all is not blocked by it. Both 2.9.1 runs logged "Model returned 0 bullet lines" and went green before this existed. The check lives in this job, not a `pull_request` workflow, because a `pull_request` check would run on release-please's own push before the section is added and fail on every release PR update. The consequence is that if this workflow never runs, nothing goes red.
- "Out of credit" has no single status: it can be a 402 `billing_error`, a 400 `invalid_request_error` when a spend limit is reached, or a 429 with no `retry-after` at the monthly tier cap. `Invoke-RestMethod`'s exception message holds only the status line; the API's error type and message are in `ErrorDetails.Message`, which `Format-AnthropicFailure` (in `scripts/release-highlights-helpers.ps1`) reads. Every call logs `stop_reason` and token usage, and an unusable answer logs the model's text.
- A release with nothing a player would notice is answered with the line `NO_PLAYER_FACING_CHANGES`, which the script replaces with the `GenericHighlight` bullet ("Bug fixes and under-the-hood improvements for a smoother experience."). Without it, an internal-only release has no Highlights and the manifest shows the raw commit bullets.
- `max_tokens` is 16000 because `claude-sonnet-5` thinks by default and thinking counts toward it. Anything but `stop_reason: end_turn` is rejected, since a cut-off answer can end mid-bullet.
- It is triggered by `push`, not `pull_request`, so it never checks out a pull request head (CodeQL `actions/untrusted-checkout/medium`, alert #6). Only accounts with write access can push those branches, so no fork guard is needed. `push` also fires when a branch is deleted, and `delete_branch_on_merge` deletes the release branch after merge, so the job skips `github.event.deleted`.
- `scripts/update-installer-manifest.ps1` prefers `### Highlights` bullets for the manifest; when absent it falls back to the raw Features/Bug Fixes bullets.
- Before generating, the job runs `scripts/remove-duplicate-changelog-entries.ps1`, which drops repeated entries from the release version's section (see **Pull Request Titles** for why they occur). Entries repeat only within one subsection and are compared by the text before the commit link, since the PR's own commit can add ", closes [#N]" that the merge commit's copy lacks. It keeps the entry whose commit is not a merge (`git rev-list --parents`, hence `fetch-depth: 0`), and the first one when that cannot be told. The bot's commit is "docs: update release notes", which covers both changes.
- `scripts/*.Tests.ps1` run in CI under Pester 5.6.1. Locally, `update-installer-manifest.Tests.ps1` fails wholesale unless `powershell-yaml` is checked out at the repo root, as `build.yml` does. See **Code Scanning** for why script tests run in-process.
- `.github/workflows/installer-manifest.yml` updates `installer_manifest.yaml`. `build.yml` starts it on every build of `main` with a `repository_dispatch` event and waits for it, so a failed update fails the release build. It avoids `workflow_run`, which also fires for pull requests from forks, and `workflow_dispatch`, which would give pull request builds `actions: write`. It acts whenever the manifest lacks the version in `.release-please-manifest.json` and that release has its `.pext` published, not only when `release_created` is true, because `release_created` is true on one run only and a failed update could then not be retried. To retry, re-run the failed build or this workflow, start it by hand on `main`, or wait for the next push to `main` (the entry gets that day's `ReleaseDate`). It always checks out current `main`, so the version, manifest and `CHANGELOG.md` match. A failed release lookup fails the job; only "release not found" or a release without its `.pext` skips the update. The upload of the `.pext` and the Sentry release stay in `build.yml`.
- **A release build that failed partway is completed by re-running it.** `scripts/get-release-build.ps1` compares the release and its tag with the built commit, because `release_created` is true on one run only. It uploads a missing `.pext` only in the build of the tagged commit; a later build of `main` just warns that it is missing and names the build to re-run. The Sentry release comes last, after the upload and the installer manifest, so that a failure there does not keep the plugin from players.
- That workflow pushes to `main` with a write deploy key, the secret `MANIFEST_DEPLOY_KEY` of the `installer-manifest` environment, which accepts runs from `main` only. The ruleset on `main` exempts deploy keys and nothing else. GitHub exempts all of a repository's deploy keys at once, so do not add another write deploy key. A deploy key push starts workflows (a `GITHUB_TOKEN` push does not), hence `[skip ci]` in the manifest commit.

### Sentry Release Management
- Runtime: Plugin reports version as `GsPlugin@X.Y.Z` from AssemblyInfo
- CI/CD: GitHub Actions creates Sentry releases, uploads portable PDB files (`--type=portablepdb`), and associates commits
- release-please keeps versions synchronized across `AssemblyInfo.cs`, `extension.yaml`, and manifests
- Only runs in the build of the release's own commit (`steps.build.outputs.tag`), also when that build is re-run

### Code Scanning (CodeQL & SonarCloud)
- `.github/workflows/codeql.yml` runs GitHub Advanced Security CodeQL (`security-extended`) on push/PR to `main` and weekly. C# uses `build-mode: manual` with full MSBuild on `windows-2022`, because `build-mode: none` cannot see the XAML-generated `.g.cs` partials. The `actions` language scans the workflows themselves. Repository "default setup" must stay disabled, or GitHub rejects this workflow's uploads.
- `.github/workflows/sonarcloud.yml` wraps the MSBuild build in `dotnet-sonarscanner begin/end` (CI-based analysis, so SonarCloud's Automatic Analysis must be off). Coverage comes from `dotnet-coverage` (VS XML format, `sonar.cs.vscoveragexml.reportsPaths`), which instruments the net462 test run; coverlet is not used. It needs the `SONAR_TOKEN` secret and is skipped for fork PRs, which get no secrets.
- PowerShell coverage: SonarCloud analyses `scripts/*.ps1` and counts every new line toward the 80% new-code coverage gate, but has no PowerShell coverage importer. The workflow runs Pester with JaCoCo coverage and `scripts/convert-pester-coverage.ps1` rewrites it in Sonar's generic format (`sonar.coverageReportPaths`, absolute paths). `**/*.Tests.ps1` is excluded from coverage like `GsPlugin.Tests/**`; before that, test files alone made a 175-line script change read as 0%.
- Pester only measures code that runs in its own process, so script tests invoke the script with `&`, not a child `pwsh -File`. `exit` in a script run with `&` ends only that script and sets `$LASTEXITCODE`; it is dot-sourcing that would end the caller. In-process runs also let tests `Mock git` and `Mock Invoke-RestMethod`. The exception is `update-installer-manifest.Tests.ps1`, which deliberately runs the updater in a Windows PowerShell child process to match the release workflow, so that script reports no coverage and the SonarCloud job skips its tests (they need the `powershell-yaml` checkout; Release Build runs them).
