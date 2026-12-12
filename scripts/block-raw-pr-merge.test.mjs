import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';

import { decide } from './block-raw-pr-merge.mjs';

const bash = command => ({ tool_name: 'Bash', tool_input: { command } });
const powershell = command => ({
  tool_name: 'PowerShell',
  tool_input: { command },
});
const verdict = input => decide(input)?.hookSpecificOutput.permissionDecision;
const SHA = 'a'.repeat(40);

test('raw merge commands are denied with the guarded command', () => {
  for (const command of [
    'gh pr merge 285',
    'gh pr merge 285 --squash --auto',
    'gh -R game-scrobbler/gs-mono pr merge 285',
    'gh pr merge --repo game-scrobbler/gs-mono 285',
    'GH pr merge 285',
    'gh api -X PUT repos/o/r/pulls/285/merge',
    'gh api --method PUT repos/o/r/pulls/285/merge',
    'gh api repos/o/r/pulls/285/merge -f merge_method=squash',
    'gh api graphql -f query=\'mutation { mergePullRequest(input: {pullRequestId: "x"}) { clientMutationId } }\'',
    "gh api graphql -f query='mutation { enablePullRequestAutoMerge(input: {}) { clientMutationId } }'",
    'curl -X PUT https://api.github.com/repos/o/r/pulls/285/merge',
    'git status && gh pr merge 285',
    'bash -c "gh pr merge 285"',
  ]) {
    const decision = decide(bash(command));
    assert.equal(
      decision?.hookSpecificOutput.permissionDecision,
      'deny',
      command
    );
    const reason = decision.hookSpecificOutput.permissionDecisionReason;
    assert.match(
      reason,
      /merge-pr\.mjs --pr <number> --expected-head <full-sha> --merge/,
      command
    );
    assert.match(reason, /Allowed forms/, command);
  }
  for (const command of [
    'gh pr merge 285',
    'Invoke-RestMethod -Method Put https://api.github.com/repos/o/r/pulls/285/merge',
    'iwr -Method PUT https://api.github.com/repos/o/r/pulls/285/merge',
  ])
    assert.equal(verdict(powershell(command)), 'deny', command);
});

test('the guard, read-only gh calls and mentions in data are allowed', () => {
  for (const command of [
    `node scripts/merge-pr.mjs --pr 285 --expected-head ${SHA} --merge`,
    `node scripts/merge-pr.mjs --pr 285 --expected-head ${SHA}`,
    'gh pr view 285',
    'gh pr checks 285',
    'gh pr list --search "merge conflict"',
    'gh api repos/o/r/pulls/285/merge',
    'gh api -X GET repos/o/r/pulls/285/merge',
    'gh api -X=GET repos/o/r/pulls/285/merge',
    'gh api -XGET repos/o/r/pulls/285/merge',
    "gh api graphql -f query='query { viewer { login } }'",
    'echo gh pr merge 285',
    'rg -n "gh pr merge" docs',
    'git log --grep=merge',
    'git merge origin/main',
    'pnpm test -- scripts/merge-pr.test.mjs',
    'ls',
  ])
    assert.equal(decide(bash(command)), null, command);
  assert.equal(decide(powershell('gh pr view 285')), null);
});

test('GitHub MCP immediate and auto-merge tools are denied, including ChatGPT', () => {
  for (const tool_name of [
    'mcp__github__merge_pull_request',
    'mcp__plugin_github__mergePullRequest',
    'mcp__codex_apps__github_merge_pull_request',
    'mcp__codex_apps__github_enable_auto_merge',
    'mcp__github__enableAutoMerge',
    'mcp__github__enable_pull_request_auto_merge',
    'mcp__github__enablePullRequestAutoMerge',
  ])
    assert.equal(verdict({ tool_name, tool_input: {} }), 'deny', tool_name);
});

test('generic MCP API tools cannot send REST or multiline GraphQL merges', () => {
  for (const input of [
    {
      tool_name: 'mcp__github__graphql',
      tool_input: {
        query:
          'mutation {\n mergePullRequest(input: {}) { clientMutationId } }',
      },
    },
    {
      tool_name: 'mcp__github__api',
      tool_input: { method: 'PUT', path: 'repos/o/r/pulls/12/merge' },
    },
    {
      tool_name: 'mcp__github__http_request',
      tool_input: {
        request: {
          body: JSON.stringify({
            query:
              '\nmutation{\nenablePullRequestAutoMerge(input:{}){clientMutationId}}',
          }),
        },
      },
    },
    {
      tool_name: 'mcp__github__api',
      tool_input: {
        method: { toString: null },
        path: 'repos/o/r/pulls/12/merge',
      },
    },
  ])
    assert.equal(verdict(input), 'deny', JSON.stringify(input.tool_input));
  assert.equal(
    decide({
      tool_name: 'mcp__github__graphql',
      tool_input: { query: 'query { viewer { login } }' },
    }),
    null
  );
  assert.equal(
    decide({
      tool_name: 'mcp__github__api',
      tool_input: { method: 'GET', path: 'repos/o/r/pulls/12/merge' },
    }),
    null
  );
});

