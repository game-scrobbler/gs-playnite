import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { test } from 'node:test';

import {
  assertReady,
  ghApiArgs,
  matchesWorkflowPath,
  parseArgs,
  REPOSITORY,
  runGuard,
  WORKFLOW_GATES,
} from './merge-pr.mjs';

const head = '1'.repeat(40);
const base = '2'.repeat(40);
let checkId = 0;
const check = (name, fields = {}) => ({
  id: ++checkId,
  name,
  head_sha: head,
  app: { slug: 'github-actions' },
  status: 'completed',
  conclusion: 'success',
  ...fields,
});
function green() {
  return {
    pull: {
      state: 'open',
      auto_merge: null,
      draft: false,
      head: { sha: head },
      base: { sha: base, ref: 'main', repo: { full_name: REPOSITORY } },
      mergeable: true,
      mergeable_state: 'clean',
      changed_files: 1,
    },
    files: [{ filename: 'Services/GsScrobblingService.cs' }],
    checks: WORKFLOW_GATES.filter(gate => gate.paths === null).flatMap(gate =>
      gate.checks.map(name => check(name))
    ),
    statuses: [{ id: 9001, context: 'ci/example', state: 'success' }],
    threads: [],
  };
}

const thread = (fields = {}) => ({
  id: 'T' + ++checkId,
  isResolved: false,
  path: 'Services/GsApiClient.cs',
  line: 12,
  comments: { nodes: [{ author: { login: 'sourcery-ai' } }] },
  ...fields,
});

// One GraphQL page of review threads, as GitHub returns it.
const threadPage = (nodes, { total = nodes.length, next = null } = {}) => ({
  data: {
    repository: {
      pullRequest: {
        reviewThreads: {
          totalCount: total,
          pageInfo: { hasNextPage: next !== null, endCursor: next },
          nodes,
        },
      },
    },
  },
});

function fixture(
  states = [green()],
  response = { merged: true, sha: '3'.repeat(40) }
) {
  let index = -1;
  const writes = [];
  const api = async (endpoint, options) => {
    if (endpoint === 'graphql') {
      const state = states[Math.min(Math.max(index, 0), states.length - 1)];
      return state.threadPages
        ? state.threadPages[options.body.variables.after ?? 'first']
        : threadPage(state.threads);
    }
    if (options?.method === 'PUT') {
      writes.push({ endpoint, ...options });
      return response;
    }
    if (endpoint.endsWith('/pulls/273')) {
      index++;
      return [states[Math.min(index, states.length - 1)].pull];
    }
    const state = states[Math.min(index, states.length - 1)];
    if (endpoint.endsWith('/branches/main'))
      return [{ name: 'main', commit: { sha: state.pull.base.sha } }];
    if (endpoint.includes('/compare/'))
      return [
        {
          status: 'ahead',
          behind_by: 0,
          base_commit: { sha: state.pull.base.sha },
          merge_base_commit: { sha: state.pull.base.sha },
        },
      ];
    if (endpoint.includes('/files?')) return [state.files];
    if (endpoint.includes('/check-runs?'))
      return [{ check_runs: state.checks, total_count: state.checks.length }];
    if (endpoint.includes('/status?'))
      return [
        {
          sha: state.pull.head.sha,
          statuses: state.statuses,
          total_count: state.statuses.length,
        },
      ];
    throw new Error('Unexpected API endpoint');
  };
  return { api, writes };
}

test('every gh api call is pinned to github.com', () => {
  for (const method of ['GET', 'POST', 'PUT']) {
    const args = ghApiArgs('repos/' + REPOSITORY + '/pulls/1', method);
    assert.deepEqual(args.slice(0, 3), ['api', '--hostname', 'github.com']);
    assert.equal(args.at(-1), 'repos/' + REPOSITORY + '/pulls/1');
  }
  assert.deepEqual(ghApiArgs('graphql', 'POST'), [
    'api',
    '--hostname',
    'github.com',
    '--method',
    'POST',
    '--input',
    '-',
    'graphql',
  ]);
});

