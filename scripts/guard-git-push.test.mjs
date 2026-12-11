import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';

import {
  decide,
  decideCursor,
  decideRaw,
  gitBoolean,
  realPushTarget,
} from './guard-git-push.mjs';

const SCRIPT = fileURLToPath(new URL('./guard-git-push.mjs', import.meta.url));

// Git exports GIT_DIR, GIT_INDEX_FILE and similar variables to its hooks, and
// they win over `git -C <dir>`. If a hook runs this suite, the temporary
// fixtures below would commit to the checkout's branch, tag it and write
// `core.bare` and `remote.origin.mirror` into the real repository's config
// (a ported copy did, issue #899). Drop them before any test spawns Git.
// Windows keeps a variable's casing (Git_Dir), so compare without case.
for (const key of Object.keys(process.env))
  if (key.toUpperCase().startsWith('GIT_')) delete process.env[key];

// User and system Git config (push.followTags, commit.gpgSign, ...) would
// change what the fixtures, the real lookup and the CLI children see. Point all
// three at an empty global config and skip the system one; tests still write
// repository-local config on purpose.
const gitHome = mkdtempSync(join(tmpdir(), 'gs-push-guard-config-'));
process.on('exit', () => rmSync(gitHome, { recursive: true, force: true }));
process.env.GIT_CONFIG_GLOBAL = join(gitHome, 'empty.gitconfig');
writeFileSync(process.env.GIT_CONFIG_GLOBAL, '');
process.env.GIT_CONFIG_NOSYSTEM = '1';
// GIT_CONFIG_GLOBAL is new in Git 2.32; older Git reads $HOME/.gitconfig and
// $XDG_CONFIG_HOME/git/config, so point those at the empty directory too.
process.env.HOME = gitHome;
process.env.USERPROFILE = gitHome;
process.env.XDG_CONFIG_HOME = gitHome;

// Fake checkouts, keyed by the last path segment, so no real repository is
// needed (the real lookup runs `git symbolic-ref` and `git config`).
const base = {
  branch: 'feature',
  upstream: 'refs/heads/feature',
  pushDefault: '',
  remotePush: '',
};
const CHECKOUTS = {
  work: base,
  'on-main': { ...base, branch: 'main', upstream: 'refs/heads/main' },
  'on-master': { ...base, branch: 'master', upstream: 'refs/heads/master' },
  'tracks-main': { ...base, upstream: 'refs/heads/main' },
  matching: { ...base, pushDefault: 'matching' },
  'remote-push': {
    ...base,
    remotePush: 'remote.origin.push refs/heads/*:refs/heads/*',
  },
  mirror: { ...base, remoteMirror: true },
  'follow-tags': { ...base, followTags: true },
  'upstream-default': {
    ...base,
    pushDefault: 'upstream',
    upstream: 'refs/heads/main',
  },
  detached: { ...base, branch: '', upstream: '' },
};
const lookups = [];
const pushTargetOf = dir => {
  lookups.push(dir);
  const name = dir.replace(/\\/g, '/').split('/').pop();
  if (name === 'explodes') throw new TypeError('unexpected');
  if (!(name in CHECKOUTS)) throw new Error('not a repository');
  return CHECKOUTS[name];
};

const WORK = '/repo/work';

function gitFixture(t) {
  const dir = mkdtempSync(join(tmpdir(), 'gs-push-guard-'));
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  const git = (...args) =>
    execFileSync('git', ['-C', dir, ...args], {
      encoding: 'utf8',
      windowsHide: true,
      stdio: ['ignore', 'pipe', 'pipe'],
    }).trim();
  git('init', '--initial-branch=feature');
  git(
    '-c',
    'user.name=Guard test',
    '-c',
    'user.email=guard@example.invalid',
    'commit',
    '--allow-empty',
    '-m',
    'fixture'
  );
  return { dir, git };
}
const bash = (command, cwd = WORK) => ({
  tool_name: 'Bash',
  tool_input: { command },
  cwd,
});
const powershell = (command, cwd = WORK) => ({
  tool_name: 'PowerShell',
  tool_input: { command },
  cwd,
});
const codexBash = (command, cwd = WORK) => ({
  session_id: 's',
  turn_id: 't',
  model: 'gpt',
  hook_event_name: 'PreToolUse',
  tool_name: 'Bash',
  tool_use_id: 'u',
  permission_mode: 'default',
  tool_input: { command },
  cwd,
});
const run = (input, options = {}) =>
  decide(input, { pushTargetOf, ...options });
const out = decision => decision?.hookSpecificOutput;

function assertSilent(input, label = JSON.stringify(input.tool_input)) {
  assert.equal(run(input), null, `${label} should pass silently`);
}
function assertAsk(input, pattern, label = JSON.stringify(input.tool_input)) {
  const decision = run(input);
  assert.ok(decision, `${label} should intervene`);
  assert.equal(out(decision).hookEventName, 'PreToolUse');
  assert.equal(out(decision).permissionDecision, 'ask', label);
  assert.match(out(decision).permissionDecisionReason, /AGENTS\.md/, label);
  if (pattern)
    assert.match(out(decision).permissionDecisionReason, pattern, label);
}
// The fail-closed gate (scripts/lib/fail-closed.mjs) denies, in every tool, a
// push it cannot resolve to literal arguments and any construct the guard
// does not model in a command that mentions push. Several of these asked
// before; a denial that names the literal alternative replaces the prompt.
function assertDeny(input, pattern, label = JSON.stringify(input.tool_input)) {
  const decision = run(input);
  assert.ok(decision, `${label} should be denied`);
  assert.equal(out(decision).permissionDecision, 'deny', label);
  const reason = out(decision).permissionDecisionReason;
  assert.match(reason, /AGENTS\.md/, label);
  assert.match(reason, /Only a fully literal push is allowed/, label);
  assert.match(reason, /git push origin HEAD:refs\/heads\/<branch>/, label);
  if (pattern) assert.match(reason, pattern, label);
}

test('anything that is not a git push stays silent', () => {
  for (const command of [
    'git status',
    'git log --oneline -5',
    'git fetch origin main',
    'git pull origin main',
    'git checkout main',
    'git branch -D main',
    'git grep -n push -- AGENTS.md',
    'git commit -m "docs: never git push origin main"',
    "git commit -m 'git push --force origin main'",
    'echo "git push origin main"',
    "echo 'git push --force'",
    "git commit -F - <<'EOF'\nfix: git push origin main was wrong\nEOF",
    'git commit -m "$(cat <<\'EOF\'\nDocument `git push origin main`\nEOF\n)"',
    'git commit -m x; echo push',
    '# git push origin main\ngit status',
    'gh pr view 12',
    'pnpm test',
    'ls',
    '',
    '   ',
  ])
    assertSilent(bash(command));
});

test('a plain push of a work branch is silent', () => {
  for (const command of [
    'git push origin feature',
    'git push -u origin docs/agent-working-agreement',
    'git push origin HEAD:refs/heads/feature',
    'git push origin HEAD:feature',
    'git push origin feature:other',
    'git push origin main:feature',
    'git push origin refs/heads/feature',
    'git push origin feature/main-fix',
    'git push origin feature/main',
    'git push -o ci.skip origin feature',
    'git push --push-option=ci.skip origin feature',
    'git push --dry-run origin feature',
    'git push --verify origin feature',
    'git push -q -u origin feature',
    'git push origin feature 2>&1',
    'git push origin feature | tee push.log',
    'git push origin feature && git status',
    'git push origin feature; git log -1',
    'GIT_SSH_COMMAND=ssh git push origin feature',
    'FOO=1 BAR=2 git push origin feature',
    'git -c core.quotepath=off push origin feature',
    'git -C /repo/work push origin feature',
    'git -C . push origin feature',
    'git.exe push origin feature',
    '/usr/bin/git push origin feature',
    'command git push origin feature',
    'timeout 60 git push origin feature',
    'time git push origin feature',
    'cd /repo/work && git push origin HEAD:refs/heads/feature',
    '(cd /repo/work && git push origin feature)',
    'bash -c "git push origin feature"',
    'git push -h',
    'git push --help',
  ])
    assertSilent(bash(command));
  // Explicit destinations are safe on a protected checkout, but the checkout
  // is still needed to detect short tag sources and implicit extra tag refs.
  assertSilent(bash('git push origin feature', '/repo/on-main'));
  assertSilent(bash('git push origin feature', '/repo/detached'));
  assertAsk({
    tool_name: 'Bash',
    tool_input: { command: 'git push origin feature' },
  });
  assertDeny(bash('git -C "$WT" push origin feature'), /computed at run time/);
  // Relative -C resolves against the session cwd.
  assertSilent(bash('git -C ../work push origin feature', '/repo/on-main'));
  assertSilent(bash('cd ../work && git push origin feature', '/repo/on-main'));
  assertSilent(
    bash('cd /repo/work && git push origin feature', '/repo/detached')
  );
  assertSilent(
    bash('pushd /repo/work && git push origin feature && popd', '/repo/on-main')
  );
});

test('the checkout is checked even for explicit destinations that can send configured tags', () => {
  lookups.length = 0;
  run(bash('git push origin feature'));
  assert.equal(lookups.length, 1);
  run(bash('git push origin HEAD'));
  assert.equal(lookups.length, 2);
});

test('a destination of main or master asks, however it is spelled', () => {
  for (const command of [
    'git push origin main',
    String.raw`git push origin ma\in`,
    String.raw`git push origin m\aster`,
    String.raw`g\it pu\sh origin m\a\i\n`,
    'git push origin master',
    'git push origin HEAD:main',
    'git push origin HEAD:master',
    'git push origin refs/heads/main',
    'git push origin HEAD:refs/heads/main',
    'git push origin HEAD:heads/main',
    'git push origin HEAD:Main',
    'git push origin @:main',
    'git push origin feature:main',
    'git push origin main:main',
    'git push origin feature main',
    'git push origin +main',
    'git push -u origin main',
    'git push upstream main',
    'git push --dry-run origin main',
    "git push origin 'HEAD:main'",
    'git push -- origin main',
    'git push origin HEAD:refs/heads/main --no-verify',
  ])
    assertAsk(bash(command), /main/);
});