test('other tools are ignored; a shell tool without a text command is denied', () => {
  for (const input of [
    undefined,
    null,
    {},
    { tool_name: 'Read', tool_input: { file_path: 'gh pr merge 1' } },
  ])
    assert.equal(decide(input), null, JSON.stringify(input));
  for (const input of [
    { tool_name: 'Bash' },
    { tool_name: 'Bash', tool_input: {} },
    { tool_name: 'Bash', tool_input: { command: null } },
    { tool_name: 'PowerShell', tool_input: { command: undefined } },
  ]) {
    const output = decide(input).hookSpecificOutput;
    assert.equal(output.permissionDecision, 'deny', JSON.stringify(input));
    assert.match(output.permissionDecisionReason, /not text/);
  }
  assert.equal(
    verdict({
      tool_name: 'Bash',
      tool_input: { command: ['gh', 'pr', 'merge'] },
    }),
    'deny'
  );
});

test('the CLI denies on stdout, allows silently and fails closed on bad input', () => {
  const run = input =>
    execFileSync(
      process.execPath,
      [fileURLToPath(new URL('./block-raw-pr-merge.mjs', import.meta.url))],
      // Run from outside the checkout: the path must not depend on the cwd.
      { input, encoding: 'utf8', cwd: tmpdir() }
    );
  const denied = JSON.parse(run(JSON.stringify(bash('gh pr merge 1'))));
  assert.equal(denied.hookSpecificOutput.permissionDecision, 'deny');
  assert.equal(run(JSON.stringify(bash('gh pr view 1'))), '');
  for (const input of ['not json', '', 'null', '[]', '{"tool_name":"Bash"']) {
    const failed = JSON.parse(run(input)).hookSpecificOutput;
    assert.equal(failed.permissionDecision, 'deny', input);
    assert.match(failed.permissionDecisionReason, /the guard failed/);
  }
});

