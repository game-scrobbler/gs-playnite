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
    "gh 'pr' 'it'\\''s' 'pr' 'zero'"
  );
  assert.equal(input('sh', '-c', 'gh "$@"').script, 'gh "$@"');
});