test('default mode only checks; --merge is explicit and unknown overrides fail', () => {
  assert.deepEqual(parseArgs(['--pr', '273', '--expected-head', head]), {
    number: '273',
    expectedHead: head,
    merge: false,
  });
  assert.equal(
    parseArgs(['--pr', '273', '--expected-head', head, '--merge']).merge,
    true
  );
  for (const args of [
    [],
    ['--pr', '0', '--expected-head', head],
    ['--pr', '273', '--expected-head', 'short'],
    ['--pr', '273', '--expected-head', head, '--admin'],
    ['--pr', '273', '--expected-head', head, '--force'],
    ['--pr', '273', '--expected-head', head, '--pr', '274'],
    ['--pr', '273', '--expected-head', head, '--merge', '--merge'],
  ])
    assert.throws(() => parseArgs(args));
});

test('a red build never reaches the merge API', async () => {
  const state = green();
  state.checks.find(row => row.name === 'build').conclusion = 'failure';
  const { api, writes } = fixture([state]);
  await assert.rejects(
    runGuard({ api, number: '273', expectedHead: head, merge: true }),
    /not successful: build/
  );
  assert.equal(writes.length, 0);
});

test('scheduled or unknown auto-merge state never reaches the merge API', async () => {
  for (const scheduled of [{ enabled_by: { login: 'bot' } }, undefined]) {
    const state = green();
    state.pull.auto_merge = scheduled;
    const { api, writes } = fixture([state]);
    await assert.rejects(
      runGuard({ api, number: '273', expectedHead: head, merge: true }),
      /Auto-merge/
    );
    assert.equal(writes.length, 0);
  }
});

for (const conclusion of [
  'failure',
  'cancelled',
  'timed_out',
  'action_required',
  'stale',
  null,
  'unknown',
]) {
  test('blocks check conclusion ' + conclusion, () => {
    const state = green();
    state.checks.push(check('Additional gate', { conclusion }));
    assert.throws(() => assertReady(state, head), /Additional gate/);
  });
}

for (const status of [
  'queued',
  'in_progress',
  'waiting',
  'pending',
  'unknown',
]) {
  test('blocks unfinished check ' + status, () => {
    const state = green();
    state.checks[0].status = status;
    assert.throws(() => assertReady(state, head));
  });
}

test('missing, skipped, neutral, spoofed and stale mandatory checks fail closed', () => {
  for (const mutate of [
    state => {
      state.checks = [];
    },
    state => {
      state.checks.pop();
    },
    state => {
      state.checks[0].conclusion = 'skipped';
    },
    state => {
      state.checks[0].conclusion = 'neutral';
    },
    state => {
      state.checks[0].app = { slug: 'other-app' };
    },
    state => {
      state.checks[0].head_sha = base;
    },
  ]) {
    const state = green();
    mutate(state);
    assert.throws(() => assertReady(state, head), /Required GitHub Actions/);
  }
});

test('every reported legacy commit status must succeed', () => {
  for (const value of ['failure', 'error', 'pending', null, 'unknown']) {
    const state = green();
    state.statuses[0].state = value;
    assert.throws(() => assertReady(state, head), /Commit status/);
  }
});

test('docs still require successful stable gates, even when internal workloads skip', () => {
  const docs = green();
  docs.files = [{ filename: 'README.md' }, { filename: 'docs/guide.md' }];
  docs.checks.push(
    check('Quality workload', { conclusion: 'skipped' }),
    check('Test workload', { conclusion: 'skipped' })
  );
  assert.doesNotThrow(() => assertReady(docs, head));
  for (const name of WORKFLOW_GATES.flatMap(gate => gate.checks)) {
    const changed = structuredClone(docs);
    changed.checks.find(row => row.name === name).conclusion = 'skipped';
    assert.throws(() => assertReady(changed, head), /Required GitHub Actions/);
    changed.checks = changed.checks.filter(row => row.name !== name);
    assert.throws(() => assertReady(changed, head), /Required GitHub Actions/);
  }
});

