import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';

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

test('a gh api merge-status GET is allowed; PUT, body fields and unknown methods are denied', () => {
  for (const command of [
    'gh api repos/o/r/pulls/285/merge',
    'gh api --method GET repos/o/r/pulls/285/merge',
    'gh api --method=get repos/o/r/pulls/285/merge',
    'gh api -X GET /repos/o/r/pulls/285/merge --silent',
    'gh api -XGET repos/o/r/pulls/285/merge',
    'gh api --hostname github.com repos/o/r/pulls/285/merge',
    'gh api -X GET repos/o/r/pulls/285/merge -f per_page=1',
    'gh api -i -X GET repos/o/r/pulls/285/merge',
    'gh api -iX GET repos/o/r/pulls/285/merge',
    'gh api -iXGET repos/o/r/pulls/285/merge',
    "gh api repos/o/r/pulls/285/merge --jq '.merged' -H 'Accept: x'",
    "gh api repos/o/r/pulls/285/merge --template '-XPUT'",
  ])
    assert.equal(decide(bash(command)), null, command);
  for (const command of [
    'gh api --method PUT repos/o/r/pulls/285/merge',
    'gh api --method=PUT repos/o/r/pulls/285/merge',
    'gh api -XPUT repos/o/r/pulls/285/merge',
    'gh api -X GET -X PUT repos/o/r/pulls/285/merge',
    'gh api repos/o/r/pulls/285/merge -f merge_method=squash',
    'gh api repos/o/r/pulls/285/merge -Fmerge_method=squash',
    'gh api repos/o/r/pulls/285/merge --raw-field merge_method=squash',
    'gh api repos/o/r/pulls/285/merge --input body.json',
    'gh api --method "$method" repos/o/r/pulls/285/merge',
    'gh api repos/o/r/pulls/285/merge --method',
    // An option operand is not a method or a flag: gh still sends PUT here.
    "gh api -X PUT repos/o/r/pulls/285/merge --template '-XGET'",
    'gh api -X PUT repos/o/r/pulls/285/merge -t -XGET',
    "gh api -X PUT repos/o/r/pulls/285/merge -q '-XGET'",
    'gh api -X PUT repos/o/r/pulls/285/merge --jq -XGET',
    'gh api -X PUT repos/o/r/pulls/285/merge -H -XGET',
    'gh api repos/o/r/pulls/285/merge -f -XGET',
    // Grouped short flags are read one by one.
    'gh api -iX PUT repos/o/r/pulls/285/merge',
    'gh api -iXPUT repos/o/r/pulls/285/merge',
    'gh api -if merge_method=squash repos/o/r/pulls/285/merge',
    // An option the hook does not know may change the request: not a GET.
    'gh api --unknown repos/o/r/pulls/285/merge',
    'gh api -z repos/o/r/pulls/285/merge',
    'gh api -Z repos/o/r/pulls/285/merge',
    'gh api repos/o/r/pulls/285/merge -X',
    'curl https://api.github.com/repos/o/r/pulls/285/merge',
    "gh api graphql -X GET -f query='mutation { mergePullRequest(input: {}) { clientMutationId } }'",
  ])
    assert.equal(
      decide(bash(command))?.hookSpecificOutput.permissionDecision,
      'deny',
      command
    );
  const api = tool_input =>
    decide({ tool_name: 'mcp__github__api', tool_input });
  assert.equal(api({ method: 'GET', path: 'repos/o/r/pulls/12/merge' }), null);
  assert.equal(api({ Method: 'get', path: 'repos/o/r/pulls/12/merge' }), null);
  assert.equal(
    api({
      request: JSON.stringify({
        method: 'GET',
        url: '/repos/o/r/pulls/12/merge',
      }),
    }),
    null
  );
  for (const tool_input of [
    { path: 'repos/o/r/pulls/12/merge' },
    { method: 'PUT', path: 'repos/o/r/pulls/12/merge' },
    {
      method: 'GET',
      request: { method: 'PUT', path: 'repos/o/r/pulls/12/merge' },
    },
    {
      method: 'GET',
      body: 'mutation { mergePullRequest(input: {}) { clientMutationId } }',
    },
  ])
    assert.equal(
      api(tool_input)?.hookSpecificOutput.permissionDecision,
      'deny',
      JSON.stringify(tool_input)
    );
});

