# AGENTS.md

The working rules for every agent and tool in this repository. [CLAUDE.md](CLAUDE.md) has the build commands and the layout. Team members and their agents also follow the full rules in the private `gs-mono` repository, `docs/plugin/GS_PLAYNITE_WORKFLOW.md`; [CLAUDE.md](CLAUDE.md#team-documentation) says how to open them.

1. **Start from an issue.** One issue, one branch, one draft pull request that says `Fixes #<n>`. An agent starts only an issue labelled `agent-ready`, never `human-only` or `triage`, and comments that it is working on it. `triage` means nobody has decided on it yet, `agent-ready` that a human approved it for an agent, `human-only` that a person has to do it.
2. **Never push to `main`, force-push, delete a remote branch or push a tag** without a human's explicit go-ahead.
3. **Report the state when a session ends.** Comment on the issue: State, Done, Next, Blocked on, Where.
4. **Say who wrote it.** Every agent commit has a `Co-Authored-By` trailer with the model. Every issue, comment, pull request or review an agent posts through a person's account opens with a line that says so and names the tool, the model and the effort. `scripts/lib/post-disclosure.mjs` builds that line. Example:

   ```text
   > **Posted by an AI agent, not by <account>.** <tool>, model `<model>`, effort `<effort>`, acting on <account>'s behalf.
   ```

5. **Stop and ask a human** before a merge, a release, a write to production, a change to a saved data format or an API contract, or new spend.
6. **This repository is public.** Never write anything here that helps attackers, worries users about their data, shows how many users we have, or names unreleased features. Team knowledge goes into the private guide.

## Pull requests

- Titles are plain English without a prefix such as `fix:`. Fill in the template.
- Merge only with the guarded command, from a checkout of `main`. It refuses failing or missing checks and open review threads:

      node scripts/merge-pr.mjs --pr <number> --expected-head <full-sha> --merge

- When behavior described in README.md, CLAUDE.md or this file changes, update it in the same pull request. Search these files for the names you changed.
- Close a pull request only after a comment that says why.

## Commits and hooks

- [Conventional Commits](https://www.conventionalcommits.org/), a header of at most 72 characters, no em or en dashes.
- Before you push or build a branch with an outside contributor's commits, read its build files (`*.csproj`, `*.props`, `*.targets`, `GsPlugin.sln`, `global.json`, `NuGet.config`, `packages.config`) and any new package: the `pre-push` hook builds the branch on your machine. If something looks wrong, stop and ask.
- Never bypass a hook (`--no-verify`, `core.hooksPath`, editing the hook files). If a hook fails, fix the cause or ask.
- Never run `git stash` without a human's confirmation.
