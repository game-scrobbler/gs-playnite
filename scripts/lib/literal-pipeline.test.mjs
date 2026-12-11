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
  // The stream is marked incomplete, so a shell reading it is refused.
  const incomplete = (...items) => Object.assign(items, { incomplete: true });
  assert.deepEqual(
    printf('%5s', 'git push origin main'),
    incomplete('%5s', 'git push origin main')
  );
  assert.deepEqual(
    printf('-v', 'name', 'git push'),
    incomplete('-v', 'name git push')
  );
});

test('printf expansion is bounded', () => {
  const output = printf('x'.repeat(40000) + '%s', ...Array(15000).fill('a'));
  assert.ok(output.join('').length < 2 * (1 << 20));
  assert.equal(output.length, 2, 'unexpanded operands stay visible');
});

test('escapes printf and echo -e do not model mark the stream incomplete', () => {
  assert.equal(printf('git push origin mai\\x6e\\n').incomplete, true);
  assert.equal(printf('git push origin %b', 'mai\\156').incomplete, true);
  assert.equal(
    literalPipelineOutput(['echo', '-e', 'mai\\x6e'], false, []).incomplete,
    true
  );
  assert.equal(printf('a\\tb\\n').incomplete, undefined);
});

test('a conversion-free format over the printf limit is incomplete', () => {
  const limit = 1 << 20;
  assert.equal(printf('x'.repeat(limit)).incomplete, undefined);
  assert.equal(printf('x'.repeat(limit + 1)).incomplete, true);
});
