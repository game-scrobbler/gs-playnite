# CLAUDE.md

Guidance for Claude Code and other agents in this repository. **Read [AGENTS.md](AGENTS.md) first**: it has the working rules.

## Overview

GameScrobbler for Playnite is a Playnite plugin that records game sessions and shows statistics. It is a .NET Framework 4.6.2 C# project that uses the Playnite SDK.

**This repository is public.** Code comments, docs, commits, issues and pull requests never describe how the server works, how the plugin and the server talk to each other beyond what the code shows, who works on it, or anything that is not released yet.

## Team documentation

The architecture guide, with the behavior that is easy to break, is in the team's private `gs-mono` repository. Team members and their agents read it before changing code:

- `docs/plugin/GS_PLAYNITE_GUIDE.md`: architecture, constraints, release steps
- `docs/plugin/GS_PLAYNITE_WORKFLOW.md`: the full working rules

Open them in a `gs-mono` checkout, or with:

```bash
gh api -H "Accept: application/vnd.github.raw" repos/game-scrobbler/gs-mono/contents/docs/plugin/GS_PLAYNITE_GUIDE.md
```

If you cannot open them, you are an outside contributor: this file, AGENTS.md and the README are enough.

## Build and test

- Restore: `nuget restore GsPlugin.sln`
- Build: `MSBuild.exe GsPlugin.sln -p:Configuration=Release -restore` (`dotnet build` cannot compile the WPF views)
- All tests, after a build: `dotnet test GsPlugin.Tests/GsPlugin.Tests.csproj --configuration Release --no-build`
- One test: add `--filter "FullyQualifiedName~ClassName.MethodName"`
- Format: `powershell -ExecutionPolicy Bypass -File scripts/format-code.ps1` (not `dotnet format` directly)
- Git hooks, once per clone, from the main worktree: `powershell -ExecutionPolicy Bypass -File scripts/setup-hooks.ps1`

## Constraints

- Playnite ignores a plugin's binding redirects. The `AssemblyResolve` handler in `GsPlugin.cs` resolves only the DLLs the plugin ships. Do not broaden it: all extensions share one AppDomain.
- The web dashboard uses the plugin's own WebView2 profile folder. Never fall back to the shared default profile.
- Use a short checkout path. The build fails when a path is longer than 260 characters.

## Layout

- `Api/`: HTTP client and DTOs
- `Services/`: sessions, sync, achievements, notifications
- `Models/`: settings and saved data
- `Infrastructure/`: logging, localization, file helpers
- `View/`: settings screen and dashboards
- `Localization/`: one XAML file per language; every file has the same keys as `en_US.xaml`
- `GsPlugin.Tests/`: xUnit tests