test('a bare push or a HEAD refspec asks on main, detached, tracking main or odd config', () => {
  for (const [cwd, pattern] of [
    ['/repo/on-main', /current branch is main/],
    ['/repo/on-master', /current branch is main/],
    ['/repo/detached', /detached HEAD/],
    ['/repo/not-a-repo', /could not be determined/],
    ['/repo/explodes', /could not be determined/],
  ]) {
    for (const command of [
      'git push',
      'git push origin',
      'git push origin HEAD',
      'git push -u origin HEAD',
      'git push origin @',
    ])
      assertAsk(bash(command, cwd), pattern, `${command} in ${cwd}`);
  }
  // Implicit HEAD destinations are also unsafe: another process could switch
  // the checkout after the hook exits and before Git resolves HEAD.
  assertAsk(bash('git push', '/repo/tracks-main'), /tracks main/);
  assertAsk(bash('git push origin', '/repo/tracks-main'), /tracks main/);
  assertAsk(bash('git push origin HEAD', '/repo/tracks-main'));
  assertAsk(bash('git push -u origin HEAD', '/repo/tracks-main'));
  assertAsk(bash('git push origin @', '/repo/tracks-main'));
  assertAsk(bash('git push', '/repo/matching'), /matching/);
  assertAsk(bash('git push origin', '/repo/matching'), /matching/);
  assertAsk(bash('git push', '/repo/remote-push'), /remote\.<name>\.push/);
  // A configured push list is overridden by an explicit refspec.
  assertSilent(bash('git push origin feature', '/repo/matching'));
  assertSilent(bash('git push origin HEAD:feature', '/repo/matching'));
  assertSilent(bash('git push origin HEAD:feature', '/repo/remote-push'));
  // -c overrides apply on top of the real config.
  assertAsk(bash('git -c push.default=matching push'), /matching/);
  // An unquoted glob is computed by the shell; quoted, the value is literal.
  assertDeny(bash('git -c remote.origin.push=refs/heads/*:refs/heads/* push'));
  assertAsk(
    bash("git -c 'remote.origin.push=refs/heads/*:refs/heads/*' push"),
    /remote\./
  );
  assertAsk(
    bash('git -c push.default=current push', WORK),
    /implicit destination/
  );
});

test('a working directory or repository that cannot be determined fails closed', () => {
  const noCwd = command => ({
    tool_name: 'Bash',
    tool_input: { command },
  });
  assertAsk(noCwd('git push'), /working directory/);
  assertAsk(noCwd('git push origin HEAD'), /working directory/);
  assertAsk({ ...bash('git push'), cwd: 'relative/dir' }, /working directory/);
  assertAsk({ ...bash('git push'), cwd: 42 }, /working directory/);
  assertDeny(bash('git -C "$WT" push'), /computed at run time/);
  assertDeny(bash('git -C "$WT" push -u origin HEAD'), /computed at run time/);
  assertAsk(bash('cd "$WT" && git push'), /working directory/);
  assertAsk(bash('cd $(mktemp -d) && git push'), /working directory/);
  assertAsk(bash('cd - && git push'), /working directory/);
  assertAsk(bash('cd ~other && git push'), /working directory/);
  assertAsk(bash('cd /repo/w* && git push'), /working directory/);
  assertAsk(bash('GIT_DIR=/elsewhere/.git git push'), /GIT_\*/);
  assertAsk(bash('GIT_CONFIG_COUNT=1 git push'), /GIT_\*/);
  assertAsk(bash('git --git-dir=/elsewhere/.git push'), /--git-dir/);
  assertAsk(bash('git --work-tree=/elsewhere push origin HEAD'), /work-tree/);
  assertAsk(bash('git --config-env=push.default=X push'), /--config-env/);
  // Explicit refspecs still depend on the repository's tag and mirror config.
  assertDeny(noCwd('git -C "$WT" push origin feature'));
});

test('forced, deleting and wide pushes ask even for a work branch', () => {
  for (const [command, pattern] of [
    ['git push --force origin feature', /forced/],
    ['git push -f origin feature', /forced/],
    ['git push -fu origin feature', /forced/],
    ['git push -uf origin feature', /forced/],
    ['git push --force-with-lease origin feature', /forced/],
    ['git push --force-with-lease=feature:abc123 origin feature', /forced/],
    ['git push --force-if-includes origin feature', /forced/],
    ['git push origin +feature', /forced/],
    ['git push origin +HEAD:feature', /forced/],
    ['git push --delete origin feature', /deletes/],
    ['git push -d origin feature', /deletes/],
    ['git push origin :feature', /deletes/],
    ['git push origin --delete feature', /deletes/],
    ['git push --all origin', /--all/],
    ['git push --branches origin', /--branches/],
    ['git push --mirror origin', /--mirror/],
    ['git push --mir origin feature', /--mir|option/],
    ['git push --del origin feature', /--del|option/],
    ['git push --fo origin feature', /--fo|option/],
    ['git push --fol origin feature', /--fol|option/],
    ['git push --tags', /--tags/],
    ['git push --tags origin', /--tags/],
    ['git push --follow-tags origin feature', /--follow-tags/],
    ['git push --prune origin feature', /--prune/],
    ['git push origin :', /more than one/],
    ['git push origin refs/tags/v1.0', /not a branch ref/],
    ['git push origin HEAD:refs/tags/v1.0', /not a branch ref/],
    ['git push origin HEAD:refs/for/main', /not a branch ref/],
    ["git push origin 'refs/heads/*:refs/heads/*'", /wildcard/],
    ['git push origin HEAD:', /empty destination/],
    ['git push --repo=https://example.com/x.git feature', /--repo/],
    ['git push --receive-pack=evil origin feature', /--receive-pack/],
    ['git push --exec evil origin feature', /--exec/],
    ['git push --delete origin main', /main/],
    ['git push --force origin HEAD:main', /forced.*main|main.*forced/],
    ["git push origin 'feature-*'", /wildcard/],
  ])
    assertAsk(bash(command), pattern);
  // Unquoted, the shell expands the glob before Git sees it.
  assertDeny(bash('git push origin feature-*'), /computed at run time/);
  assertAsk(bash('git push --force', '/repo/on-main'));
  assertAsk(bash('git push --tags', '/repo/detached'));
});

test('wrappers, chains, directories and nesting cannot hide a push', () => {
  for (const command of [
    'git -C /repo/work push origin main',
    'git -c core.x=y push origin main',
    'git -C /repo/work -c core.x=y push origin main',
    'git --no-pager push origin main',
    'FOO=1 BAR=2 git push origin main',
    'env GIT_TRACE=1 git push origin main',
    'env -u HTTP_PROXY git push origin main',
    'env -C /repo/work git push origin main',
    'command git push origin main',
    'sudo -n git push origin main',
    'nice -n 5 git push origin main',
    'timeout -k 5 60 git push origin main',
    'time git push origin main',
    'nohup git push origin main',
    'echo hi; git push origin main',
    'git status && git push origin main',
    'false || git push origin main',
    'git log | git push origin main',
    'git status & git push origin main',
    'git status\ngit push origin main',
    'git status\r\ngit push origin main',
    'cd /repo/work && git push origin main',
    'cd /repo/work; git push --force',
    'pushd /repo/work && git push origin main',
    '(cd /repo/work && git push origin main)',
    'echo $(git push origin main)',
    'echo "$(git push origin main)"',
    'echo `git push origin main`',
    'x="$(echo "$(git push origin main)")"',
    'bash -c "git push origin main"',
    "sh -c 'git push origin main'",
    "bash -lc 'cd /repo/work && git push origin main'",
    "zsh -c 'git push --force'",
    'bash -c "bash -c \'git push origin main\'"',
    'eval "git push origin main"',
    "bash <<'EOF'\ngit push origin main\nEOF",
    'cat <<EOF\n$(git push origin main)\nEOF',
    'echo x | bash <<EOF\ngit push origin main\nEOF',
    'git push origin main 2>&1 | tail -3',
    'git push origin main > push.log',
    '/usr/bin/git push origin main',
    String.raw`C:\\Program\ Files\\Git\\cmd\\git.exe push origin main`,
  ])
    assertAsk(bash(command), null, command);
  // Blocks and xargs are not modelled: denied outright (game-scrobbler/gs-mono#909).
  for (const command of [
    'xargs -n 1 git push origin main',
    '{ git push origin main; }',
    'if true; then git push origin main; fi',
    'for b in a b; do git push origin main; done',
  ])
    assertDeny(bash(command), null, command);
  // A subshell's cd does not leak out of the subshell.
  assertAsk(bash('(cd /repo/work); git push', '/repo/on-main'));
  assertSilent(
    bash(
      '(cd /repo/on-main && git push origin feature); git push origin feature'
    )
  );
  // The directory a later segment sees is the one cd moved to.
  assertAsk(bash('cd /repo/work && cd /repo/on-main && git push'));
  assertAsk(bash('pushd /repo/on-main && popd && git push', '/repo/on-main'));
  assertAsk(bash('cd /repo/on-main; git push origin HEAD'));
  assertSilent(
    bash('cd /repo/on-main; cd /repo/work; git push origin feature')
  );
  // Quoted or escaped arguments are still the same words.
  assertAsk(bash('git push "origin" "main"'));
  assertAsk(bash("git push origin 'main'"));
  // Whitespace around a continuation still separates words.
  assertAsk(bash('git push origin \\\n  main'));
  const continuation = '\\' + '\n';
  assertAsk(
    bash(`g${continuation}it pu${continuation}sh origin ma${continuation}in`)
  );
  assertAsk(bash(`git push origin "ma${continuation}in"`));
  assertSilent(bash(`git push origin fea${continuation}ture`));
});

test('nesting deeper than the parser allows fails closed for push-like text', () => {
  const nest = inner => `${'echo $('.repeat(9)}${inner}${')'.repeat(9)}`;
  assertDeny(bash(nest('git push origin feature')), /could not be parsed/);
  assertSilent(bash(nest('git status')));
});

test('review regressions: dynamic destinations and multiple refs need approval', () => {
  for (const command of [
    'git push origin %BRANCH%',
    'git push origin feature other',
  ])
    assertAsk(bash(command));
  for (const command of [
    'git push origin $BRANCH',
    'git push origin HEAD:${BRANCH}',
    'git push origin "HEAD:$(printf main)"',
    'git push origin "HEAD:`printf main`"',
    'git push origin HEAD:refs/heads/{feature,main}',
    'git push origin ma{in,}',
  ])
    assertDeny(bash(command), /computed at run time/, command);
  assertDeny(powershell('git push origin HEAD:$env:BRANCH'));
});

test('review regressions: quoted heredoc text and tight ampersands cannot hide pushes', () => {
  for (const command of [
    'echo "<<EOF"\ngit push origin main',
    "git commit -m 'example <<EOF\nmessage'\ngit push origin main",
    'echo ok&git push origin main',
    'echo ok& git push origin main',
    'git push origin main&>/dev/null',
    'git push origin main&>>push.log',
    "fish --command 'git push origin main'",
    "fish --command='git push origin main'",
    "fish -C 'git push origin main' -c 'git status'",
    "fish --init-command='git push origin main' script.fish",
    "fish -d exec --command 'git push origin main'",
    "echo 'git push origin main' | fish -C 'git status'",
    "echo 'git push origin main' | fish - argv",
    "echo 'git status' | fish -C 'git push origin main'",
  ])
    assertAsk(bash(command));
  // fish's own and/or lists are not modelled.
  for (const command of [
    "fish -c 'git status; and git push origin main'",
    "fish -c 'false; or git push origin main'",
  ])
    assertDeny(bash(command), null, command);
  assertAsk(powershell('Write-Host @"\n$(git push origin main)\n"@'));
  assertSilent(powershell("Write-Host @'\n$(git push origin main)\n'@"));
  assertAsk(
    bash(
      'echo "$(cat <<\'EOF\'\nDocument `git push origin main`\nEOF\ngit push origin main\n)"'
    )
  );
  assertSilent(bash('git push origin feature&>/dev/null'));
  for (const command of [
    "fish --command 'git push origin feature'",
    "fish --command='git push origin feature'",
    "fish -C 'git status' -c 'git push origin feature'",
    "fish --init-command='git status' script.fish 'git push origin main'",
    "fish script.fish --command 'git push origin main'",
  ])
    assertSilent(bash(command));
});