test('pr merge counts only in the gh subcommand position', () => {
  for (const command of [
    'gh issue create --title pr --body merge',
    'gh issue comment 5 --body "pr merge"',
    'gh search issues pr merge',
    'gh --repo o/r issue create --title pr --body merge',
  ])
    assert.equal(decide(bash(command)), null, command);
  for (const command of [
    'gh --repo o/r pr merge 285',
    'gh -R o/r pr --repo o/r merge 285',
    // An unknown option may take a value: fall back to the broad search.
    'gh --unknown value pr merge 285',
  ])
    assert.equal(
      decide(bash(command))?.hookSpecificOutput.permissionDecision,
      'deny',
      command
    );
});

test('operands forwarded into an inline script are read in place', () => {
  for (const command of [
    "pwsh -cwa 'gh @args' pr merge 285",
    "pwsh -CommandWithArgs 'gh $args' pr merge 285",
    "pwsh -cwa '& $args' gh pr merge 285",
    'pwsh -cwa \'Invoke-Expression "gh $args"\' pr merge 285',
    'sh -c \'"$@"\' _ gh pr merge 285',
    'bash -c \'gh "$@"\' _ pr merge 285',
    "bash -c 'gh pr $1 285' _ merge",
    'sh -c \'$0 "$@"\' gh pr merge 285',
  ])
    assert.equal(
      decide(bash(command))?.hookSpecificOutput.permissionDecision,
      'deny',
      command
    );
  for (const command of [
    "pwsh -cwa 'Write-Output @args' 'gh pr merge 285'",
    // Literal operands bind reliably, so a forwarded read passes.
    "pwsh -cwa 'gh @args' pr view 285",
    'sh -c \'gh "$@"\' _ pr view 285',
  ])
    assert.equal(decide(bash(command)), null, command);
});

test('text that a shell receives but never executes is not a merge', () => {
  for (const command of [
    "printf 'echo ok' 'gh pr merge 285' | sh",
    "printf 'echo ok\\n' 'gh pr merge 285' | bash",
    "printf '%s\\n' 'echo ok' | sh",
    "pwsh -CommandWithArgs 'Write-Output $args[0]' 'x; gh pr merge 285'",
    "pwsh -cwa 'Write-Output $args' 'x; gh pr merge 285'",
    "bash -n -c 'gh pr merge 285'",
    "bash -nc 'gh pr merge 285'",
    "bash -o noexec -c 'gh pr merge 285'",
    "bash -n <<< 'gh pr merge 285'",
    "echo 'gh pr merge 285' | sh -n",
    "bash -c '' 'gh pr merge 285'",
    'bash -c "" \'gh pr merge 285\'',
    "cat <<'EOF' | grep bash\ngh pr merge 285\nEOF",
    "cat <<'EOF' | rg -n 'bash|sh'\ngh pr merge 285\nEOF",
  ])
    assert.equal(decide(bash(command)), null, command);
  for (const command of [
    "printf -- 'gh pr merge 285' | sh",
    "printf '%5s' 'gh pr merge 285' | sh",
    "printf '%d' 'gh pr merge 285' | sh",
    "printf 'gh pr %s\\n' merge | sh",
    "printf '%s %s %s %s\\n' gh pr merge 285 | sh",
    "pwsh -CommandWithArgs 'gh pr merge 285' x",
    "pwsh -cwa 'gh pr merge 285'",
    "bash -n +n -c 'gh pr merge 285'",
    "bash -n -i -c 'gh pr merge 285'",
    "bash -c 'gh pr merge 285' ''",
    "echo '' && gh pr merge 285",
    // The -c script's own stdin consumers are not modelled (cat | sh would
    // run the body), so a here-doc into any shell stays executable.
    "bash -c 'cat | sh' <<'EOF'\ngh pr merge 285\nEOF",
    "bash -c 'cat' <<'EOF'\ngh pr merge 285\nEOF",
    "cat <<'EOF' | sudo bash\ngh pr merge 285\nEOF",
    "cat <<'EOF' | grep . | bash\ngh pr merge 285\nEOF",
  ])
    assert.equal(
      decide(bash(command))?.hookSpecificOutput.permissionDecision,
      'deny',
      command
    );
});

