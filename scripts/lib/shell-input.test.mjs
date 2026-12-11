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

test('pwsh -CommandWithArgs takes only the next operand as source', () => {
  for (const flag of ['-CommandWithArgs', '-cwa', '--cwa'])
    assert.equal(
      input('pwsh', flag, 'Write-Output $args', 'a; git push').script,
      'Write-Output $args'
    );
  assert.equal(
    input('pwsh', '-Command', 'Write-Output', 'a').script,
    'Write-Output a'
  );
  assert.equal(input('pwsh', '-cwa', '-').stdin, true);
});