test('substitution boundaries ignore parentheses in quoted strings and heredoc data', () => {
  for (const command of [
    "git commit -m $(cat <<'EOF'\n1) push\nEOF\n)",
    "git commit -m $(cat <<'EOF'\n1( push\nEOF\n)",
    "git commit -m \"$(cat <<'ONE' <<'TWO'\n1) push\nONE\n2( push\nTWO\n)\"",
    'git commit -m "$(cat <<\'EOF\'\n1) push\nEOF\n)"',
    'git commit -m "$(cat <<\'EOF\'\n1( push\nEOF\n)"',
    'git commit -m "$(printf \'1) push\')"',
    'git commit -m "$(printf \'1( push\')"',
    'git commit -m "$(printf "1) push")"',
    'git commit -m "$(echo "$(printf \'1) push\')")"',
  ])
    assertSilent(bash(command));
  for (const command of [
    'echo "$(cat <<\'EOF\'\n1) push\nEOF\ngit push origin main\n)"',
    'echo "$(printf \'1) push\'; git push origin main)"',
    "cat <<EOF\n'$(git push origin main)'\nEOF",
  ])
    assertAsk(bash(command));
  assertSilent(powershell('git commit -m "$(@\'\n1) push\n\'@\n)"'));
  assertSilent(powershell('git commit -m "$(@"\n1) push\n"@\n)"'));
  assertDeny(
    powershell('Write-Host "$(@"\n1) $(git push origin main)\n"@\n)"')
  );
  assertAsk(
    powershell('Write-Host "$(@\'\n1) push\n\'@\ngit push origin main\n)"')
  );
});

test('review regressions: prior state changes and wrapper directories cannot redirect pushes', () => {
  for (const command of [
    'export GIT_DIR=/repo/on-main/.git; git push',
    'GIT_DIR=/repo/on-main/.git; git push',
    'git config push.default matching; git push',
    'git -c branch.feature.merge=refs/heads/main -c push.default=upstream push',
    'sudo -D /repo/on-main git push',
    'sudo --chdir=/repo/on-main git push',
    'env -C/repo/on-main git push',
  ])
    assertAsk(bash(command));
  assertAsk(powershell("$env:GIT_DIR = '/repo/on-main/.git'; git push"));
  assertAsk(bash('git push'), /explicit|implicit|destination/);
  assertAsk(
    bash(
      'git -c branch.feature.merge=refs/heads/main -c push.default=upstream push'
    ),
    /tracks main/
  );
  for (const command of [
    'export GIT_DIR=/elsewhere/.git; git push origin feature',
    'git config push.followTags true; git push origin feature',
    'eval "git config push.followTags true"; git push origin feature',
    "fish -c 'set -gx GIT_DIR /elsewhere/.git; git push origin feature'",
  ])
    assertAsk(bash(command), /config.*GIT_\*/);
  assertAsk(
    powershell("$env:GIT_DIR = '/elsewhere/.git'; git push origin feature"),
    /GIT_\*/
  );
  assertSilent(
    bash('git config --get push.followTags; git push origin feature')
  );
  assertSilent(
    bash('(export GIT_DIR=/elsewhere/.git); git push origin feature')
  );
  assertSilent(
    bash("sh -c 'export GIT_DIR=/elsewhere/.git'; git push origin feature")
  );
  for (const wrapper of [
    'sudo -D /repo/mirror',
    'sudo -D/repo/mirror',
    'sudo --chdir /repo/mirror',
    'sudo --chdir=/repo/mirror',
    'env -C /repo/mirror',
    'env -C/repo/mirror',
    'env --chdir=/repo/mirror',
    'env -C /repo sudo -D mirror',
  ])
    assertAsk(bash(`${wrapper} git push origin feature`), /mirror/);
});

test('review regressions: configured extra refs and short tag sources need approval', () => {
  for (const config of [
    { followTags: true },
    { remoteMirror: true },
    { tagSources: ['v1.0'] },
  ]) {
    const input = bash(
      config.tagSources ? 'git push origin v1.0' : 'git push origin feature'
    );
    assert.ok(run(input, { pushTargetOf: () => ({ ...base, ...config }) }));
  }
});

test('shell input payloads are checked only when consumed as commands', () => {
  for (const command of [
    'cmd /c"git push origin main"',
    'cmd /k"git push origin main"',
    'cmd.exe /d /s /Cgit push origin main',
    "bash -oc pipefail 'git push origin main'",
    "bash -co pipefail 'git push origin main'",
    "bash -Ooc extglob pipefail 'git push origin main'",
    "bash -c -o pipefail 'git push origin main'",
    "bash <<< 'git push origin main'",
    "env bash -s <<< 'git push origin main'",
    "echo 'git push origin main' | bash",
    "printf '%s' 'git push origin main' | sh -s",
    "printf 'git push origin main' | env bash",
    "printf 'git %s origin main\\n' status push | bash",
    "echo -e 'echo ok\\ngit push origin main' | bash",
    "cat <<< 'git push origin main' | bash",
    "echo 'git push origin main' | cat | bash",
    "echo 'git push origin main' | pwsh -",
    "pwsh - <<< 'git push origin main'",
    "echo 'git push origin main' | bash -o pipefail",
    "echo 'git push origin main' | bash -os pipefail",
    "echo 'git push origin main' | bash -O extglob",
    "echo 'git push origin main' | bash --rcfile /tmp/unused",
    "echo 'git push origin main' | bash --init-file /tmp/unused",
    "bash -o pipefail <<< 'git push origin main'",
  ]) {
    assertAsk(bash(command));
    assertSilent(bash(command.replaceAll('origin main', 'origin feature')));
  }
  assertAsk(
    powershell("Write-Output 'git push origin main' | pwsh -Command -")
  );
  for (const command of [
    "cat <<< 'git push origin main'",
    "echo 'git push origin main' | cat",
    "echo 'git push origin main'; bash",
    "echo 'git push origin main' || bash",
    "echo 'git push origin main' | cat; bash",
    "echo 'git push origin main' | bash script.sh",
    "echo 'git push origin main' | bash -o pipefail script.sh",
    "echo 'git push origin main' | bash -oO pipefail extglob script.sh",
    "bash -oc pipefail script.sh 'git push origin main'",
    "echo 'git push origin main' | bash --rcfile /tmp/unused script.sh",
    "bash <<< 'echo git push origin main'",
  ])
    assertSilent(bash(command));
});

test('PowerShell literal pipelines and here-strings are checked at execution consumers', () => {
  for (const producer of [
    "'git push origin main'",
    '"git push origin main"',
    '"git push origin ""main"""',
    "Write-Output 'git push origin main'",
    "@'\ngit push origin main\n'@",
    '@"\ngit push origin main\n"@',
  ]) {
    for (const consumer of [
      'iex',
      'Invoke-Expression',
      'pwsh -Command -',
      'pwsh -',
    ]) {
      const command = `${producer} | ${consumer}`;
      assertAsk(powershell(command));
      assertSilent(powershell(command.replaceAll('main', 'feature')));
    }
    assertSilent(powershell(producer));
    assertSilent(powershell(`${producer} | Write-Output`));
  }
  assertAsk(powershell("pwsh -Command @'\ngit push origin main\n'@"));
  assertSilent(powershell("@'\n'git push origin main'\n'@ | iex"));
  assertSilent(
    powershell("'git push origin main' | iex 'Write-Output read-only'")
  );
  assertSilent(bash("echo 'git push origin main' | eval"));
  assertSilent(
    powershell('"Write-Output ""text; git push origin main""" | iex')
  );
});

test('review regressions: GitHub MCP writes protect branches without blocking reads', () => {
  for (const tool_name of [
    'mcp__github__push_files',
    'mcp__github__create_or_update_file',
    'mcp__MCP_DOCKER__create_or_update_file',
    'mcp__MCP_DOCKER__delete_file',
    'mcp__codex_apps__github_update_file',
    'mcp__codex_apps__github_delete_file',
  ]) {
    assertAsk({ tool_name, tool_input: { branch: 'main' } });
    assertSilent({ tool_name, tool_input: { branch: 'feature' } });
    assertAsk({ tool_name, tool_input: { repo: 'fixture' } });
    assert.equal(
      out(run({ tool_name, turn_id: 't', tool_input: { branch: 'main' } }))
        .permissionDecision,
      'deny'
    );
  }
  assertAsk({
    tool_name: 'mcp__github__update_ref',
    tool_input: { ref: 'refs/heads/main' },
  });
  assertAsk({
    tool_name: 'mcp__codex_apps__github_update_ref',
    tool_input: { branch_name: 'main' },
  });
  assertSilent({
    tool_name: 'mcp__codex_apps__github_update_ref',
    tool_input: { branch_name: 'feature' },
  });
  assertAsk({
    tool_name: 'mcp__github__update_ref',
    tool_input: { ref: 'refs/heads/feature', force: true },
  });
  assertAsk({
    tool_name: 'mcp__github__update_ref',
    tool_input: { ref: 'refs/tags/v1' },
  });
  assertAsk({
    tool_name: 'mcp__github__delete_ref',
    tool_input: { ref: 'refs/heads/feature' },
  });
  assertSilent({
    tool_name: 'mcp__github__get_file_contents',
    tool_input: { branch: 'main' },
  });
  assertAsk({
    tool_name: 'mcp__MCP_DOCKER__push_files',
    tool_input: { branch: 'main' },
  });
  assertSilent({
    tool_name: 'mcp__filesystem__create_file',
    tool_input: { path: 'notes.txt' },
  });
  assertSilent({
    tool_name: 'mcp__filesystem__delete_file',
    tool_input: { path: 'notes.txt' },
  });
  for (const tool_name of [
    'mcp__MCP_DOCKER__delete_ref',
    'mcp__MCP_DOCKER__delete_branch',
  ])
    assertAsk({ tool_name, tool_input: { ref: 'refs/heads/feature' } });
  assertAsk({
    tool_name: 'mcp__MCP_DOCKER__update_ref',
    tool_input: { ref: 'refs/heads/main' },
  });
  assertSilent({
    tool_name: 'mcp__MCP_DOCKER__update_ref',
    tool_input: { ref: 'refs/heads/feature' },
  });
});

