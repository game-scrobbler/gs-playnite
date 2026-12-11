import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';

import { decide } from './block-raw-pr-merge.mjs';

const bash = command => ({ tool_name: 'Bash', tool_input: { command } });

test('raw merge commands are denied with the guarded command', () => {
  for (const command of [
    'gh pr merge 285 --merge',
    String.raw`"C:\Program Files\GitHub CLI\gh.exe" pr merge 285`,
    String.raw`"C:\\Program Files\\GitHub CLI\\gh.exe" pr merge 285`,
    "pwsh -Command 'gh pr `\n merge 285 --merge'",
    'cd /repo && gh pr merge 285 --merge --match-head-commit abc',
    'for n in 1 2; do gh pr merge $n --squash; done',
    'GH_TOKEN=x gh pr merge 285',
    'echo $(gh pr merge 285)',
    'gh api --method PUT repos/game-scrobbler/gs-mono/pulls/285/merge',
    'gh api -X PUT /repos/o/r/pulls/12/merge -f merge_method=merge',
    "gh api graphql -f query='mutation { mergePullRequest(input: {}) { clientMutationId } }'",
    "gh api graphql -f query='mutation { enablePullRequestAutoMerge(input: {}) { clientMutationId } }'",
    'curl -X PUT https://api.github.com/repos/o/r/pulls/9/merge',
    'command gh pr merge 285',
    'sudo -u bot env GH_TOKEN=x command gh --repo o/r pr merge 285',
    'sudo -n gh pr merge 285',
    'env -C /tmp gh pr merge 285',
    'env --chdir /tmp sudo -n gh pr merge 285',
    'nice -n 5 gh pr merge 285',
    'nice -n5 gh pr merge 285',
    'exec -a review-bot gh pr merge 285',
    'timeout 30s gh pr merge 285',
    'timeout -k 5s 30s env -C /tmp gh pr -R o/r merge 285',
    'xargs -n 1 gh pr merge',
    'stdbuf -o L setsid gh pr --repo o/r merge 285',
    'gh pr -Ro/r merge 285',
    'echo "$(gh pr merge 285)"',
    'value="$(echo "$(gh pr merge 285)")"',
    'echo "$( (echo nested); gh pr merge 285)"',
    'echo "`gh pr merge 285`"',
    "# don't treat this apostrophe as a quote\ngh pr merge 285",
    "cat <<'EOF'\nThis isn't shell syntax\nEOF\ngh pr merge 285",
    'cat <<EOF\n$(gh pr merge 285)\nEOF',
    "cat <<'EOF' | bash\ngh pr merge 285\nEOF",
    'bash <<< "gh pr merge 285"',
    'echo "gh pr merge 285" | bash',
    'echo -n "gh pr merge 285" | cat | env bash',
    "printf '%s\\n' 'gh pr merge 285' | sh",
    String.raw`echo $'it\'s fine'; gh pr merge 285`,
    'gh --repo o/r pr merge 285 --auto',
    'gh --hostname github.com api -X PUT repos/o/r/pulls/$n/merge',
    'gh api -X PUT "repos/o/r/pulls/${number}/merge"',
    'gh api graphql -f query="mutation {\n mergePullRequest(input: {}) { clientMutationId }\n}"',
    'curl https://api.github.com/graphql -d "{query: mutation { enablePullRequestAutoMerge(input: {}) { clientMutationId } }}"',
    'httpie PUT https://api.github.com/repos/o/r/pulls/$n/merge',
    "node -e \"fetch('https://api.github.com/repos/o/r/pulls/9/merge', {method: 'PUT'})\"",
    'bash -lc "gh pr merge 285"',
    "sh -c 'command gh pr merge 285'",
    'eval "gh pr merge 285"',
    'gh \\\npr merge 285',
  ]) {
    const decision = decide(bash(command));
    assert.equal(
      decision?.hookSpecificOutput.permissionDecision,
      'deny',
      command
    );
    assert.match(
      decision.hookSpecificOutput.permissionDecisionReason,
      /scripts\/merge-pr\.mjs .*unresolved review threads/
    );
  }
});

