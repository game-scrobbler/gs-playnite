# GameScrobbler — Playnite Plugin

[![GitHub license](https://img.shields.io/github/license/game-scrobbler/gs-playnite.svg)](https://github.com/game-scrobbler/gs-playnite/blob/main/LICENSE)
[![GitHub release](https://img.shields.io/github/v/release/game-scrobbler/gs-playnite.svg)](https://github.com/game-scrobbler/gs-playnite/releases/latest)
[![GitHub downloads](https://img.shields.io/github/downloads/game-scrobbler/gs-playnite/total.svg)](https://github.com/game-scrobbler/gs-playnite/releases)
[![Build](https://img.shields.io/github/actions/workflow/status/game-scrobbler/gs-playnite/build.yml?branch=playnite11)](https://github.com/game-scrobbler/gs-playnite/actions)
[![GitHub issues](https://img.shields.io/github/issues/game-scrobbler/gs-playnite.svg)](https://github.com/game-scrobbler/gs-playnite/issues/)
[![GitHub pull-requests](https://img.shields.io/github/issues-pr/game-scrobbler/gs-playnite.svg)](https://github.com/game-scrobbler/gs-playnite/pulls/)
[![GitHub contributors](https://img.shields.io/github/contributors/game-scrobbler/gs-playnite.svg)](https://github.com/game-scrobbler/gs-playnite/graphs/contributors/)
[![.NET](https://img.shields.io/badge/.NET-10-blue.svg)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![Discord](https://img.shields.io/badge/Discord-community-5865F2?logo=discord&logoColor=white)](https://discord.gg/ynEGCAEBun)

Track, analyze, and visualize your gaming life — like Last.fm, but for games.

[GameScrobbler](https://gamescrobbler.com) is the official Playnite plugin for the GameScrobbler platform. It automatically tracks your play sessions, syncs your library, and turns your gaming data into interactive analytics, visual maps, and AI-powered insights.

Instead of a static list of games, your library becomes a living profile of how you actually play — across every platform Playnite manages.

<p align="center">
  <a href="https://www.youtube.com/watch?v=aIkQVpO8NoA">
    <img src="screenshots/demo.gif" alt="GameScrobbler Demo" width="100%">
  </a>
</p>

---

## Install

This branch is the Playnite 11 version, which is still in development. No Playnite 11 package has been published yet: the [releases page](https://github.com/game-scrobbler/gs-playnite/releases) has only the Playnite 10 version (`.pext`), which does not work in Playnite 11.

- **Playnite 10**: see the [README of the `main` branch](https://github.com/game-scrobbler/gs-playnite/blob/main/README.md#install).
- **Playnite 11**: build the `.pext2` package yourself, see [Development](#development).

---

## Supported Platforms

Playnite aggregates games from many launchers. GameScrobbler tracks everything Playnite sees, including games from:

Steam, GOG, Epic Games, Xbox, PlayStation, Battle.net, Ubisoft Connect, itch.io, Humble, Amazon Games, and more.

Which of these you can use depends on the library add-ons available for Playnite 11. Games from other library add-ons, including community ones, are supported when Playnite shows a known source name for them, such as Steam, GOG OSS, Legendary, Epic Games, or Amazon Games. Manual/custom games without a library add-on are not synced.

You can also link your GameScrobbler account to Steam and Discord at [gamescrobbler.com](https://gamescrobbler.com), with more platforms coming soon.

---

## Features

All features are accessible inside Playnite through the embedded sidebar dashboard and on the web at [gamescrobbler.com](https://gamescrobbler.com).

### Universe

Interactive graph visualizations of your gaming library. Games, genres, platforms, companies, and themes form a force-directed network that reveals your play patterns at a glance.

### Play Timeline

Track your gaming sessions over time. See when you were most active, which games dominated specific periods, and how your habits evolve.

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

Steam friends, Discord servers, and linked accounts — all visible in one place.

---

## Screenshots

### Universe (Mind Map)

![Gamer Mind Map](screenshots/gamer-mind-map.png)

### Play Timeline

![Play Timeline](screenshots/timeline-screenshot.jpg)

### Chat With Library

![Chat With Library](screenshots/chats-screenshot.jpg)

### AI Roast

![AI Roast](screenshots/roast-screenshot.jpg)

---

## How It Works

1. You play a game — the plugin records the session automatically
2. Your library, playtime, and achievements sync to GameScrobbler in bounded batches
3. AI and analytics generate insights, visualizations, and recommendations
4. View everything in Playnite's sidebar or at [gamescrobbler.com](https://gamescrobbler.com)

Link your GameScrobbler account to connect data from other platforms (Steam, Xbox, PlayStation, etc.) into one unified profile.

### Reliable synchronization

- Full library and achievement uploads are divided into chunks, preventing large Playnite libraries from producing oversized requests.
- Later syncs compare compact local fingerprints and send only added, changed, or removed entries.
- Failed chunked uploads are aborted without replacing the last known-good local baseline, so the next sync can retry safely.
- When an upload is reported as failed, the previous local baseline is kept, so the next sync sends the changes again.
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

## Choosing a Dashboard

Playnite 11 can show either of two dashboards. Pick one under **Settings → Theme & Dashboard**; an open dashboard switches as soon as you save.

- **Native dashboard** (default): the same tabs drawn with Playnite's own controls, including game pages, lists, the universe map, chat history, sharing and account settings. All data comes from the Game Scrobbler server, so it needs an internet connection; game covers come from your Playnite library when it has them. Signing in to a gaming platform and turning your public page on open the website, and **Web version** shows the web page for any tab.
- **Web dashboard**: the full Game Scrobbler hub. Needs an internet connection.

From the native dashboard you can also play or install a game, or show it in your Playnite library: use the buttons on a game's page, or the menu on its cover.

## Theme Integration

Playnite 11 has no custom theme elements, so the embeddable `GameScrobbler_Dashboard` control from the Playnite 10 plugin does not exist in this build. The dashboard is a Playnite 11 app view instead: it appears in the sidebar and opens from **Game Scrobbler → Open Dashboard**. If the user has opted out of data collection, it shows a native "tracking is off" panel with an Opt Back In action instead of the live dashboard.

Themes get per-game data rather than the dashboard. For each game Game Scrobbler would sync, the plugin provides a `GsGameDataPresenter` that Playnite exposes on the game presenter, so a theme can render it in its own visual language:

```xml
<!-- In the theme's resources -->
<BooleanToVisibilityConverter x:Key="BoolToVisibility" />

<TextBlock Visibility="{Binding GameDataExists.GameScrobbler, Converter={StaticResource BoolToVisibility}}"
           Text="{Binding GameData.GameScrobbler.PlaytimeHours}" />
```

Bindable properties on `GameData.GameScrobbler`: `HasData`, `IsLoading`, `PlaytimeSeconds`, `PlaytimeHours`, `PlayCount`, `CompletionStatus`, `AchievementsUnlocked`, `AchievementsTotal` and `HasAchievements`. Data loads when the game is shown in the details view, not when the presenter is created, so scrolling a large library does not fetch every game. No presenter is provided while tracking is off, or for games Game Scrobbler does not sync.

Finer-grained integration is being scoped in [#74](https://github.com/game-scrobbler/gs-playnite/issues/74). If you build themes, that issue is the place to say which pieces you want.

---

## Achievement Sync

Playnite 11 stores achievements itself, so no extra achievement add-on is needed. Its Steam and GOG library add-ons import them:

1. Sign in to the Steam or GOG add-on in Playnite.
2. Update your library. Playnite then imports the achievements.
3. Game Scrobbler sends them shortly afterwards.

If the Achievements page stays empty, check that you are still signed in to the add-on: Playnite cannot import achievements without it. Achievements from an account you connected to Game Scrobbler, such as Steam, appear as well.

For each achievement the plugin sends its name and description, whether and when you unlocked it, and its rarity if Playnite knows it. The library sync also includes how many achievements of each game you have unlocked.

To stop sending achievements, turn off `Sync achievements` under `Privacy Controls` in the plugin settings. Your sessions and playtime sync either way.

---

## Localization

The plugin UI is fully localized. Playnite automatically selects the matching language file based on the language set in Playnite. Other languages show English.

| Language | Locale | Contributors |
| --- | --- | --- |
| English | `en_US` | Default |
| Russian | `ru_RU` | [@godOFslaves](https://github.com/godOFslaves) |
| Portuguese (Brazil) | `pt_BR` | — |
| German | `de_DE` | — |
| French | `fr_FR` | — |
| Chinese (Simplified) | `zh_CN` | — |
| Hindi | `hi_IN` | — |
| Spanish | `es_ES` | — |
| Italian | `it_IT` | — |
| Dutch | `nl_NL` | — |
| Polish | `pl_PL` | — |
| Turkish | `tr_TR` | — |

Want to add a language or fix a translation? See [`Localization/`](Localization/) — each file is a [Fluent](https://projectfluent.org/) `.ftl` file with the same keys as `en_US.ftl`.

---

## Privacy

GameScrobbler is [open source](https://github.com/game-scrobbler/gs-playnite) — you can audit exactly what data is collected and sent.

The plugin asks before it sends error reports or usage analytics. You can allow both, refuse
both, or choose. Until you answer, and if you say no, it sends neither.

Settings allow you to:

- disable scrobbling entirely
- disable error reporting
- disable achievement syncing
- **delete all your data** from GameScrobbler servers (permanently removes server-side data and disables the plugin)
- opt back in at any time after deletion

All options are configurable inside the plugin settings.

Library synchronization is authenticated with a per-install token stored in Playnite's plugin data directory. Current full-sync requests do not place the installation identity in the request body.

---

## Development

### Requirements

- Windows with the .NET 10 SDK
- Playnite 11 SDK (restored from the feed in `nuget.config`)

### Build

```bash
dotnet build GsPlugin.sln --configuration Release
```

### Tests

```bash
dotnet test GsPlugin.Tests/GsPlugin.Tests.csproj --configuration Release --no-build
```

### Package

```powershell
New-Item -ItemType Directory -Force PackingOutput
tools\playnite-toolbox\Toolbox.exe pack "bin\Release\net10.0-windows" "PackingOutput\GsPlugin.pext2"
```

### Repository Structure

```text
gs-playnite/
├── Api/                — HTTP client, request/response DTOs, circuit breaker
├── Services/           — scrobbling, chunked sync, hashes, achievements
├── Models/             — settings, persistent data, compact sync indexes
├── Infrastructure/     — logging, telemetry, localization, atomic files
├── View/
├── Localization/       — one .ftl file per language
└── GsPlugin.Tests/
```

---

## Release Management

This project uses Release Please with Conventional Commits.

| Commit type | Version bump |
| --- | --- |
| fix | patch |
| feat | minor |
| feat! | major |

Release Please updates version files and generates changelogs, and the release build is set up to attach the `.pext2` package. There has been no Playnite 11 release yet; [MIGRATION.md](MIGRATION.md) lists what is left to do first.

---

## Contributing

1. Fork the repository
2. Clone your fork
3. Run the setup script to install git hooks:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/setup-hooks.ps1
```

4. All commits must follow [Conventional Commits](https://www.conventionalcommits.org/) (enforced by the `commit-msg` hook).

---

## Links

- [GameScrobbler](https://gamescrobbler.com)
- [Repository](https://github.com/game-scrobbler/gs-playnite)
- [Issues](https://github.com/game-scrobbler/gs-playnite/issues)
- [Discord](https://discord.gg/ynEGCAEBun)
- [Playnite](https://playnite.link)
- [API Documentation](https://api.gamescrobbler.com/api/v1/public/docs)