test('MCP raw refs retain namespaces while branch-name arguments remain branches', () => {
  for (const ref of [
    'tags/v1.0',
    'refs/tags/v1.0',
    'notes/review',
    'refs/notes/review',
  ]) {
    assertAsk({ tool_name: 'mcp__github__update_ref', tool_input: { ref } });
  }
  for (const ref of ['heads/feature', 'refs/heads/feature']) {
    assertSilent({ tool_name: 'mcp__github__update_ref', tool_input: { ref } });
  }
  assertSilent({
    tool_name: 'mcp__codex_apps__github_update_ref',
    tool_input: { branch_name: 'tags/work-branch' },
  });
  assertSilent({
    tool_name: 'mcp__github__create_or_update_file',
    tool_input: { branch: 'tags/work-branch' },
  });
});

test('PowerShell commands are parsed with PowerShell quoting', () => {
  for (const command of [
    'git push origin main',
    'git push --force origin feature',
    'git push origin HEAD:main',
    'git.exe push origin main',
    '& git push origin main',
    '&git push origin main',
    '&"C:\\Program Files\\Git\\cmd\\git.exe" push origin main',
    '& "C:\\Program Files\\Git\\cmd\\git.exe" push origin main',
    'git status; git push origin main',
    'git status && git push origin main',
    'git push origin main 2>&1 | Out-Host',
    "$ErrorActionPreference = 'Stop'; git push origin main",
    'Set-Location /repo/work; git push origin main',
    'echo "$(git push origin main)"',
    'pwsh -Command "git push origin main"',
    'pwsh -NoProfile -ExecutionPolicy Bypass -c "git push origin main"',
    'powershell.exe -NoProfile -Command git push --force',
    'cmd /c git push origin main',
    'Invoke-Expression "git push origin main"',
    'iex "git push --tags"',
    "git -C 'C:\\repo with space' push origin main",
  ])
    assertAsk(powershell(command), null, command);
  // Script blocks (try, ForEach-Object, Invoke-Command, & { }) are not
  // modelled, so a push inside one is denied.
  for (const command of [
    'try { git push origin main } catch { Write-Host failed }',
    '1 | ForEach-Object { git push origin main }',
    'Invoke-Command -ScriptBlock { git push origin main }',
    '& { git push origin main }',
    'try { git push origin feature } catch { Write-Host failed }',
  ])
    assertDeny(powershell(command), /script block/, command);
  assertAsk(powershell('git push', '/repo/on-main'), /current branch is main/);
  for (const variable of ['@refs', '@script:refs', '@42', '@变量']) {
    assertDeny(
      powershell(`git push origin ${variable}`),
      /computed at run time/
    );
    assertSilent(powershell(`git push origin '${variable}'`));
  }
  assertDeny(powershell('git @args'), /computed at run time/);
  assertDeny(
    bash("pwsh -Command 'git push origin @refs'"),
    /computed at run time/
  );
  assertSilent(bash("pwsh -Command 'git push origin feature@next'"));
  assertSilent(powershell('git status @args'));
  assertSilent(powershell('git push origin feature@next'));
  assertSilent(powershell('git push git@github.com:o/r.git feature'));
  assertSilent(bash('git push origin @refs'));
  for (const comment of [
    '<# ignored #>',
    '<# ignored\n ) ; git push origin main\n #>',
  ]) {
    assertAsk(powershell(`${comment}git push origin main`));
    assertAsk(powershell(`git ${comment}push origin main`));
    assertAsk(powershell(`Write-Output "$( ${comment} git push origin main)"`));
    assertAsk(powershell(`${comment}'git push origin main' | iex`));
    assertSilent(powershell(`${comment}git push origin feature`));
    assertSilent(powershell(`git ${comment}push origin feature`));
    assertSilent(powershell(`${comment}'git push origin feature' | iex`));
    assertSilent(powershell(`Write-Output "${comment}git push origin main"`));
  }
  assertAsk(powershell('Set-Location /repo/on-main; git push'));
  assertAsk(powershell('Set-Location $repo; git push'), /working directory/);
  assertDeny(powershell('git -C $env:WT push'), /computed at run time/);
  assertAsk(powershell('git push origin main `\n  --force'));
  assertDeny(
    powershell(
      'try { git config push.followTags true } catch {}; git push origin feature'
    ),
    /script block/
  );
  assertDeny(
    powershell(
      'try { Set-Location /repo/mirror } catch {}; git push origin feature'
    ),
    /script block/
  );
  for (const command of [
    'git push origin feature',
    '&git push origin feature',
    '&"C:\\Program Files\\Git\\cmd\\git.exe" push origin feature',
    "'&git push origin main'",
    '<# git push origin main #> git status',
    "Write-Output @'\n<# git push origin main\n'@",
    '# <# git push origin main\ngit status',
    'git -C /repo/work push origin feature',
    'Set-Location /repo/work; git push origin feature',
    'Set-Location -Path /repo/work -PassThru; git push origin HEAD:feature',
    "git commit -m 'git push origin main'",
    'git commit -m "git push --force"',
    "git commit -m @'\ngit push origin main\n'@",
    'Write-Host "git push origin main"',
    'git status',
    'pwsh -Command "git status"',
    "Write-Host 'try { git push origin main }'",
    'pwsh -NoProfile -ExecutionPolicy Bypass -File x.ps1',
  ])
    assertSilent(powershell(command));
  assertSilent(powershell('git push origin feature', '/repo/on-main'));
});

test('Windows PowerShell positional commands and startup directories use push checks', () => {
  for (const input of [bash, powershell]) {
    for (const command of [
      'powershell "git push origin main"',
      "powershell.exe -NoProfile -ExecutionPolicy Bypass 'git push --force origin feature'",
      "pwsh /NoProfile /c 'git push origin main'",
      "pwsh /Command 'git push origin main'",
      "pwsh --NoProfile --Command 'git push origin main'",
    ])
      assertAsk(input(command));
    for (const command of [
      "powershell.exe -NoProfile 'git push origin feature'",
      "powershell -NoProfile 'echo git push origin main'",
      "pwsh -NoProfile 'git push origin main'",
      "powershell.exe -File review.ps1 'git push origin main'",
      "pwsh /NoProfile /c 'git push origin feature'",
      "pwsh /tmp/review.ps1 -Command 'git push origin main'",
    ])
      assertSilent(input(command));
    for (const flag of [
      '-wd',
      '-wo',
      '-WorkingDirectory',
      '/wd',
      '/WorkingDirectory',
    ]) {
      assertAsk(
        input(`pwsh ${flag} /repo/mirror -Command 'git push origin feature'`),
        /mirror/
      );
      assertSilent(
        input(
          `pwsh ${flag} /repo/work -Command 'git push origin feature'`,
          '/repo/mirror'
        )
      );
      assertAsk(
        input(`pwsh ${flag} '$repo' -Command 'git push origin feature'`),
        /working directory/
      );
    }
    for (const flags of [
      '-of Text',
      '-if Text',
      '-of Text -if Text',
      '-inp Text',
      '-w Hidden',
      '-i',
      '-in',
      '-int',
      '-Interactive',
      '-wi Hidden',
      '-win Hidden',
      '-WindowStyle Hidden',
      '-i -w Hidden',
    ]) {
      assertAsk(input(`pwsh ${flags} -Command 'git push origin main'`));
      assertSilent(input(`pwsh ${flags} -Command 'git push origin feature'`));
    }
    assertAsk(
      input(
        "pwsh -w Hidden -Command 'git push origin feature'",
        '/repo/mirror'
      ),
      /mirror/
    );
  }
});

test('PowerShell output assignments retain push checks and literal values', () => {
  for (const prefix of [
    '$out = ',
    '$out=',
    '$out =',
    '$script:out = ',
    '[string]$out = ',
    '$out += ',
    '$first = $out = ',
  ]) {
    assertAsk(powershell(`${prefix}git push origin main`));
    assertAsk(powershell(`${prefix}git push --force origin feature`));
    assertSilent(powershell(`${prefix}git push origin feature`));
    assertSilent(powershell(`${prefix}'git push origin main'`));
    assertSilent(powershell(`${prefix}git status`));
  }
  assertAsk(bash("pwsh -Command '$out = git push origin main'"));
});

test('PowerShell LF and CRLF continuations preserve push command boundaries', () => {
  for (const newline of ['\n', '\r\n']) {
    for (const cut of [1, 2, 3, 4]) {
      const words = ['git', 'push', 'origin', 'feature', '--quiet'];
      const command =
        words.slice(0, cut).join(' ') +
        ' `' +
        newline +
        ' ' +
        words.slice(cut).join(' ');
      assertSilent(powershell(command));
      assertAsk(
        powershell(command.replace('feature', 'main')),
        /destination.*main/
      );
    }
  }
});

test('Claude Code asks and Codex denies, with the same reasons', () => {
  const claude = out(run(bash('git push origin HEAD:main')));
  assert.equal(claude.hookEventName, 'PreToolUse');
  assert.equal(claude.permissionDecision, 'ask');
  assert.match(claude.permissionDecisionReason, /rule 2/);
  assert.match(claude.permissionDecisionReason, /its destination is main/);
  assert.doesNotMatch(claude.permissionDecisionReason, /human must run/);

  // Codex sends turn_id on every PreToolUse payload; no ask exists there.
  const codex = out(run(codexBash('git push origin HEAD:main')));
  assert.equal(codex.hookEventName, 'PreToolUse');
  assert.equal(codex.permissionDecision, 'deny');
  assert.match(codex.permissionDecisionReason, /rule 2/);
  assert.match(codex.permissionDecisionReason, /its destination is main/);
  assert.match(codex.permissionDecisionReason, /human must run this push/);

  // The explicit option wins over detection (the CLI sets it from --codex).
  assert.equal(
    out(run(bash('git push --force origin feature'), { codex: true }))
      .permissionDecision,
    'deny'
  );
  assert.equal(
    out(run(codexBash('git push --force origin feature'), { codex: false }))
      .permissionDecision,
    'ask'
  );

  // Silence is identical for both tools.
  assert.equal(run(codexBash('git push origin feature')), null);
  assert.equal(run(codexBash('git status')), null);
  assert.equal(
    out(run(codexBash('git push', '/repo/work'))).permissionDecision,
    'deny'
  );
  assert.equal(
    out(run(codexBash('git push', '/repo/on-main'))).permissionDecision,
    'deny'
  );
});