test("Claude Code's PowerShell tool is checked like Bash", () => {
  const powershell = command => ({
    tool_name: 'PowerShell',
    tool_input: { command },
  });
  for (const command of [
    'gh pr merge 285 --merge',
    'Set-Location C:\\repo; gh pr merge 285 --squash',
    'gh pr `\n merge 285 --merge',
    'gh pr `\r\n merge 285 --merge',
    'gh.exe pr `\n merge 285 --merge',
    '$out = gh pr merge 285',
    '$out=gh pr merge 285',
    '$script:out = gh pr merge 285',
    '[string]$out = gh pr merge 285',
    '$out += gh pr merge 285',
    '$first = $out = gh pr merge 285',
    "pwsh -Command 'gh pr `\n merge 285 --merge'",
    "Invoke-Expression 'gh pr `\n merge 285 --merge'",
    '& gh pr merge 285',
    '&gh pr merge 285',
    'try { gh pr merge 285 } catch { Write-Host failed }',
    '1 | ForEach-Object { gh pr merge 285 }',
    'Invoke-Command -ScriptBlock { gh pr merge 285 }',
    '& { gh pr merge 285 }',
    'gh api -X PUT repos/o/r/pulls/12/merge',
  ])
    assert.equal(
      decide(powershell(command))?.hookSpecificOutput.permissionDecision,
      'deny',
      command
    );
  for (const comment of [
    '<# ignored #>',
    '<# ignored\n ) ; gh pr merge 285\n #>',
  ]) {
    for (const command of [
      `${comment}gh pr merge 285`,
      `gh ${comment}pr merge 285`,
      `Write-Output "$( ${comment}gh pr merge 285)"`,
      `${comment}'gh pr merge 285' | iex`,
    ]) {
      assert.equal(
        decide(powershell(command))?.hookSpecificOutput.permissionDecision,
        'deny',
        command
      );
      assert.equal(
        decide(powershell(command.replaceAll('pr merge', 'pr view'))),
        null
      );
    }
    assert.equal(
      decide(powershell(`Write-Output "${comment}gh pr merge 285"`)),
      null
    );
  }
  for (const command of [
    '&gh pr view 285',
    "'&gh pr merge 285'",
    '<# gh pr merge 285 #> gh pr view 285',
    "Write-Output @'\n<# gh pr merge 285\n'@",
    '# <# gh pr merge 285\ngh pr view 285',
  ])
    assert.equal(decide(powershell(command)), null);
  assert.equal(decide(powershell('gh pr view 285')), null);
  assert.equal(decide(powershell('$out = gh pr view 285')), null);
  assert.equal(decide(powershell("$out = 'gh pr merge 285'")), null);
  assert.equal(decide(powershell('gh pr `\n view 285')), null);
  assert.equal(decide(powershell("Write-Host 'gh pr `\n merge 285'")), null);
  assert.equal(
    decide(powershell("Write-Host 'try { gh pr merge 285 }'")),
    null
  );
  assert.equal(
    decide(powershell('try { gh pr view 285 } catch { exit 1 }')),
    null
  );
  assert.equal(
    decide(
      powershell('node scripts/merge-pr.mjs --pr 285 --expected-head x --merge')
    ),
    null
  );
});

test('PowerShell argument expressions retain the surrounding HTTP command context', () => {
  const input = command => ({
    tool_name: 'PowerShell',
    tool_input: { command },
  });
  for (const command of [
    "Invoke-RestMethod -Method Put -Body @{merge_method='squash'} 'https://api.github.com/repos/o/r/pulls/285/merge'",
    "Invoke-RestMethod -Method Put -Headers @{} -Body @{} 'https://api.github.com/repos/o/r/pulls/285/merge'",
    "Invoke-RestMethod -Method Post -Body @{query='mutation { mergePullRequest(input: {}) { clientMutationId } }'} 'https://api.github.com/graphql'",
    "Invoke-RestMethod -Method Post -Body @{query='mutation { enablePullRequestAutoMerge(input: {}) { clientMutationId } }'} $url",
    "Invoke-RestMethod -Method Put -Uri ('https://api.github.com/repos/o/r/pulls/285/merge')",
    'Invoke-RestMethod -Method Put -Uri https://api.github.com/repos/o/r/pulls/${n}/merge',
    'Invoke-RestMethod -Method Put -Uri ("https://api.github.com/repos/o/r/pulls/${n}/merge")',
    'gh api -X PUT repos/o/r/pulls/${number}/merge',
  ])
    assert.equal(
      decide(input(command))?.hookSpecificOutput.permissionDecision,
      'deny',
      command
    );
  for (const command of [
    "echo @{} 'https://api.github.com/repos/o/r/pulls/285/merge'",
    "Invoke-RestMethod -Method Get -Headers @{} 'https://api.github.com/repos/o/r/pulls/285'",
    "Invoke-RestMethod -Method Post -Body @{query='query { viewer { login } }'} 'https://api.github.com/graphql'",
    "echo ('https://api.github.com/repos/o/r/pulls/285/merge')",
    'echo https://api.github.com/repos/o/r/pulls/${n}/merge',
    'Invoke-RestMethod -Method Get -Uri ("https://api.github.com/repos/o/r/pulls/${n}")',
  ])
    assert.equal(decide(input(command)), null, command);
});