test('workflow patterns include hidden files and preserve directory boundaries', () => {
  assert.equal(matchesWorkflowPath('Services/.editorconfig', 'Services/**'), true);
  assert.equal(matchesWorkflowPath('Services/.hidden/config', 'Services/**'), true);
  assert.equal(
    matchesWorkflowPath('Localization/en_US.xaml', 'Localization/*.xaml'),
    true
  );
  assert.equal(
    matchesWorkflowPath('Localization/sub/en_US.xaml', 'Localization/*.xaml'),
    false
  );
  assert.equal(matchesWorkflowPath('GsPluginXcs', 'GsPlugin.cs'), false);
  assert.equal(matchesWorkflowPath('file.json', '**/*.json'), true);
  assert.equal(matchesWorkflowPath('.hidden/file.json', '**/*.json'), true);
  assert.throws(() => matchesWorkflowPath('file', '!file'), /Unsupported/);
  // Git allows a line feed in a filename; ** and * must still match it.
  assert.equal(matchesWorkflowPath('Services/a\nb.cs', 'Services/**'), true);
  assert.equal(matchesWorkflowPath('x/a\nb/file.json', '**/*.json'), true);
  assert.equal(
    matchesWorkflowPath('Localization/e\nn.xaml', 'Localization/*.xaml'),
    true
  );
});

test('draft, closed, moved head, wrong base and unknown merge states refuse', () => {
  for (const mutate of [
    state => {
      state.pull.draft = true;
    },
    state => {
      state.pull.state = 'closed';
    },
    state => {
      state.pull.head.sha = base;
    },
    state => {
      state.pull.base.ref = 'release';
    },
    state => {
      state.pull.base.repo.full_name = 'other/repo';
    },
    state => {
      state.pull.mergeable = null;
    },
    state => {
      state.pull.mergeable_state = 'unstable';
    },
    state => {
      state.pull.mergeable_state = 'unknown';
    },
  ]) {
    const state = green();
    mutate(state);
    assert.throws(() => assertReady(state, head));
  }
});

for (const gate of WORKFLOW_GATES.filter(row => row.paths !== null)) {
  test(
    'requires applicable ' + gate.workflow + ' checks, including renames',
    () => {
      for (const file of [
        { filename: gate.paths[0].replace('**', 'file.ts') },
        {
          filename: 'docs/moved.md',
          previous_filename: gate.paths[0].replace('**', 'file.ts'),
        },
      ]) {
        const state = green();
        state.files = [file];
        // A manifest can affect several path-scoped workflows. Isolate the
        // gate under test while preserving every other applicable gate.
        state.checks.push(
          ...WORKFLOW_GATES.filter(
            other => other !== gate && other.paths !== null
          ).flatMap(other => other.checks.map(name => check(name)))
        );
        assert.throws(
          () => assertReady(state, head),
          /Required GitHub Actions/
        );
        state.checks.push(...gate.checks.map(name => check(name)));
        assert.doesNotThrow(() => assertReady(state, head));
      }
    }
  );
}

test('safe read-only mode never mutates; merge pins the reviewed head', async () => {
  const { api, writes } = fixture();
  assert.equal(
    (await runGuard({ api, number: '273', expectedHead: head, merge: false }))
      .ready,
    true
  );
  assert.equal(writes.length, 0);
  assert.equal(
    (await runGuard({ api, number: '273', expectedHead: head, merge: true }))
      .merged,
    true
  );
  assert.deepEqual(writes, [
    {
      endpoint: 'repos/' + REPOSITORY + '/pulls/273/merge',
      method: 'PUT',
      body: { sha: head, merge_method: 'merge' },
    },
  ]);
});

