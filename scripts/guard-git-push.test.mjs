import assert from 'node:assert/strict';
import { execFileSync, spawn, spawnSync } from 'node:child_process';
import {
  existsSync,
  mkdirSync,
  mkdtempSync,
  readFileSync,
  realpathSync,
  rmSync,
  symlinkSync,
  writeFileSync,
} from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath, pathToFileURL } from 'node:url';

import {
  decide,
  decideCursor,
  decideHookInput,
  gitBoolean,
  realPushTarget,
} from './guard-git-push.mjs';
import { decideFailClosed } from './lib/hook-runner.mjs';

const SCRIPT = fileURLToPath(new URL('./guard-git-push.mjs', import.meta.url));

// Git exports GIT_DIR, GIT_INDEX_FILE and similar variables to its hooks, and
// they win over `git -C <dir>`. If a hook runs this suite, the temporary
// fixtures below would commit to the checkout's branch, tag it and write
// config into the real repository (a ported copy once did). Drop them
// before any test spawns Git. Windows keeps a variable's casing (Git_Dir).
for (const key of Object.keys(process.env))
  if (key.toUpperCase().startsWith('GIT_')) delete process.env[key];

// User and system Git config (push.followTags, commit.gpgSign, ...) would
// change what the fixtures, the real lookup and the CLI children see. Point
// every lookup at one empty global config and skip the system one. Git 2.32+
// reads GIT_CONFIG_GLOBAL; older Git (2.31 still supports --initial-branch)
// ignores it and reads $HOME/.gitconfig when there is no XDG config, so the
// file lives at that fallback path and both variables name it.
const gitHome = mkdtempSync(join(tmpdir(), 'gs-push-guard-config-'));
process.on('exit', () => rmSync(gitHome, { recursive: true, force: true }));
process.env.GIT_CONFIG_GLOBAL = join(gitHome, '.gitconfig');
writeFileSync(process.env.GIT_CONFIG_GLOBAL, '');
process.env.GIT_CONFIG_NOSYSTEM = '1';
process.env.HOME = gitHome;
process.env.USERPROFILE = gitHome;
process.env.XDG_CONFIG_HOME = gitHome;

