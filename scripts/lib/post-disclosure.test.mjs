import assert from 'node:assert/strict';
import { test } from 'node:test';

import {
  agentDisclosure,
  scriptDisclosure,
  withDisclosure,
} from './post-disclosure.mjs';

const AGENT = {
  account: 'Farzad-Haghighat',
  tool: 'Claude Code',
  model: 'claude-opus-5-5',
  effort: 'low',
};

test('the agent line names the account, tool, model and effort', () => {
  assert.equal(
    agentDisclosure(AGENT),
    "> **Posted by an AI agent, not by Farzad-Haghighat.** Claude Code, model `claude-opus-5-5`, effort `low`, acting on Farzad-Haghighat's behalf."
  );
});

test('the agent line refuses to guess a missing or malformed field', () => {
  for (const field of ['account', 'tool', 'model', 'effort']) {
    for (const value of [undefined, null, '', '  ', 'a\nb', 'x`y']) {
      assert.throws(
        () => agentDisclosure({ ...AGENT, [field]: value }),
        new RegExp(`needs a ${field}`),
        `${field}=${JSON.stringify(value)}`
      );
    }
  }
  assert.throws(() => agentDisclosure(), /needs a account/);
});

test('the agent line escapes Markdown in the account and tool', () => {
  assert.equal(
    agentDisclosure({
      ...AGENT,
      account: 'a_b_',
      tool: 'Tool _Preview_ <x> [y] ~z~ & \\ :smile: :+1: :thumbs_up:',
    }),
    "> **Posted by an AI agent, not by a\\_b\\_.** Tool \\_Preview\\_ \\<x\\> \\[y\\] \\~z\\~ \\& \\\\ <span>:</span>smile: <span>:</span>+1: <span>:</span>thumbs\\_up:, model `claude-opus-5-5`, effort `low`, acting on a\\_b\\_'s behalf."
  );
});

test('the script line says it is a script and names it', () => {
  assert.equal(
    scriptDisclosure({ script: 'scripts/merge-train.mjs' }),
    '> **Posted by an automated script, not by a person.** `scripts/merge-train.mjs` ran under this account.'
  );
  assert.throws(() => scriptDisclosure({}), /needs a script/);
});

test('withDisclosure keeps leading markers first and opens the visible text', () => {
  const line = scriptDisclosure({ script: 's.mjs' });
  assert.equal(withDisclosure('Hello', line), `${line}\n\nHello`);
  assert.equal(
    withDisclosure('<!-- a -->\n<!-- b -->\nHello\nmore', line),
    `<!-- a -->\n<!-- b -->\n${line}\n\nHello\nmore`
  );
  assert.equal(withDisclosure('<!-- a -->', line), `<!-- a -->\n${line}`);
  assert.equal(withDisclosure('', line), line);
  for (const newline of ['\n', '\r\n', '\r']) {
    const body = `<!-- a -->${newline}Hi`;
    const once = withDisclosure(body, line);
    assert.equal(once, `<!-- a -->${newline}${line}${newline}${newline}Hi`);
    assert.equal(withDisclosure(once, line), once, 'not added twice');
  }
  assert.equal(
    withDisclosure('<!-- a -->\r\n<!-- b -->\rHi\nmore', line),
    `<!-- a -->\r\n<!-- b -->\r${line}\r\rHi\nmore`,
    'mixed line endings in the original body are preserved'
  );
  assert.equal(
    withDisclosure('quoted <!-- a -->\nHi', line),
    `${line}\n\nquoted <!-- a -->\nHi`,
    'only whole marker lines stay above it'
  );
  assert.equal(
    withDisclosure('<!-- a --> visible <!-- b -->\nHi', line),
    `${line}\n\n<!-- a --> visible <!-- b -->\nHi`,
    'visible text between two comments on one line stays below it'
  );
  assert.equal(
    withDisclosure('<!-- a --> <!-- b -->\nHi', line),
    `<!-- a --> <!-- b -->\n${line}\n\nHi`,
    'a line of only comments is still a marker line'
  );
});

