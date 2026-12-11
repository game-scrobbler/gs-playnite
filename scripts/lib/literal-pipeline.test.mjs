import assert from 'node:assert/strict';
import { test } from 'node:test';

import { echoOptions, literalPipelineOutput } from './literal-pipeline.mjs';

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
  const incomplete = (...items) =>
    Object.assign(items, { incomplete: 'format' });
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
  assert.equal(printf('git push origin mai\\x6e\\n').incomplete, 'format');
  assert.equal(printf('git push origin %b', 'mai\\156').incomplete, 'format');
  assert.equal(
    literalPipelineOutput(['echo', '-e', 'mai\\x6e'], false, []).incomplete,
    'format'
  );
  assert.equal(printf('a\\tb\\n').incomplete, undefined);
});

test('a conversion-free format over the printf limit is incomplete', () => {
  const limit = 1 << 20;
  assert.equal(printf('x'.repeat(limit)).incomplete, undefined);
  assert.equal(printf('x'.repeat(limit + 1)).incomplete, 'size');
});

test('each backslash escape is consumed once, left to right', () => {
  const echo = (...args) =>
    literalPipelineOutput(['echo', '-e', ...args], false, []);
  // \\ is one escape: the next character is plain text, not a new escape.
  assert.deepEqual(echo('echo a\\\\path'), ['echo a\\path']);
  assert.deepEqual(printf('echo %b\\n', 'A\\\\q'), ['echo A\\q\n']);
  assert.deepEqual(printf('\\\\q'), ['\\q']);
  // A real unsupported escape or a lone trailing backslash stays unknown.
  assert.equal(echo('a\\\\\\q').incomplete, 'format');
  assert.equal(printf('a\\').incomplete, 'format');
});

test('printf consumes many empty operands', () => {
  // Correctness only; operands are read by index, so this stays linear.
  const command = ['printf', '%s', ...Array(200000).fill('')];
  assert.deepEqual(literalPipelineOutput(command, false, []), ['']);
});

test('round 6: echo flags apply in order and printf -- keeps a hyphen format', () => {
  const echo = (...args) => literalPipelineOutput(['echo', ...args], false, []);
  assert.deepEqual(echo('-Ee', 'A\\nB'), ['A\nB']);
  assert.deepEqual(echo('-eE', 'A\\nB'), ['A\\nB']);
  assert.deepEqual(echoOptions(['-n', '-e', '-E', 'x']), {
    expand: false,
    start: 3,
  });
  assert.deepEqual(printf('--', '-%s\\n', 'sample'), ['-sample\n']);
  assert.equal(printf('-v', 'x', 'y').incomplete, 'format');
  // Many options are scanned in one pass.
  const options = ['echo', ...Array(80000).fill('-n'), 'hello'];
  assert.deepEqual(literalPipelineOutput(options, false, []), ['hello']);
});
