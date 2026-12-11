import assert from 'node:assert/strict';
import { test } from 'node:test';

import { literalPipelineOutput } from './literal-pipeline.mjs';

const printf = (...args) =>
  literalPipelineOutput(['printf', ...args], false, []);

test('printf output omits operands that no conversion consumes', () => {
  assert.deepEqual(printf('echo ok', 'echo BAD'), ['echo ok']);
  assert.deepEqual(printf(':\\n', 'git push origin main'), [':\n']);
  assert.deepEqual(printf('%s\\n', 'a', 'b'), ['a\nb\n']);
  assert.deepEqual(printf('%%s', 'spare'), ['%s']);
  assert.deepEqual(printf('--', 'git push %s', 'origin'), ['git push origin']);
});

test('printf keeps operands visible when the format or options are not modelled', () => {
  assert.deepEqual(printf('%5s', 'git push origin main'), [
    '%5s',
    'git push origin main',
  ]);
  assert.deepEqual(printf('-v', 'name', 'git push'), ['-v', 'name git push']);
});

test('printf expansion is bounded', () => {
  const output = printf('x'.repeat(40000) + '%s', ...Array(15000).fill('a'));
  assert.ok(output.join('').length < 2 * (1 << 20));
  assert.equal(output.length, 2, 'unexpanded operands stay visible');
});
