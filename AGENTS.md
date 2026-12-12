# AGENTS.md

This is the single source of the working rules for every agent and tool in
gs-playnite (Claude Code, Codex, Cursor, Gemini CLI, Warp and anything else).
[CLAUDE.md](CLAUDE.md), [GEMINI.md](GEMINI.md), [WARP.md](WARP.md) and
`.cursor/rules/*.mdc` point here; keep the rules in this file and do not copy them
into those. The repository map, build commands and the plugin's non-obvious
behavior live in [CLAUDE.md](CLAUDE.md). Read both before you start.

The rules come from the gs-mono monorepo, which the same team works in, adapted to
this repository's C#/PowerShell tooling.

## Working agreement (all agents, all tools)

Three people (Ebrahim, Mehrad and Farzad) run agents in this repo from different
tools and models. These six rules keep everyone's work visible to the other two.

1. **Start from an issue.** Every unit of work has a GitHub issue assigned to a human owner. Start an existing issue only when it is labelled `agent-ready`, never `human-only` or still `triage`. If your human hands you work that has no issue, open one with the `triage` label and assign it to them before the first commit (see [Opening an issue](#opening-an-issue)). Claim the issue before you write code: comment `State: running` with your branch on it, and do not start one whose latest status is another session's `running`. One issue is one reviewable change; split anything that needs more than one PR.
2. **One issue, one branch, one draft PR.** Push the branch and open a draft PR whose body says `Fixes #<n>` when the work reaches a logical conclusion, and at the latest before the session ends. Do not push after every commit: every push starts a CI run. A work branch may be pushed without asking, with an explicit refspec (`git push -u origin HEAD:refs/heads/<branch>`); `main` never without a human's explicit go-ahead. The repo's `scripts/guard-git-push.mjs` hook allows only literal pushes such as `git push origin HEAD:refs/heads/<branch>`, denies force, delete and tag pushes, and asks in Claude Code and Cursor, or blocks in Codex, for `main`; commands that mention git, gh, merge or push must be literal and in the [allowed forms](#which-file-each-tool-reads).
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

`issue.md` holds Outcome, Acceptance criteria, Agent policy and Human owner. Keep the
command on one line: the push and merge guards deny a `\` line continuation.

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
full head SHA they reviewed. Without `--merge` it only checks.

    node scripts/merge-pr.mjs --pr <number> --expected-head <full-sha> --merge

It refuses a draft, a PR whose head is not the reviewed SHA or does not contain the
current `main`, a scheduled auto-merge, a missing `WORKFLOW_GATES` check (`build`,
`Analyze (csharp)`, `Analyze (actions)`, `analyze`), any failing or pending check
or status on the reviewed head (the one exception is a failing `Vercel` status whose
description is exactly `Deployment was blocked`, a preview blocked by Vercel's seat
policy, which it ignores), any unresolved review thread, bots included, and an
outstanding change request from a writer. Where GraphQL is unreachable it reads
review threads over REST instead. With `--require-cross-model` (or
`GS_MERGE_REQUIRE_CROSS_MODEL=true`; off by default) it also requires an
agent-authored head to carry an approval from a trusted person or a review from a
different model family. The gate recognizes only the agent names, models and
address domains listed in `scripts/lib/cross-model-review.mjs`; a `Co-Authored-By`
trailer naming any other model counts as a person, so that head needs a human
review rather than the gate. It merges with a merge commit, the method this repo uses.
Every `gh api` call it makes is pinned to `github.com`. The script and
`scripts/lib/cross-model-review.mjs` are the gs-mono profile from
game-scrobbler/devtools, unchanged except for `REPOSITORY` and `WORKFLOW_GATES`.

Never bypass a failing, pending or missing CI gate, or an unresolved review thread.
Do not use raw merge tools (`gh pr merge`, the merge API, a GitHub MCP merge tool),
auto-merge (turned off for this repository) or direct pushes to `main`, even where
hooks are inactive. `main` has no branch protection, so the
`scripts/block-raw-pr-merge.mjs` hook (Claude Code and Codex), the push guard in
Cursor and the guarded command are the only merge controls for agents. They deny
`gh pr merge`, `gh api` with any method but GET or with `-f`, `-F` or `--input`,
GraphQL mutations and GitHub MCP merge tools; a GET of `pulls/<n>/merge`, which only
reports whether the PR was merged, passes. Keep `WORKFLOW_GATES` in
`scripts/merge-pr.mjs` in sync with the PR workflows; its test reads every
`.yml`/`.yaml` workflow with a `pull_request` or `pull_request_target` trigger, in any
`on:` form, and fails when a workflow or job changes or a PR trigger gains a path filter.

## Commits and hooks

- Commit messages follow **Conventional Commits** (`type(scope): description`). Types: `feat`, `fix`, `chore`, `docs`, `refactor`, `test`, `perf`, `ci`, `build`, `style`, `revert`; no `wip`. Breaking changes: add `!` after type/scope. release-please builds the version bump and changelog from them.
- The header is 72 characters or fewer.
- **No em dashes (U+2014) or en dashes (U+2013)** in commit messages. Use a colon, comma, parentheses or a plain hyphen. The same goes for PR bodies, comments and docs you write.
- **Write git and gh commands literally.** The push and merge guards deny any command that mentions git, gh, GitHub, merge or push and uses `$(...)`, a variable, a pipe, a here-document or a shell wrapper ([allowed forms](#which-file-each-tool-reads)). Write a commit message to a file and run `git commit -F <file>`, or use `-m '<subject>' -m '<body>'`.
- `hooks/commit-msg.ps1` enforces all three, except that it skips messages that start with `Merge` or `Revert` (the ones Git generates), so check those by hand for dashes and the header length. It also skips the dash check while a merge, cherry-pick or revert is in progress (`MERGE_HEAD`, `CHERRY_PICK_HEAD` or `REVERT_HEAD`, as during a conflicted cherry-pick), because that text is someone else's. The type and description are checked on the header Git will store, so `fix:  ` (stored as `fix:`) is rejected. The dash check skips only what git will drop: comment lines (`core.commentChar`, `#` by default) and the `--verbose` diff below the scissors line when the editor ran (the hook cuts at the scissors line only when `commit.cleanup` is `scissors` or a `diff --git` line follows it, as with `--verbose`; text you type below a scissors line yourself is still checked), but not with `git commit -m` or `-F`, whose default cleanup keeps both. This holds with `commit.cleanup` unset or set, which the hook reads; Git does not pass a `--cleanup` flag to the hook, so an editor commit with `--cleanup=whitespace` or `--cleanup=verbatim` keeps comment lines the hook skipped, and you check those yourself. For an editor commit the header is measured after trailing ASCII whitespace is stripped, as Git does in every mode but verbatim (a `--cleanup=verbatim` flag is again invisible to the hook); without an editor Git has already cleaned the message, so it is measured as written; `hooks/pre-commit.ps1` checks C# formatting. Install them once per clone with `powershell -ExecutionPolicy Bypass -File scripts/setup-hooks.ps1`, run from the main worktree: in a linked worktree `.git` is a file, so the script cannot install there. Linked worktrees then share the clone's hooks.
- **Never bypass a hook**: no `--no-verify`, no `-n` on commit, no `core.hooksPath` override, no `HUSKY=0`-style environment switch, no editing or deleting the hook files in `hooks/` or `.git/hooks/` to get a commit through. If a hook fails, fix the cause; if it fails for an environmental reason you cannot fix, stop and ask your human. Never run `git stash` (push, pop, apply or drop) without your human's explicit confirmation. When a commit or other git step is blocked by unrelated local work, stop, say what blocks it, offer options (fix the blocker, change what is staged, let the human tidy up, split commits) and wait.
- **No shortcuts**: fix the root cause of a failing build, test or hook or ask; stage only what was asked; if you cannot finish cleanly, stop and ask.

## Which file each tool reads

| Tool                              | Reads                                             | Hook in this repo                                          |
| --------------------------------- | ------------------------------------------------- | ---------------------------------------------------------- |
| Claude Code (also inside T3 Code) | `CLAUDE.md`, which points to `AGENTS.md`          | `.claude/settings.json`: merge and push guards             |
| Codex (also inside T3 Code)       | `AGENTS.md`                                       | `.codex/hooks.json`: merge and push guards                 |
| Cursor                            | `.cursor/rules/*.mdc`, which point to `AGENTS.md` | `.cursor/hooks.json`: push guard, which also denies merges |
| Gemini CLI                        | `GEMINI.md`, which points to `AGENTS.md`          | none                                                       |
| Warp                              | `WARP.md`, which points to `AGENTS.md`            | none                                                       |
| Bots configured outside the repo  | Only their own instructions                       | none                                                       |

A bot that takes its instructions from its own settings (a chat bot, a review bot,
an automation runner) does not see this repo's files until it is told to. Its owner
adds one line to its instructions: "Before working in gs-playnite, read `AGENTS.md`
and follow its working agreement."

The hooks need Node.js on the machine. The push guard
(`scripts/guard-git-push.mjs`) and the merge hook use one strict allowlist
(`scripts/lib/command-allowlist.mjs`) that does not interpret shell. It asks two
questions of a shell command:

1. **Is it sensitive?** It is when its raw text, without case and without
   unquoting (and again with quote, backslash, backtick and caret characters
   deleted, so `g"i"t` counts), names `git`, `gh` or `hub`; contains `github`,
   `graphql`, `merge` or `push`; names a shell, an interpreter's inline or stdin
   code, an indirection (`eval`, `source`, `exec`, `xargs`, `env`, ...), a
   downloader or a decoder; or uses `$`, a backtick, parentheses, braces, a lone
   `&` or a glob in the program position. Anything else passes untouched.
2. **Is every part of it allowlisted?** A sensitive command must be bare words,
   single-quoted strings and double-quoted strings without `$`, backtick,
   backslash or `!`, joined only by `&&`, `||`, `;` and line breaks, with an
   optional trailing `> file` and `2>&1`. Pipes, input redirects, here-documents,
   substitutions, globs, `\` line continuations and PowerShell splatting are
   refused. Each command must then match an allowed form; otherwise it is denied
   and the message lists the forms:
   - `git push [-u] <remote> HEAD:refs/heads/<branch>` or `git push [-u] <remote> <branch>` (one literal ref; no force, delete, tags, mirror, `--all` or `--no-verify`);
   - read-only git (`status`, `log`, `diff`, `show`, `fetch`, `branch`, `rev-parse`, config reads, ...) and other local git (`add`, `commit`, `switch`, `restore`, `stash`, `worktree`, ...), with only `-C <dir>` and `--no-pager` before the subcommand;
   - gh reads (`pr view/list/checks/diff/status`, `issue view/list`, `run view/list/watch`, `gh api <literal path>` as a GET, read-only `gh api graphql -f query=...`) and gh writes that are not merges (`pr create/comment/edit/ready`, `issue create/comment/edit`, `label create`);
   - `node scripts/merge-pr.mjs ...`, `node --test ...`, `node <script file> ...`, `powershell -ExecutionPolicy Bypass -File <script>.ps1 ...` (this repo's PowerShell scripts), and other programs (`cd`, `dotnet`, `nuget`, `echo`, `cat`, `grep`, ...) whose arguments mention git, GitHub, merge or push only inside a file path.

A `cd <dir>` moves only the commands chained after it with `&&`. A literal push in
an allowed form then gets the checks that do not depend on shell: the destination
is not `main` or `master`, the remote is configured, and the checkout's
configuration cannot widen or redirect it (effective `push.followTags`, a mirror
remote, a local tag of the source's name, submodule recursion, and for a
branch-only refspec `remote.<name>.push` or `push.default=upstream`). When one
fails, Claude Code and Cursor show an approval prompt; Codex hooks cannot ask, so
there the hook denies and a human runs that push. The checks read the checkout
before the command runs, so a push chained after a git command that can create a
tag or switch, move or rename a branch (`tag`, `branch`, `checkout`, `switch`,
`reset`, `fetch`, `pull`, `stash` and similar) also needs intervention: run the push
as its own command. Committing before a push in the same command is fine. A `~` the
shell would not expand (quoted, or under cmd.exe) makes the directory unknown, and
so does a bare relative `cd` target (`cd work`, which Bash may resolve through
`CDPATH`; write `cd ./work` or an absolute path); a `git -C` path with `..` is resolved through the filesystem the way Git resolves it.
`--no-verify` is refused only as an option of a command that runs hooks, not as a
search pattern. A command outside the allowlist, including one with a carriage
return or whitespace other than spaces, tabs and line feeds outside quotes, is
denied in every tool.

Both hooks fail closed (`scripts/lib/hook-runner.mjs`). One 10-second deadline
covers reading the input and deciding; the decision runs in a child process that is
killed at the deadline, together with the Git processes it started. Its answer
counts only when it exits with code 0. Unreadable input, an exception, a result that is neither
silence nor a well-formed ask or deny, or no answer in time prints a denial. When
node itself cannot start, Claude Code blocks through `"onFailure": "block"` and a
30-second timeout on both hooks (Claude Code v2.1.295 or later). The Codex
registrations print a reason on stderr and exit 2, which Codex reads as a block:
`command` does it with `||` for POSIX shells, and `commandWindows` with `$?` and
`$LASTEXITCODE`, since Windows PowerShell 5.1 has no `||`. Two gaps remain: an
older Claude Code ignores `onFailure`, and Cursor lets the command run when the hook
cannot start, crashes or times out. Cursor's `failClosed` would close that, but it
also blocks on empty output, which is how this hook says it has no objection. Both hook registrations also cover GitHub MCP tools: file
and ref writers with a protected or implicit target, tag refs, ref deletions and
forced updates need intervention, and merge tools are denied. Cursor runs the push
guard as its `beforeShellExecution` and `beforeMCPExecution` hooks; for MCP calls
it answers `deny`, because Cursor does not honor `ask` there, and it denies MCP
merges since Cursor has no separate merge hook. Neither hook is a sandbox: a push
or merge in a script file, a git alias or a program that never names the verb is
not seen. The ported scripts and their tests are the gs-mono versions; see gs-mono's
`docs/development/TEAM_WORKFLOW.md` for the full behavior.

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