// Fake checkouts, keyed by the last path segment, so no real repository is
// needed (the real lookup runs `git remote`, `git symbolic-ref` and `git config`).
const base = { branch: 'feature', remotes: ['origin', 'upstream'] };
const CHECKOUTS = {
  work: base,
  'on-main': { ...base, branch: 'main' },
  detached: { ...base, branch: '' },
  'remote-push': { ...base, remotePush: true },
  mirror: { ...base, remoteMirror: true },
  'follow-tags': { ...base, followTags: true },
  'upstream-default': { ...base, pushDefault: 'upstream' },
  submodules: { ...base, recurseSubmodules: 'on-demand' },
  'submodules-check': { ...base, recurseSubmodules: 'check' },
};
const lookups = [];
const pushTargetOf = (dir, { sources = [] } = {}) => {
  lookups.push(dir);
  const name = dir.replace(/\\/g, '/').split('/').pop();
  if (!(name in CHECKOUTS)) throw new Error('not a repository');
  return {
    ...CHECKOUTS[name],
    tagSources: sources.filter(src => /^(?:v\d|tags\/|refs\/tags\/)/.test(src)),
  };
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
  git('remote', 'add', 'origin', 'https://example.invalid/fixture.git');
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
// The allowlist denies, in every tool, a command that mentions a verb, shell,
// interpreter or expansion and is not a list of literal allowlisted commands.
function assertDeny(input, pattern, label = JSON.stringify(input.tool_input)) {
  const decision = run(input);
  assert.ok(decision, `${label} should be denied`);
  assert.equal(out(decision).permissionDecision, 'deny', label);
  const reason = out(decision).permissionDecisionReason;
  assert.match(reason, /Allowed forms/, label);
  assert.match(
    reason,
    /git push \[-u\|--set-upstream\] <remote> HEAD:refs\/heads\/<branch>/,
    label
  );
  if (pattern) assert.match(reason, pattern, label);
}

test('commands that are not pushes stay silent, and plain work-branch pushes pass', () => {
  for (const command of [
    'ls',
    'pnpm test',
    'git status',
    'git log --oneline -5',
    'git commit -m "fix: x"',
    'git push origin HEAD:refs/heads/feature',
    'git push -u origin HEAD:refs/heads/feature',
    'git push origin feature',
    'git push origin feature:refs/heads/feature',
    'git push upstream HEAD:refs/heads/feature',
    'cd /repo/work && git push origin HEAD:refs/heads/feature',
    'git -C /repo/work push origin HEAD:refs/heads/feature',
    'git push origin HEAD:refs/heads/feature > push.log 2>&1; echo EXIT=$?',
  ])
    assertSilent(bash(command), command);
  // A detached worktree pushes HEAD to an explicit branch.
  assertSilent(
    bash('git push origin HEAD:refs/heads/feature', '/repo/detached')
  );
  assertSilent(powershell('git push origin HEAD:refs/heads/feature'));
});

test('main or master asks in Claude Code and Cursor, and is denied in Codex', () => {
  for (const command of [
    'git push origin HEAD:refs/heads/main',
    'git push origin HEAD:refs/heads/master',
    'git push origin main',
    'git push origin MAIN',
    'git push origin feature:refs/heads/main',
  ])
    assertAsk(bash(command), /main or master/, command);
  const codex = out(run(codexBash('git push origin main')));
  assert.equal(codex.permissionDecision, 'deny');
  assert.match(codex.permissionDecisionReason, /human must run this push/);
  assert.equal(
    out(run(bash('git push origin main'), { codex: true })).permissionDecision,
    'deny'
  );
  assert.equal(
    out(run(codexBash('git push origin main'), { codex: false }))
      .permissionDecision,
    'ask'
  );
});

test('checkout configuration that widens or redirects a push asks', () => {
  for (const [command, cwd, pattern] of [
    [
      'git push origin HEAD:refs/heads/feature',
      '/repo/follow-tags',
      /followTags/,
    ],
    ['git push origin HEAD:refs/heads/feature', '/repo/mirror', /mirror/],
    ['git push origin v1.0', WORK, /local tag/],
    ['git push origin tags/v1', WORK, /local tag/],
    ['git push origin feature', '/repo/remote-push', /remote\.<name>\.push/],
    [
      'git push origin feature',
      '/repo/upstream-default',
      /push\.default=upstream/,
    ],
    [
      'git push origin HEAD:refs/heads/feature',
      '/repo/submodules',
      /submodule/,
    ],
    ['git push nowhere HEAD:refs/heads/feature', WORK, /not configured/],
    [
      'git push origin HEAD:refs/heads/feature',
      '/repo/unknown',
      /could not be read/,
    ],
    ['cd /repo/work; git push origin feature', WORK, /working directory/],
    [
      'true || cd /repo/work && git push origin feature',
      '/repo/mirror',
      /working directory/,
    ],
  ])
    assertAsk(bash(command, cwd), pattern, `${command} in ${cwd}`);
  for (const [command, cwd] of [
    [
      'git push --no-follow-tags origin HEAD:refs/heads/feature',
      '/repo/follow-tags',
    ],
    ['git push origin feature:refs/heads/feature', '/repo/remote-push'],
    ['git push origin feature:refs/heads/feature', '/repo/upstream-default'],
    ['git push origin HEAD:refs/heads/feature', '/repo/submodules-check'],
  ])
    assertSilent(bash(command, cwd), `${command} in ${cwd}`);
  assertAsk(
    bash('git push origin HEAD:refs/heads/feature', null),
    /working directory/
  );
});

test('pushes outside the allowlisted forms are denied in every tool', () => {
  for (const command of [
    'git push',
    'git push origin HEAD',
    'git push --force origin feature',
    'git push -f origin feature',
    'git push origin +feature',
    'git push --delete origin feature',
    'git push origin :feature',
    'git push --tags origin',
    'git push --follow-tags origin feature',
    'git push --all origin',
    'git push --mirror origin',
    'git push --no-verify origin feature',
    'git push origin feature other',
    'git -c push.followTags=false push origin feature',
    'GIT_DIR=x git push origin feature',
    'git push origin $BRANCH',
    "g''it push origin main",
    'bash -c "git push origin feature"',
  ]) {
    assertDeny(bash(command), null, command);
    assert.equal(
      out(run(codexBash(command))).permissionDecision,
      'deny',
      command
    );
    assert.equal(
      run(powershell(command)) &&
        out(run(powershell(command))).permissionDecision,
      'deny',
      command
    );
    assert.equal(
      decideCursor({ command, cwd: WORK }, { pushTargetOf }).permission,
      'deny',
      command
    );
  }
  assertDeny(
    bash('git push --no-verify origin feature'),
    /AGENTS\.md prohibits/
  );
});

test('GitHub MCP writes protect branches without blocking reads', () => {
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
  assertSilent({
    tool_name: 'mcp__filesystem__create_file',
    tool_input: { path: 'notes.txt' },
  });
  for (const ref of [
    'tags/v1.0',
    'refs/tags/v1.0',
    'notes/review',
    'refs/notes/review',
  ])
    assertAsk({ tool_name: 'mcp__github__update_ref', tool_input: { ref } });
  for (const ref of ['heads/feature', 'refs/heads/feature'])
    assertSilent({ tool_name: 'mcp__github__update_ref', tool_input: { ref } });
});

test('tools other than the shell tools are ignored, and malformed input never crashes', () => {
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
  ])
    assert.equal(run(input), null, JSON.stringify(input));
  // A shell tool without a text command is malformed input: denied.
  for (const input of [
    { tool_name: 'Bash' },
    { tool_name: 'Bash', tool_input: {} },
    { tool_name: 'Bash', tool_input: { command: null } },
    { tool_name: 'PowerShell', tool_input: { description: 'git push' } },
  ])
    assertDeny(input, /not text/, JSON.stringify(input));
  for (const input of [undefined, null, 42, 'git push origin main', [], {}])
    assert.doesNotThrow(() => run(input));
  assertSilent(bash('echo "oops'));
  assertDeny(bash('git push origin "main'), /unterminated/);
  assertDeny(
    { tool_name: 'Bash', tool_input: { command: ['git', 'push', 'origin'] } },
    /not text/
  );
  for (const raw of [
    'not json',
    '{"tool_input": {"command": "git push --f',
    'null',
    '[]',
    '"git push"',
    '',
  ])
    assert.throws(() => decideHookInput(raw), raw);
});

test('a failing real lookup is treated as unreadable, not as allowed', () => {
  const decision = decide(
    bash('git push origin HEAD:refs/heads/feature', '/repo/anywhere'),
    {
      pushTargetOf: () => {
        throw new Error('git is not installed');
      },
    }
  );
  assert.equal(out(decision).permissionDecision, 'ask');
  assert.match(out(decision).permissionDecisionReason, /could not be read/);
  lookups.length = 0;
  run(bash('git push origin feature'));
  assert.equal(lookups.length, 1, 'the checkout is read for every push');
});

test('real Git reads remotes, tags and the settings that widen a push, without pushing', t => {
  const { dir, git } = gitFixture(t);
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
  assert.equal(check('git push origin some-work-branch'), undefined);
  assert.equal(check('git push origin HEAD:refs/heads/feature'), undefined);
  assert.match(
    check('git push upstream HEAD:refs/heads/feature'),
    /not configured/
  );
  assert.match(check('git push origin main'), /main or master/);
  git('tag', 'v1.0');
  assert.match(check('git push origin v1.0'), /local tag/);
  assert.match(check('git push origin v1.0:refs/heads/feature'), /local tag/);
  git('tag', 'v1');
  assert.match(check('git push origin tags/v1'), /local tag/);
  git('config', 'push.followTags', 'true');
  assert.match(check('git push origin HEAD:refs/heads/feature'), /followTags/);
  // GIT_CONFIG redirects `git config` but not `git push`.
  process.env.GIT_CONFIG = process.env.GIT_CONFIG_GLOBAL;
  try {
    assert.match(
      check('git push origin HEAD:refs/heads/feature'),
      /followTags/
    );
  } finally {
    delete process.env.GIT_CONFIG;
  }
  assert.equal(
    check('git push --no-follow-tags origin HEAD:refs/heads/feature'),
    undefined
  );
  git('config', 'push.followTags', '0x0');
  assert.equal(check('git push origin HEAD:refs/heads/feature'), undefined);
  git('config', 'push.followTags', 'false');
  git('config', 'remote.origin.mirror', 'true');
  assert.match(check('git push origin HEAD:refs/heads/feature'), /mirror/);
  git('config', 'remote.origin.mirror', 'false');
  // A push mapping on another remote does not change what origin receives.
  git('remote', 'add', 'other', 'https://example.invalid/other.git');
  git('config', 'remote.other.push', 'refs/heads/feature:refs/heads/main');
  assert.equal(check('git push origin feature'), undefined);
  assert.match(check('git push other feature'), /remote/);
  assert.equal(check('git push other feature:refs/heads/feature'), undefined);
  git('config', '--unset', 'remote.other.push');
  git('config', 'push.default', 'upstream');
  git('config', 'branch.feature.merge', 'refs/heads/main');
  assert.match(check('git push origin feature'), /push\.default=upstream/);
  git('config', '--unset', 'push.default');
});

