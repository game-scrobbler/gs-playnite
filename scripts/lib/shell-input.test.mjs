import assert from 'node:assert/strict';
import { test } from 'node:test';

import { shellInput } from './shell-input.mjs';

const input = (...words) => shellInput(words, words[0]);

test('a noexec POSIX shell neither runs its -c script nor its stdin', () => {
  for (const words of [
    ['bash', '-n', '-c', 'git push origin main'],
    ['bash', '-nc', 'git push origin main'],
    ['sh', '-o', 'noexec', '-c', 'git push origin main'],
    ['bash', '-n'],
  ])
    assert.deepEqual(input(...words), {
      script: null,
      stdin: false,
      chdirs: [],
      noexec: true,
    });
  assert.equal(input('bash', '-n', '+n', '-c', 'x').script, 'x');
  assert.equal(input('bash', '-n', '-i', '-c', 'x').script, 'x');
  assert.equal(input('bash', '-o', 'pipefail', '-c', 'x').script, 'x');
});

test('zsh -o exec, the inverse of noexec, runs the script again', () => {
  for (const words of [
    ['zsh', '-n', '-o', 'exec', '-c', 'x'],
    ['zsh', '-n', '-o', 'EXEC', '-c', 'x'],
    ['zsh', '-o', 'no_exec', '+o', 'noexec', '-c', 'x'],
    ['zsh', '-o', 'NO_EXEC', '-o', 'exec', '-c', 'x'],
  ])
    assert.equal(input(...words).script, 'x', words.join(' '));
  for (const words of [
    ['zsh', '+o', 'exec', '-c', 'x'],
    ['zsh', '-o', 'No_Exec', '-c', 'x'],
  ])
    assert.equal(input(...words).script, null, words.join(' '));
});

test('pwsh -CommandWithArgs takes the next operand as source, later ones as $args literals', () => {
  for (const flag of ['-CommandWithArgs', '-cwa', '--cwa'])
    assert.equal(
      input('pwsh', flag, 'Write-Output $args', 'a; git push').script,
      "Write-Output 'a; git push'"
    );
  assert.equal(
    input('pwsh', '-Command', 'Write-Output', 'a').script,
    'Write-Output a'
  );
  assert.equal(input('pwsh', '-cwa', '-').stdin, true);
});

test('operands after an inline script replace the parameters that read them', () => {
  assert.equal(
    input('pwsh', '-cwa', 'gh @args', 'pr', "it's").script,
    "gh 'pr' 'it''s'"
  );
  assert.equal(
    input('sh', '-c', 'gh "$@" $1 ${0}', 'zero', 'pr', "it's").script,
    // "$@" keeps its double quotes; unquoted parameters are single-quoted.
    `gh "pr" "it's" 'pr' 'zero'`
  );
  assert.equal(input('sh', '-c', 'gh "$@"').script, 'gh "$@"');
});

test('operands bound into quotes cannot change the surrounding script', () => {
  // A double quote passed as $1 stays inside the single-quoted echo.
  assert.equal(
    input('sh', '-c', "echo '$1'; gh pr view 1", '_', '"').script,
    "echo '$1'; gh pr view 1"
  );
  assert.equal(
    input('sh', '-c', 'echo "$1"', '_', '"$(x)').script,
    'echo "\\"\\$(x)"'
  );
  assert.equal(
    input('pwsh', '-cwa', 'gh $args[-1]', 'a', 'b').script,
    "gh 'b'"
  );
});

test('only zsh attaches a value to -o; bash -oc reads -o then -c', () => {
  assert.equal(input('bash', '-oc', 'pipefail', 'x').script, 'x');
  assert.equal(input('zsh', '-onoexec', '-c', 'x').noexec, true);
  // The long form turns execution back on; +- turns it off.
  assert.equal(input('zsh', '-n', '--exec', '-c', 'x').script, 'x');
  assert.equal(input('zsh', '+-exec', '-c', 'x').noexec, true);
});