test('a changed base, head or CI result at the final read prevents mutation', async () => {
  for (const mutate of [
    state => {
      state.pull.base.sha = '4'.repeat(40);
    },
    state => {
      state.pull.head.sha = '4'.repeat(40);
    },
    state => {
      state.checks[0].conclusion = 'failure';
    },
  ]) {
    const changed = green();
    mutate(changed);
    const { api, writes } = fixture([green(), changed]);
    await assert.rejects(
      runGuard({ api, number: '273', expectedHead: head, merge: true })
    );
    assert.equal(writes.length, 0);
  }
});

test('a stale PR base cannot conceal a newer main commit', async () => {
  const good = fixture();
  const api = async (endpoint, options) =>
    endpoint.endsWith('/branches/main')
      ? [{ name: 'main', commit: { sha: '4'.repeat(40) } }]
      : good.api(endpoint, options);
  await assert.rejects(
    runGuard({ api, number: '273', expectedHead: head, merge: true }),
    /PR base differs from the current main commit/
  );
  assert.equal(good.writes.length, 0);
});

test('main advancing independently during the final read prevents mutation', async () => {
  const good = fixture();
  let reads = 0;
  const api = async (endpoint, options) => {
    if (endpoint.endsWith('/branches/main'))
      return [
        {
          name: 'main',
          commit: { sha: ++reads === 1 ? base : '4'.repeat(40) },
        },
      ];
    return good.api(endpoint, options);
  };
  await assert.rejects(
    runGuard({ api, number: '273', expectedHead: head, merge: true }),
    /PR base differs from the current main commit/
  );
  assert.equal(reads, 2);
  assert.equal(good.writes.length, 0);
});

test('missing or malformed live-main evidence never authorizes a merge', async () => {
  for (const response of [
    [],
    [{}],
    [{ name: 'main', commit: { sha: 'short' } }],
    [{ name: 'other', commit: { sha: base } }],
  ]) {
    const good = fixture();
    const api = async (endpoint, options) =>
      endpoint.endsWith('/branches/main')
        ? response
        : good.api(endpoint, options);
    await assert.rejects(
      runGuard({ api, number: '273', expectedHead: head, merge: true }),
      /main branch/
    );
    assert.equal(good.writes.length, 0);
  }
});

test('live-main API failure never authorizes a merge', async () => {
  const good = fixture();
  const api = async (endpoint, options) => {
    if (endpoint.endsWith('/branches/main')) throw new Error('Unavailable');
    return good.api(endpoint, options);
  };
  await assert.rejects(
    runGuard({ api, number: '273', expectedHead: head, merge: true }),
    /Unavailable/
  );
  assert.equal(good.writes.length, 0);
});

test('API failures, malformed data and incomplete pagination never authorize a merge', async () => {
  for (const bad of ['failure', 'json', 'files', 'checks', 'statuses', 'sha']) {
    const good = fixture();
    const api = async (endpoint, options) => {
      if (endpoint.includes('/check-runs?') && bad === 'failure')
        throw new Error('Unavailable');
      if (endpoint.includes('/check-runs?') && bad === 'json') return {};
      if (endpoint.includes('/files?') && bad === 'files') return [[]];
      if (endpoint.includes('/check-runs?') && bad === 'checks')
        return [{ total_count: 100, check_runs: [] }];
      if (endpoint.includes('/status?') && bad === 'statuses')
        return [{ sha: head, total_count: 100, statuses: [] }];
      if (endpoint.includes('/status?') && bad === 'sha')
        return [{ sha: base, total_count: 0, statuses: [] }];
      return good.api(endpoint, options);
    };
    await assert.rejects(
      runGuard({ api, number: '273', expectedHead: head, merge: true })
    );
    assert.equal(good.writes.length, 0);
  }
});