test('round 7: submodule recursion asks, check and no stay silent', t => {
  const { dir, git } = gitFixture(t);
  const check = command =>
    out(decide(bash(command, dir), { pushTargetOf: realPushTarget }))
      ?.permissionDecisionReason;
  const push = 'git push origin HEAD:refs/heads/feature';
  for (const value of ['on-demand', 'only']) {
    git('config', 'push.recurseSubmodules', value);
    assert.match(check(push), /submodule/, value);
  }
  for (const value of ['check', 'no']) {
    git('config', 'push.recurseSubmodules', value);
    assert.equal(check(push), undefined, value);
  }
  git('config', '--unset', 'push.recurseSubmodules');
  git('config', 'submodule.recurse', 'true');
  assert.match(check(push), /submodule/, 'submodule.recurse fallback');
  git('config', 'push.recurseSubmodules', 'check');
  assert.equal(check(push), undefined, 'push.recurseSubmodules wins');
  git('config', '--unset', 'push.recurseSubmodules');
  git('config', 'submodule.recurse', 'false');
  assert.equal(check(push), undefined);
});

test('real-Git fixtures ignore user and system configuration', t => {
  const { git } = gitFixture(t);
  assert.equal(process.env.GIT_CONFIG_NOSYSTEM, '1');
  assert.equal(process.env.GIT_CONFIG_GLOBAL, join(gitHome, '.gitconfig'));
  assert.equal(
    git('config', '--global', '--list', '--show-origin'),
    '',
    'the global config the tests use is empty'
  );
});

test('Git booleans are read the way Git reads them', () => {
  for (const value of ['0x0', '0k', '0', '00', 'false', 'off', '', ' 0'])
    assert.equal(gitBoolean(value), false, value);
  for (const value of ['0x1', '1k', '017', 'true', 'yes', true, '2097151k'])
    assert.equal(gitBoolean(value), true, String(value));
  for (const value of ['maybe', '2097152k', '2147483648', '\u00a00'])
    assert.equal(gitBoolean(value), undefined, value);
});

const runCli = (stdin, args = []) =>
  execFileSync(process.execPath, [SCRIPT, ...args], {
    input: stdin,
    encoding: 'utf8',
  });

test('the CLI asks for Claude Code, denies for Codex, and is silent otherwise', t => {
  const { dir: cwd } = gitFixture(t);
  const ask = JSON.parse(
    runCli(JSON.stringify(bash('git push origin main', cwd)))
  );
  assert.equal(ask.hookSpecificOutput.permissionDecision, 'ask');
  const deny = JSON.parse(
    runCli(JSON.stringify(powershell('git push --force origin feature')))
  );
  assert.equal(deny.hookSpecificOutput.permissionDecision, 'deny');
  const viaFlag = JSON.parse(
    runCli(JSON.stringify(bash('git push origin main', cwd)), ['--codex'])
  );
  assert.equal(viaFlag.hookSpecificOutput.permissionDecision, 'deny');
  assert.equal(
    runCli(
      JSON.stringify(bash('git push origin HEAD:refs/heads/feature', cwd))
    ),
    ''
  );
  assert.equal(runCli(JSON.stringify(bash('git status', cwd))), '');
  assert.equal(runCli(JSON.stringify({ tool_name: 'Read' })), '');
  // Unreadable or unexpected input fails closed in every host's shape.
  for (const stdin of [
    'null',
    '',
    'not json',
    '[]',
    '{"tool_name":"Bash","tool_input":{"command":"git push origin main"',
  ]) {
    const denied = JSON.parse(runCli(stdin));
    assert.equal(denied.hookSpecificOutput.permissionDecision, 'deny', stdin);
    assert.match(
      denied.hookSpecificOutput.permissionDecisionReason,
      /the guard failed/
    );
    assert.equal(
      JSON.parse(runCli(stdin, ['--codex'])).hookSpecificOutput
        .permissionDecision,
      'deny'
    );
    assert.equal(JSON.parse(runCli(stdin, ['--cursor'])).permission, 'deny');
  }
});

test('every lexer advances or refuses: CR, CRLF, U+00A0, U+2028, form feed and tab', () => {
  for (const command of [
    'git push --force origin main\r',
    'git status\r\n',
    'git status\r\ngit push origin HEAD:refs/heads/feature',
    'git status\rgit push origin main',
    'git push origin main\u00a0',
    'git\u00a0push origin main',
    'git push\u2028origin main',
    'git push\u2029origin main',
    'git\fpush origin main',
    'git\vpush origin main',
    'git status \u3000',
    'git status\u200b',
  ]) {
    assertDeny(bash(command), /carriage return|U\+|outside quotes/);
    assertDeny(powershell(command), /carriage return|U\+|outside quotes/);
    assert.equal(
      runCursor(cursorShell(command), { platform: 'win32' }).permission,
      'deny',
      JSON.stringify(command)
    );
    assert.equal(
      runCursor(cursorShell(command)).permission,
      'deny',
      JSON.stringify(command)
    );
  }
  // A tab separates words in every reading; a no-break space inside quotes
  // is literal text in both shells.
  assertSilent(bash('git\tstatus'));
  assertSilent(bash('git log --grep "a\u00a0b"'));
  assert.equal(
    runCursor(cursorShell('git\tstatus'), { platform: 'win32' }),
    null
  );
});