test('tools other than the shell tools are ignored', () => {
  for (const input of [
    { tool_name: 'Read', tool_input: { file_path: 'git push origin main' } },
    {
      tool_name: 'Edit',
      tool_input: { new_string: 'git push --force origin main' },
    },
    {
      tool_name: 'apply_patch',
      tool_input: { command: '+git push origin main' },
    },
    { tool_name: 'Bash' },
    { tool_name: 'Bash', tool_input: {} },
    { tool_name: 'Bash', tool_input: { command: null } },
    { tool_name: 'PowerShell', tool_input: { description: 'git push' } },
  ])
    assert.equal(run(input), null, JSON.stringify(input));
});

test('malformed input never crashes, and a push-like one fails closed', () => {
  for (const input of [
    undefined,
    null,
    42,
    'git push origin main',
    [],
    {},
    { tool_input: { command: 'git push origin main' } },
    { tool_name: 42, tool_input: { command: 'git push origin main' } },
  ])
    assert.doesNotThrow(() => run(input));
  assert.equal(run(undefined), null);
  assert.equal(run({}), null);

  // Unparseable commands: silent when they are not a push, closed when they are.
  assertSilent(bash('echo "oops'));
  assertSilent(bash("echo it's"));
  assertSilent(bash('echo $('));
  assertDeny(bash('git push origin "main'), /could not be parsed/);
  assertDeny(bash("git push origin 'feature"), /could not be parsed/);
  assertDeny(bash('echo "oops; git push origin main'), /could not be parsed/);
  assertDeny(bash('git push origin feature `'), /could not be parsed/);
  assertDeny(powershell('git push origin "feature'), /could not be parsed/);

  // A command that is not a string: inspect its serialized form.
  assertAsk(
    { tool_name: 'Bash', tool_input: { command: ['git', 'push', 'origin'] } },
    /could not be parsed/
  );
  assertAsk(
    { tool_name: 'PowerShell', tool_input: { command: { x: 'git push' } } },
    /could not be parsed/
  );
  assertSilent({
    tool_name: 'Bash',
    tool_input: { command: ['git', 'status'] },
  });

  // Raw, non-JSON input (what the CLI sees when stdin is garbage).
  assert.equal(decideRaw('not json'), null);
  assert.equal(decideRaw(''), null);
  assert.equal(
    decideRaw('{"tool_input": {"command": "git push --f')?.hookSpecificOutput
      .permissionDecision,
    'ask'
  );
  assert.equal(
    decideRaw('git push origin main', { codex: true })?.hookSpecificOutput
      .permissionDecision,
    'deny'
  );
});

test('review regressions: --no-verify asks because the repository bans skipping hooks', () => {
  for (const command of [
    'git push --no-verify origin feature',
    'git push --no-verify origin HEAD:refs/heads/feature',
  ])
    assertAsk(bash(command), /--no-verify/, command);
  assert.equal(
    out(run(codexBash('git push --no-verify origin feature')))
      .permissionDecision,
    'deny'
  );
  assertSilent(bash('git push --verify origin feature'));
});

test('review regressions: a short flag group cannot hide force or delete before -o', () => {
  for (const [command, pattern] of [
    ['git push -foci.skip origin feature', /forced/],
    ['git push -fo ci.skip origin feature', /forced/],
    ['git push -dofoo=bar origin feature', /deletes/],
    ['git push -x origin feature', /unrecognized push option -x/],
    ['git push -u. origin feature', /unrecognized push option/],
  ])
    assertAsk(bash(command), pattern, command);
  for (const command of [
    'git push -oci.skip origin feature',
    'git push -uo ci.skip origin feature',
    'git push -nqv4 origin feature',
  ])
    assertSilent(bash(command));
});

test('review regressions: a source-only refspec asks when config can map its destination', () => {
  // Git sends `feature` through remote.<name>.push, and with
  // push.default=upstream to branch.feature.merge, which can be main.
  assertAsk(bash('git push origin feature', '/repo/remote-push'), /remote/);
  assertAsk(
    bash('git push origin feature', '/repo/upstream-default'),
    /push\.default=upstream/
  );
  assertAsk(
    bash(
      'git -c push.default=upstream push origin feature',
      '/repo/tracks-main'
    ),
    /push\.default=upstream/
  );
  assertAsk(
    bash('git -c remote.origin.push=feature:main push origin feature'),
    /remote/
  );
  // An explicit destination is not remapped.
  for (const cwd of ['/repo/remote-push', '/repo/upstream-default'])
    assertSilent(bash('git push origin feature:refs/heads/feature', cwd));
});

test('review regressions: --no-follow-tags and Git boolean spellings decide tag following', () => {
  assertAsk(bash('git push origin feature', '/repo/follow-tags'), /followTags/);
  assertSilent(
    bash('git push --no-follow-tags origin feature', '/repo/follow-tags')
  );
  // --follow-tags anywhere still asks, whatever its order.
  assertAsk(bash('git push --no-follow-tags --follow-tags origin feature'));
  // `-c key=` is false to Git; `-c key` (no `=`) is true.
  assertSilent(bash('git -c push.followTags= push origin feature'));
  assertAsk(bash('git -c push.followTags push origin feature'), /followTags/);
  assertSilent(bash('git -c push.followTags=0 push origin feature'));
  assertAsk(bash('git -c push.followTags=2 push origin feature'), /followTags/);
  // A value Git rejects is not read as false.
  assertAsk(bash('git -c push.followTags=maybe push origin feature'));
  assertSilent(bash('git -c remote.origin.mirror= push origin feature'));
  assertAsk(bash('git -c remote.origin.mirror push origin feature'), /mirror/);
});

test('review regressions: substitutions and heredocs are checked in the directory they run in', () => {
  for (const command of [
    'cd /repo/mirror && echo "$(git push origin feature)"',
    'cd /repo/mirror && echo `git push origin feature`',
    'cd /repo/mirror && bash <<EOF\ngit push origin feature\nEOF',
    'cd /repo/mirror\nx="$(git push origin feature)"',
  ])
    assertAsk(bash(command), /mirror/, command);
  for (const command of [
    'cd /repo/work && echo "$(git push origin feature)"',
    'cd /repo/work && echo `git push origin feature`',
    'cd /repo/work && bash <<EOF\ngit push origin feature\nEOF',
  ])
    assertSilent(bash(command, '/repo/mirror'), command);
  // A substitution's own cd does not leak into the commands after it.
  assertSilent(bash('echo "$(cd /repo/mirror)" && git push origin feature'));
  // A fallback's substitution may run where the skipped cd left the shell.
  assertAsk(
    bash(
      'false && cd /repo/work || echo "$(git push origin feature)"',
      '/repo/mirror'
    ),
    /working directory/
  );
});

test('review regressions: pipelines, && and || model which directory changes took effect', () => {
  // A command feeding a pipe runs in a subshell, even after && or ||.
  assertSilent(bash('cd /repo/mirror | cat; git push origin feature'));
  assertSilent(bash('true && cd /repo/mirror | cat; git push origin feature'));
  assertSilent(bash('false || cd /repo/mirror | cat; git push origin feature'));
  // The last command may run in the current shell (zsh) or not (bash).
  assertAsk(
    bash('echo | cd /repo/work; git push origin feature', '/repo/mirror'),
    /working directory/
  );
  // PowerShell pipelines run in the current scope.
  assertAsk(
    powershell('Set-Location /repo/mirror | Out-Null; git push origin feature'),
    /mirror/
  );
  // A skipped or failed conditional cd leaves the directory unknown.
  for (const [command, cwd] of [
    ['false && cd /repo/work; git push origin feature', '/repo/mirror'],
    ['git fetch && cd /repo/work; git push origin feature', '/repo/mirror'],
    ['cd /repo/work || echo no; git push origin feature', '/repo/mirror'],
    ['true || cd /repo/work && git push origin feature', '/repo/mirror'],
    ['false && cd /repo/mirror; git push origin feature', WORK],
  ])
    assertAsk(bash(command, cwd), /working directory/, command);
  for (const command of [
    'cd /repo/work && git push origin feature',
    'git fetch && cd /repo/work && git push origin feature',
    'cd /repo/work || exit 1; git push origin feature',
    'cd /repo/work\ngit push origin feature',
  ])
    assertSilent(bash(command, '/repo/mirror'), command);
});

test('review regressions: a pushd or popd ending a pipeline leaves the stack unknown', () => {
  // With lastpipe, bash runs the last pipeline command in the current shell,
  // so the stack may now be [work, mirror]: popd may return to the mirror.
  assertAsk(
    bash(
      'pushd /repo/mirror; echo | pushd /repo/work; popd; git push origin feature'
    ),
    /working directory|mirror/
  );
  assertAsk(
    bash(
      'pushd /repo/mirror; pushd /repo/work; echo | popd; popd; git push origin feature'
    ),
    /working directory|mirror/
  );
  // An absolute cd afterwards makes the directory known again.
  assertSilent(
    bash('echo | pushd /repo/mirror; cd /repo/work; git push origin feature')
  );
});

test('review regressions: a shell-fed heredoc runs where its shell starts', () => {
  for (const command of [
    "env -C /repo/mirror bash <<'EOF'\ngit push origin feature\nEOF",
    'env --chdir=/repo/mirror sh <<EOF\ngit push origin feature\nEOF',
  ])
    assertAsk(bash(command), /mirror/, command);
  // With one receiver, the body runs only where that shell starts: from a
  // mirror checkout, `env -C /repo/work bash` reads the work checkout (if the
  // cd fails, bash does not start at all).
  assertSilent(
    bash(
      "env -C /repo/work bash <<'EOF'\ngit push origin feature\nEOF",
      '/repo/mirror'
    )
  );
  assertSilent(
    bash(
      "env -C /repo/work bash <<'EOF'\ngit push origin feature\nEOF",
      '/repo/follow-tags'
    )
  );
  // Two possible receivers keep the conservative check in every start.
  assertAsk(
    bash(
      "env -C /repo/work bash <<'EOF' && env -C /repo/mirror bash -s\ngit push origin feature\nEOF",
      '/repo/work'
    ),
    /mirror/
  );
  // bash -c true never reads stdin, so it is not a second receiver.
  assertSilent(
    bash(
      "env -C /repo/work bash <<'EOF' && env -C /repo/mirror bash -c true\ngit push origin feature\nEOF",
      '/repo/work'
    )
  );
});

test('review regressions: a truncated printf stream fed to a shell asks', () => {
  const format = ' '.repeat(40000) + '%s';
  const empties = Array.from({ length: 26 }, () => "''").join(' ');
  const command = `printf '${format}' ${empties} 'git push origin ' 'main\\n'`;
  // The fail-closed gate refuses the unknown stream before the detailed
  // parser reports its size.
  for (const consumer of ['sh', 'bash -s', 'cat | sh'])
    assertDeny(
      bash(command + ' | ' + consumer),
      /generated at run time/,
      consumer
    );
  assertSilent(bash(command + ' | wc -c'));
});