test('an unsupported form is refused without implying a merge', () => {
  const reason = command =>
    decide(bash(command)).hookSpecificOutput.permissionDecisionReason;
  for (const command of [
    'git status | head',
    'git status\r',
    'git\u00a0status',
    // A search for the word merge is not a merge (betamuncher :99).
    'git log --grep=merge | head',
    'git merge feature | tee merge.log',
  ]) {
    assert.match(reason(command), /Allowed forms/, command);
    assert.doesNotMatch(reason(command), /Merge with|may merge/, command);
  }
  for (const command of [
    'gh pr merge 1',
    "g'h' pr me'r'ge 1",
    'echo gh pr merge 1 | sh',
  ])
    assert.match(
      reason(command),
      /Merge with `node scripts\/merge-pr/,
      command
    );
});

for (const path of ['.claude/settings.json', '.codex/hooks.json'])
  test(path + ' registers a synchronous hook for Bash and MCP merges', () => {
    const settings = JSON.parse(
      readFileSync(new URL('../' + path, import.meta.url), 'utf8')
    );
    const entry = settings.hooks.PreToolUse.find(row =>
      row.hooks.some(hook => hook.command.includes('block-raw-pr-merge.mjs'))
    );
    assert.ok(entry, 'hook is registered');
    const matcher = new RegExp('^(?:' + entry.matcher + ')$');
    assert.ok(matcher.test('Bash'));
    if (path.startsWith('.claude')) assert.ok(matcher.test('PowerShell'));
    assert.ok(matcher.test('mcp__github__merge_pull_request'));
    assert.ok(matcher.test('mcp__codex_apps__github_enable_auto_merge'));
    for (const hook of entry.hooks) assert.notEqual(hook.async, true);
  });

test(
  'the registered Codex hook denies merges from a workspace subdirectory',
  { skip: process.platform === 'win32' },
  () => {
    const settings = JSON.parse(
      readFileSync(new URL('../.codex/hooks.json', import.meta.url), 'utf8')
    );
    // Find the merge hook by its script, not by its position.
    const hook = settings.hooks.PreToolUse.flatMap(entry => entry.hooks).find(
      entry => entry.command.includes('block-raw-pr-merge.mjs')
    );
    const run = input =>
      execFileSync('sh', ['-c', hook.command], {
        cwd: new URL('../Services/', import.meta.url),
        env: Object.fromEntries(
          Object.entries(process.env).filter(([key]) => !/^GIT_/i.test(key))
        ),
        input: JSON.stringify(input),
        encoding: 'utf8',
      });
    assert.equal(
      JSON.parse(run(bash('gh pr merge 285 --merge'))).hookSpecificOutput
        .permissionDecision,
      'deny'
    );
    assert.equal(
      run(
        bash(
          `node scripts/merge-pr.mjs --pr 285 --expected-head ${SHA} --merge`
        )
      ),
      ''
    );
  }
);

// Every command the shell-modelling merge guard decided in rounds 1 to 6
// (guard-regressions.jsonl). Each one it denied must still be denied.
test('rounds 1-6: every merge or bypass the old guard denied is still denied', () => {
  const corpus = readFileSync(
    new URL('./guard-regressions.jsonl', import.meta.url),
    'utf8'
  )
    .split('\n')
    .filter(Boolean)
    .map(line => JSON.parse(line))
    .filter(row => row.hook === 'merge');
  const failures = [];
  let checked = 0;
  for (const entry of corpus) {
    if (entry.old === null) continue;
    const decision = decide(entry.input);
    checked++;
    if (decision?.hookSpecificOutput?.permissionDecision !== 'deny')
      failures.push(JSON.stringify(entry.input));
  }
  assert.ok(checked > 300, `checked ${checked}`);
  assert.deepEqual(failures, []);
});

test('round 7: the shell-modelling findings are now denied by the allowlist', () => {
  for (const command of [
    // gs-playnite block-raw-pr-merge.mjs:464, filemuncher :460 (stdin replaced by a file)
    "printf 'gh pr merge 1\\n' | bash -s </dev/null",
    'echo gh pr merge 1 | bash -s </dev/null',
    // filemuncher :423 (stdout redirected away from the pipe)
    'echo gh pr merge 1 >/dev/null | bash -s',
    // gs-playnite fail-closed.mjs:1581 (a pipe inside an awk string)
    'awk \'BEGIN { print "merge | done" }\'',
    // shell-input.mjs:93 (a comment that mentions shift)
    'sh -c \'gh "$@" # note; shift\' _ pr view 1',
    // shell-input.mjs:199 (IFS)
    "sh -c 'IFS=,; gh $1' _ pr,view,1",
    // powershell-input.mjs:54 (braced $args) and fail-closed.mjs:1041 (typographic apostrophe)
    'pwsh -cwa \'Write-Output "${args}tail"\' sample',
    "pwsh -cwa 'Write-Output $args' 'it’s merge'",
  ])
    assert.equal(verdict(bash(command)), 'deny', command);
  // filemuncher :587: gh drops the `=` of -X=GET, so this is a merge-status read.
  assert.equal(decide(bash('gh api -X=GET repos/o/r/pulls/285/merge')), null);
  assert.equal(
    verdict(bash('gh api -X=PUT repos/o/r/pulls/285/merge')),
    'deny'
  );
});

// The bypasses reported on issue #909 against the shell-modelling merge guard.
test('issue #909: the reported merge bypasses are denied', () => {
  for (const command of [
    "gh api --template ''# -X PUT repos/o/r/pulls/285/merge",
    "opts='-X PUT'; gh api repos/o/r/pulls/285/merge $opts",
    'URL=repos/o/r/pulls/1/merge; gh api -X PUT "$URL"',
    'gh api graphql --input merge.json',
    "printf 'gh pr %5s 285\\n' merge | sh",
    "printf 'gh pr merg\\145 285\\n' | sh",
    "printf '%b' 'gh pr merg\\x65 285' | sh",
    "pwsh -cwa 'gh pr $args[0] 285' merge",
    'bash -c \'gh pr "mer$1" 285\' _ ge',
  ])
    assert.equal(verdict(bash(command)), 'deny', command);
});

test('any mention of a merge mutation name in a GraphQL document is denied', () => {
  const graphql = query => ({
    tool_name: 'mcp__github__graphql',
    tool_input: { query },
  });
  for (const query of [
    // filemuncher block-raw-pr-merge.mjs:45: an escaped """ inside a block
    // string, then # on the same line as the real mutation.
    'mutation { updatePullRequest(input: {pullRequestId: "PR_ID", body: """ \\""" # """}) { clientMutationId } mergePullRequest(input: {pullRequestId: "PR_ID"}) { clientMutationId } }',
    'mutation # note\n{ mergePullRequest(input: {}) { clientMutationId } }',
    'query { a(x: "# not a comment") } mutation M { mergePullRequest(input: {}) { x } }',
    'query { a(x: """\n# kept\n""") } mutation { enablePullRequestAutoMerge(input: {}) { x } }',
    'query { a(x: "open) } mutation { mergePullRequest(input: {}) { x } }',
    // Fail closed: a read whose comment or string names the mutation.
    'query { viewer { login } }\n# Example mutation: mergePullRequest',
    'query { a(x: "mergepullrequest") }',
  ])
    assert.equal(verdict(graphql(query)), 'deny', query);
  assert.equal(
    decide(graphql('query { viewer { login } }\n# a comment')),
    null
  );
});

test('a non-text shell command is denied, not read as text', () => {
  for (const command of [42, true, ['gh', 'pr', 'merge', '1'], { cmd: 'x' }]) {
    const output = decide({
      tool_name: 'Bash',
      tool_input: { command },
    }).hookSpecificOutput;
    assert.equal(output.permissionDecision, 'deny', JSON.stringify(command));
    assert.match(output.permissionDecisionReason, /not text/);
  }
});

test('the PowerShell tool gets the PowerShell reading (@name splats)', () => {
  assert.equal(verdict(powershell('gh issue list --assignee @me')), 'deny');
  assert.equal(decide(bash('gh issue list --assignee @me')), null);
});