test('the CLI fails closed when the decision throws or never returns', async t => {
  const dir = mkdtempSync(join(tmpdir(), 'gs-push-guard-runner-'));
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  const fixture = join(dir, 'decisions.mjs');
  writeFileSync(
    fixture,
    [
      "export const throws = () => { throw new Error('injected'); };",
      'export const loops = () => { for (;;); };',
      "export const odd = () => 'allow';",
      'export const silent = () => null;',
      'export const nothing = () => undefined;',
      'export const empty = () => ({});',
      "export const allow = () => ({ permission: 'allow', user_message: 'x', agent_message: 'x' });",
      "export const allowHook = () => ({ hookSpecificOutput: { hookEventName: 'PreToolUse', permissionDecision: 'allow', permissionDecisionReason: 'x' } });",
      "export const askHook = () => ({ hookSpecificOutput: { hookEventName: 'PreToolUse', permissionDecision: 'ask', permissionDecisionReason: 'x' } });",
      "export const denyCursor = () => ({ permission: 'deny', user_message: 'x', agent_message: 'x' });",
    ].join('\n')
  );
  const deny = reason => ({ denied: reason });
  const run = (exportName, timeoutMs = 2000) =>
    decideFailClosed({
      module: pathToFileURL(fixture).href,
      exportName,
      raw: '{}',
      deny,
      timeoutMs,
    });
  assert.match(
    (await run('throws')).denied,
    /the guard failed \(Error: injected\)/
  );
  assert.match((await run('loops', 300)).denied, /no decision within 300 ms/);
  assert.match((await run('odd')).denied, /unexpected value/);
  assert.match((await run('missing')).denied, /the guard failed/);
  assert.equal(await run('silent'), null);
  // Only an explicit null is silence; anything but an ask or deny verdict in
  // a host's shape is a failure.
  for (const name of ['nothing', 'empty', 'allow', 'allowHook'])
    assert.match((await run(name)).denied, /the guard failed/, name);
  assert.equal(
    (await run('askHook')).hookSpecificOutput.permissionDecision,
    'ask'
  );
  assert.equal((await run('denyCursor')).permission, 'deny');
  // The real entry point, with a throw injected through its dependencies.
  assert.equal(
    decide(bash('git push origin feature'), {
      pushTargetOf: () => {
        throw new Error('injected');
      },
    }).hookSpecificOutput.permissionDecision,
    'ask'
  );
});

test('a push chained after a command that can change refs asks', () => {
  for (const command of [
    'git tag feature && git push origin feature',
    'git branch -f feature main && git push origin feature',
    'git checkout -b other && git push -u origin other',
    'git switch other && git push origin HEAD:refs/heads/feature',
    'git fetch --tags && git push origin feature',
    'git tag -a v2 -m x; git push origin HEAD:refs/heads/feature',
    'git reset --hard v1 && git push origin feature',
    'git -C /repo/work stash && git push origin feature',
  ])
    assertAsk(bash(command), /earlier command in the same call/);
  for (const command of [
    'git add -A && git commit -F msg.txt && git push origin HEAD:refs/heads/feature',
    'git branch --show-current && git push origin feature',
    'git tag -l && git push origin feature',
    'git push origin feature && git tag v9',
  ])
    assertSilent(bash(command));
});

test('a quoted ~ or one cmd.exe reads literally is an unknown directory', () => {
  for (const command of [
    "cd '~/work' && git push origin feature",
    'cd "~/work" && git push origin feature',
    "git -C '~/work' push origin feature",
  ])
    assertAsk(bash(command), /working directory could not be determined/);
  assert.equal(
    runCursor(cursorShell('cd ~/work && git push origin feature'), {
      platform: 'win32',
    }).permission,
    'ask'
  );
});

const cursorShell = (command, cwd = WORK) => ({
  conversation_id: 'c',
  generation_id: 'g',
  hook_event_name: 'beforeShellExecution',
  command,
  cwd,
  sandbox: false,
});
const cursorMcp = (tool, args, extra = {}) => ({
  conversation_id: 'c',
  generation_id: 'g',
  hook_event_name: 'beforeMCPExecution',
  tool_name: tool,
  tool_input: typeof args === 'string' ? args : JSON.stringify(args),
  url: 'https://api.githubcopilot.com/mcp/',
  mcp_server_name: 'github',
  ...extra,
});
const runCursor = (input, options = {}) =>
  decideCursor(input, { pushTargetOf, platform: 'linux', ...options });

test('Cursor asks or denies in its own shape and is silent for work-branch pushes', () => {
  for (const command of [
    'git status',
    'npm test',
    'git push origin feature',
    'git push -u origin HEAD:refs/heads/feature',
    'cd /repo/work && git push origin feature',
  ])
    assert.equal(runCursor(cursorShell(command)), null, command);
  const ask = runCursor(cursorShell('git push origin main'));
  assert.equal(ask.permission, 'ask');
  assert.match(ask.user_message, /main or master/);
  assert.equal(ask.agent_message, ask.user_message);
  assert.deepEqual(Object.keys(ask).sort(), [
    'agent_message',
    'permission',
    'user_message',
  ]);
  const deny = runCursor(cursorShell('gh pr merge 285'));
  assert.equal(deny.permission, 'deny');
  assert.match(deny.user_message, /merge-pr\.mjs/);
  assert.equal(runCursor({}), null);
  assert.equal(runCursor({ command: '' }), null);
  assert.equal(runCursor({ command: ['git', 'push'] }).permission, 'deny');
});

test('on Windows Cursor also reads a command as cmd.exe', () => {
  const win = { platform: 'win32' };
  assert.equal(
    runCursor(cursorShell('git push origin HEAD:refs/heads/feature'), win),
    null
  );
  for (const command of [
    'git push origin ma^in',
    'git push origin %BRANCH%',
    'git push origin HEAD:refs/heads/feature ; git show main:refs/heads/main',
    "gh pr comment 1 --body 'x & gh pr merge 1'",
  ])
    assert.equal(
      runCursor(cursorShell(command), win)?.permission,
      'deny',
      command
    );
  assert.equal(runCursor(cursorShell('git commit -m "50%"')), null);
});

