# GameScrobbler for Playnite

[![GitHub license](https://img.shields.io/github/license/game-scrobbler/gs-playnite.svg)](https://github.com/game-scrobbler/gs-playnite/blob/main/LICENSE)
[![GitHub release](https://img.shields.io/github/v/release/game-scrobbler/gs-playnite.svg)](https://github.com/game-scrobbler/gs-playnite/releases/latest)
[![GitHub downloads](https://img.shields.io/github/downloads/game-scrobbler/gs-playnite/total.svg)](https://github.com/game-scrobbler/gs-playnite/releases)
[![Build](https://img.shields.io/github/actions/workflow/status/game-scrobbler/gs-playnite/build.yml?branch=main)](https://github.com/game-scrobbler/gs-playnite/actions)
[![GitHub issues](https://img.shields.io/github/issues/game-scrobbler/gs-playnite.svg)](https://github.com/game-scrobbler/gs-playnite/issues/)
[![GitHub pull-requests](https://img.shields.io/github/issues-pr/game-scrobbler/gs-playnite.svg)](https://github.com/game-scrobbler/gs-playnite/pulls/)
[![GitHub contributors](https://img.shields.io/github/contributors/game-scrobbler/gs-playnite.svg)](https://github.com/game-scrobbler/gs-playnite/graphs/contributors/)
[![.NET Framework](https://img.shields.io/badge/.NET%20Framework-4.6.2-blue.svg)](https://dotnet.microsoft.com/download/dotnet-framework)
[![Discord](https://img.shields.io/badge/Discord-community-5865F2?logo=discord&logoColor=white)](https://discord.gg/ynEGCAEBun)

Track, analyze, and visualize your gaming life. Like Last.fm, but for games.

[GameScrobbler](https://gamescrobbler.com) is the official Playnite plugin for the GameScrobbler platform. It automatically tracks your play sessions, syncs your library, and turns your gaming data into interactive analytics, visual maps, and AI-powered insights.

Instead of a static list of games, your library becomes a living profile of how you actually play, across every platform Playnite manages.

<p align="center">
  <a href="https://www.youtube.com/watch?v=aIkQVpO8NoA">
    <img src="screenshots/demo.gif" alt="GameScrobbler Demo" width="100%">
  </a>
</p>

---

## Install

### Install from Playnite (recommended)

1. Open Playnite
2. Go to Addons -> Browse
3. Search `GameScrobbler`
4. Click **Install**

### Manual installation

Download the latest `.pext` from the [releases page](https://github.com/game-scrobbler/gs-playnite/releases/latest), then install via `Playnite -> Addons -> Install from file`.

---

## Supported Platforms

Playnite aggregates games from many launchers. GameScrobbler tracks games imported by Playnite's library plugins, including:

Steam, GOG, Epic Games, Xbox, PlayStation, Battle.net, Ubisoft Connect, itch.io, Humble, Amazon Games, and more.

Official Playnite library plugins are supported by plugin ID. Recognized OSS/forked library plugins are also supported when Playnite exposes a known source name such as GOG OSS, Legendary, Epic Games, or Amazon Games. Manual/custom games without a library plugin are not synced.

You can also link Steam, Xbox, PlayStation, Discord, and other accounts to your GameScrobbler profile at [gamescrobbler.com](https://gamescrobbler.com).

---

## Features

All features are accessible inside Playnite through the sidebar dashboard and on the web at [gamescrobbler.com](https://gamescrobbler.com).

### Choose your dashboard

The plugin has two dashboards with the same tabs and the same data. Pick one in the plugin settings, under **Theme & Dashboard**:

- **Native** (default): drawn by Playnite itself, in your theme's colors and fonts.
- **Web**: the dashboard from gamescrobbler.com, shown inside Playnite.

From the native dashboard you can also play or install a game, or show it in your Playnite library: use the buttons on a game's page, or the menu on its cover.

You can also open the dashboard and sync your library from the Extensions menu or Playnite's search, and right-click a game to see its GameScrobbler stats.

### Universe

Interactive graph visualizations of your gaming library. Games, genres, platforms, companies, and themes form a force-directed network that reveals your play patterns at a glance.

### Play Timeline

Track your gaming sessions over time. See when you were most active, which games dominated specific periods, and how your habits evolve.

If you used the [GameActivity](https://github.com/Lacro59/playnite-gameactivity-plugin) add-on before, you can import the sessions it recorded. Sessions you already have are not added twice, and you can remove the import again.

### Dossier

AI-generated gaming personality profile. GameScrobbler analyzes your play history and produces an archetype, playstyle breakdown, and personality insights.

### Chat With Your Library

Ask natural language questions about your gaming habits.

Examples:

- What genre do I play the most?
- Which games did I abandon halfway?
- What should I finish next?

### For You

Personalized game recommendations based on your library and play patterns, with similarity scores and reasons for each suggestion.

### AI Roast

Humorous AI-generated commentary about your gaming habits.

> You own 287 games.
> You have finished 19.
> Your backlog now qualifies as a museum.

### Stats

17 analytics charts covering genres, themes, platforms, companies, franchises, release years, game modes, playtime trends, and more.

### Library

Full game collection view with achievement rarity tracking, sortable by playtime, and switchable between grid and table layouts.

### Social

Steam friends, Discord servers, and linked accounts, all in one place.

---

## Screenshots

### Universe

![Universe](screenshots/universe.png)

### Dossier

![Dossier](screenshots/dossier.png)

### Stats

![Stats](screenshots/stats.png)

### Library

![Library](screenshots/library.png)

---

## How It Works

1. You play a game, and the plugin records the session automatically
2. Your library, playtime, and achievements sync to GameScrobbler in bounded batches
3. AI and analytics generate insights, visualizations, and recommendations
4. View everything in Playnite's sidebar or at [gamescrobbler.com](https://gamescrobbler.com)

Link your GameScrobbler account to connect data from other platforms (Steam, Xbox, PlayStation, Discord, and more) into one unified profile.

### Reliable synchronization

- Full library and achievement uploads are divided into chunks, preventing large Playnite libraries from producing oversized requests.
- Later syncs compare compact local fingerprints and send only added, changed, or removed entries.
- Failed chunked uploads are aborted without replacing the last known-good local baseline, so the next sync can retry safely.
- The plugin saves a recovery marker before sending a diff or committing a staged full upload. It records the queue job ID on admission and rechecks pending jobs every five minutes while Playnite is open, including after a restart. Completed jobs reuse the saved baseline. A full upload repairs failed, partial, or missing jobs, jobs still unconfirmed after 24 hours, and uploads whose queue ID could not be saved.
- Session starts and stops are saved before network requests, and shutdown saves all active sessions before waiting on the server.
- Achievement read failures postpone the upload instead of clearing previously synced achievements.
- Existing installations migrate their legacy local sync snapshot automatically. This migration affects only plugin state on your computer and does not delete library or achievement data.
- Sync writes use the server-issued install token. On first startup, registration completes before the initial library sync begins.

---

## Public API & MCP

GameScrobbler exposes a read-only public API and an MCP server for AI agents.

### REST API

Base URL: `https://api.gamescrobbler.com/api/v1/public`

| Endpoint | Description |
| --- | --- |
| `GET /library/{token}` | Paginated game library |
| `GET /insights/{token}` | Player archetype, stats, top genres |
| `GET /recommendations/{token}` | Personalized game recommendations |
| `GET /mind-map/{token}` | Force-directed graph of your gaming profile |
| `GET /docs` | Interactive API documentation |
| `GET /openapi.json` | OpenAPI 3.0.3 specification |

Authentication is via a profile token (no API key needed). Rate limit: 30 requests per minute.

### MCP Server

Endpoint: `POST https://api.gamescrobbler.com/api/v1/public/mcp`

Provides 5 tools for AI agents: `get_game_library`, `get_player_insights`, `get_recommendations`, `get_mind_map`, and `get_profile_summary`. Compatible with Claude, ChatGPT, and other MCP clients.

Auth via `x-profile-token` header or `profile_token` parameter.

---

## Theme Integration

The dashboard is exposed as a custom element, so theme developers can place it anywhere in a **Desktop or Fullscreen** theme. This is how GameScrobbler becomes usable in Fullscreen mode, which has no sidebar.

Add this to your theme XAML:

```xml
<ContentControl x:Name="GameScrobbler_Dashboard" />
```

Playnite renders the dashboard wherever you place the control, and your layout controls its position and size. Nothing else is required: no configuration, and no reference to the plugin assembly.

Notes:

- The element resolves only when the Game Scrobbler plugin is installed and enabled. If the user has opted out of data collection, the control shows a native “tracking is off” panel with an Opt Back In action instead of the live dashboard.
- The user's choice of dashboard (native or web) applies on every surface: sidebar, Extensions menu, and your theme. The native one takes its colors and fonts from your theme's standard Playnite resources, such as `TextBrush` and `GlyphBrush`.
- The control cleans up after itself when unloaded, so theme reloads and view changes are safe.

**Current limitation:** this embeds the *whole* dashboard. You can position and size it, but you cannot place individual pieces (the Dossier board, the AI Roast text, specific stats) separately in your theme's own visual language.

Finer-grained integration is being scoped in [#74](https://github.com/game-scrobbler/gs-playnite/issues/74), either as separate native WPF widgets that inherit your theme's styles or as bindable data you render yourself. If you build themes, that issue is the place to say which pieces you want and which of the two approaches suits you.

---

## Achievement Sync

GameScrobbler can aggregate achievement progress from multiple Playnite addons.

Supported providers:

- [SuccessStory](https://playnite.link/addons.html#Success_Story_Addon)
- [Playnite Achievements](https://playnite.link/addons.html#PlayniteAchievements_e6aad2c9-6e06-4d8d-ac55-ac3b252b5f7b)

The plugin checks providers in priority order and uses the first one that returns data. If neither addon is installed, achievement fields are sent as unknown, not zero.

Achievements sync together with your library, and again a minute or two after an addon has updated them, for example when you close a game.

You can disable achievement sync in the plugin settings, under `Sync Settings -> Sync achievement data`.

---

## Localization

The plugin UI is fully localized. Playnite automatically selects the matching language file based on your system locale.

| Language | Locale | Contributors |
| --- | --- | --- |
| English | `en_US` | Default |
| Russian | `ru_RU` | [@godOFslaves](https://github.com/godOFslaves) |
| Portuguese (Brazil) | `pt_BR` | |
| German | `de_DE` | |
| French | `fr_FR` | |
| Chinese (Simplified) | `zh_CN` | |
| Hindi | `hi_IN` | |
| Spanish | `es_ES` | |
| Italian | `it_IT` | |
| Dutch | `nl_NL` | |
| Polish | `pl_PL` | |
| Turkish | `tr_TR` | |

Want to add a language or fix a translation? See [`Localization/`](Localization/). Each file is a standalone XAML resource dictionary, and every locale must define the same keys as `en_US.xaml` (a test enforces this).

---

## Privacy

GameScrobbler is [open source](https://github.com/game-scrobbler/gs-playnite), so you can audit exactly what data is collected and sent.

Settings allow you to:

- disable scrobbling entirely
- disable error reporting (crash reports and diagnostics sent to [Sentry](https://sentry.io))
- disable usage analytics (plugin usage events sent to [PostHog](https://posthog.com))
- disable achievement syncing
- **delete all your data** from GameScrobbler servers (permanently removes server-side data and disables the plugin)
- opt back in at any time after deletion

All options are configurable inside the plugin settings.

Library synchronization is authenticated with a per-install token stored in Playnite's plugin data directory. Current full-sync requests do not place the installation identity in the request body.

---

## Development

### Requirements

- Visual Studio or Visual Studio Build Tools, for the full `MSBuild.exe`. `dotnet build` cannot compile the WPF views.
- .NET Framework 4.6.2 Developer Pack
- .NET 8 SDK for the tests, and a .NET 10 SDK for code formatting
- [`nuget.exe`](https://www.nuget.org/downloads), to restore the plugin's packages, including the Playnite SDK

Keep the checkout path short (under about 100 characters). The WPF build cannot open files past 260 characters and fails with a misleading "Could not load file or assembly" error.

### Build

The plugin project uses `packages.config`, which MSBuild's `-restore` does not cover, so restore with `nuget` first:

```bash
nuget restore GsPlugin.sln
MSBuild.exe GsPlugin.sln -p:Configuration=Release -restore
```

### Tests

Build first; the test command uses the build output.

```bash
dotnet test GsPlugin.Tests/GsPlugin.Tests.csproj --configuration Release --no-build
```

### Formatting

```powershell
powershell -ExecutionPolicy Bypass -File scripts/format-code.ps1
```

Use this script instead of calling `dotnet format` directly: it picks an SDK that can load the solution's .NET Framework project.

### Repository Structure

```text
gs-playnite/
├── Api/                # HTTP client, request/response DTOs, circuit breaker
├── Services/           # scrobbling, chunked sync, hashes, achievements
├── Models/             # settings, persistent data, compact sync indexes
├── Infrastructure/     # logging, telemetry, localization, atomic files
├── View/               # settings screen, native and web dashboards, opted-out panel
├── Localization/       # one XAML file per language (12), en_US is the source
├── scripts/            # formatting, hook setup, release automation
├── hooks/              # pre-commit, commit-msg and pre-push hooks
└── GsPlugin.Tests/     # xUnit tests
```

---

## Release Management

This project uses Release Please with Conventional Commits.

| Commit type | Version bump |
| --- | --- |
| fix | patch |
| feat | minor |
| feat! | major |

Release Please automatically updates version files, generates changelogs, and publishes `.pext` plugin releases.

---

## Contributing

1. Fork the repository
2. Clone your fork
3. Run the setup script to install git hooks:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/setup-hooks.ps1
```

4. All commits must follow [Conventional Commits](https://www.conventionalcommits.org/), with a header of at most 72 characters and no em or en dashes (enforced by the `commit-msg` hook). The `pre-commit` hook checks that staged C# files are formatted, and the `pre-push` hook builds the plugin when its sources changed.
5. Give your pull request a plain-English title, without a `fix:`-style prefix. Pull requests land as merge commits, and a prefixed title would add a duplicate entry to the changelog.
6. Fill in the pull request template, including `Fixes #<issue>`. Team members and AI agents follow the working agreement in [AGENTS.md](AGENTS.md): issues, labels, status comments and the guarded merge.

---

## Acknowledgements

Thanks to [Sentry](https://sentry.io/for/open-source/) for sponsoring GameScrobbler's error monitoring through its open-source program.

---

## Links

- [GameScrobbler](https://gamescrobbler.com)
- [Repository](https://github.com/game-scrobbler/gs-playnite)
- [Issues](https://github.com/game-scrobbler/gs-playnite/issues)
- [Discord](https://discord.gg/ynEGCAEBun)
- [Playnite](https://playnite.link)
- [API Documentation](https://api.gamescrobbler.com/api/v1/public/docs)