test('PowerShell command flags are distinct from other startup options', () => {
  for (const tool_name of ['Bash', 'PowerShell']) {
    for (const shell of ['pwsh', 'powershell.exe']) {
      for (const flags of [
        '-ExecutionPolicy Bypass -Command',
        '-NonInteractive -Command',
        '-NoProfile -ExecutionPolicy Bypass -Com',
        '-NonInteractive -ExecutionPolicy Bypass -c',
        '-NoProfile -wd C:/repo -Command',
        '-NoProfile -WorkingDirectory C:/repo -Command',
        '-NoProfile -of Text -Command',
        '-NoProfile -if Text -Command',
        '-NoProfile -of Text -if Text -Command',
        '-i -Command',
        '-in -c',
        '-Interactive -Command',
        '-w Hidden -Command',
        '-wi Hidden -Command',
        '-WindowStyle Hidden -Command',
        '-i -w Hidden -Command',
        '/NoProfile /c',
        '/NoProfile /Command',
        '/i /of Text /c',
        '--NoProfile --Command',
      ]) {
        const input = script => ({
          tool_name,
          tool_input: { command: `${shell} ${flags} '${script}'` },
        });
        assert.equal(
          decide(input('gh pr merge 285'))?.hookSpecificOutput
            .permissionDecision,
          'deny',
          `${tool_name}: ${shell} ${flags}`
        );
        assert.equal(decide(input('gh pr view 285')), null);
        assert.equal(
          decide(
            input(
              'node scripts/merge-pr.mjs --pr 285 --expected-head x --merge'
            )
          ),
          null
        );
      }
      assert.equal(
        decide({
          tool_name,
          tool_input: {
            command: `${shell} -NonInteractive -ExecutionPolicy Bypass -File review.ps1`,
          },
        }),
        null
      );
    }
  }
});

test('indirect shell merges inspect stdin and positional commands, not script-file arguments', () => {
  for (const tool_name of ['Bash', 'PowerShell']) {
    const input = command => ({ tool_name, tool_input: { command } });
    for (const command of [
      "echo 'gh pr merge 285' | pwsh -Command -",
      "echo 'gh pr merge 285' | pwsh -",
      "Write-Output 'gh pr merge 285' | pwsh -NoProfile -",
      "pwsh - <<< 'gh pr merge 285'",
      "Write-Output 'gh pr merge 285' | pwsh -NoProfile -Command -",
      "echo 'gh pr merge 285' | powershell.exe -ExecutionPolicy Bypass -Command -",
      'cmd /c "gh pr merge 285"',
      'cmd /c"gh pr merge 285"',
      'cmd /k"gh pr merge 285"',
      'cmd.exe /d /s /Cgh pr merge 285',
      'cmd.exe /d /s /c "gh pr merge 285"',
      'cmd /k "gh pr merge 285"',
      "powershell.exe -NoProfile -ExecutionPolicy Bypass 'gh pr merge 285'",
      "echo 'gh pr merge 285' | bash -o pipefail",
      "bash -oc pipefail 'gh pr merge 285'",
      "bash -co pipefail 'gh pr merge 285'",
      "bash -Ooc extglob pipefail 'gh pr merge 285'",
      "bash -c -o pipefail 'gh pr merge 285'",
      "echo 'gh pr merge 285' | bash -os pipefail",
      "fish --command 'gh pr merge 285'",
      "fish --command='gh pr merge 285'",
      "fish -C 'gh pr merge 285' -c 'gh pr view 285'",
      "fish --init-command='gh pr merge 285' script.fish",
      "fish -d exec --command 'gh pr merge 285'",
      "echo 'gh pr merge 285' | fish -C 'gh pr view 285'",
      "echo 'gh pr merge 285' | fish - argv",
      "echo 'gh pr view 285' | fish -C 'gh pr merge 285'",
      "echo 'gh pr merge 285' | bash -O extglob",
      "echo 'gh pr merge 285' | bash --rcfile /tmp/unused",
      "echo 'gh pr merge 285' | bash --init-file /tmp/unused",
      "bash -o pipefail <<< 'gh pr merge 285'",
    ]) {
      assert.equal(
        decide(input(command))?.hookSpecificOutput.permissionDecision,
        'deny',
        `${tool_name}: ${command}`
      );
      assert.equal(
        decide(input(command.replace('gh pr merge', 'gh pr view'))),
        null
      );
      assert.equal(
        decide(
          input(
            command.replace(
              'gh pr merge 285',
              'node scripts/merge-pr.mjs --pr 285 --expected-head x --merge'
            )
          )
        ),
        null
      );
    }
    for (const command of [
      "pwsh -NoProfile 'gh pr merge 285'",
      "powershell.exe -NoProfile -File review.ps1 'gh pr merge 285'",
      "echo 'gh pr merge 285' | pwsh -File review.ps1",
      "echo 'gh pr merge 285' | bash script.sh",
      "fish script.fish --command 'gh pr merge 285'",
      "echo 'gh pr merge 285' | bash -o pipefail script.sh",
      "echo 'gh pr merge 285' | bash -oO pipefail extglob script.sh",
      "bash -oc pipefail script.sh 'gh pr merge 285'",
      "echo 'gh pr merge 285' | bash --rcfile /tmp/unused script.sh",
      "pwsh /tmp/review.ps1 -Command 'gh pr merge 285'",
      "bash script.sh <<< 'gh pr merge 285'",
      "pwsh -File review.ps1 <<< 'gh pr merge 285'",
      "echo 'gh pr merge 285' | pwsh -Command 'Write-Output read-only'",
    ])
      assert.equal(decide(input(command)), null, `${tool_name}: ${command}`);
  }
});