test('checks on later pages are evaluated, including red results', async () => {
  const good = fixture();
  const state = green();
  const api = async (endpoint, options) =>
    endpoint.includes('/check-runs?')
      ? [
          { total_count: state.checks.length + 1, check_runs: state.checks },
          {
            total_count: state.checks.length + 1,
            check_runs: [check('Late failure', { conclusion: 'failure' })],
          },
        ]
      : good.api(endpoint, options);
  await assert.rejects(
    runGuard({ api, number: '273', expectedHead: head, merge: true }),
    /Late failure/
  );
  assert.equal(good.writes.length, 0);
});

test('duplicate pagination entries and an outdated branch fail closed', async () => {
  // Each duplicate case keeps every count consistent, so only the uniqueness
  // check can refuse it; the control with a fresh id or name must pass.
  const withChecks = extra => {
    const state = green();
    state.checks = [...state.checks, extra(state.checks[0])];
    return state;
  };
  const withFiles = second => {
    const state = green();
    state.pull = { ...state.pull, changed_files: 2 };
    state.files = [state.files[0], second(state.files[0])];
    return state;
  };
  for (const [kind, duplicate, control, message] of [
    [
      'duplicate checks',
      withChecks(row => row),
      withChecks(row => ({ ...row, id: ++checkId })),
      'Incomplete or changing check_runs response',
    ],
    [
      'duplicate files',
      withFiles(file => file),
      withFiles(() => ({ filename: 'apps/frontend/src/other.ts' })),
      'Incomplete or changing changed files response',
    ],
  ]) {
    const bad = fixture([duplicate]);
    await assert.rejects(
      runGuard({
        api: bad.api,
        number: '273',
        expectedHead: head,
        merge: true,
      }),
      { message },
      kind
    );
    assert.equal(bad.writes.length, 0, kind);
    const ok = fixture([control]);
    await runGuard({
      api: ok.api,
      number: '273',
      expectedHead: head,
      merge: true,
    });
    assert.equal(ok.writes.length, 1, kind + ' control');
  }

  const good = fixture();
  const api = async (endpoint, options) => {
    if (endpoint.includes('/compare/'))
      return [
        {
          status: 'diverged',
          behind_by: 1,
          base_commit: { sha: base },
          merge_base_commit: { sha: '4'.repeat(40) },
        },
      ];
    return good.api(endpoint, options);
  };
  await assert.rejects(
    runGuard({ api, number: '273', expectedHead: head, merge: true }),
    { message: 'PR head must include the current main commit' }
  );
  assert.equal(good.writes.length, 0);
});

test('an unconfirmed merge response is not reported as merged', async () => {
  const { api } = fixture([green()], { merged: false, message: 'Rejected' });
  await assert.rejects(
    runGuard({ api, number: '273', expectedHead: head, merge: true }),
    /did not confirm/
  );
});