test('a large standalone printf does not expand its operands', () => {
  const format = 'x'.repeat(40000) + '%s';
  const operands = Array.from({ length: 15000 }, () => 'a').join(' ');
  const started = Date.now();
  assert.equal(decide(bash(`printf '${format}' ${operands}`)), null);
  assert.equal(decide(bash(`printf '${format}' ${operands} | cat`)), null);
  assert.ok(Date.now() - started < 5000);
});

test('a truncated printf stream fed to a shell is denied, not split', () => {
  const format = ' '.repeat(40000) + '%s';
  const empties = Array.from({ length: 26 }, () => "''").join(' ');
  const command = `printf '${format}' ${empties} 'gh pr ' 'merge 285\n'`;
  for (const consumer of ['sh', 'bash -s', 'cat | sh'])
    assert.equal(
      decide(bash(command + ' | ' + consumer))?.hookSpecificOutput
        .permissionDecision,
      'deny',
      consumer
    );
  // Without a shell reading it, the stream is harmless.
  assert.equal(decide(bash(command)), null);
  assert.equal(decide(bash(command + ' | wc -c')), null);
});

test('the CLI denies on stdout and allows silently, including bad input', () => {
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
        cwd: new URL('../Services/', import.meta.url),
        // Inherited GIT_DIR and friends would point rev-parse elsewhere.
        env: Object.fromEntries(
          Object.entries(process.env).filter(([key]) => !/^GIT_/i.test(key))
        ),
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

// Round 4 review findings: each command once slipped past the guard (or was
// wrongly refused) and is now decided by the fail-closed evaluator.
test('commands the guard cannot resolve to literal arguments are denied', () => {
  for (const command of [
    // a comment marker glued to a word does not start a comment
    "gh api --template ''# -X PUT repos/o/r/pulls/285/merge",
    "echo ''#; gh pr merge 285",
    // computed gh api arguments, routes and GraphQL bodies
    "opts='-X PUT'; gh api repos/o/r/pulls/285/merge $opts",
    'URL=repos/o/r/pulls/285/merge; gh api -X PUT "$URL"',
    'gh api graphql --input merge.json',
    // printf output that the guard does not model exactly
    "printf 'gh pr %5s 285\\n' merge | sh",
    "printf 'gh pr %b 285\\n' '\\155erge' | sh",
    "printf 'gh pr merg\\145 285\\n' | sh",
    // forwarded operands, including quotes that change the script
    "pwsh -cwa 'gh pr $args[0] 285' merge",
    "pwsh -cwa 'gh $args[1] $args[0] $args[2]' merge pr 1",
    `pwsh -cwa "Write-Output '\\$args'; gh pr merge 1" '"'`,
    `bash -c 'gh pr "mer$1" 285' _ ge`,
    `sh -c "echo '\\$1'; gh pr merge 1" _ '"'`,
    `sh -c '"g$1" pr merge 1' _ h`,
    // shell options that re-enable execution after -n
    "zsh -n -oexec -c 'gh pr merge 1'",
    "bash -n --exec -c 'gh pr merge 1'",
    "bash -n +-exec -c 'gh pr merge 1'",
    // ANSI-C escapes, compound statements and function bodies (issue #909)
    String.raw`gh pr $'mer\x67e' 285`,
    'if true; then gh pr merge 1; fi',
    'f() { gh pr merge 1; }; f',
    'for i in 1; do gh pr merge $i; done',
    // a here-string replaces the pipe as the shell's script
    "echo 'gh pr view 285' | bash <<< 'gh pr merge 285'",
    // a computed route may only be read, and only as one quoted word
    'gh api repos/o/r/pulls/$N/comments',
    'gh api -X PUT "repos/o/r/pulls/$N/merge"',
    'gh api "repos/o/r/pulls/$N/merge" -f merge_method=squash',
    'gh api "$ROUTE"',
  ])
    assert.equal(
      decide(bash(command))?.hookSpecificOutput.permissionDecision,
      'deny',
      command
    );
  for (const command of [
    "echo 'gh pr merge 285' | bash <<< 'echo redirected'",
    'gh api --hostname github.com repos/o/r/pulls/285/merge',
    'gh api "repos/o/r/pulls/$N/comments"',
  ])
    assert.equal(decide(bash(command)), null, command);
});

test('PowerShell HTTP calls are judged by method, target and body', () => {
  const ps = command => ({ tool_name: 'PowerShell', tool_input: { command } });
  for (const command of [
    'Invoke-RestMethod -Method $m https://api.github.com/repos/o/r/pulls/1/merge',
    'Invoke-RestMethod -Method Put -Uri ("https://api.github.com/repos/o/r/pulls/${n}/merge")',
    'irm -Method Post -Body $b https://api.github.com/graphql',
  ])
    assert.equal(
      decide(ps(command))?.hookSpecificOutput.permissionDecision,
      'deny',
      command
    );
  assert.equal(
    decide(
      ps(
        'Invoke-RestMethod -Method Get -Uri ("https://api.github.com/repos/o/r/pulls/${n}")'
      )
    ),
    null
  );
});

test('an MCP method that is not a string is a possible merge, not a crash', () => {
  const input = {
    tool_name: 'mcp__github__api',
    tool_input: {
      method: { toString: null },
      path: 'repos/o/r/pulls/12/merge',
    },
  };
  assert.equal(decide(input)?.hookSpecificOutput.permissionDecision, 'deny');
});

// Round 5 review findings.
test('round 5: literal-safe reads pass and unresolved input is named as such', () => {
  for (const command of [
    'gh api --method GET "repos/o/r/pulls/$pr/merge"',
    'gh api "repos/o/r/pulls/$pr/merge"',
    'gh alias list',
    "bash -c 'echo ok' <<'EOF'\ngh pr merge 285\nEOF",
    "zsh -n -o exec -c 'gh pr view 1'",
    "echo -e 'echo a\\\\path' | bash",
    "printf 'echo %b\\n' 'A\\\\q' | bash",
    // the last input redirection wins: bash reads /dev/null
    'label=\'printf visible # merge\'; bash <<< "$label" < /dev/null',
  ])
    assert.equal(decide(bash(command)), null, command);
  for (const command of [
    'gh alias set m "pr merge"',
    'gh api -X PUT "repos/o/r/pulls/$pr/merge"',
    // an unquoted option value can split into -X PUT
    'gh api --jq $q repos/o/r/pulls/285/merge',
    "bash -c 'bash' <<'EOF'\ngh pr merge 285\nEOF",
    'label=\'gh pr merge 1\'; bash < /dev/null <<< "$label"',
  ])
    assert.equal(
      decide(bash(command))?.hookSpecificOutput.permissionDecision,
      'deny',
      command
    );
  const reason = decide(bash("printf 'echo %02d\\n' 1 | sh"))
    ?.hookSpecificOutput.permissionDecisionReason;
  assert.match(reason, /could not inspect the shell input/);
  assert.doesNotMatch(reason, /^This command merges/);
});

// Round 6 review findings.
test('round 6: rebinding, quoted shell names and awk cannot hide a merge', () => {
  for (const command of [
    `bash -c 'set -- merge; gh pr "$1" 285' _ view`,
    `bash -c 'shift; gh pr "$1" 285' _ view merge`,
    `bash -c 'b"a"s"h"' <<'EOF'\ngh pr merge 285\nEOF`,
    `awk 'BEGIN{system("gh pr merge 285")}'`,
    `awk 'BEGIN{system("g" "h pr me" "rge 285")}'`,
    `pwsh -cwa '$args = "merge"; gh pr $args 285' view`,
  ])
    assert.equal(
      decide(bash(command))?.hookSpecificOutput.permissionDecision,
      'deny',
      command
    );
});

test('round 6: literal data and replaced stdin are not merges', () => {
  for (const command of [
    `bash -c 'echo cat' <<'EOF'\ngh pr merge 285\nEOF`,
    "bash -s <<'EOF' </dev/null\ngh pr merge 285\nEOF",
    "cat <<'EOF' | bash -s </dev/null\ngh pr merge 285\nEOF",
    `sh -c 'echo function; gh "$@"' _ pr view 1`,
    `pwsh -cwa "Write-Output '{sample}'; gh @args" pr view 1`,
    "pwsh -cwa 'Write-Output $args[0]' 'it’s a merge example'",
    "pwsh -cwa 'Write-Output @args' 'team’s merge notes'",
    "pwsh -cwa 'Write-Output $args' -e",
    `awk '/merge|rebase/ {print}' log.txt`,
  ])
    assert.equal(decide(bash(command)), null, command);
  assert.equal(
    decide(bash("bash </dev/null <<'EOF'\ngh pr merge 285\nEOF"))
      ?.hookSpecificOutput.permissionDecision,
    'deny'
  );
});