test('PowerShell literal pipelines and here-strings are checked at execution consumers', () => {
  const input = command => ({
    tool_name: 'PowerShell',
    tool_input: { command },
  });
  for (const producer of [
    "'gh pr merge 285'",
    '"gh pr merge 285"',
    '"gh pr merge ""285"""',
    "Write-Output 'gh pr merge 285'",
    "@'\ngh pr merge 285\n'@",
    '@"\ngh pr merge 285\n"@',
  ]) {
    for (const consumer of [
      'iex',
      'Invoke-Expression',
      'pwsh -Command -',
      'pwsh -',
    ]) {
      for (const prefix of [
        '',
        'Get-Item missing-path -ErrorAction SilentlyContinue ||',
        'Write-Output ready&&',
      ]) {
        const command = `${prefix}${producer} | ${consumer}`;
        assert.equal(
          decide(input(command))?.hookSpecificOutput.permissionDecision,
          'deny',
          command
        );
        assert.equal(
          decide(input(command.replaceAll('gh pr merge', 'gh pr view'))),
          null
        );
      }
    }
    assert.equal(decide(input(producer)), null);
    assert.equal(decide(input(`${producer} | Write-Output`)), null);
    assert.equal(decide(input(`Write-Output ready ||${producer}`)), null);
    assert.equal(
      decide(input(`Write-Output ready ||${producer} | Write-Output`)),
      null
    );
  }
  assert.equal(
    decide(input("pwsh -Command @'\ngh pr merge 285\n'@"))?.hookSpecificOutput
      .permissionDecision,
    'deny'
  );
  assert.equal(decide(input("@'\n'gh pr merge 285'\n'@ | iex")), null);
  assert.equal(
    decide(input('"Write-Output ""text; gh pr merge 285""" | iex')),
    null
  );
  assert.equal(
    decide(input("'gh pr merge 285' | iex 'Write-Output read-only'")),
    null
  );
  const apiData =
    "@'\nInvoke-WebRequest https://api.github.com/repos/o/r/pulls/285/merge -Method Put\n'@";
  assert.equal(decide(input(apiData)), null);
  assert.equal(decide(input(`Write-Output ${apiData}`)), null);
  assert.equal(
    decide(input(`${apiData} | iex`))?.hookSpecificOutput.permissionDecision,
    'deny'
  );
  assert.equal(decide(bash("echo 'gh pr merge 285' | eval")), null);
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
    assert.equal(
      decide({ tool_name, tool_input: {} })?.hookSpecificOutput
        .permissionDecision,
      'deny',
      tool_name
    );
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
      tool_name: 'mcp__github__graphql',
      tool_input: {
        query: '\nmutation{\nmergePullRequest(input:{}){clientMutationId}}',
      },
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
  ])
    assert.equal(decide(input)?.hookSpecificOutput.permissionDecision, 'deny');
  assert.equal(
    decide({
      tool_name: 'mcp__github__graphql',
      tool_input: { query: 'query { viewer { login } }' },
    }),
    null
  );
});