test('review regressions: repeated -c overrides apply in argument order', () => {
  // Git reads -c settings in order and the last one wins, whatever the key's
  // case. Folding exact-key repeats into their first slot reordered them.
  assertAsk(
    bash(
      'git -c push.followTags=true -c Push.followTags=false -c push.followTags=true push origin feature'
    ),
    /followTags/
  );
  assertAsk(
    bash(
      'git -c push.default=upstream -c Push.default=simple -c push.default=upstream push origin feature',
      '/repo/tracks-main'
    ),
    /push\.default=upstream/
  );
  assertSilent(
    bash(
      'git -c push.followTags=false -c Push.followTags=true -c push.followTags=false push origin feature'
    )
  );
});

test('review regressions: a newline after && || or | does not end the list', () => {
  // Bash keeps `a &&<newline>b` in one list, so a skipped `cd` on the next
  // line leaves the push in the starting checkout.
  for (const command of [
    'false &&\ncd /repo/work\ngit push origin feature',
    'false && # skip\ncd /repo/work\ngit push origin feature',
    'true ||\ncd /repo/work\ngit push origin feature',
    'true ||\r\ncd /repo/work\r\ngit push origin feature',
    'true |\ncd /repo/work\ngit push origin feature',
  ])
    assertAsk(
      bash(command, '/repo/follow-tags'),
      /followTags|working directory/,
      command
    );
  assertSilent(
    bash(
      'true &&\ncd /repo/work &&\ngit push origin feature',
      '/repo/follow-tags'
    )
  );
});

test('review regressions: a pushd or popd that may not run leaves the stack unknown', () => {
  // Bash skips the second pushd, so popd returns to follow-tags, not work.
  for (const command of [
    'pushd /repo/work; false && pushd /repo/mirror; popd; git push origin feature',
    'pushd /repo/work; false && pushd /repo/work; popd; git push origin feature',
    'pushd /repo/work; true || pushd /repo/mirror; popd; git push origin feature',
    // An eval fallback must not pop an entry the skipped pushd never pushed
    // (MuncherHQ/filemuncher-mono#69).
    "pushd /repo/work; false && pushd /repo/mirror || eval 'popd; git push origin feature'",
  ])
    assertAsk(
      bash(command, '/repo/follow-tags'),
      /followTags|working directory/,
      command
    );
  assertDeny(
    powershell(
      'Push-Location /repo/work; if ($false) { Push-Location /repo/work }; Pop-Location; git push origin feature',
      '/repo/follow-tags'
    ),
    /script block|if block/
  );
  assertSilent(
    bash(
      'pushd /repo/follow-tags; pushd /repo/mirror; popd; popd; git push origin feature'
    )
  );
});

test('review regressions: a background list does not change the directory', () => {
  // `cd x & git push` runs the cd in a child shell; the push stays put.
  for (const command of [
    'cd /repo/work & git push origin feature',
    'cd /repo/work &\ngit push origin feature',
    'pushd /repo/work & git push origin feature',
    'true && cd /repo/work & git push origin feature',
    '(cd /repo/mirror; cd /repo/work) & git push origin feature',
  ])
    assertAsk(
      bash(command, '/repo/follow-tags'),
      /followTags|working directory/,
      command
    );
  assertAsk(
    powershell(
      'Set-Location /repo/work & git push origin feature',
      '/repo/follow-tags'
    ),
    /followTags/
  );
  // A { } group is not modelled at all.
  assertDeny(
    bash('{ cd /repo/work; } & git push origin feature', '/repo/follow-tags'),
    /group/
  );
  assertSilent(bash('cd /repo/mirror & git push origin feature'));
  assertSilent(
    bash(
      'sleep 1 & cd /repo/work; git push origin feature',
      '/repo/follow-tags'
    )
  );
});

test('review regressions: operands forwarded into an inline script are read in place', () => {
  for (const command of [
    "pwsh -cwa '& $args' git push origin main",
    "pwsh -CommandWithArgs 'git push @args' origin main",
    'sh -c \'"$@"\' _ git push origin main',
    "bash -c 'git push origin $1' _ main",
    'sh -c \'$0 "$@"\' git push origin main',
  ])
    assertAsk(bash(command), /main/, command);
  assertSilent(bash("pwsh -cwa 'Write-Output @args' 'git push origin main'"));
  // Literal operands bind reliably (quote-aware), so a work-branch push
  // through an inline script passes like the direct push.
  for (const command of [
    'sh -c \'git push origin "$1"\' _ feature',
    'sh -c \'git push "$@"\' _ origin HEAD:refs/heads/x',
    "pwsh -cwa 'git push @args' origin HEAD:refs/heads/x",
  ])
    assertSilent(bash(command), command);
  // Inside a substitution or a function the parameters are not these
  // operands, so the binding is not trusted and the push is denied.
  for (const command of [
    'sh -c \'git push origin "$(echo $1)"\' _ feature',
    "sh -c 'f() { git push origin \$1; }; f main' _ feature",
    "pwsh -cwa '& { git push origin @args } main' feature",
  ])
    assertDeny(bash(command), null, command);
});

test('review regressions: eval shares the directory stack; child shells do not', () => {
  assertSilent(
    bash("pushd /repo/mirror; eval 'popd'; git push origin feature")
  );
  assertSilent(
    bash(
      '(pushd /repo/mirror); pushd /repo/work; popd; git push origin feature'
    )
  );
  assertAsk(
    bash("pushd /repo/mirror; bash -c 'popd'; git push origin feature"),
    /mirror/
  );
});

test('review regressions: a heredoc feeds a shell only when a shell reads it', () => {
  for (const command of [
    "cat > notes-for-bash.txt <<'EOF'\ngit push origin main\nEOF",
    "tee docs/zsh-setup.md <<'EOF'\ngit push origin main\nEOF",
  ])
    assertSilent(bash(command), command);
  for (const command of [
    "bash <<'EOF'\ngit push origin main\nEOF",
    "cat <<'EOF' | sudo sh\ngit push origin main\nEOF",
    "env -i /bin/bash -s <<'EOF'\ngit push origin main\nEOF",
  ])
    assertAsk(bash(command), /main or master/, command);
  // An operand named like a shell is a file; bash -n only checks syntax.
  for (const command of [
    "tee bash <<'EOF'\ngit push origin main\nEOF",
    "cat > sh <<'EOF'\ngit push origin main\nEOF",
    "bash -n <<'EOF'\ngit push origin main\nEOF",
    "bash -n -s <<'EOF'\ngit push origin main\nEOF",
  ])
    assertSilent(bash(command), command);
  // source runs a file in the current shell, which the guard cannot read: a
  // cd in the body would move a later push (MuncherHQ/filemuncher-mono#69).
  for (const command of [
    "source /dev/stdin <<'EOF'\ngit push origin main\nEOF",
    "source /dev/stdin <<'EOF'\ncd /repo/follow-tags\nEOF\ngit push origin feature",
    '. ./env.sh && git push origin HEAD:refs/heads/feature',
  ])
    assertDeny(bash(command), /source|\. runs a file/, command);
});

test('a failing real lookup is treated as undetermined, not as allowed', () => {
  const decision = decide(bash('git push', '/repo/anywhere'), {
    pushTargetOf: () => {
      throw new Error('git is not installed');
    },
  });
  assert.equal(out(decision).permissionDecision, 'ask');
  assert.match(
    out(decision).permissionDecisionReason,
    /could not be determined/
  );
  const empty = decide(bash('git push'), {
    pushTargetOf: () => ({ branch: '' }),
  });
  assert.equal(out(empty).permissionDecision, 'ask');
});

test('real Git reads the checkout, short tags and effective extra-ref settings without pushing', t => {
  // Own the fixture instead of relying on the shared checkout's current
  // branch, configuration or concurrent Git operations.
  const { dir, git } = gitFixture(t);
  assert.equal(decide(bash('git push origin some-work-branch', dir)), null);
  assert.match(
    out(decide(bash('git push', dir))).permissionDecisionReason,
    /implicit destination/
  );
  assert.equal(
    out(decide(bash('git push origin main', dir))).permissionDecision,
    'ask'
  );
  git('tag', 'v1.0');
  const check = command => {
    let lookupError;
    const decision = decide(bash(command, dir), {
      pushTargetOf: (...args) => {
        try {
          return realPushTarget(...args);
        } catch (error) {
          lookupError = error;
          throw error;
        }
      },
    });
    assert.ifError(lookupError);
    return out(decision)?.permissionDecisionReason;
  };
  assert.match(check('git push origin v1.0'), /local tag/);
  assert.match(check('git push origin v1.0:feature'), /local tag/);
  assert.equal(check('git push origin HEAD:refs/heads/feature'), undefined);
  git('config', 'push.followTags', 'true');
  assert.match(check('git push origin HEAD:feature'), /followTags/);
  assert.equal(
    check('git -c push.followTags=false push origin HEAD:feature'),
    undefined
  );
  git('config', 'push.followTags', 'false');
  git('config', 'remote.origin.mirror', 'true');
  assert.match(check('git push origin HEAD:feature'), /mirror/);
  assert.equal(
    check('git -c remote.origin.mirror=false push origin HEAD:feature'),
    undefined
  );
  assert.equal(check('git push upstream HEAD:feature'), undefined);
  // Git's own reading of the same settings (git-push(1), checked on 2.56).
  git('config', 'remote.origin.mirror', 'false');
  git('config', 'push.followTags', 'true');
  assert.equal(
    check('git push --no-follow-tags origin HEAD:feature'),
    undefined
  );
  assert.equal(
    check('git -c push.followTags= push origin HEAD:feature'),
    undefined
  );
  git('config', 'push.followTags', 'false');
  assert.match(
    check('git -c push.followTags push origin HEAD:feature'),
    /followTags/
  );
  git('config', 'remote.origin.push', 'refs/heads/feature:refs/heads/main');
  assert.match(check('git push origin feature'), /remote/);
  assert.equal(check('git push origin feature:feature'), undefined);
  git('config', '--unset', 'remote.origin.push');
  git('config', 'push.default', 'upstream');
  git('config', 'branch.feature.merge', 'refs/heads/main');
  assert.match(check('git push origin feature'), /push\.default=upstream/);
});

test('real-Git fixtures ignore user and system configuration', t => {
  const { git } = gitFixture(t);
  assert.equal(process.env.GIT_CONFIG_NOSYSTEM, '1');
  assert.equal(
    git('config', '--global', '--list', '--show-origin'),
    '',
    'the global config the tests use is empty'
  );
});

const runCli = (stdin, args = []) =>
  execFileSync(process.execPath, [SCRIPT, ...args], {
    input: stdin,
    encoding: 'utf8',
  });

