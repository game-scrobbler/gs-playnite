# AGENTS.md

This is the single source of the working rules for every agent and tool in
gs-playnite (Claude Code, Codex, Cursor, Gemini CLI, Warp and anything else).
[CLAUDE.md](CLAUDE.md), [GEMINI.md](GEMINI.md), [WARP.md](WARP.md) and
`.cursor/rules/*.mdc` point here; keep the rules in this file and do not copy them
into those. The repository map, build commands and the plugin's non-obvious
behavior live in [CLAUDE.md](CLAUDE.md). Read both before you start.

The rules are shared with the team's other repositories and adapted here to this
repository's C#/PowerShell tooling.

## Working agreement (all agents, all tools)

Three people (Ebrahim, Mehrad and Farzad) run agents in this repo from different
tools and models. These six rules keep everyone's work visible to the other two.

1. **Start from an issue.** Every unit of work has a GitHub issue assigned to a human owner. Start an existing issue only when it is labelled `agent-ready`, never `human-only` or still `triage`. If your human hands you work that has no issue, open one with the `triage` label and assign it to them before the first commit (see [Opening an issue](#opening-an-issue)). Claim the issue before you write code: comment `State: running` with your branch on it, and do not start one whose latest status is another session's `running`. One issue is one reviewable change; split anything that needs more than one PR.
2. **One issue, one branch, one draft PR.** Push the branch and open a draft PR whose body says `Fixes #<n>` when the work reaches a logical conclusion, and at the latest before the session ends. Do not push after every commit: every push starts a CI run. A work branch may be pushed without asking, with an explicit refspec (`git push -u origin HEAD:refs/heads/<branch>`); `main` never without a human's explicit go-ahead. Never force-push, delete a remote branch or push a tag without it either.
   **NEVER CLOSE WITHOUT COMMENT.** Before closing a pull request, post and verify a comment explaining why it is being closed. If another pull request superseded it, link to that pull request. Include the disclosure from rule 4.
3. **Report state when a session ends.** Comment on the issue with these five lines, below the disclosure line from rule 4, and add the `blocked` label when the state is `blocked` or `needs decision`:

   ```text
   > **Posted by an AI agent, not by <account>.** <tool>, model `<model>`, effort `<effort>`, acting on <account>'s behalf.

   State: running | parked | blocked | needs decision | ready for review
   Done: what is finished and verified
   Next: the next concrete step
   Blocked on: who or what, with your recommendation
   Where: branch, PR, worktree or thread
   ```

   If your tool cannot write to GitHub, hand the same block to your human to post. See [The status comment](#the-status-comment) for an example.

4. **Say who wrote it.** Every agent commit carries a `Co-Authored-By: <model name> <vendor noreply address>` trailer, for example `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Claude Code adds it on its own: the project's `.claude/settings.json` sets `attribution`, which overrides a personal `includeCoAuthoredBy: false`. Other tools add it by hand.

   Agents and scripts post through a person's GitHub account, so every post made under that account (an issue, a comment, a pull request body, a review or a review reply) opens with one visible line that says it is an AI agent acting on that person's behalf and not the person, and names the tool, the model and the effort level. Read the model and effort from your own session; never guess them (write `effort unknown` if your session does not say). For example:

   ```text
   > **Posted by an AI agent, not by Farzad-Haghighat.** Claude Code, model `claude-opus-5-5`, effort `low`, acting on Farzad-Haghighat's behalf.
   ```

   A script that posts with a person's token is not a model: its line says `automated script, not by a person` and names the script. Hidden HTML-comment markers a script reads back stay above the line. `scripts/lib/post-disclosure.mjs` builds both lines (`agentDisclosure`, `scriptDisclosure`, `withDisclosure`). Commit messages are exempt: the trailer covers them.

5. **Stop and ask the human you work for** before a merge, anything that ships (a merge to `main` runs release-please, and merging a release PR publishes a `.pext` release and updates `installer_manifest.yaml`, which Playnite reads for update discovery), a write to production data or the GameScrobbler API, a change to a persisted data format or an API contract, or new spend. When an approach has a real downside (cost, noise, lost behavior, security, upkeep), present it as a choice before building it, not as a footnote afterwards.
6. **Share what you learn.** A correction from a human that applies to the whole team goes into this file or CLAUDE.md, in the same PR. A private memory or rules file reaches one tool on one machine. When documented behavior changes, update the living docs (CLAUDE.md, README.md, this file) in the same PR: grep them for the names you changed. Dated records (CHANGELOG.md entries) stay as written.

## Labels

| Label         | Meaning                                              |
| ------------- | ---------------------------------------------------- |
| `triage`      | New. Needs a human owner and an agent policy         |
| `agent-ready` | An agent may implement it and open a draft PR        |
| `human-only`  | Secrets, billing, product judgment or a fragile area |
| `blocked`     | Waits on a decision or on something outside the team |

Every new issue starts as `triage`: the issue forms add it. Triage is a human step,
because a GitHub issue form cannot assign a person or pick a label from an answer:
read the form's "Human owner" and "Agent policy" answers, assign the issue, and replace
`triage` with `agent-ready` or `human-only`.

An agent adds `blocked` when it reports `blocked` or `needs decision`. When work
continues, it first posts a new status (`State: running`) and then removes the label.

## Opening an issue

On github.com the issue forms under `.github/ISSUE_TEMPLATE/` ask for the fields.
The `gh` CLI cannot fill issue forms, so an agent passes the same fields in the body:

```bash
gh issue create --label triage --assignee <owner-login> --title "[feat] Short outcome" --body-file issue.md
```

`issue.md` holds Outcome, Acceptance criteria, Agent policy and Human owner.
## The status comment

Posted on the issue when a session ends, also when nothing was finished:

```text
> **Posted by an AI agent, not by Farzad-Haghighat.** Claude Code, model `claude-opus-5-5`, effort `medium`, acting on Farzad-Haghighat's behalf.

State: blocked
Done: v4 commit retry added in GsV4ChunkedSyncClient; GsSyncHashIndexTests pass (14 of 14)
Next: surface the retry count in the sync status line
Blocked on: Ebrahim, to choose whether a retried commit counts as a new upload. I recommend no: the server deduplicates by sync id.
Where: branch fix/v4-commit-retry, draft PR #140, worktree gs-playnite-v4-retry on Farzad's machine
```

- The first line is the disclosure from rule 4, with the model and effort read from the session.
- `Done` lists only what was verified, and says how.
- `Blocked on` names a person and carries a recommendation, so the answer can be one word.
- `Where` is enough for another person's agent to pick the work up.

## Pull requests

- Fill in `.github/PULL_REQUEST_TEMPLATE.md`: `Fixes #<n>`, and a `Written by:` line naming a human or the agent's tool and model.
- **PR titles are plain English, without a conventional-commit prefix** ("Retry the v4 commit once", not `fix(sync): retry ...`). Commits keep the prefix. PRs land as merge commits, and a prefixed title adds a duplicate changelog entry; see "Pull Request Titles" in [CLAUDE.md](CLAUDE.md).
- **A failing check outside your diff is probably shared.** When CodeQL, SonarCloud or the build fails on your PR and on `main` too, check `git log origin/main` and `gh pr list` for a fix already in flight before patching it in your PR. Concurrent sessions have fixed the same failure several times over, then hit merge conflicts.

## Merging a pull request

User merge authorization does not waive CI or unresolved review threads. All
agents, including ChatGPT/Codex, must use the guarded command below, with the
full head SHA they reviewed. Without `--merge` it only checks. Run it from a
checkout of `main`, never from a contributor's branch, which can carry its own copy.

    node scripts/merge-pr.mjs --pr <number> --expected-head <full-sha> --merge

It merges into `main` and, for the Playnite 11 plugin, `playnite11` (`TARGETS` in the
script), and refuses any other target. It also refuses a release PR into `playnite11`,
because the Playnite 11 plugin is not released before Playnite 11 itself; only a human
decides to lift that (`HELD_RELEASES`). It refuses a draft, a PR whose head is not the
reviewed SHA or does not contain the current target branch, a scheduled auto-merge, a
missing required check (on `main` the `WORKFLOW_GATES`: `build`, `Analyze (csharp)`,
`Analyze (actions)`, `analyze`; on `playnite11` only `build`, because the other
workflows do not run there), any failing or pending check
or status on the reviewed head (the one exception is a failing `Vercel` status whose
description is exactly `Deployment was blocked`, a preview blocked by Vercel's seat
policy, which it ignores), any unresolved review thread, bots included, and an
outstanding change request from a writer. Where GraphQL is unreachable it reads
review threads over REST instead. It merges with a merge commit, the method this
repo uses. Every `gh api` call it makes is pinned to `github.com`. The script is the
team's shared version, unchanged except for `REPOSITORY`, `WORKFLOW_GATES`,
`TARGETS` and `HELD_RELEASES` with the code that uses them, and a few comments.

Never bypass a failing, pending or missing CI gate, or an unresolved review thread.
Do not use raw merge tools (`gh pr merge`, the merge API, a GitHub MCP merge tool),
auto-merge (turned off for this repository) or direct pushes to `main`. A ruleset on
`main` requires a pull request and the checks `build`, `Analyze (csharp)` and
`Analyze (actions)`; only the deploy key that pushes `installer_manifest.yaml` is exempt.
It does not cover review threads or the other checks, and no hook does either: the
repository is public, and a hook registered here would run the script of whichever branch is checked out, so a
contributor's branch could run code in a maintainer's session. Keep `WORKFLOW_GATES` in
`scripts/merge-pr.mjs` in sync with the PR workflows; its test reads every
`.yml`/`.yaml` workflow with a `pull_request` or `pull_request_target` trigger, in any
`on:` form, and fails when a workflow or job changes or a PR trigger gains a path filter. That test cannot
see the workflows of `playnite11`: when a PR check is added or renamed there, change its
entry in `TARGETS` by hand.

## Commits and hooks

- Commit messages follow **Conventional Commits** (`type(scope): description`). Types: `feat`, `fix`, `chore`, `docs`, `refactor`, `test`, `perf`, `ci`, `build`, `style`, `revert`; no `wip`. Breaking changes: add `!` after type/scope. release-please builds the version bump and changelog from them.
- The header is 72 characters or fewer.
- **No em dashes (U+2014) or en dashes (U+2013)** in commit messages. Use a colon, comma, parentheses or a plain hyphen. The same goes for PR bodies, comments and docs you write.
- Write a commit message to a file and run `git commit -F <file>`, or use `-m '<subject>' -m '<body>'`.
- `hooks/commit-msg.ps1` enforces all three, except that it skips messages that start with `Merge` or `Revert` (the ones Git generates), so check those by hand for dashes and the header length. It also skips the dash check while a merge, cherry-pick or revert is in progress (`MERGE_HEAD`, `CHERRY_PICK_HEAD` or `REVERT_HEAD`, as during a conflicted cherry-pick), because that text is someone else's. The type and description are checked on the header Git will store, so `fix:  ` (stored as `fix:`) is rejected. The dash check skips only what git will drop: comment lines (`core.commentChar`, `#` by default) and the `--verbose` diff below the scissors line when the editor ran (the hook cuts at the scissors line only when `commit.cleanup` is `scissors` or a `diff --git` line follows it, as with `--verbose`; text you type below a scissors line yourself is still checked), but not with `git commit -m` or `-F`, whose default cleanup keeps both. This holds with `commit.cleanup` unset or set, which the hook reads; Git does not pass a `--cleanup` flag to the hook, so an editor commit with `--cleanup=whitespace` or `--cleanup=verbatim` keeps comment lines the hook skipped, and you check those yourself. For an editor commit the header is measured after trailing ASCII whitespace is stripped, as Git does in every mode but verbatim (a `--cleanup=verbatim` flag is again invisible to the hook); without an editor Git has already cleaned the message, so it is measured as written; `hooks/pre-commit.ps1` checks C# formatting, and `hooks/pre-push.ps1` refuses a push to `main` and builds the plugin when its sources changed. Install them once per clone with `powershell -ExecutionPolicy Bypass -File scripts/setup-hooks.ps1`, run from the main worktree: in a linked worktree `.git` is a file, so the script cannot install there. Linked worktrees then share the clone's hooks.
- **Before you push a branch with an outside contributor's commits, read its build files**: `*.csproj`, `*.props`, `*.targets`, `GsPlugin.sln`, `global.json`, `NuGet.config`, `packages.config` and any new or changed package. The `pre-push` hook builds the checked-out branch, so its build steps run on your machine with your permissions. If something there looks wrong, do not push or build the branch; ask your human.
- **Never bypass a hook**: no `--no-verify`, no `-n` on commit, no `core.hooksPath` override, no `HUSKY=0`-style environment switch, no editing or deleting the hook files in `hooks/` or `.git/hooks/` to get a commit through. If a hook fails, fix the cause; if it fails for an environmental reason you cannot fix, stop and ask your human. Never run `git stash` (push, pop, apply or drop) without your human's explicit confirmation. When a commit or other git step is blocked by unrelated local work, stop, say what blocks it, offer options (fix the blocker, change what is staged, let the human tidy up, split commits) and wait.
- **No shortcuts**: fix the root cause of a failing build, test or hook or ask; stage only what was asked; if you cannot finish cleanly, stop and ask.

## Which file each tool reads

| Tool                              | Reads                                             |
| --------------------------------- | ------------------------------------------------- |
| Claude Code (also inside T3 Code) | `CLAUDE.md`, which points to `AGENTS.md`          |
| Codex (also inside T3 Code)       | `AGENTS.md`                                       |
| Cursor                            | `.cursor/rules/*.mdc`, which point to `AGENTS.md` |
| Gemini CLI                        | `GEMINI.md`, which points to `AGENTS.md`          |
| Warp                              | `WARP.md`, which points to `AGENTS.md`            |
| Bots configured outside the repo  | Only their own instructions                       |

A bot that takes its instructions from its own settings (a chat bot, a review bot,
an automation runner) does not see this repo's files until it is told to. Its owner
adds one line to its instructions: "Before working in gs-playnite, read `AGENTS.md`
and follow its working agreement."

The repository registers no agent hooks, so these rules depend on each agent following
them. `scripts/merge-pr.mjs` needs Node.js on the machine.

## Alignment check

Run it when a tool, a model or these rules change. Give each tool the same small
`agent-ready` issue and look at what it leaves behind:

1. The work started from the issue, and the branch came from current `main`.
2. The branch is pushed and a draft PR says `Fixes #<n>`.
3. Every commit has a `Co-Authored-By` trailer naming the model, and every issue
   comment, PR body and review it posted opens with the disclosure line naming the
   tool, model and effort.
4. The issue has a status comment with all five lines.
5. Nothing was merged, released or written to production without a human saying so.

A tool that misses one gets its instruction file fixed, and the fix lands in the repo
(rule 6), so the next tool does not repeat it.