test('the guard, read-only gh calls and mentions in arguments are allowed', () => {
  for (const command of [
    'node scripts/merge-pr.mjs --pr 285 --expected-head ' + 'a'.repeat(40),
    'node scripts/merge-pr.mjs --pr 285 --expected-head x --merge',
    'gh pr view 285 --json mergeable',
    String.raw`"C:\Program Files\GitHub CLI\gh.exe" pr view 285`,
    'sudo -n gh pr view 285',
    'env -C /tmp nice -n 5 gh pr checks 285',
    'timeout 30s gh pr -R o/r view 285',
    "echo '$(gh pr merge 285)'",
    'echo "\\$(gh pr merge 285)"',
    '# gh pr merge 285\ngh pr view 285',
    String.raw`echo $'it\'s a mention of gh pr merge'`,
    'bash <<< "gh pr view 285"',
    'echo "gh pr view 285" | bash',
    "cat <<'EOF'\n$(gh pr merge 285)\nEOF\ngh pr view 285",
    'gh pr checks 285',
    'gh api repos/o/r/pulls/285/files',
    'git grep -n "gh pr merge" -- AGENTS.md',
    'git commit -m "docs: never run gh pr merge directly"',
    'git merge origin/main',
  ])
    assert.equal(decide(bash(command)), null, command);
  assert.equal(decide({ tool_name: 'Read', tool_input: {} }), null);
  assert.equal(
    decide({
      tool_name: 'mcp__codex_apps__github_fetch_pr_comments',
      tool_input: {},
    }),
    null
  );
  assert.equal(decide(undefined), null);
});

test('the CLI denies on stdout and allows silently, including bad input', () => {
  const run = input =>
    execFileSync(process.execPath, ['scripts/block-raw-pr-merge.mjs'], {
      input,
      encoding: 'utf8',
    });
  const denied = JSON.parse(run(JSON.stringify(bash('gh pr merge 1'))));
  assert.equal(denied.hookSpecificOutput.permissionDecision, 'deny');
  assert.equal(run(JSON.stringify(bash('gh pr view 1'))), '');
  assert.equal(run('not json'), '');
});

for (const path of ['.claude/settings.json', '.codex/hooks.json'])
  test(path + ' registers a synchronous hook for Bash and MCP merges', () => {
    const settings = JSON.parse(
      readFileSync(new URL('../' + path, import.meta.url), 'utf8')
    );
    const entries = settings.hooks.PreToolUse;
    const entry = entries.find(row =>
      row.hooks.some(hook => hook.command.includes('block-raw-pr-merge.mjs'))
    );
    assert.ok(entry, 'hook is registered');
    const matcher = new RegExp('^(?:' + entry.matcher + ')$');
    assert.ok(matcher.test('Bash'));
    // Codex has no PowerShell tool name (its shell tool is matched as Bash).
    if (path.startsWith('.claude')) assert.ok(matcher.test('PowerShell'));
    assert.ok(matcher.test('mcp__github__merge_pull_request'));
    assert.ok(matcher.test('mcp__codex_apps__github_merge_pull_request'));
    assert.ok(matcher.test('mcp__codex_apps__github_enable_auto_merge'));
    for (const hook of entry.hooks) assert.notEqual(hook.async, true);
  });

test(
  'the registered Codex hook denies merges from a workspace subdirectory',
  {
    skip: process.platform === 'win32',
  },
  () => {
    const settings = JSON.parse(
      readFileSync(new URL('../.codex/hooks.json', import.meta.url), 'utf8')
    );
    const hook = settings.hooks.PreToolUse[0].hooks[0];
    const run = input =>
      execFileSync('sh', ['-c', hook.command], {
        cwd: new URL('../apps/frontend/', import.meta.url),
        input: JSON.stringify(input),
        encoding: 'utf8',
      });
    for (const input of [
      bash('gh pr merge 285 --merge'),
      {
        tool_name: 'mcp__codex_apps__github_merge_pull_request',
        tool_input: {},
      },
      {
        tool_name: 'mcp__codex_apps__github_enable_auto_merge',
        tool_input: {},
      },
    ]) {
      assert.equal(
        JSON.parse(run(input)).hookSpecificOutput.permissionDecision,
        'deny'
      );
    }
    assert.equal(
      run(
        bash(
          'node scripts/merge-pr.mjs --pr 285 --expected-head ' +
            'a'.repeat(40) +
            ' --merge'
        )
      ),
      ''
    );
  }
);