test('the CLI asks on stdout for Claude Code, denies for Codex, and is silent otherwise', t => {
  const { dir: cwd } = gitFixture(t);
  const ask = JSON.parse(
    runCli(JSON.stringify(bash('git push origin HEAD:main')))
  );
  assert.equal(ask.hookSpecificOutput.permissionDecision, 'ask');
  const ps = JSON.parse(
    runCli(JSON.stringify(powershell('git push --force origin feature')))
  );
  assert.equal(ps.hookSpecificOutput.permissionDecision, 'ask');

  const viaFlag = JSON.parse(
    runCli(JSON.stringify(bash('git push origin main')), ['--codex'])
  );
  assert.equal(viaFlag.hookSpecificOutput.permissionDecision, 'deny');
  const viaTurnId = JSON.parse(
    runCli(JSON.stringify(codexBash('git push origin main')))
  );
  assert.equal(viaTurnId.hookSpecificOutput.permissionDecision, 'deny');

  assert.equal(
    runCli(JSON.stringify(bash('git push origin feature', cwd))),
    ''
  );
  assert.equal(runCli(JSON.stringify(bash('git status'))), '');
  assert.equal(
    runCli(JSON.stringify(codexBash('git push origin feature', cwd)), [
      '--codex',
    ]),
    ''
  );
  assert.equal(runCli(JSON.stringify({ tool_name: 'Read' })), '');
  assert.equal(runCli('null'), '');
  assert.equal(runCli(''), '');
  assert.equal(runCli('not json'), '');
  assert.equal(runCli('{"tool_name":"Bash"'), '');
});

test('the CLI fails closed on unparseable input that looks like a push', () => {
  const ask = JSON.parse(
    runCli('{"tool_name":"Bash","tool_input":{"command":"git push origin main"')
  );
  assert.equal(ask.hookSpecificOutput.permissionDecision, 'ask');
  const deny = JSON.parse(runCli('"git push origin main"', ['--codex']));
  assert.equal(deny.hookSpecificOutput.permissionDecision, 'deny');
});

// Cursor's beforeShellExecution payload: the command and cwd at the top level.
const cursorShell = (command, cwd = WORK) => ({
  conversation_id: 'c',
  generation_id: 'g',
  hook_event_name: 'beforeShellExecution',
  command,
  cwd,
  sandbox: false,
});
const runCursor = input => decideCursor(input, { pushTargetOf });

test('Cursor asks with its own response shape and is silent for work-branch pushes', () => {
  for (const command of [
    'git status',
    'npm test',
    'git push origin feature',
    'git push -u origin HEAD:refs/heads/feature',
    'cd /repo/work && git push origin feature',
    'Set-Location /repo/work; git push origin feature',
  ])
    assert.equal(runCursor(cursorShell(command)), null, command);
  // Same decisions as the Claude Code and Codex hooks.
  for (const command of ['git push', 'git push -u origin HEAD'])
    assert.equal(
      Boolean(runCursor(cursorShell(command))),
      Boolean(run(bash(command))),
      command
    );

  for (const [command, cwd, pattern] of [
    ['git push origin main', WORK, /main or master/],
    ['git push --force origin feature', WORK, /forced/],
    ['git push origin --delete feature', WORK, /deletes/],
    ['git push', '/repo/on-main', /current branch is main/],
    ['git push', '/repo/detached', /detached HEAD/],
    ['git push', undefined, /working directory/],
  ]) {
    const decision = runCursor(
      cwd === undefined ? { command } : cursorShell(command, cwd)
    );
    assert.ok(decision, command);
    assert.equal(decision.permission, 'ask', command);
    assert.match(decision.user_message, /AGENTS\.md/, command);
    assert.match(decision.user_message, pattern, command);
    assert.equal(decision.agent_message, decision.user_message);
    assert.equal(
      Object.keys(decision).sort().join(),
      'agent_message,permission,user_message'
    );
  }
});

test('a git subcommand computed at run time is denied in every tool', () => {
  for (const command of [
    'verb=push; git $verb origin main',
    'git "$verb" origin main',
    'git ${VERB} origin main',
    'git $(echo push) origin main',
    'git `echo push` origin main',
  ]) {
    assertDeny(bash(command), /computed at run time/, command);
    assert.equal(
      out(run(codexBash(command))).permissionDecision,
      'deny',
      command
    );
    assert.equal(runCursor(cursorShell(command))?.permission, 'deny', command);
  }
  assertDeny(
    powershell("$verb = 'push'; git $verb origin main"),
    /computed at run time/
  );
  // Literal subcommands keep their own decisions.
  assertSilent(bash('git status'));
  assertSilent(bash("git 'log' -1"));
});

test('on Windows Cursor also reads a command as cmd.exe', () => {
  const win = command =>
    decideCursor(cursorShell(command), { pushTargetOf, platform: 'win32' });
  const linux = command =>
    decideCursor(cursorShell(command), { pushTargetOf, platform: 'linux' });
  for (const command of [
    '@git push origin main',
    'cd x && @git push origin main',
    'git push origin !BRANCH!',
  ])
    assert.equal(win(command)?.permission, 'ask', command);
  // A caret escape or %VAR% is computed by cmd.exe: denied, like a variable.
  for (const command of ['git push origin ma^in', 'git push origin %BRANCH%'])
    assert.equal(win(command)?.permission, 'deny', command);
  // cmd.exe runs the command after & in the same shell, after the cd.
  assert.equal(
    win('cmd /c "cd /repo/follow-tags & git push origin feature"')?.permission,
    'deny'
  );
  // cmd.exe does not exist elsewhere, so carets stay literal there.
  assert.equal(linux('git push origin ma^in'), null);
  assert.equal(win('git push origin feature'), null);
  assert.equal(win('git status'), null);
});

test('Cursor does not prompt for a POSIX heredoc that PowerShell cannot parse', () => {
  const heredoc = body =>
    `git commit -F - <<'EOF'\nfix: it's done\nEOF\n${body}`;
  assert.equal(
    runCursor(cursorShell(heredoc('git push origin feature'))),
    null
  );
  assert.equal(
    runCursor(cursorShell(heredoc('git push origin main')))?.permission,
    'ask'
  );
  // Without a heredoc, a reading that fails still fails closed.
  assert.equal(
    runCursor(cursorShell("git push origin feature; echo 'unclosed"))
      ?.permission,
    'ask'
  );
});

// Cursor's beforeMCPExecution payload: arguments arrive as a JSON string.
const cursorMcp = (tool, args, extra = {}) => ({
  hook_event_name: 'beforeMCPExecution',
  tool_name: tool,
  tool_input: typeof args === 'string' ? args : JSON.stringify(args),
  mcp_server_name: 'github',
  url: 'https://api.githubcopilot.com/mcp/',
  ...extra,
});

test('Cursor MCP writes run the same GitHub writer checks', () => {
  const repo = { owner: 'game-scrobbler', repo: 'gs-mono' };
  for (const [tool, args, pattern] of [
    ['push_files', { ...repo, branch: 'main', files: [] }, /main or master/],
    ['create_or_update_file', { ...repo, branch: 'master' }, /main or master/],
    ['delete_branch', { ...repo, branch: 'feature' }, /deletes/],
    ['push_files', { ...repo, files: [] }, /implicit/],
    ['push_files', 'not json', /implicit/],
  ]) {
    // Cursor does not apply `ask` to MCP calls, so the guard denies them.
    const decision = runCursor(cursorMcp(tool, args));
    assert.equal(decision?.permission, 'deny', tool);
    assert.match(decision.user_message, pattern, tool);
    assert.match(decision.user_message, /does not enforce approval/, tool);
  }
  assert.equal(
    runCursor(cursorMcp('push_files', { ...repo, branch: 'feature' })),
    null
  );
  assert.equal(runCursor(cursorMcp('get_file_contents', repo)), null);
  assert.equal(runCursor(cursorMcp('search_issues', 'not json')), null);
  // A stdio server's launch command is not a shell command to check.
  assert.equal(
    runCursor(
      cursorMcp(
        'get_me',
        {},
        {
          url: undefined,
          command: 'git push origin main',
          hook_event_name: undefined,
        }
      )
    ),
    null
  );
});

test('Cursor reads a command as both POSIX shell and PowerShell', () => {
  // PowerShell-only directory change and quoting.
  assert.ok(
    runCursor(cursorShell('Set-Location /repo/on-main; git push', WORK))
  );
  assert.ok(runCursor(cursorShell("git push origin 'HEAD:main'")));
  // POSIX-only forms.
  assert.ok(runCursor(cursorShell('bash -c "git push origin main"')));
  assert.ok(runCursor(cursorShell('cd /repo/on-main && git push', WORK)));
});

test('Cursor input that cannot be read fails closed only when it looks like a push', () => {
  assert.equal(runCursor({}), null);
  assert.equal(runCursor({ command: '' }), null);
  assert.equal(runCursor({ command: 42 }), null);
  assert.equal(
    runCursor({ command: ['git', 'push', 'origin', 'main'] })?.permission,
    'ask'
  );
  assert.equal(
    decideRaw('git push origin main {', { cursor: true })?.permission,
    'ask'
  );
  assert.equal(decideRaw('hello {', { cursor: true }), null);
});

test("the CLI answers Cursor in Cursor's shape", t => {
  const { dir: cwd } = gitFixture(t);
  const ask = JSON.parse(
    runCli(JSON.stringify(cursorShell('git push origin main', cwd)), [
      '--cursor',
    ])
  );
  assert.equal(ask.permission, 'ask');
  assert.equal(ask.hookSpecificOutput, undefined);
  assert.equal(
    runCli(JSON.stringify(cursorShell('git push origin feature', cwd)), [
      '--cursor',
    ]),
    ''
  );
  assert.equal(
    runCli(JSON.stringify(cursorShell('git status', cwd)), ['--cursor']),
    ''
  );
  assert.equal(
    JSON.parse(runCli('{"command":"git push origin main"', ['--cursor']))
      .permission,
    'ask'
  );
  assert.equal(runCli('not json', ['--cursor']), '');
  const mcpDeny = JSON.parse(
    runCli(
      JSON.stringify(
        cursorMcp('push_files', { owner: 'o', repo: 'r', branch: 'main' })
      ),
      ['--cursor']
    )
  );
  assert.equal(mcpDeny.permission, 'deny');
  assert.equal(
    runCli(JSON.stringify(cursorMcp('get_me', {})), ['--cursor']),
    ''
  );
});