test('Cursor MCP calls get the writer checks, and merges are denied', () => {
  const repo = { owner: 'game-scrobbler', repo: 'other-repo' };
  for (const [tool, args, pattern] of [
    ['push_files', { ...repo, branch: 'main', files: [] }, /main or master/],
    ['create_or_update_file', { ...repo, branch: 'master' }, /main or master/],
    ['delete_branch', { ...repo, branch: 'feature' }, /deletes/],
    ['push_files', { ...repo, files: [] }, /implicit/],
    ['push_files', 'not json', /implicit/],
    ['merge_pull_request', { ...repo, pullNumber: 1 }, /merge-pr\.mjs/],
    ['enable_auto_merge', { ...repo, pullNumber: 1 }, /merge-pr\.mjs/],
  ]) {
    const decision = runCursor(cursorMcp(tool, args));
    assert.equal(decision?.permission, 'deny', tool);
    assert.match(decision.user_message, pattern, tool);
  }
  assert.equal(
    runCursor(cursorMcp('push_files', { ...repo, branch: 'feature' })),
    null
  );
  assert.equal(runCursor(cursorMcp('get_file_contents', repo)), null);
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
    'deny'
  );
  assert.equal(JSON.parse(runCli('not json', ['--cursor'])).permission, 'deny');
  const mcpDeny = JSON.parse(
    runCli(
      JSON.stringify(
        cursorMcp('push_files', { owner: 'o', repo: 'r', branch: 'main' })
      ),
      ['--cursor']
    )
  );
  assert.equal(mcpDeny.permission, 'deny');
});

test('.cursor/hooks.json registers the push guard for shell and MCP calls', () => {
  const config = JSON.parse(
    readFileSync(new URL('../.cursor/hooks.json', import.meta.url), 'utf8')
  );
  assert.equal(config.version, 1);
  for (const event of ['beforeShellExecution', 'beforeMCPExecution']) {
    const entry = config.hooks[event].find(row =>
      row.command.includes('guard-git-push.mjs')
    );
    assert.ok(entry, event);
    assert.equal(entry.command, 'node scripts/guard-git-push.mjs --cursor');
    // The silent case prints nothing, so failClosed would block every command.
    assert.notEqual(entry.failClosed, true);
    // No matcher: a text prefilter misses `g"i"t push`.
    assert.equal(entry.matcher, undefined);
  }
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
    if (path.startsWith('.claude')) assert.ok(matcher.test('PowerShell'));
    for (const hook of entry.hooks) {
      assert.notEqual(hook.async, true);
      assert.equal(hook.type, 'command');
      // A hook that cannot start must block, not let the call through:
      // Claude Code's onFailure (v2.1.295+), and exit code 2 for Codex.
      if (path.startsWith('.claude')) {
        assert.equal(hook.onFailure, 'block');
        assert.ok(hook.timeout >= 20);
      } else {
        // POSIX shells, and Windows PowerShell 5.1 (no `||`) through
        // commandWindows: both exit 2 with a reason on stderr.
        assert.match(
          hook.command,
          / \|\| \{ echo '.+Blocked.+' >&2; exit 2; \}$/
        );
        assert.doesNotMatch(hook.commandWindows, /\|\||&&/);
        assert.match(hook.commandWindows, /exit 2 \}$/);
      }
    }
    assert.equal(
      entry.hooks[0].command.includes('--codex'),
      path.startsWith('.codex')
    );
  });

// Every command the shell-modelling guards decided in rounds 1 to 6 (their
// test suites, recorded with the old decisions in guard-regressions.jsonl).
// Each one they stopped must still be stopped: denied by the allowlist, or a
// literal allowlisted push that the checkout checks ask about.
// Entries recorded against a temporary real-Git fixture keep a neutral
// `<fixture-tmp>` placeholder instead of the recording machine's temp path;
// it maps to a fresh empty directory here (the recorded fixture is gone).
const corpusText = readFileSync(
  new URL('./guard-regressions.jsonl', import.meta.url),
  'utf8'
);
const fixtureTmp = mkdtempSync(join(tmpdir(), 'gs-push-guard-corpus-'));
process.on('exit', () => rmSync(fixtureTmp, { recursive: true, force: true }));
const withFixture = value =>
  typeof value === 'string'
    ? value.replaceAll('<fixture-tmp>', fixtureTmp.replace(/\\/g, '/'))
    : value;
const corpus = corpusText
  .split('\n')
  .filter(Boolean)
  .map(line => JSON.parse(line))
  .map(entry =>
    typeof entry.input?.cwd === 'string'
      ? {
          ...entry,
          input: { ...entry.input, cwd: withFixture(entry.input.cwd) },
        }
      : entry
  );

test('the guard corpus holds no machine-local user paths', () => {
  for (const pattern of [
    /[A-Za-z]:(?:\\\\|\\|\/)Users(?:\\\\|\\|\/)/i,
    /\/Users\//,
    /\/home\//,
    /AppData/i,
  ])
    assert.doesNotMatch(corpusText, pattern);
  assert.ok(
    corpus.some(entry =>
      entry.input.cwd?.startsWith(fixtureTmp.replace(/\\/g, '/'))
    )
  );
});
// Literal allowlisted pushes whose old intervention came from a test-specific
// fake checkout; the semantic checks they exercised are tested above.
const PASSES_AS_LITERAL = new Set([
  JSON.stringify(['claude', bash('git push origin feature')]),
]);
const kindOf = decision =>
  decision == null
    ? null
    : (decision.hookSpecificOutput?.permissionDecision ?? decision.permission);

test('rounds 1-6: every push or bypass the old guard stopped is still stopped', () => {
  const failures = [];
  let checked = 0;
  for (const entry of corpus.filter(row => row.hook === 'push')) {
    let decision;
    if (entry.kind === 'cursor')
      decision = decideCursor(entry.input, {
        pushTargetOf,
        platform: entry.platform ?? 'linux',
      });
    else if (entry.kind === 'raw')
      // Unreadable input: the CLI denies whatever decideHookInput throws on.
      decision = (() => {
        try {
          return decideHookInput(entry.input);
        } catch {
          return { permission: 'deny' };
        }
      })();
    else
      decision = decide(entry.input, {
        pushTargetOf,
        codex: entry.kind === 'codex',
      });
    if (entry.old === null) continue;
    checked++;
    if (PASSES_AS_LITERAL.has(JSON.stringify([entry.kind, entry.input])))
      continue;
    // A historical denial stays a denial (an ask would let a person approve
    // it); a historical ask may now be an ask or a denial, never silence.
    const now = kindOf(decision);
    const ok =
      entry.old === 'deny' ? now === 'deny' : now === 'ask' || now === 'deny';
    if (!ok)
      failures.push(`${entry.old} -> ${now}: ${JSON.stringify(entry.input)}`);
  }
  assert.ok(checked > 500, `checked ${checked}`);
  assert.deepEqual(failures, []);
});