// The events under a workflow's top-level `on` key, in any of the forms
// GitHub accepts: a scalar, a flow list, a flow map or a block map or list.
// Anything else throws, so a workflow the test cannot read fails the policy
// test instead of dropping out of it.
function workflowEvents(source, name = 'workflow') {
  const lines = source.split(/\r?\n/);
  const strip = line => line.replace(/\s+#.*$/, '').replace(/^#.*$/, '');
  const start = lines.findIndex(line => /^(?:on|"on"|'on'):/.test(line));
  if (start === -1) throw new Error(name + ': no top-level on key');
  let inline = strip(lines[start].replace(/^[^:]*:/, '')).trim();
  // A flow list or map may continue over several lines; read to its close.
  const depth = text =>
    [...text].reduce(
      (sum, char) => sum + '[{'.includes(char) - ']}'.includes(char),
      0
    );
  for (
    let next = start + 1;
    /^[[{]/.test(inline) && depth(inline) > 0;
    next++
  ) {
    if (next >= lines.length) throw new Error(name + ': unclosed on value');
    inline += ' ' + strip(lines[next]).trim();
  }
  const unquote = value => value.trim().replace(/^(['"])(.*)\1$/, '$2');
  const word = value => {
    if (!/^[a-z_]+$/.test(value))
      throw new Error(name + ': cannot read on value ' + value);
    return value;
  };
  if (inline === '{}') return [];
  if (inline.startsWith('['))
    return inline
      .replace(/^\[|\]$/g, '')
      .replace(/\s+/g, '')
      .split(',')
      .map(unquote)
      .filter(Boolean)
      .map(word);
  if (inline.startsWith('{'))
    return inline
      .replace(/^\{|\}$/g, '')
      .split(',')
      .map(entry => unquote(entry.split(':')[0]))
      .filter(Boolean)
      .map(word);
  if (inline) return [word(unquote(inline))];
  const events = [];
  let indent;
  for (const line of lines.slice(start + 1)) {
    const text = strip(line);
    if (!text.trim()) continue;
    if (!/^\s/.test(text)) break;
    const depth = text.length - text.trimStart().length;
    indent ??= depth;
    if (depth > indent) continue;
    if (depth < indent) throw new Error(name + ': cannot read on block');
    const item = text.trim();
    const key = /^(['"]?)([^'":]+)\1:(?:\s|$)/.exec(item);
    const entry = /^-\s+(.+)$/.exec(item);
    if (key) events.push(word(key[2]));
    else if (entry) events.push(word(unquote(entry[1])));
    else throw new Error(name + ': cannot read on entry ' + item);
  }
  if (events.length === 0) throw new Error(name + ': empty on block');
  return events;
}

const PR_EVENTS = new Set(['pull_request', 'pull_request_target']);

// The text that configures each PR event under `on`, in every form
// workflowEvents accepts: the whole inline value (scalar, flow list or flow
// map) or the block entry of each pull_request/pull_request_target key.
// Comment lines are dropped first so they cannot shift the key indentation.
function prTriggerSections(source) {
  const lines = source
    .split(/\r?\n/)
    .map(line => line.replace(/\s+#.*$/, ''))
    .filter(line => !/^\s*#/.test(line));
  const start = lines.findIndex(line => /^(?:on|"on"|'on'):/.test(line));
  const inline = lines[start].replace(/^[^:]*:/, '').trim();
  if (inline) {
    // A multi-line flow value continues on indented lines.
    const rest = lines.slice(start + 1);
    const end = rest.findIndex(line => /^\S/.test(line));
    return [
      [inline, ...rest.slice(0, end < 0 ? rest.length : end)]
        .join('\n')
        .trimEnd(),
    ];
  }
  const block = [];
  for (const line of lines.slice(start + 1)) {
    if (/^\S/.test(line)) break;
    block.push(line);
  }
  const indent = Math.min(
    ...block.filter(line => line.trim()).map(line => /^ */.exec(line)[0].length)
  );
  const sections = [];
  let current = null;
  for (const line of block) {
    const depth = /^ */.exec(line)[0].length;
    if (line.trim() && depth === indent) {
      const key = /^\s*(?:-\s+)?(['"]?)([^'":]+)\1(?::|$)/.exec(line)?.[2];
      current = PR_EVENTS.has(key?.trim()) ? [line] : null;
      if (current) sections.push(current);
    } else if (current) current.push(line);
  }
  return sections.map(section => section.join('\n').trimEnd());
}

// A path filter key, quoted or not.
const PATH_FILTER = /(['"]?)paths(?:-ignore)?\1\s*:/;

test('PR trigger sections cover inline, flow and block forms', () => {
  assert.deepEqual(prTriggerSections('on: pull_request\n'), ['pull_request']);
  assert.deepEqual(prTriggerSections('on: [push, pull_request_target]\n'), [
    '[push, pull_request_target]',
  ]);
  const sections = prTriggerSections(
    'on:\n  push:\n    paths: [a]\n  pull_request_target:\n    paths-ignore: [b]\njobs: {}\n'
  );
  assert.equal(sections.length, 1);
  assert.match(sections[0], PATH_FILTER);
  assert.match(
    prTriggerSections("on: { pull_request: { paths: ['a'] } }\n")[0],
    PATH_FILTER
  );
  assert.match(
    prTriggerSections('on: {\n  pull_request: { paths: [a] } }\njobs: {}\n')[0],
    PATH_FILTER
  );
  // A comment indented differently does not hide the trigger.
  assert.match(
    prTriggerSections(
      'on:\n # comment\n  pull_request:\n    paths: [app/**]\n'
    )[0],
    PATH_FILTER
  );
  // A quoted key is still a path filter.
  assert.match(
    prTriggerSections('on:\n  pull_request:\n    "paths": [app/**]\n')[0],
    PATH_FILTER
  );
  assert.deepEqual(prTriggerSections('on:\n  - push\n  - pull_request\n'), [
    '  - pull_request',
  ]);
});

test('workflow trigger discovery reads every form GitHub accepts', () => {
  for (const [source, events] of [
    ['on: pull_request\n', ['pull_request']],
    ["on: [push, 'pull_request']\n", ['push', 'pull_request']],
    ['on: { pull_request: {}, push: {} }\n', ['pull_request', 'push']],
    ['"on":\n  - push\n  - pull_request\n', ['push', 'pull_request']],
    ['on: [push,\n  pull_request]\njobs: {}\n', ['push', 'pull_request']],
    [
      'on: {\n  push: {},\n  pull_request: {} }\njobs: {}\n',
      ['push', 'pull_request'],
    ],
    [
      'name: x\non:\n  # comment\n  pull_request: {}\n  push:\n    branches: [main]\njobs: {}\n',
      ['pull_request', 'push'],
    ],
    [
      'on:\n    pull_request_target:\n      types: [opened]\n',
      ['pull_request_target'],
    ],
  ])
    assert.deepEqual(workflowEvents(source), events, source);
  for (const source of [
    'name: x\n',
    'on: ${{ x }}\n',
    'on:\n  ? pull_request\n',
    'on: [push,\n',
  ])
    assert.throws(
      () => workflowEvents(source),
      /cannot read|no top-level|unclosed/,
      source
    );
});

test('policy covers every PR workflow and matches its jobs and path filters', () => {
  const directory = new URL('../.github/workflows/', import.meta.url);
  const workflows = readdirSync(directory)
    .filter(name => /\.ya?ml$/.test(name))
    .filter(name =>
      workflowEvents(readFileSync(new URL(name, directory), 'utf8'), name).some(
        event => PR_EVENTS.has(event)
      )
    )
    .sort();
  assert.deepEqual(workflows, WORKFLOW_GATES.map(gate => gate.workflow).sort());
  for (const gate of WORKFLOW_GATES) {
    const source = readFileSync(new URL(gate.workflow, directory), 'utf8');
    // gs-playnite's job names are either a `name:` (CodeQL's per-language
    // matrix) or the job key. Check both, so renaming a job cannot silently
    // drop a gate.
    const jobs = source.split(/^jobs:\r?$/m)[1];
    const keys = [...jobs.matchAll(/^  ([\w-]+):\r?$/gm)].map(m => m[1]);
    const names = [];
    for (const key of keys) {
      const body = jobs.split(new RegExp('^  ' + key + ':\\r?$', 'm'))[1]
        .split(/^  [\w-]+:\r?$/m)[0];
      const name = body.match(/^    name: (.+?)\r?$/m)?.[1];
      if (!name) names.push(key);
      else if (name.includes('${{ matrix.language }}'))
        for (const lang of body.matchAll(/^\s+- language: (\w+)/gm))
          names.push(name.replace('${{ matrix.language }}', lang[1]));
      else names.push(name);
    }
    assert.deepEqual(names.sort(), [...gate.checks].sort(), gate.workflow);
    // Only the pull_request trigger may carry the gate's path filter; any
    // other PR trigger (pull_request_target, or a scalar or flow form) with
    // a filter would leave the guard demanding a check that never ran.
    const sections = prTriggerSections(source);
    assert.ok(sections.length, gate.workflow);
    for (const section of sections)
      if (!/^\s*['"]?pull_request['"]?:\s*(?:\{\})?\s*(?:\n|$)/.test(section))
        assert.doesNotMatch(section, PATH_FILTER, gate.workflow);
    if (gate.paths === null) {
      // gs-playnite's PR workflows run on every PR to main: the
      // pull_request trigger keeps its branches filter but no path filter.
      assert.match(source, /^  pull_request:(?: \{\})?\r?$/m);
      const section = source
        .split(/^  pull_request:(?: \{\})?\r?$/m)[1]
        .split(/^(?:  \w|[a-z])/m)[0];
      assert.doesNotMatch(section, PATH_FILTER, gate.workflow);
    } else {
      const section = source
        .split(/^  pull_request:\r?$/m)[1]
        .split(/^(?:  \w|[a-z])/m)[0];
      const paths = [...section.matchAll(/^      - '([^']+)'/gm)].map(
        match => match[1]
      );
      assert.deepEqual(paths, gate.paths);
    }
  }
});

test('an unresolved review thread, bot or human, refuses the merge', async () => {
  for (const threads of [
    [thread()],
    [thread({ isResolved: true }), thread({ path: null, line: null })],
    [thread({ comments: { nodes: [{ author: { login: 'farzad' } }] } })],
  ]) {
    const state = green();
    state.threads = threads;
    const { api, writes } = fixture([state]);
    await assert.rejects(
      runGuard({ api, number: '273', expectedHead: head, merge: true }),
      /Unresolved review thread/
    );
    assert.equal(writes.length, 0);
  }
});

test('resolved threads, including outdated ones, allow the merge', async () => {
  const state = green();
  state.threads = [thread({ isResolved: true }), thread({ isResolved: true })];
  const { api, writes } = fixture([state]);
  const result = await runGuard({
    api,
    number: '273',
    expectedHead: head,
    merge: true,
  });
  assert.equal(result.merged, true);
  assert.equal(writes.length, 1);
});

test('an unresolved thread on a later page is still found', async () => {
  const state = green();
  state.threadPages = {
    first: threadPage([thread({ isResolved: true })], { total: 2, next: 'c1' }),
    c1: threadPage([thread()], { total: 2 }),
  };
  const { api, writes } = fixture([state]);
  await assert.rejects(
    runGuard({ api, number: '273', expectedHead: head, merge: true }),
    /Unresolved review thread/
  );
  assert.equal(writes.length, 0);
});

test('a thread opened between the two preflights prevents mutation', async () => {
  const open = green();
  open.threads = [thread()];
  const { api, writes } = fixture([green(), open]);
  await assert.rejects(
    runGuard({ api, number: '273', expectedHead: head, merge: true }),
    /Unresolved review thread/
  );
  assert.equal(writes.length, 0);
});

test('missing, malformed or incomplete thread evidence fails closed', async () => {
  for (const pages of [
    { first: null },
    { first: { data: { repository: { pullRequest: null } } } },
    { first: threadPage([{ id: 'T1' }]) },
    { first: threadPage([thread({ isResolved: true })], { total: 2 }) },
    {
      first: threadPage([thread({ isResolved: true })], { next: 7 }),
    },
  ]) {
    const state = green();
    state.threadPages = pages;
    const { api, writes } = fixture([state]);
    await assert.rejects(
      runGuard({ api, number: '273', expectedHead: head, merge: true }),
      /review thread/i
    );
    assert.equal(writes.length, 0);
  }
  assert.throws(
    () => assertReady({ ...green(), threads: undefined }, head),
    /Review thread evidence is missing/
  );
});