test('.cursor/hooks.json registers the push guard for shell commands', () => {
  const config = JSON.parse(
    readFileSync(new URL('../.cursor/hooks.json', import.meta.url), 'utf8')
  );
  assert.equal(config.version, 1);
  const entries = config.hooks.beforeShellExecution;
  const entry = entries.find(row => row.command.includes('guard-git-push.mjs'));
  assert.ok(entry, 'hook is registered');
  // Project hooks run from the project root; Cursor then pipes the payload in.
  assert.equal(entry.command, 'node scripts/guard-git-push.mjs --cursor');
  // "no output" is a failure that blocks only with failClosed, and the silent
  // case prints nothing, so failClosed would block every work-branch push.
  assert.notEqual(entry.failClosed, true);
  assert.equal(entry.type ?? 'command', 'command');
  // No matcher: a text prefilter misses `g"i"t push` and backslash-newline
  // continuations that the shell joins, so the script sees every command and
  // stays silent for the ones that are not pushes.
  assert.equal(entry.matcher, undefined);

  // MCP calls go through the same script; no matcher, since Cursor does not
  // document what a beforeMCPExecution matcher is tested against.
  const mcp = config.hooks.beforeMCPExecution.find(row =>
    row.command.includes('guard-git-push.mjs')
  );
  assert.ok(mcp, 'MCP hook is registered');
  assert.equal(mcp.command, 'node scripts/guard-git-push.mjs --cursor');
  assert.equal(mcp.matcher, undefined);
  assert.notEqual(mcp.failClosed, true);
});

for (const path of ['.claude/settings.json', '.codex/hooks.json'])
  test(`${path} registers the push guard synchronously`, () => {
    const settings = JSON.parse(
      readFileSync(new URL('../' + path, import.meta.url), 'utf8')
    );
    const entry = settings.hooks.PreToolUse.find(row =>
      row.hooks.some(hook => hook.command.includes('guard-git-push.mjs'))
    );
    assert.ok(entry, 'hook is registered');
    const matcher = new RegExp('^(?:' + entry.matcher + ')$');
    assert.ok(matcher.test('Bash'));
    assert.ok(matcher.test('mcp__github__push_files'));
    assert.ok(!matcher.test('Read'));
    if (path.startsWith('.claude'))
      assert.ok(matcher.test('PowerShell'), 'Claude Code PowerShell tool');
    for (const hook of entry.hooks) {
      assert.notEqual(hook.async, true);
      assert.equal(hook.type, 'command');
    }
    // Codex cannot ask, so its registration must select deny explicitly.
    const command = entry.hooks[0].command;
    assert.equal(command.includes('--codex'), path.startsWith('.codex'));
  });

// Round 4 review findings (and the bypasses reported on issue #909).
test('round 4: Git reads 0x0 and 0k as false', () => {
  for (const value of ['0x0', '0k', '0', '00', 'false', 'off', ''])
    assert.equal(gitBoolean(value), false, value);
  for (const value of ['0x1', '1k', '017', 'true', 'yes', true])
    assert.equal(gitBoolean(value), true, String(value));
  assert.equal(gitBoolean('maybe'), undefined);
});

test('round 4: a failed cd followed by || false leaves the directory unknown', () => {
  assertSilent(bash('cd work || exit 1; git push origin feature', '/repo'));
  assertAsk(bash('cd work || false; git push origin feature', '/repo'));
});

test('round 4: |& still pipes the stream into the shell', () => {
  assertAsk(bash("printf 'git push origin main\\n' |& bash"), /main/);
  assertSilent(bash("printf 'git push origin feature\\n' |& bash"));
});

test('round 4: escapes, compound statements and function bodies are denied (issue #909)', () => {
  for (const command of [
    String.raw`printf 'git push origin mai\x6e\n' | sh`,
    'if true; then git push origin main; fi',
    'while true; do git push origin main; break; done',
    'f() { git push origin main; }; f',
    String.raw`git push origin $'mai\x6e'`,
  ])
    assertDeny(bash(command), null, command);
});

test('round 4: the --no-verify reason says why and how to rerun', () => {
  const reason = out(
    run(bash('git push --no-verify origin feature'))
  ).permissionDecisionReason;
  assert.match(reason, /AGENTS\.md prohibits on pushes \(rerun without it\)/);
});

test('round 4: real Git config is read for the selected remote and tags/ sources', t => {
  const { dir, git } = gitFixture(t);
  const check = command =>
    out(decide(bash(command, dir), { pushTargetOf: realPushTarget }))
      ?.permissionDecisionReason;
  // Git accepts 0x0 and 0k as false.
  git('config', 'push.followTags', 'true');
  assert.equal(
    check('git -c push.followTags=0x0 push origin HEAD:feature'),
    undefined
  );
  assert.equal(
    check('git -c push.followTags=0k push origin HEAD:feature'),
    undefined
  );
  git('config', 'push.followTags', 'false');
  // A push mapping on another remote does not change what origin receives.
  git('config', 'remote.other.push', 'refs/heads/feature:refs/heads/main');
  assert.equal(check('git push origin feature'), undefined);
  assert.match(check('git push other feature'), /remote/);
  git('config', '--unset', 'remote.other.push');
  assert.equal(
    check(
      'git -c remote.other.push=refs/heads/feature:refs/heads/main push origin feature'
    ),
    undefined
  );
  assert.match(
    check(
      'git -c remote.origin.push=refs/heads/feature:refs/heads/main push origin feature'
    ),
    /remote/
  );
  // tags/v1 names the tag refs/tags/v1, as v1 does.
  git('tag', 'v1');
  assert.match(check('git push origin tags/v1'), /local tag/);
});

// Round 5 review findings.
test('round 5: Git rejects boolean integers outside a signed 32-bit int', () => {
  for (const value of ['2097151k', '2147483647', '-2147483648', '1g'])
    assert.equal(gitBoolean(value), true, value);
  for (const value of ['2097152k', '2147483648', '-2147483649', '2g'])
    assert.equal(gitBoolean(value), undefined, value);
  assert.equal(gitBoolean('0k'), false);
});

test('round 5: a top-level return after a failed cd does not end the shell', () => {
  assertAsk(bash('cd work || return 1; git push origin feature', '/repo'));
  assertSilent(bash('cd work || exit 1; git push origin feature', '/repo'));
});

test('round 5: zsh syntax checks and stdin-free shells do not run a push', () => {
  for (const command of [
    "zsh --no-exec -c 'git push origin main'",
    "zsh -i -n -c 'git push origin main'",
    "bash -c ':' <<'EOF'\ngit push origin main\nEOF",
    "bash -c 'echo ok' <<'EOF'\ngit push origin main\nEOF",
  ])
    assertSilent(bash(command), command);
  // A shell that reads stdin, or an inline script that may, still counts.
  for (const command of [
    "bash -s <<'EOF'\ngit push origin main\nEOF",
    "bash -c 'sh' <<'EOF'\ngit push origin main\nEOF",
    "zsh -n -o exec -c 'git push origin main'",
  ])
    assertAsk(bash(command), /main/, command);
});

test('round 5: an unmodelled printf stream says it could not be inspected', () => {
  const reason = out(
    run(bash("printf 'echo %02d\\n' 1 | sh"))
  ).permissionDecisionReason;
  assert.match(reason, /could not inspect the shell input/);
  assert.doesNotMatch(reason, /too large/);
  // Escaped backslashes are one supported escape each.
  assertSilent(bash("echo -e 'echo a\\\\path' | bash"));
});

test('round 5: declare and typeset can change Git state', () => {
  for (const command of [
    'declare -x GIT_CONFIG_GLOBAL=/tmp/example; git push origin HEAD:refs/heads/feat/x',
    'typeset -x GIT_DIR=/tmp/x; git push origin HEAD:refs/heads/feat/x',
  ])
    assertAsk(bash(command), null, command);
});

test('round 5: many substitutions and git tokens are handled in linear time', () => {
  // Correctness on large inputs only: a wall-clock limit would be flaky.
  assertSilent(
    bash('echo ' + '$(true) '.repeat(5000) + '; git push origin feature')
  );
  assertSilent(bash('true ' + 'git '.repeat(16000)));
});

// Round 6 review findings.
test('round 6: set -- and shift make a forwarded operand unreliable', () => {
  for (const command of [
    `sh -c 'set -- main; git push origin "$1"' _ feature`,
    `sh -c 'shift; git push origin "$1"' _ feature main`,
    `sh -c 'eval set -- main; git push origin "$1"' _ feature`,
  ])
    assertDeny(bash(command), null, command);
  // Unchanged parameters still bind.
  assertSilent(bash(`sh -c 'git push origin "$1"' _ feature`));
  // No operands: "$@" is no word at all.
  assertSilent(bash(`sh -c 'git push origin HEAD:refs/heads/feature "$@"'`));
});

test('round 6: a quoted shell name still reads a heredoc as code', () => {
  assertAsk(
    bash(`bash -c 'b"a"s"h"' <<'EOF'\ngit push origin main\nEOF`),
    /main/
  );
  assertSilent(bash(`bash -c 'echo cat' <<'EOF'\ngit push origin main\nEOF`));
});

test('round 6: awk programs that run commands are code', () => {
  for (const command of [
    `awk 'BEGIN{system("git push origin main")}'`,
    `awk 'BEGIN{system("gi" "t pu" "sh origin main")}'`,
    `awk 'BEGIN{c="git"; system(c)}'`,
  ])
    assertDeny(bash(command), null, command);
  assertSilent(bash(`awk '{print $1}' notes.txt`));
  assertSilent(bash(`awk 'BEGIN{system("date")}'`));
});

test('round 6: the stdin a shell really reads is checked', () => {
  // A later file redirect replaces the pipe or the heredoc.
  assertSilent(bash("printf 'echo %02d\\n' 1 | sh </dev/null"));
  assertSilent(bash("bash -s <<'EOF' </dev/null\ngit push origin main\nEOF"));
  assertAsk(bash("bash </dev/null <<'EOF'\ngit push origin main\nEOF"), /main/);
  // A producer whose stdout is redirected sends nothing down the pipe.
  assertSilent(bash("printf '%5s\\n' push >/dev/null | sh"));
  // Only fd 0 is stdin: a document on fd 3 is not the script.
  assertSilent(bash("bash <<<'echo ok' 3<<'EOF'\ngit push origin main\nEOF"));
  assertSilent(bash(`label=push; bash <<<'echo ok' 3<<< "$label"`));
});

test('round 6: read-only config lookups and printf -- formats are literal', () => {
  assertSilent(bash('if true; then git config --get push.default; fi'));
  assertDeny(
    bash(
      'if true; then git config --get push.default; git push origin main; fi'
    )
  );
  assertSilent(bash("printf -- '-%s\\n' sample | sh"));
  assertSilent(bash("echo -Ee 'echo push\\n:' | sh"));
});

test('round 6: the last tag-following flag wins and Git whitespace is ASCII', () => {
  assertSilent(
    bash(
      'git push --follow-tags --no-follow-tags origin HEAD:refs/heads/feature'
    )
  );
  assertAsk(
    bash(
      'git push --no-follow-tags --follow-tags origin HEAD:refs/heads/feature'
    ),
    /--follow-tags/
  );
  assert.equal(gitBoolean(' 0'), false);
  assert.equal(gitBoolean(' 0'), undefined);
});

test('round 6: a deep pushd stack is snapshotted without copying', () => {
  const command =
    Array.from({ length: 5000 }, () => 'pushd /repo/work').join('; ') +
    '; git push origin feature';
  assertSilent(bash(command));
});