test('round 7: the shell-modelling findings are now denied by the allowlist', () => {
  for (const command of [
    // gs-playnite guard-git-push.mjs:96 (eval recreating the pushd stack)
    "pushd /repo/work; true && eval 'popd; pushd /repo/work'; git push origin HEAD:refs/heads/feature",
    // :375 (a heredoc on fd 3)
    "printf ':\\n' | bash 3<<'EOF'\ngit push origin main\nEOF",
    // :620 (stdout duplicated onto itself)
    "printf 'echo %02d\\n' 1 >/dev/null >&1 | sh",
    // :1248 and filemuncher :1250 (cat with a stdin redirect)
    "printf 'echo %02d\\n' 1 | cat </dev/null | sh",
    // fail-closed.mjs:802 (printf x 1>&1 | cat)
    'printf x 1>&1 | cat && git status',
    // betamuncher fail-closed.mjs:629 (escaped heredoc text)
    'bash <<EOF\necho \\$HOME\nEOF',
    // betamuncher fail-closed.mjs:1595 (awk system with a variable)
    'awk \'BEGIN { label="push"; system("echo " label) }\'',
    // betamuncher fail-closed.mjs:1786 (encoded PowerShell after a directory option)
    'pwsh -WorkingDirectory C:/x -EncodedCommand ZwBpAHQA',
    // shell-input.mjs comment, IFS and quote findings
    'sh -c \'git push origin "$1" # do not; shift\' _ feature',
    "sh -c 'IFS=,; git $1' _ push,origin,main",
    "bash -c '# don\\'t\nbash -c \"$1\"' _ 'git push origin feature'",
    // filemuncher fail-closed.mjs:1400 (many assignments before a command)
    'X=1 '.repeat(2000) + 'git push origin feature',
  ])
    assertDeny(bash(command), null, command.slice(0, 80));
});

// The cases d201da232 added to the shell-modelling guard (stdout duplicated
// onto itself, a subshell fallback after cd, an exit behind a wrapper, a
// changed IFS). None is a literal allowlisted list, so each is denied, and a
// cd that may not have run leaves the directory unknown.
test('round 7: the parallel shell-model fixes are denied or ask', () => {
  for (const command of [
    "printf 'git push origin main' 1>&1 | sh",
    "printf 'git push origin main' >&1 | sh",
    "printf 'git push origin main' 2>&1 1>&1 | sh",
    "printf 'git push origin main' >/dev/null >&1 | sh",
    "printf 'git push origin main' >&- | sh",
    'cd /repo/work || (git push origin feature)',
    'cd /repo/work || true && (git push origin feature)',
    'cd /repo/work && (git push origin feature)',
    'cd /repo/work || env exit; git push origin feature',
    'cd /repo/work || sudo exit 1; git push origin feature',
    'cd /repo/work || exit 1 | cat; git push origin feature',
    'cd /repo/work || command exit 1; git push origin feature',
    "bash -c 'IFS=:; git $1' _ push:origin:main",
  ])
    assertDeny(bash(command, '/repo/mirror'), null, command);
  for (const command of [
    'cd /repo/work || exit; git push origin feature',
    'cd /repo/work || timeout 5 exit; git push origin feature',
  ])
    assertAsk(bash(command, '/repo/mirror'), /working directory/, command);
});

// The bypasses reported against the earlier shell-modelling guards.
test('the reported push bypasses are denied', () => {
  for (const command of [
    String.raw`printf 'git push origin mai\x6e\n' | sh`,
    "printf 'git push origin main\\n' |& sh",
    "source /dev/stdin <<'EOF'\ncd /repo/follow-tags\nEOF\ngit push origin feature",
    "pushd A; false && pushd B || eval 'popd; git push origin feature'",
    'cmd /c "cd /repo/follow-tags & git push origin feature"',
    'if false; then cd /repo/work; fi; git push origin feature',
    'while false; do cd /repo/work; done; git push origin feature',
    'f() { git push origin main; }; f',
  ])
    assertDeny(bash(command), null, command);
  // tags/v1 is the tag refs/tags/v1: the checkout check asks.
  assertAsk(bash('git push origin tags/v1'), /local tag/);
});

// A host-shaped CLI around runHook with a short deadline, for the timing tests.
function runnerFixture(t, body) {
  const dir = mkdtempSync(join(tmpdir(), 'gs-push-guard-runner-'));
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  const decisions = join(dir, 'decisions.mjs');
  writeFileSync(decisions, body);
  const cli = join(dir, 'cli.mjs');
  writeFileSync(
    cli,
    [
      `import { runHook } from ${JSON.stringify(new URL('./lib/hook-runner.mjs', import.meta.url).href)};`,
      'await runHook({',
      `  module: ${JSON.stringify(pathToFileURL(decisions).href)},`,
      "  exportName: 'decide',",
      '  timeoutMs: 1500,',
      "  deny: reason => ({ permission: 'deny', user_message: reason, agent_message: reason }),",
      '});',
    ].join('\n')
  );
  return cli;
}
// Runs a hook CLI. The time is taken when the process exits; the result is
// read when its stdout has closed, so no output is cut short. A watchdog
// closes stdin and kills the hook if it never exits (a hook that ignores
// its deadline must fail the test, not hang it).
const timed = (cli, stdin, watchdogMs = 8000) =>
  new Promise(done => {
    const started = Date.now();
    const child = spawn(process.execPath, [cli], {
      stdio: ['pipe', 'pipe', 'inherit'],
    });
    let out = '';
    let ms;
    child.stdout.on('data', chunk => (out += chunk));
    const watchdog = setTimeout(() => {
      child.stdin.destroy();
      child.kill('SIGKILL');
    }, watchdogMs);
    child.once('exit', () => (ms = Date.now() - started));
    child.once('close', (code, signal) => {
      clearTimeout(watchdog);
      done({ code, signal, out, ms });
    });
    stdin(child.stdin);
  });