test('withDisclosure treats a four-space-indented comment as visible code', () => {
  const line = scriptDisclosure({ script: 's.mjs' });
  const indented = '    <!-- code -->\nHi';
  assert.equal(withDisclosure(indented, line), `${line}\n\n${indented}`);
  const tabbed = '\t<!-- code -->\nHi';
  assert.equal(withDisclosure(tabbed, line), `${line}\n\n${tabbed}`);
  assert.equal(
    withDisclosure('<!-- merge-train -->\nHi', line),
    `<!-- merge-train -->\n${line}\n\nHi`,
    'an unindented marker stays first'
  );
});

test('withDisclosure keeps a leading multiline comment marker first', () => {
  const line = scriptDisclosure({ script: 's.mjs' });
  const marker = '<!-- gs-marker\nstate: {"a":1}\n-->';
  const wrapped = withDisclosure(`${marker}\nHi`, line);
  assert.equal(wrapped, `${marker}\n${line}\n\nHi`);
  assert.equal(
    withDisclosure(wrapped, line),
    wrapped,
    'second call is a no-op'
  );
  assert.equal(
    withDisclosure(`<!-- a -->\n${marker}\n<!-- b -->\nHi`, line),
    `<!-- a -->\n${marker}\n<!-- b -->\n${line}\n\nHi`
  );
  assert.equal(
    withDisclosure(`\n${marker}\n${line}\nHi`, line),
    `\n${marker}\n${line}\nHi`,
    'a multiline marker before the line counts as hidden'
  );
  for (const body of [
    '<!-- open\n--> visible\nHi',
    '<!-- never closed\nHi',
    '    <!-- code\n-->\nHi',
  ]) {
    assert.equal(
      withDisclosure(body, line),
      `${line}\n\n${body}`,
      JSON.stringify(body)
    );
  }
});

test('withDisclosure leaves a body that opens with the line after a blank line', () => {
  const line = scriptDisclosure({ script: 's.mjs' });
  for (const body of [
    `\n${line}\n\nHi`,
    `<!-- m -->\n\n${line}\nHi`,
    `\r\n${line}\r\nHi`,
    `<!-- m -->\r\r${line}\rHi`,
  ]) {
    assert.equal(withDisclosure(body, line), body);
  }
});

test('withDisclosure prefixes a body that carries the line only further down', () => {
  const line = scriptDisclosure({ script: 's.mjs' });
  const fenced = `Example:\n\n\`\`\`text\n${line}\n\`\`\``;
  assert.equal(withDisclosure(fenced, line), `${line}\n\n${fenced}`);
  const belowIntro = `Intro paragraph.\n\n${line}\nmore`;
  assert.equal(withDisclosure(belowIntro, line), `${line}\n\n${belowIntro}`);
  const markedBelow = `<!-- m -->\nIntro\n${line}`;
  assert.equal(
    withDisclosure(markedBelow, line),
    `<!-- m -->\n${line}\n\nIntro\n${line}`
  );
  for (const body of [fenced, belowIntro, markedBelow]) {
    const once = withDisclosure(body, line);
    assert.equal(withDisclosure(once, line), once, 'second call is a no-op');
  }
});

test('retry upgrades only the matching legacy agent notice in place', () => {
  const who = {
    ...AGENT,
    account: 'A:smile:',
    tool: 'Tool:+1:',
    model: '<span>:</span>',
  };
  const line = agentDisclosure(who);
  const old =
    "> **Posted by an AI agent, not by A:smile:.** Tool:+1:, model `<span>:</span>`, effort `low`, acting on A:smile:'s behalf.";
  const body = '<!-- retained -->\r\n\r\n' + old + '\nDetails';
  const upgraded = body.replace(old, line);
  assert.equal(withDisclosure(body, line), upgraded);
  assert.equal(withDisclosure(upgraded, line), upgraded);
  const different = old.replace('Tool:+1:', 'Another tool');
  assert.equal(withDisclosure(different, line), line + '\n\n' + different);
});

test('withDisclosure trims a line with a long interior space run in linear time', () => {
  // A backtracking `/\s+$/` retries from every space of the run: 100,000
  // spaces took seconds. trimEnd() keeps this to a few milliseconds.
  const body = 'Example' + ' '.repeat(100_000) + 'end';
  const line = scriptDisclosure({ script: 'scripts/merge-pr.mjs' });
  const started = performance.now();
  const result = withDisclosure(body, line);
  const elapsed = performance.now() - started;
  assert.equal(result, `${line}\n\n${body}`);
  assert.ok(elapsed < 1000, `took ${Math.round(elapsed)} ms`);
});
