<!-- PR title: plain English, no conventional-commit prefix ("Retry the v4 commit once", not "fix(sync): ..."). Commits keep the prefix. See AGENTS.md. -->
<!-- Agents: open this body with the disclosure line from AGENTS.md rule 4. -->

## Summary

<!-- One paragraph describing what this PR does and why. -->

Fixes #

Written by: <!-- a human, or the agent's tool and model (for example: Claude Code, Opus 5.5) -->

## Type of change

- [ ] Bug fix
- [ ] New feature
- [ ] Refactor / cleanup
- [ ] Performance improvement
- [ ] Documentation update
- [ ] CI / tooling

## Checklist

- [ ] The solution builds (`MSBuild.exe GsPlugin.sln -p:Configuration=Release -restore`)
- [ ] `dotnet test GsPlugin.Tests/GsPlugin.Tests.csproj --configuration Release --no-build` passes
- [ ] C# is formatted with `scripts/format-code.ps1` (the pre-commit hook checks it)
- [ ] If PowerShell scripts or hooks changed: their Pester suites pass
- [ ] If `scripts/*.mjs` changed: `node --test` passes for their suites
- [ ] If a localized string was added: the key exists in every `Localization/*.xaml` file
- [ ] README.md, CLAUDE.md and AGENTS.md updated where documented behavior changed (team members: also the team guide)

## Testing

<!-- Commands run and their result. For UI changes, screenshots from Desktop and Fullscreen mode. -->

## Notes for reviewer

<!-- Anything non-obvious, follow-up items. -->