// Whether a process can still run. Only ESRCH proves it is gone; a zombie
// (killed, not yet reaped by its parent, state Z in /proc on Linux) is
// stopped too.
const alive = pid => {
  try {
    process.kill(pid, 0);
  } catch (error) {
    return error.code !== 'ESRCH';
  }
  try {
    const stat = readFileSync(`/proc/${pid}/stat`, 'utf8');
    return stat.slice(stat.lastIndexOf(')') + 2)[0] !== 'Z';
  } catch {
    return true; // no /proc: signal 0 succeeded, so it exists
  }
};

test('a timeout denies at once and kills the decision process with its children', async t => {
  const pidFile = join(
    mkdtempSync(join(tmpdir(), 'gs-push-guard-pid-')),
    'grandchild.pid'
  );
  t.after(() => rmSync(dirname(pidFile), { recursive: true, force: true }));
  const cli = runnerFixture(
    t,
    [
      "import { execFileSync } from 'node:child_process';",
      'export const decide = () => {',
      '  execFileSync(',
      '    process.execPath,',
      "    ['-e', \"require('node:fs').writeFileSync(process.env.PID_FILE, String(process.pid)); setTimeout(() => {}, 8000)\"],",
      `    { env: { ...process.env, PID_FILE: ${JSON.stringify(pidFile)} } }`,
      '  );',
      '  return null;',
      '};',
    ].join('\n')
  );
  const result = await timed(cli, stdin => stdin.end('{}'));
  assert.equal(result.code, 0);
  assert.match(JSON.parse(result.out).user_message, /no decision within/);
  // The 1500 ms deadline plus start-up: cleanup adds no second wait.
  assert.ok(result.ms < 3500, `exited after ${result.ms} ms`);
  // The Git-like grandchild is gone too, not left to its own timeout.
  const pid = Number(readFileSync(pidFile, 'utf8'));
  const until = Date.now() + 3000;
  while (alive(pid) && Date.now() < until)
    await new Promise(done => setTimeout(done, 50));
  assert.equal(alive(pid), false, `grandchild ${pid} still running`);
});

test(
  'a timeout kills the decision process group even after its leader exited',
  { skip: process.platform === 'win32' },
  async t => {
    const pidFile = join(
      mkdtempSync(join(tmpdir(), 'gs-push-guard-pid-')),
      'helper.pid'
    );
    t.after(() => rmSync(dirname(pidFile), { recursive: true, force: true }));
    // The decision answers and exits at once, but leaves a helper holding its
    // stdout, so the process never closes before the deadline.
    const cli = runnerFixture(
      t,
      [
        "import { spawn } from 'node:child_process';",
        'export const decide = () => {',
        '  spawn(',
        '    process.execPath,',
        "    ['-e', \"require('node:fs').writeFileSync(process.env.PID_FILE, String(process.pid)); setTimeout(() => {}, 8000)\"],",
        `    { stdio: ['ignore', 'inherit', 'ignore'], env: { ...process.env, PID_FILE: ${JSON.stringify(pidFile)} } }`,
        '  ).unref();',
        '  return null;',
        '};',
      ].join('\n')
    );
    const result = await timed(cli, stdin => stdin.end('{}'));
    assert.match(JSON.parse(result.out).user_message, /no decision within/);
    const pid = Number(readFileSync(pidFile, 'utf8'));
    const until = Date.now() + 3000;
    while (alive(pid) && Date.now() < until)
      await new Promise(done => setTimeout(done, 50));
    assert.equal(alive(pid), false, `helper ${pid} still running`);
  }
);

