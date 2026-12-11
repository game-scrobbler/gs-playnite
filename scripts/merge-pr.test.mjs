import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { test } from 'node:test';

import {
  assertReady,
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
  for (const kind of ['duplicate checks', 'duplicate files', 'behind']) {
    const good = fixture();
    const state = green();
    const api = async (endpoint, options) => {
      if (kind === 'duplicate checks' && endpoint.includes('/check-runs?'))
        return [
          {
            total_count: 5,
            check_runs: [...state.checks, state.checks[0]],
          },
        ];
      if (kind === 'duplicate files' && endpoint.includes('/files?'))
        return [[state.files[0], state.files[0]]];
      if (kind === 'duplicate files' && endpoint.endsWith('/pulls/273'))
        return [{ ...state.pull, changed_files: 2 }];
      if (kind === 'behind' && endpoint.includes('/compare/'))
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
      runGuard({ api, number: '273', expectedHead: head, merge: true })
    );
    assert.equal(good.writes.length, 0);
  }
});

test('an unconfirmed merge response is not reported as merged', async () => {
  const { api } = fixture([green()], { merged: false, message: 'Rejected' });
  await assert.rejects(
    runGuard({ api, number: '273', expectedHead: head, merge: true }),
    /did not confirm/
  );
});

// gs-playnite's PR workflows run on every PR to main (no path filters), and
// their job names are either a `name:` (CodeQL's per-language matrix) or the
// job key. Check both, so renaming a job cannot silently drop a gate.
test('policy covers every PR workflow and matches its jobs', () => {
  const directory = new URL('../.github/workflows/', import.meta.url);
  const workflows = readdirSync(directory)
    .filter(name => name.endsWith('.yml'))
    .filter(name =>
      /^  pull_request:/m.test(readFileSync(new URL(name, directory), 'utf8'))
    )
    .sort();
  assert.deepEqual(workflows, WORKFLOW_GATES.map(gate => gate.workflow).sort());
  for (const gate of WORKFLOW_GATES) {
    const source = readFileSync(new URL(gate.workflow, directory), 'utf8');
    const section = source
      .split(/^  pull_request:\r?$/m)[1]
      .split(/^(?:  \w|[a-z])/m)[0];
    assert.doesNotMatch(section, /paths/, gate.workflow + ' gained a path filter');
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