test('an answer from a decision process that exited non-zero is not accepted', async () => {
  const dir = mkdtempSync(join(tmpdir(), 'gs-push-guard-exit-'));
  try {
    const fixture = join(dir, 'decisions.mjs');
    writeFileSync(
      fixture,
      [
        'export const failing = () => { process.exitCode = 1; return null; };',
        "export const crashing = () => { setTimeout(() => { throw new Error('late'); }, 0); return null; };",
        'export const fine = () => null;',
      ].join('\n')
    );
    const run = exportName =>
      decideFailClosed({
        module: pathToFileURL(fixture).href,
        exportName,
        raw: '{}',
        deny: reason => ({ denied: reason }),
        timeoutMs: 5000,
      });
    assert.match((await run('failing')).denied, /exited with code 1/);
    assert.match((await run('crashing')).denied, /exited with code/);
    assert.equal(await run('fine'), null);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test('the deadline covers reading stdin: open input is denied in time', async t => {
  const cli = runnerFixture(t, 'export const decide = () => null;');
  let held;
  const result = await timed(cli, stdin => {
    stdin.write('{"tool_name":"Bash"');
    held = stdin; // never ended
  });
  held.destroy();
  assert.equal(result.signal, null, 'the watchdog had to kill the hook');
  assert.equal(result.code, 0);
  assert.match(
    JSON.parse(result.out).user_message,
    /the hook input could not be read: the hook input did not arrive in time/
  );
  assert.ok(result.ms < 5000, `exited after ${result.ms} ms`);
  // Complete input still gets the decision.
  const silent = await timed(cli, stdin => stdin.end('{}'));
  assert.equal(silent.out, '');
});

test('the effective remote.<name>.mirror wins: a local false overrides a global true', t => {
  const { dir, git } = gitFixture(t);
  const global = process.env.GIT_CONFIG_GLOBAL;
  t.after(() => writeFileSync(global, ''));
  writeFileSync(global, '[remote "origin"]\n\tmirror = true\n');
  assert.equal(realPushTarget(dir, { remote: 'origin' }).remoteMirror, true);
  git('config', 'remote.origin.mirror', 'false');
  assert.equal(realPushTarget(dir, { remote: 'origin' }).remoteMirror, false);
  assert.equal(
    decide(bash('git push origin HEAD:refs/heads/feature', dir), {
      pushTargetOf: realPushTarget,
    }),
    null
  );
  // A later true, or any value Git would reject, still intervenes.
  git('config', '--add', 'remote.origin.mirror', 'maybe');
  // (Git itself refuses to read the config then, so the checkout is unreadable.)
  assert.equal(
    decide(bash('git push origin HEAD:refs/heads/feature', dir), {
      pushTargetOf: realPushTarget,
    }).hookSpecificOutput.permissionDecision,
    'ask'
  );
  git('config', '--unset-all', 'remote.origin.mirror');
  git('config', 'remote.origin.mirror', 'true');
  assert.equal(realPushTarget(dir, { remote: 'origin' }).remoteMirror, true);
});

test('the PowerShell tool gets the PowerShell reading (@name splats)', () => {
  assertDeny(powershell('gh issue list --assignee @me'), /splatting/);
  assertSilent(bash('gh issue list --assignee @me'));
});

test(
  'a git -C path with .. resolves the way Git does (through symlinks)',
  { skip: process.platform === 'win32' },
  t => {
    const { dir: work } = gitFixture(t);
    const root = mkdtempSync(join(tmpdir(), 'gs-push-guard-link-'));
    t.after(() => rmSync(root, { recursive: true, force: true }));
    const child = join(work, 'child');
    mkdirSync(child);
    mkdirSync(join(root, 'entry'));
    symlinkSync(child, join(root, 'entry', 'link'));
    const lookups = [];
    decide(
      bash('git -C entry/link/.. push origin HEAD:refs/heads/feature', root),
      {
        pushTargetOf: dir => {
          lookups.push(dir);
          return { branch: 'feature', remotes: ['origin'] };
        },
      }
    );
    assert.deepEqual(lookups, [realpathSync(work)]);
  }
);

const shPath = (() => {
  for (const candidate of [
    '/bin/sh',
    '/usr/bin/sh',
    'C:/Program Files/Git/usr/bin/sh.exe',
  ])
    if (existsSync(candidate)) return candidate;
  return null;
})();

const codexHooks = () =>
  JSON.parse(
    readFileSync(new URL('../.codex/hooks.json', import.meta.url), 'utf8')
  ).hooks.PreToolUse.flatMap(entry => entry.hooks);
const repoRoot = fileURLToPath(new URL('..', import.meta.url));

test(
  'the Codex registrations exit 2 with a reason when node cannot start',
  { skip: !shPath },
  t => {
    // A PATH with a git shim that finds the checkout and no node, so the
    // command gets as far as launching node.
    const bin = mkdtempSync(join(tmpdir(), 'gs-push-guard-bin-'));
    t.after(() => rmSync(bin, { recursive: true, force: true }));
    writeFileSync(
      join(bin, 'git'),
      `#!/bin/sh\necho '${repoRoot.replace(/\\/g, '/').replace(/\/$/, '')}'\n`,
      { mode: 0o755 }
    );
    for (const hook of codexHooks()) {
      const result = spawnSync(shPath, ['-c', hook.command], {
        input: '{}',
        encoding: 'utf8',
        env: { PATH: bin },
      });
      assert.equal(result.status, 2, hook.command);
      assert.match(result.stderr, /node/, 'node was launched');
      assert.match(result.stderr, /Blocked because the guard could not run/);
    }
  }
);

// The real git executable, for a PATH that has Git but not node.
const gitExe = (() => {
  if (process.platform !== 'win32') return null;
  try {
    return (
      execFileSync('where.exe', ['git'], { encoding: 'utf8' })
        .split(/\r?\n/)
        .map(line => line.trim())
        .find(line => /git\.exe$/i.test(line)) ?? null
    );
  } catch {
    return null;
  }
})();

const windowsPowerShell = (() => {
  const path = 'C:/Windows/System32/WindowsPowerShell/v1.0/powershell.exe';
  return process.platform === 'win32' && existsSync(path) ? path : null;
})();

test(
  'the Codex commandWindows forms run under Windows PowerShell 5.1',
  { skip: !windowsPowerShell || !gitExe },
  () => {
    const run = (command, input, env = process.env) =>
      spawnSync(
        windowsPowerShell,
        ['-NoProfile', '-NonInteractive', '-Command', command],
        { input: JSON.stringify(input), encoding: 'utf8', env }
      );
    for (const hook of codexHooks()) {
      // The guard runs and its verdict passes through.
      const denied = run(hook.commandWindows, {
        tool_name: 'Bash',
        tool_input: {
          command: 'gh pr merge 1 && git push --force origin main',
        },
      });
      assert.equal(denied.status, 0, denied.stderr);
      assert.equal(
        JSON.parse(denied.stdout).hookSpecificOutput.permissionDecision,
        'deny'
      );
      const silent = run(hook.commandWindows, {
        tool_name: 'Bash',
        tool_input: { command: 'git status' },
      });
      assert.equal(silent.status, 0, silent.stderr);
      assert.equal(silent.stdout.trim(), '');
      // Without node but with Git: the checkout is found, launching node
      // fails, and the command exits 2 with the reason on stderr.
      const gitBin = mkdtempSync(join(tmpdir(), 'gs-push-guard-gitbin-'));
      try {
        writeFileSync(join(gitBin, 'git.cmd'), `@"${gitExe}" %*\r\n`);
        const env = {
          ...process.env,
          PATH: `${gitBin};${process.env.SystemRoot ?? 'C:/Windows'}/System32`,
        };
        const found = run('git rev-parse --show-toplevel', {}, env);
        assert.equal(
          found.stdout.trim().replace(/\\/g, '/').toLowerCase(),
          repoRoot.replace(/\\/g, '/').replace(/\/$/, '').toLowerCase(),
          'Git finds the checkout with this PATH'
        );
        assert.notEqual(
          run('node --version', {}, env).status,
          0,
          'node is absent'
        );
        const missing = run(hook.commandWindows, {}, env);
        assert.equal(missing.status, 2, hook.commandWindows);
        assert.match(
          missing.stderr,
          /'?node'? is not recognized|CommandNotFound/
        );
        assert.match(missing.stderr, /Blocked because the guard could not run/);
      } finally {
        rmSync(gitBin, { recursive: true, force: true });
      }
    }
  }
);

test('only HEAD skips the tag lookup; head in another case is a ref name', () => {
  const seen = [];
  const lookup = (dir, { sources = [] } = {}) => {
    seen.push(sources);
    return {
      branch: 'feature',
      remotes: ['origin'],
      tagSources: sources.filter(src => src === 'head'),
    };
  };
  for (const src of ['HEAD', 'head', 'Head'])
    decide(bash(`git push origin ${src}:refs/heads/feature`), {
      pushTargetOf: lookup,
    });
  assert.deepEqual(seen, [[], ['head'], ['Head']]);
  // A local tag named head makes the push ask.
  assert.match(
    decide(bash('git push origin head:refs/heads/feature'), {
      pushTargetOf: lookup,
    }).hookSpecificOutput.permissionDecisionReason,
    /local tag/
  );
});
