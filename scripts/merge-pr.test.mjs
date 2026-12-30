import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { test } from 'node:test';

import { parse } from 'yaml';

import {
  assertReady,
  GH_API_TIMEOUT_MS,
  ghApi,
  ghApiArgs,
  HELD_RELEASES,
  matchesWorkflowPath,
  requiredWorkflowChecks,
  parseArgs,
  REPOSITORY,
  reviewThreads,
  runGuard,
  TARGETS,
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
      head: { sha: head, ref: 'fix/something' },
      labels: [],
      base: { sha: base, ref: 'main', repo: { full_name: REPOSITORY } },
      mergeable: true,
      mergeable_state: 'clean',
      changed_files: 1,
    },
    files: [{ filename: 'Services/GsScrobblingService.cs' }],
    checks: WORKFLOW_GATES.filter(gate => gate.paths === null).flatMap(gate =>
      gate.checks.map(name => check(name))
    ),
    statuses: [{ id: 9001, context: 'Vercel', state: 'success' }],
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

const reviewConnection = (
  field,
  nodes,
  { total = nodes.length, next = null, decision = null, pageHead = head } = {}
) => ({
  data: {
    repository: {
      pullRequest: {
        headRefOid: pageHead,
        reviewDecision: decision,
        [field]: {
          totalCount: total,
          pageInfo: { hasNextPage: next !== null, endCursor: next },
          nodes,
        },
      },
    },
  },
});

const threadPage = (nodes, options) =>
  reviewConnection('reviewThreads', nodes, options);
const writerPage = (nodes, options) =>
  reviewConnection('latestOpinionatedReviews', nodes, options);


function fixture(
  states = [green()],
  response = { merged: true, sha: '3'.repeat(40) }
) {
  let index = -1;
  const writes = [];
  const api = async (endpoint, options) => {
    if (endpoint === 'graphql') {
      const state = states[Math.min(Math.max(index, 0), states.length - 1)];
      if (state.rest) throw new Error('GraphQL unavailable');
      const cursor = options.body.variables.after ?? 'first';
      if (options.body.query.includes('latestOpinionatedReviews(')) {
        assert.match(options.body.query, /writersOnly: true/);
        return state.writerPages
          ? state.writerPages[cursor]
          : writerPage([], { pageHead: state.pull.head.sha });
      }
      return state.threadPages
        ? state.threadPages[cursor]
        : threadPage(state.threads, { pageHead: state.pull.head.sha });
    }
    if (options?.method === 'PUT') {
      writes.push({ endpoint, ...options });
      return response;
    }
    const landed = /\/compare\/([0-9a-f]{40})\.\.\.(?:main|playnite11)$/.exec(endpoint);
    if (landed) {
      const final = states[Math.min(index, states.length - 1)];
      if (final.onMain instanceof Error) throw final.onMain;
      return [
        final.onMain ?? {
          status: 'ahead',
          behind_by: 0,
          base_commit: { sha: landed[1] },
        },
      ];
    }
    const merged = /\/commits\/([0-9a-f]{40})$/.exec(endpoint);
    if (merged) {
      const final = states[Math.min(index, states.length - 1)];
      if (final.mergeCommit instanceof Error) throw final.mergeCommit;
      return [
        final.mergeCommit ?? {
          sha: merged[1],
          parents: [{ sha: final.pull.base.sha }, { sha: final.pull.head.sha }],
        },
      ];
    }
    if (endpoint.endsWith('/pulls/273')) {
      index++;
      return [states[Math.min(index, states.length - 1)].pull];
    }
    const state = states[Math.min(index, states.length - 1)];
    // Only the PR's own target answers, so reading another branch fails.
    if (endpoint.endsWith('/branches/' + state.pull.base.ref))
      return [
        { name: state.pull.base.ref, commit: { sha: state.pull.base.sha } },
      ];
    if (endpoint.includes('/compare/')) {
      const comparison = {
        status: 'ahead',
        behind_by: 0,
        base_commit: { sha: state.pull.base.sha },
        merge_base_commit: { sha: state.pull.base.sha },
      };
      return [comparison];
    }
    if (endpoint.endsWith('/pulls/273/ccr/review_threads')) {
      if (state.rest.threads instanceof Error) throw state.rest.threads;
      if (typeof state.rest.threads === 'function') return state.rest.threads();
      return state.rest.threads;
    }
    if (endpoint.endsWith('/pulls/273/reviews?per_page=100'))
      return state.rest.reviews;
    const permission = /\/collaborators\/([^/]+)\/permission$/.exec(endpoint);
    if (permission) {
      const login = decodeURIComponent(permission[1]);
      const value = state.rest.permissions?.[login];
      if (value === undefined || value instanceof Error)
        throw value ?? new Error('No permission for ' + login);
      return value;
    }
    if (endpoint.endsWith('/pulls/273/comments?per_page=100'))
      return state.rest.comments;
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

test('a stalled gh api call is bounded and fails the request', () => {
  let options;
  const timedOut = (command, args, given) => {
    options = given;
    throw Object.assign(new Error('spawnSync gh ETIMEDOUT'), {
      code: 'ETIMEDOUT',
    });
  };
  assert.throws(
    () => ghApi('repos/' + REPOSITORY + '/pulls/1', {}, timedOut),
    /GitHub API request timed out: repos\/.*\/pulls\/1/
  );
  assert.ok(Number.isFinite(GH_API_TIMEOUT_MS) && GH_API_TIMEOUT_MS > 0);
  assert.equal(options.timeout, GH_API_TIMEOUT_MS);
  assert.equal(options.killSignal, 'SIGKILL');
  assert.throws(
    () =>
      ghApi('repos/' + REPOSITORY + '/pulls/1', {}, () => {
        throw new Error('exit 1');
      }),
    /GitHub API request failed: /
  );
  assert.deepEqual(
    ghApi('repos/' + REPOSITORY + '/pulls/1', {}, () => '{"number":1}'),
    { number: 1 }
  );
});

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
    ['--pr', '273', '--expected-head', head, '--require-cross-model'],
  ])
    assert.throws(() => parseArgs(args));
});

function greenPlaynite11() {
  const state = green();
  state.pull.base.ref = 'playnite11';
  state.checks = [check('build')];
  return state;
}

test('a playnite11 PR needs its own checks and merges into playnite11', async () => {
  const { api, writes } = fixture([greenPlaynite11()]);
  const read = [];
  const result = await runGuard({
    api: (endpoint, options) => {
      read.push(endpoint);
      return api(endpoint, options);
    },
    number: '273',
    expectedHead: head,
    merge: true,
  });
  assert.equal(result.merged, true);
  assert.equal(result.target, 'playnite11');
  assert.deepEqual(result.required, ['build']);
  assert.equal(writes.length, 1);
  assert.ok(read.some(row => row.endsWith('...playnite11')));
  assert.ok(!read.some(row => /\bmain$/.test(row)));

  for (const checks of [[], [check('build', { conclusion: 'failure' })]]) {
    const state = { ...greenPlaynite11(), checks };
    assert.throws(() => assertReady(state, head), /not successful: build/);
  }
});

test('a release from playnite11 is on hold, and one from main is not', async () => {
  assert.deepEqual([...HELD_RELEASES], ['playnite11']);
  const release = 'release-please--branches--x--components--GsPlugin';
  for (const mutate of [
    pull => (pull.head.ref = release),
    pull => (pull.labels = [{ name: 'autorelease: pending' }]),
    // Without this evidence it could be a release.
    pull => delete pull.head.ref,
    pull => delete pull.labels,
  ]) {
    const held = greenPlaynite11();
    mutate(held.pull);
    const { api, writes } = fixture([held]);
    await assert.rejects(
      runGuard({ api, number: '273', expectedHead: head, merge: true }),
      /Releases from playnite11 are on hold/
    );
    assert.equal(writes.length, 0);

    const state = green();
    mutate(state.pull);
    assert.equal(assertReady(state, head).target, 'main');
  }
  const other = greenPlaynite11();
  other.pull.labels = [{ name: 'bug' }];
  assert.equal(assertReady(other, head).target, 'playnite11');
});

test('the checks of playnite11 are not enough for main', () => {
  const state = { ...green(), checks: [check('build')] };
  assert.throws(() => assertReady(state, head), /Analyze \(csharp\)/);
  assert.equal(TARGETS.get('main'), WORKFLOW_GATES);
});

test('any other target is refused before a merge request', async () => {
  for (const ref of ['release/11', 'constructor', undefined]) {
    const state = green();
    state.pull.base.ref = ref;
    assert.throws(() => assertReady(state, head), /PR must target/);
    const { api, writes } = fixture([state]);
    await assert.rejects(
      runGuard({ api, number: '273', expectedHead: head, merge: true }),
      /PR must target .*:main or :playnite11/
    );
    assert.equal(writes.length, 0);
  }
});

test('a target that changes during the check never reaches the merge API', async () => {
  // Both branches at the same commit, so that only the name differs.
  const all = greenPlaynite11();
  all.checks = green().checks;
  for (const states of [
    [all, green()],
    [all, all, green()],
  ]) {
    const { api, writes } = fixture(states);
    await assert.rejects(
      runGuard({ api, number: '273', expectedHead: head, merge: true }),
      /Base changed|base or state changed/
    );
    assert.equal(writes.length, 0);
  }
});

test('playnite11 moving after the final preflight refuses the merge', async () => {
  const { api, writes } = fixture([greenPlaynite11()]);
  let reads = 0;
  await assert.rejects(
    runGuard({
      api: async (endpoint, options) =>
        endpoint.endsWith('/branches/playnite11') && ++reads === 3
          ? [{ name: 'playnite11', commit: { sha: '5'.repeat(40) } }]
          : api(endpoint, options),
      number: '273',
      expectedHead: head,
      merge: true,
    }),
    /playnite11 moved after the final merge preflight/
  );
  assert.equal(writes.length, 0);
});

test('a red CodeQL analysis never reaches the merge API', async () => {
  const state = green();
  state.checks.find(row => row.name === 'Analyze (csharp)').conclusion =
    'failure';
  const { api, writes } = fixture([state]);
  await assert.rejects(
    runGuard({ api, number: '273', expectedHead: head, merge: true }),
    /Analyze \(csharp\)/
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

test('a blocked Vercel preview does not block; any other Vercel failure does', () => {
  const blocked = green();
  Object.assign(blocked.statuses[0], {
    state: 'failure',
    description: 'Deployment was blocked',
  });
  assert.doesNotThrow(() => assertReady(blocked, head));
  // GitHub reports this PR as unstable, not clean.
  blocked.pull.mergeable_state = 'unstable';
  assert.doesNotThrow(() => assertReady(blocked, head));
  // Without the blocked preview, unstable still refuses, as does blocked.
  const unstable = green();
  unstable.pull.mergeable_state = 'unstable';
  assert.throws(() => assertReady(unstable, head), /merge state/);
  blocked.pull.mergeable_state = 'blocked';
  assert.throws(() => assertReady(blocked, head), /merge state/);

  for (const change of [
    { description: 'Deployment has failed' },
    { description: 'Deployment was blocked ' },
    { description: undefined },
    { state: 'error' },
    { state: 'pending' },
    { context: 'Vercel Preview' },
    { context: 'vercel' },
  ]) {
    const state = green();
    Object.assign(
      state.statuses[0],
      { state: 'failure', description: 'Deployment was blocked' },
      change
    );
    assert.throws(
      () => assertReady(state, head),
      /Commit status/,
      JSON.stringify(change)
    );
  }

  // The exception covers that one status only: a red check still refuses.
  const other = green();
  Object.assign(other.statuses[0], {
    state: 'failure',
    description: 'Deployment was blocked',
  });
  other.statuses.push({ id: 9002, context: 'Other', state: 'failure' });
  assert.throws(() => assertReady(other, head), /Commit status/);
});

test('every reported legacy commit status must succeed', () => {
  for (const value of ['failure', 'error', 'pending', null, 'unknown']) {
    const state = green();
    state.statuses[0].state = value;
    assert.throws(() => assertReady(state, head), /Commit status/);
  }
});

test('docs still require every successful gate', () => {
  const docs = green();
  docs.files = [{ filename: 'README.md' }, { filename: 'docs/guide.md' }];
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
  assert.equal(
    matchesWorkflowPath('apps/android/.gitignore', 'apps/android/**'),
    true
  );
  assert.equal(
    matchesWorkflowPath('apps/android/.hidden/config', 'apps/android/**'),
    true
  );
  assert.equal(
    matchesWorkflowPath(
      'packages/translations/locales/en/overwolf.json',
      'packages/translations/locales/*/overwolf.json'
    ),
    true
  );
  assert.equal(
    matchesWorkflowPath(
      'packages/translations/locales/en/other/overwolf.json',
      'packages/translations/locales/*/overwolf.json'
    ),
    false
  );
  assert.equal(
    matchesWorkflowPath(
      'apps/android/buildXgradle',
      'apps/android/build.gradle'
    ),
    false
  );
  assert.equal(matchesWorkflowPath('file.json', '**/*.json'), true);
  assert.equal(matchesWorkflowPath('.hidden/file.json', '**/*.json'), true);
  assert.throws(() => matchesWorkflowPath('file', '!file'), /Unsupported/);
  // Git allows a line feed in a filename; ** and * must still match it.
  assert.equal(
    matchesWorkflowPath('apps/android/a\nb.kt', 'apps/android/**'),
    true
  );
  assert.equal(matchesWorkflowPath('x/a\nb/file.json', '**/*.json'), true);
  assert.equal(
    matchesWorkflowPath(
      'packages/translations/locales/e\nn/overwolf.json',
      'packages/translations/locales/*/overwolf.json'
    ),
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
      withFiles(() => ({ filename: 'Services/GsAccountService.cs' })),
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

test('main moving after the final preflight refuses before the merge request', async () => {
  const good = fixture([green()]);
  let mainReads = 0;
  const api = async (endpoint, options) => {
    if (endpoint.endsWith('/branches/main') && ++mainReads === 3)
      return [{ name: 'main', commit: { sha: '5'.repeat(40) } }];
    return good.api(endpoint, options);
  };
  await assert.rejects(
    runGuard({ api, number: '273', expectedHead: head, merge: true }),
    /main moved after the final merge preflight/
  );
  assert.equal(mainReads, 3);
  assert.equal(good.writes.length, 0);
  // Unmoved, the same flow reads main three times and merges.
  const unmoved = fixture([green()]);
  assert.equal(
    (
      await runGuard({
        api: unmoved.api,
        number: '273',
        expectedHead: head,
        merge: true,
      })
    ).merged,
    true
  );
});

test('a PR retargeted or pushed after the final preflight is not merged', async () => {
  for (const change of [
    pull => {
      pull.base = { ...pull.base, ref: 'release' };
    },
    pull => {
      pull.base = { ...pull.base, repo: { full_name: 'other/repo' } };
    },
    pull => {
      pull.head = { ...pull.head, sha: '6'.repeat(40) };
    },
    pull => {
      pull.state = 'closed';
    },
    pull => {
      pull.draft = true;
    },
    pull => {
      pull.auto_merge = { merge_method: 'merge' };
    },
    pull => {
      delete pull.auto_merge;
    },
  ]) {
    const good = fixture([green()]);
    let pullReads = 0;
    const api = async (endpoint, options) => {
      const response = await good.api(endpoint, options);
      if (endpoint.endsWith('/pulls/273') && ++pullReads === 3) {
        const pull = structuredClone(response[0]);
        change(pull);
        return [pull];
      }
      return response;
    };
    await assert.rejects(
      runGuard({ api, number: '273', expectedHead: head, merge: true }),
      /PR head, base or state changed after the final merge preflight/
    );
    assert.equal(good.writes.length, 0);
  }
});

test('a merge that did not land on the checked main is reported loudly', async () => {
  const state = green();
  for (const [mergeCommit, detail] of [
    [
      {
        sha: '3'.repeat(40),
        parents: [{ sha: '7'.repeat(40) }, { sha: head }],
      },
      /found parents 7{40}, 1{40}/,
    ],
    [new Error('unavailable'), /could not be read/],
  ]) {
    const { api, writes } = fixture([{ ...state, mergeCommit }]);
    await assert.rejects(
      runGuard({ api, number: '273', expectedHead: head, merge: true }),
      error =>
        /^MERGED, BUT NOT AS CHECKED: merge commit 3{40}/.test(error.message) &&
        detail.test(error.message)
    );
    assert.equal(writes.length, 1);
  }
  // A merge commit on the checked main and the reviewed head passes.
  const { api } = fixture([green()]);
  assert.equal(
    (await runGuard({ api, number: '273', expectedHead: head, merge: true }))
      .sha,
    '3'.repeat(40)
  );
});

test('a thread reopened while later pages are read refuses the merge', async () => {
  const first = thread({ isResolved: true });
  const second = thread({ isResolved: true });
  const pagesFor = firstResolved => ({
    first: threadPage([{ ...first, isResolved: firstResolved }], {
      total: 2,
      next: 'c1',
    }),
    c1: threadPage([second], { total: 2 }),
  });
  for (const [reopen, merges] of [
    [false, true],
    [true, false],
  ]) {
    const state = green();
    state.threadPages = pagesFor(true);
    const good = fixture([state]);
    let firstPages = 0;
    const api = async (endpoint, options) => {
      if (
        endpoint === 'graphql' &&
        options.body.query.includes('reviewThreads(') &&
        options.body.variables.after === null &&
        ++firstPages === 2 &&
        reopen
      )
        return pagesFor(false).first;
      return good.api(endpoint, options);
    };
    const merge = runGuard({
      api,
      number: '273',
      expectedHead: head,
      merge: true,
    });
    if (merges) assert.equal((await merge).merged, true);
    else
      await assert.rejects(
        merge,
        /Review threads changed while their pages were read/
      );
    assert.equal(good.writes.length, merges ? 1 : 0);
  }
});

test('a lost merge response is resolved from the PR, or reported as unknown', async () => {
  const mergedSha = '3'.repeat(40);
  for (const [after, outcome] of [
    // GitHub merged before the response was lost: the merge is verified.
    [{ merged: true, merge_commit_sha: mergedSha, state: 'closed' }, 'merged'],
    // Still open and unmerged: GitHub may yet merge it, so the outcome is
    // unknown rather than a plain failure.
    [
      { merged: false, state: 'open' },
      /MERGE OUTCOME UNKNOWN: .*still reports the PR as open and not merged.*Check PR 273/,
    ],
    // The PR cannot be read either: unknown.
    [new Error('offline'), /MERGE OUTCOME UNKNOWN: .*Check PR 273/],
  ]) {
    const good = fixture([green()]);
    let putDone = false;
    const api = async (endpoint, options) => {
      if (options?.method === 'PUT') {
        await good.api(endpoint, options);
        putDone = true;
        throw new Error('connection reset');
      }
      if (putDone && endpoint.endsWith('/pulls/273')) {
        if (after instanceof Error) throw after;
        const [pull] = await good.api(endpoint, options);
        return [{ ...pull, ...after }];
      }
      return good.api(endpoint, options);
    };
    const merge = runGuard({
      api,
      number: '273',
      expectedHead: head,
      merge: true,
    });
    if (outcome === 'merged') assert.equal((await merge).sha, mergedSha);
    else await assert.rejects(merge, outcome);
  }
});

test('a merge commit that main does not contain is reported loudly', async () => {
  for (const [onMain, detail] of [
    [
      {
        status: 'diverged',
        behind_by: 1,
        base_commit: { sha: '3'.repeat(40) },
      },
      /main does not contain the merge commit/,
    ],
    [
      {
        status: 'identical',
        behind_by: 0,
        base_commit: { sha: '8'.repeat(40) },
      },
      /main does not contain the merge commit/,
    ],
    [new Error('unavailable'), /could not confirm that main contains/],
  ]) {
    const { api, writes } = fixture([{ ...green(), onMain }]);
    await assert.rejects(
      runGuard({ api, number: '273', expectedHead: head, merge: true }),
      error =>
        error.message.startsWith('MERGED, BUT NOT AS CHECKED') &&
        detail.test(error.message)
    );
    assert.equal(writes.length, 1);
  }
  // main at the merge commit, or ahead of it, passes.
  for (const status of ['identical', 'ahead']) {
    const { api } = fixture([
      {
        ...green(),
        onMain: { status, behind_by: 0, base_commit: { sha: '3'.repeat(40) } },
      },
    ]);
    assert.equal(
      (await runGuard({ api, number: '273', expectedHead: head, merge: true }))
        .merged,
      true
    );
  }
});

test('an unconfirmed merge response is not reported as merged', async () => {
  const { api } = fixture([green()], { merged: false, message: 'Rejected' });
  await assert.rejects(
    runGuard({ api, number: '273', expectedHead: head, merge: true }),
    /did not confirm/
  );
});

// The failsafe schema keeps every scalar as text, so `on` stays a key and a
// matrix value such as 3.10 keeps its digits.
const parseWorkflowYaml = (source, name = 'workflow') => {
  try {
    return parse(source, { schema: 'failsafe' });
  } catch (error) {
    throw new Error(name + ': cannot read the YAML', { cause: error });
  }
};

const isMap = value =>
  value !== null && typeof value === 'object' && !Array.isArray(value);

// The events under a workflow's top-level `on` key, each with its
// configuration (null for the scalar and list forms, which have none).
function workflowTriggers(source, name = 'workflow') {
  const document = parseWorkflowYaml(source, name);
  if (!isMap(document) || !Object.hasOwn(document, 'on'))
    throw new Error(name + ': no top-level on key');
  const word = value => {
    if (typeof value !== 'string' || !/^[a-z_]+$/.test(value))
      throw new Error(name + ': cannot read on value ' + JSON.stringify(value));
    return value;
  };
  const on = document.on;
  if (typeof on === 'string') return new Map([[word(on), null]]);
  if (Array.isArray(on) && on.length)
    return new Map(on.map(event => [word(event), null]));
  if (isMap(on))
    return new Map(
      Object.entries(on).map(([event, config]) => [word(event), config])
    );
  throw new Error(name + ': cannot read on value ' + JSON.stringify(on));
}

function workflowEvents(source, name = 'workflow') {
  return [...workflowTriggers(source, name).keys()];
}

const PR_EVENTS = new Set(['pull_request', 'pull_request_target']);

// One trigger's filters, each a list of strings. A trigger without
// configuration has none; any other shape throws.
function triggerConfig(config, event = 'trigger', name = 'workflow') {
  // The loader keeps every scalar as text, so an empty value is ''.
  if ([null, '', '~', 'null'].includes(config)) return {};
  if (!isMap(config))
    throw new Error(name + ': cannot read the ' + event + ' trigger');
  for (const [key, value] of Object.entries(config))
    if (!Array.isArray(value) || !value.every(item => typeof item === 'string'))
      throw new Error(
        name + ': cannot read the ' + key + ' filter of ' + event
      );
  return config;
}

// GitHub's activity types for pull_request when `types` is omitted. Without
// synchronize a push to the PR gets no run; without opened or reopened the
// head has none either. The guard then refuses for a missing check.
const DEFAULT_PR_TYPES = ['opened', 'synchronize', 'reopened'];

// What would keep a gate's pull_request trigger from reporting its checks on
// every head of a PR that targets main, or from matching the gate's paths.
function prTriggerProblems(config, gatePaths) {
  const problems = [];
  // GitHub applies branch patterns in order: a later `!pattern` excludes a
  // branch an earlier pattern included, and a later pattern can include it
  // again. branches-ignore takes no `!` patterns and cannot be combined
  // with branches.
  const included = patterns => {
    let result = false;
    for (const pattern of patterns) {
      const negated = pattern.startsWith('!');
      if (matchesWorkflowPath('main', negated ? pattern.slice(1) : pattern))
        result = !negated;
    }
    return result;
  };
  if (config.branches && config['branches-ignore'])
    problems.push('branches and branches-ignore together');
  if (config.branches && !included(config.branches))
    problems.push('branches excludes main');
  if (config['branches-ignore']?.some(pattern => pattern.startsWith('!')))
    problems.push('branches-ignore cannot use !');
  else if (
    config['branches-ignore']?.some(pattern =>
      matchesWorkflowPath('main', pattern)
    )
  )
    problems.push('branches-ignore covers main');
  const missing = config.types
    ? DEFAULT_PR_TYPES.filter(type => !config.types.includes(type))
    : [];
  if (missing.length) problems.push('types omits ' + missing.join(', '));
  if (config['paths-ignore']) problems.push('paths-ignore skips runs');
  // The guard reads only literal paths, * and **: a workflow pattern it
  // cannot read (such as `!docs/**`) is refused before the lists compare.
  const unsupported = [...(config.paths ?? []), ...(gatePaths ?? [])].filter(
    pattern => {
      try {
        matchesWorkflowPath('', pattern);
        return false;
      } catch {
        return true;
      }
    }
  );
  if (unsupported.length)
    problems.push('unsupported path patterns: ' + unsupported.join(', '));
  if (JSON.stringify(config.paths ?? null) !== JSON.stringify(gatePaths))
    problems.push('paths differ from the gate');
  return problems;
}

const MATRIX_REFERENCE = /\$\{\{\s*matrix\.([A-Za-z_][\w-]*)\s*\}\}/g;

// The check names one job reports: its `name`, or its id when it has none,
// as GitHub names the check. A matrix job reports one check per combination
// of its own matrix: the name with its `matrix.*` references filled in, or
// the name followed by the combination's values. A name or matrix the test
// cannot expand throws instead of dropping the job.
function jobCheckNames(id, job, name) {
  if (!isMap(job)) throw new Error(name + ': cannot read job ' + id);
  if (job.name !== undefined && typeof job.name !== 'string')
    throw new Error(name + ': cannot read the name of job ' + id);
  const title = job.name ?? id;
  const references = [...title.matchAll(MATRIX_REFERENCE)].map(
    match => match[1]
  );
  const cannotExpand = () =>
    new Error(name + ': cannot expand the checks of job ' + id);
  if (title.replace(MATRIX_REFERENCE, '').includes('${{')) throw cannotExpand();
  const matrix = isMap(job.strategy) ? job.strategy.matrix : undefined;
  if (matrix === undefined) {
    if (references.length) throw cannotExpand();
    return [title];
  }
  const combinations = matrixCombinations(matrix);
  if (
    !combinations ||
    combinations.some(combination =>
      references.some(key => !Object.hasOwn(combination, key))
    )
  )
    throw cannotExpand();
  return combinations.map(combination =>
    references.length
      ? title.replace(MATRIX_REFERENCE, (_, key) => combination[key])
      : title + ' (' + Object.values(combination).join(', ') + ')'
  );
}

// The job combinations GitHub builds from a matrix, or null when a value
// cannot be resolved (a computed matrix, or a value that is not a scalar).
// Axes form a cartesian product; `exclude` drops each combination matching
// all of an entry's values; each `include` entry extends every combination
// whose original axis values it does not overwrite, or else becomes a
// combination of its own (so an include-only matrix has one per entry).
function matrixCombinations(matrix) {
  if (!isMap(matrix)) return null;
  const scalar = value => typeof value === 'string';
  const entries = key => {
    if (!Object.hasOwn(matrix, key)) return [];
    const list = matrix[key];
    return Array.isArray(list) &&
      list.every(
        entry =>
          isMap(entry) &&
          Object.keys(entry).length &&
          Object.values(entry).every(scalar)
      )
      ? list
      : null;
  };
  const include = entries('include');
  const exclude = entries('exclude');
  const axes = Object.keys(matrix).filter(
    key => key !== 'include' && key !== 'exclude'
  );
  if (
    !include ||
    !exclude ||
    axes.some(
      key =>
        !Array.isArray(matrix[key]) ||
        !matrix[key].length ||
        !matrix[key].every(scalar)
    )
  )
    return null;
  let base = [];
  if (axes.length) {
    base = [{}];
    for (const key of axes)
      base = base.flatMap(combination =>
        matrix[key].map(value => ({ ...combination, [key]: value }))
      );
    base = base.filter(
      combination =>
        !exclude.some(entry =>
          Object.entries(entry).every(
            ([key, value]) => combination[key] === value
          )
        )
    );
  }
  // Include entries match only the original combinations; an entry that
  // fits none becomes a job of its own, which later entries never extend.
  const standalone = [];
  const combinations = base.map(original => ({
    original,
    values: { ...original },
  }));
  for (const entry of include) {
    const matches = combinations.filter(({ original }) =>
      Object.entries(entry).every(
        ([key, value]) =>
          !Object.hasOwn(original, key) || original[key] === value
      )
    );
    if (matches.length)
      for (const match of matches)
        for (const [key, value] of Object.entries(entry))
          match.values[key] = value;
    else standalone.push({ ...entry });
  }
  const all = [...combinations.map(({ values }) => values), ...standalone];
  return all.length ? all : null;
}

// The check names of all of a workflow's jobs.
function workflowJobChecks(source, name = 'workflow') {
  const document = parseWorkflowYaml(source, name);
  const jobs = isMap(document) ? document.jobs : undefined;
  if (!isMap(jobs) || !Object.keys(jobs).length)
    throw new Error(name + ': no jobs');
  return Object.entries(jobs).flatMap(([id, job]) =>
    jobCheckNames(id, job, name)
  );
}

test('every checked-in workflow parses', () => {
  const directory = new URL('../.github/workflows/', import.meta.url);
  for (const name of readdirSync(directory).filter(file =>
    /\.ya?ml$/.test(file)
  )) {
    const document = parseWorkflowYaml(
      readFileSync(new URL(name, directory), 'utf8'),
      name
    );
    assert.ok(isMap(document) && isMap(document.jobs), name);
  }
});

test('include entries expand a matrix as GitHub does', () => {
  const checks = body =>
    workflowJobChecks('on: pull_request\njobs:\n  test:\n' + body);
  // Include only: one job per entry, named from the template or by default.
  assert.deepEqual(
    checks(
      '    name: Test (${{ matrix.suite }} on ${{ matrix.os }})\n    strategy:\n      matrix:\n        include:\n          - suite: unit\n            os: linux\n          - suite: e2e\n            os: windows\n'
    ),
    ['Test (unit on linux)', 'Test (e2e on windows)']
  );
  assert.deepEqual(
    checks(
      '    strategy:\n      matrix:\n        include:\n          - os: linux\n            node: "24"\n          - os: mac\n            node: "26"\n'
    ),
    ['test (linux, 24)', 'test (mac, 26)']
  );
  // An entry extends the combinations it does not overwrite, an entry that
  // matches none adds one, and exclude drops matching combinations.
  assert.deepEqual(
    checks(
      '    name: ${{ matrix.os }}-${{ matrix.node }}${{ matrix.extra }}\n    strategy:\n      matrix:\n        os: [linux, mac]\n        node: ["24", "26"]\n        exclude:\n          - os: mac\n            node: "24"\n        include:\n          - extra: ""\n          - os: linux\n            extra: "-x"\n          - os: bsd\n            node: "26"\n            extra: ""\n'
    ),
    ['linux-24-x', 'linux-26-x', 'mac-26', 'bsd-26']
  );
});

test('include entries match only the original matrix combinations', () => {
  const checks = body =>
    workflowJobChecks('on: pull_request\njobs:\n  test:\n' + body);
  // Two banana jobs: the second entry does not extend the first's row.
  assert.deepEqual(
    checks(
      '    strategy:\n      matrix:\n        fruit: [apple]\n        include:\n          - fruit: banana\n          - fruit: banana\n            animal: cat\n'
    ),
    ['test (apple)', 'test (banana)', 'test (banana, cat)']
  );
  // Include-only entries with disjoint keys are two jobs.
  assert.deepEqual(
    checks(
      '    strategy:\n      matrix:\n        include:\n          - os: linux\n          - node: "24"\n'
    ),
    ['test (linux)', 'test (24)']
  );
});

test('job discovery counts every job key, quoted or unnamed', () => {
  assert.deepEqual(
    workflowJobChecks(
      'on: pull_request\njobs:\n  # note\n  build:\n    name: Build & Test\n    steps:\n      - name: step\n        run: |\n          echo "a: b" # not a comment\n  "validate-metadata":\n    runs-on: x\n  \'lint\':\n    name: "Lint"\n'
    ),
    ['Build & Test', 'validate-metadata', 'Lint']
  );
  // A trailing comment is not part of the name; a quoted ` #` is.
  assert.deepEqual(
    workflowJobChecks(
      'on: pull_request\njobs:\n  e2e:\n    name: Playwright E2E # note\n  odd:\n    name: "Tag #1 check" # note\n'
    ),
    ['Playwright E2E', 'Tag #1 check']
  );
  assert.throws(() => workflowJobChecks('jobs:\n  ? odd\n'), /cannot read/);
  assert.throws(() => workflowJobChecks('jobs: {}\n'), /no jobs/);
});

test('matrix job names expand from the job matrix, or the test fails', () => {
  const jobs = body => 'on: pull_request\njobs:\n' + body;
  assert.deepEqual(
    workflowJobChecks(
      jobs(
        '  test:\n    name: Test (${{ matrix.language }})\n    strategy:\n      matrix: {language: [csharp]}\n  build:\n    strategy:\n      matrix:\n        os: [linux, windows]\n        node: ["24"]\n'
      )
    ),
    ['Test (csharp)', 'build (linux, 24)', 'build (windows, 24)']
  );
  for (const body of [
    // A reference without a matrix, to another key, or to a computed matrix.
    '  test:\n    name: Test (${{ matrix.language }})\n',
    '  test:\n    name: T ${{ matrix.os }}\n    strategy:\n      matrix:\n        language: [csharp]\n',
    '  test:\n    name: T ${{ matrix.os }}\n    strategy:\n      matrix: ${{ fromJSON(needs.a.outputs.m) }}\n',
    // A value that is not a scalar, and a name key no combination has.
    '  test:\n    strategy:\n      matrix:\n        include:\n          - os: [linux]\n',
    '  test:\n    name: T ${{ matrix.arch }}\n    strategy:\n      matrix:\n        os: [linux, mac]\n        include:\n          - os: linux\n            arch: x64\n',
    '  test:\n    name: ${{ github.ref }}\n',
  ])
    assert.throws(() => workflowJobChecks(jobs(body)), /cannot expand/, body);
});

test('a PR trigger must run for PRs that target main', () => {
  const problems = (source, paths = null) =>
    prTriggerProblems(
      triggerConfig(workflowTriggers(source).get('pull_request')),
      paths
    );
  for (const [source, runs] of [
    ['on:\n  pull_request:\n', true],
    ['on:\n  pull_request:\n    branches: [main, master]\n', true],
    [
      "on:\n  pull_request:\n    branches:\n      - 'release/**'\n      - main\n",
      true,
    ],
    ['on:\n  pull_request:\n    branches: ["**"]\n', true],
    ['on:\n  pull_request:\n    branches: [master]\n', false],
    ['on:\n  pull_request:\n    branches:\n      - master\n', false],
    ['on:\n  pull_request:\n    branches-ignore: [main]\n', false],
    ['on:\n  pull_request:\n    branches-ignore: [release/**]\n', true],
    ['on: { pull_request: { branches: [master] } }\n', false],
  ])
    assert.equal(problems(source).length === 0, runs, source);
  assert.throws(
    () =>
      triggerConfig(
        workflowTriggers('on:\n  pull_request:\n    branches: main\n').get(
          'pull_request'
        )
      ),
    /cannot read the branches filter/
  );
});

test('branch patterns apply in order, exclusions included', () => {
  const problems = branches =>
    prTriggerProblems({ branches }, null).filter(problem =>
      problem.startsWith('branches')
    );
  assert.deepEqual(problems(['main']), []);
  assert.deepEqual(problems(['main', 'master']), []);
  assert.deepEqual(problems(['main', '!main']), ['branches excludes main']);
  assert.deepEqual(problems(['**', '!main']), ['branches excludes main']);
  assert.deepEqual(problems(['**', '!main', 'main']), []);
  assert.deepEqual(problems(['**', '!release/**']), []);
  assert.deepEqual(prTriggerProblems({ 'branches-ignore': ['!main'] }, null), [
    'branches-ignore cannot use !',
  ]);
  assert.deepEqual(
    prTriggerProblems({ branches: ['main'], 'branches-ignore': ['x'] }, null),
    ['branches and branches-ignore together']
  );
});

test('a PR trigger must run on every new PR head', () => {
  const problems = source =>
    prTriggerProblems(
      triggerConfig(workflowTriggers(source).get('pull_request')),
      null
    );
  assert.deepEqual(problems('on:\n  pull_request:\n'), []);
  assert.deepEqual(
    problems(
      'on:\n  pull_request:\n    types: [opened, synchronize, reopened, ready_for_review]\n'
    ),
    []
  );
  assert.deepEqual(problems('on:\n  pull_request:\n    types: [opened]\n'), [
    'types omits synchronize, reopened',
  ]);
  assert.deepEqual(problems('on: { pull_request: { types: [closed] } }\n'), [
    'types omits opened, synchronize, reopened',
  ]);
});

test('comment and blank lines inside a block path list do not end it', () => {
  const config = triggerConfig(
    workflowTriggers(
      "on:\n  pull_request:\n    paths: # gate\n      # pages\n      - 'a/**'\n\n      # more\n      - 'b/**' # trailing\n    branches: [main]\n"
    ).get('pull_request')
  );
  assert.deepEqual(config.paths, ['a/**', 'b/**']);
  assert.deepEqual(config.branches, ['main']);
});

test('a path filter reads the same in flow and block list form', () => {
  for (const source of [
    "on:\n  pull_request:\n    paths: [docs/**, 'apps/a/**']\n",
    "on:\n  pull_request:\n    paths:\n      - docs/**\n      - 'apps/a/**'\n",
    "on:\n  pull_request:\n    paths:\n    - docs/**\n    - 'apps/a/**'\n",
    "on: { pull_request: { paths: [docs/**, 'apps/a/**'] } }\n",
    "on: {\n  pull_request: { paths: [docs/**,\n    'apps/a/**'] } }\n",
  ]) {
    const config = triggerConfig(workflowTriggers(source).get('pull_request'));
    assert.deepEqual(config.paths, ['docs/**', 'apps/a/**'], source);
    assert.deepEqual(
      prTriggerProblems(config, ['docs/**', 'apps/a/**']),
      [],
      source
    );
    assert.deepEqual(prTriggerProblems(config, null), [
      'paths differ from the gate',
    ]);
  }
  const ignored = triggerConfig(
    workflowTriggers('on:\n  pull_request:\n    paths-ignore: [a]\n').get(
      'pull_request'
    )
  );
  assert.deepEqual(prTriggerProblems(ignored, null), [
    'paths-ignore skips runs',
  ]);
});

test('PR trigger sections cover inline, flow and block forms', () => {
  // Scalar and list forms name the event with no configuration: an
  // unfiltered gate passes and a path-gated one does not.
  for (const source of [
    'on: pull_request\n',
    'on: [push, pull_request]\n',
    'on:\n  - push\n  - pull_request\n',
    'on: { pull_request: {}, push: { paths: [docs/**] } }\n',
    'on:\n  pull_request: {}\n',
  ]) {
    const config = triggerConfig(workflowTriggers(source).get('pull_request'));
    assert.deepEqual(prTriggerProblems(config, null), [], source);
    assert.deepEqual(prTriggerProblems(config, ['a/**']), [
      'paths differ from the gate',
    ]);
  }
  // Another event's filter is never read as the PR event's.
  const triggers = workflowTriggers(
    'on: { push: { branches: [main, master] }, pull_request: { branches: [main, master] } }\n'
  );
  assert.deepEqual(triggers.get('push'), { branches: ['main', 'master'] });
  assert.deepEqual(triggers.get('pull_request'), {
    branches: ['main', 'master'],
  });
  assert.deepEqual(
    workflowTriggers(
      'on:\n  push:\n    paths: [a]\n  pull_request_target:\n    paths-ignore: [b]\njobs: {}\n'
    ).get('pull_request_target'),
    { 'paths-ignore': ['b'] }
  );
  // A comment indented differently, and a quoted key, are still read.
  assert.deepEqual(
    workflowTriggers(
      'on:\n # comment\n  pull_request:\n    "paths": [app/**]\n'
    ).get('pull_request'),
    { paths: ['app/**'] }
  );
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
    // Commas inside nested values or quotes do not split events.
    [
      'on: { push: { branches: [main, master] }, pull_request: { branches: [main, master] } }\n',
      ['push', 'pull_request'],
    ],
    [
      "on: { pull_request: { paths: ['a,b'] }, push: {} }\n",
      ['pull_request', 'push'],
    ],
    // An apostrophe inside a plain value does not open a quote.
    [
      "on: {push: {branches: [o'hare]}, pull_request: {}}\n",
      ['push', 'pull_request'],
    ],
    [
      "on:\n  push:\n    branches: [o'hare]\n  pull_request:\n",
      ['push', 'pull_request'],
    ],
  ])
    assert.deepEqual(workflowEvents(source), events, source);
  for (const source of [
    'name: x\n',
    'on: ${{ x }}\n',
    'on: [push,\n',
    "on: {push: {branches: ['o]}, pull_request: {}}\n",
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
    const jobs = workflowJobChecks(source, gate.workflow);
    assert.deepEqual(
      jobs.sort((a, b) => a.localeCompare(b)),
      [...gate.checks].sort((a, b) => a.localeCompare(b)),
      gate.workflow
    );
    // The pull_request trigger, in any form, must run on every head of a PR
    // to main and carry exactly the gate's path filter.
    const triggers = workflowTriggers(source, gate.workflow);
    assert.ok(
      triggers.has('pull_request'),
      gate.workflow + ' needs a pull_request trigger'
    );
    assert.deepEqual(
      prTriggerProblems(
        triggerConfig(
          triggers.get('pull_request'),
          'pull_request',
          gate.workflow
        ),
        gate.paths
      ),
      [],
      gate.workflow
    );
    // Any other PR trigger with a path filter would leave the guard demanding
    // a check that never ran.
    for (const [event, config] of triggers)
      if (event !== 'pull_request' && PR_EVENTS.has(event)) {
        const filters = triggerConfig(config, event, gate.workflow);
        assert.ok(
          !filters.paths && !filters['paths-ignore'],
          gate.workflow + ': ' + event + ' has a path filter'
        );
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

test('a writer change request without inline threads blocks both preflights', async () => {
  const state = green();
  state.writerPages = {
    first: writerPage([{ id: 'review-1', state: 'APPROVED' }], {
      total: 2,
      next: 'second',
    }),
    second: writerPage([{ id: 'review-2', state: 'CHANGES_REQUESTED' }], {
      total: 2,
    }),
  };
  for (const [states, merge] of [
    [[state], false],
    [[state], true],
    [[green(), state], true],
  ]) {
    const { api, writes } = fixture(states);
    await assert.rejects(
      runGuard({ api, number: '273', expectedHead: head, merge }),
      /reviewer requested changes/i
    );
    assert.equal(writes.length, 0);
  }
});

test('an aggregate change request blocks even without inline threads', async () => {
  const state = green();
  state.threadPages = {
    first: threadPage([], { decision: 'CHANGES_REQUESTED' }),
  };
  const { api, writes } = fixture([state]);
  await assert.rejects(
    runGuard({ api, number: '273', expectedHead: head, merge: true }),
    /reviewer requested changes/i
  );
  assert.equal(writes.length, 0);
});

test('missing or inconsistent review decisions and heads fail closed', async () => {
  for (const [threadPages, message] of [
    [
      { first: threadPage([], { decision: 'UNKNOWN' }) },
      /unknown review decision/,
    ],
    [
      { first: threadPage([], { pageHead: base }) },
      /head changed.*review threads/,
    ],
    [
      {
        first: threadPage([thread({ isResolved: true })], {
          total: 2,
          next: 'second',
        }),
        second: threadPage([thread({ isResolved: true })], {
          total: 2,
          decision: 'APPROVED',
        }),
      },
      /review decision changed/i,
    ],
  ]) {
    const { api, writes } = fixture([{ ...green(), threadPages }]);
    await assert.rejects(
      runGuard({ api, number: '273', expectedHead: head, merge: true }),
      message
    );
    assert.equal(writes.length, 0);
  }
});

test('unavailable, incomplete or mismatched writer reviews fail closed', async () => {
  for (const first of [
    null,
    { ...writerPage([]), errors: [{ message: 'Partial response' }] },
    writerPage([], { total: 1 }),
    writerPage([], { pageHead: base }),
    writerPage([], { decision: 'CHANGES_REQUESTED' }),
  ]) {
    const { api, writes } = fixture([{ ...green(), writerPages: { first } }]);
    await assert.rejects(
      runGuard({ api, number: '273', expectedHead: head, merge: true }),
      /writer reviews|writer review pagination/
    );
    assert.equal(writes.length, 0);
  }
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

// The cloud REST route, as `gh api --paginate --slurp` returns it: one page of
// threads and one page of review comments.
const restThread = (ids, fields = {}) => ({
  resolved: false,
  outdated: false,
  path: 'Services/GsApiClient.cs',
  line: 12,
  comment_ids: ids,
  ...fields,
});
const restComment = (id, login = 'sourcery-ai') => ({ id, user: { login } });
const restState = (threads, comments) => {
  const state = green();
  state.rest = { threads: [threads], comments: [comments], reviews: [[]] };
  return state;
};

test('without GraphQL, an unresolved REST thread refuses with its author', async () => {
  const state = restState(
    [
      restThread([11, 12], { resolved: true, outdated: true, line: null }),
      restThread([13], { path: null, line: null }),
    ],
    [restComment(11), restComment(12, 'farzad'), restComment(13, 'codex')]
  );
  const { api, writes } = fixture([state]);
  await assert.rejects(
    runGuard({ api, number: '273', expectedHead: head, merge: true }),
    /Unresolved review thread \(codex\) at conversation/
  );
  assert.equal(writes.length, 0);
});

test('without GraphQL, complete resolved REST evidence allows the merge', async () => {
  for (const state of [
    restState(
      [
        restThread([11, 12], { resolved: true }),
        restThread([13], { resolved: true }),
      ],
      [restComment(11), restComment(12), restComment(13)]
    ),
    restState([], []),
  ]) {
    const { api, writes } = fixture([state]);
    const result = await runGuard({
      api,
      number: '273',
      expectedHead: head,
      merge: true,
    });
    assert.equal(result.merged, true);
    assert.equal(writes.length, 1);
  }
});

test('REST-only review evidence must rule out change requests across all pages', async () => {
  for (const reviews of [
    [[{ id: 1, state: 'APPROVED' }], [{ id: 2, state: 'CHANGES_REQUESTED' }]],
    [[{ id: 1, state: 'unrecognized' }]],
    [[{ id: 1, state: 'APPROVED' }], [{ id: 1, state: 'APPROVED' }]],
    undefined,
  ]) {
    const state = restState([], []);
    state.rest.reviews = reviews;
    const { api, writes } = fixture([state]);
    await assert.rejects(
      runGuard({ api, number: '273', expectedHead: head, merge: true }),
      /review|changes requested/i
    );
    assert.equal(writes.length, 0);
  }
});

test('a REST change request clears only after a strictly later approval from the same reviewer', async () => {
  const submitted = '2026-12-01T00:00:00Z';
  const later = '2026-12-01T00:01:00Z';
  const user = { id: 8 };
  const request = {
    id: 2,
    state: 'CHANGES_REQUESTED',
    user,
    submitted_at: submitted,
  };
  const approval = { id: 1, state: 'APPROVED', user, submitted_at: later };
  for (const [candidate, passes] of [
    [approval, true],
    [{ ...approval, submitted_at: submitted }, false],
    [{ ...approval, submitted_at: null }, false],
    [{ ...approval, user: { id: 9 } }, false],
    [{ ...approval, state: 'COMMENTED' }, false],
  ]) {
    const state = restState([], []);
    state.rest.reviews = [[candidate], [request]];
    const { api, writes } = fixture([state]);
    const merge = runGuard({
      api,
      number: '273',
      expectedHead: head,
      merge: true,
    });
    if (passes) assert.equal((await merge).merged, true);
    else await assert.rejects(merge, /requested changes/i);
    assert.equal(writes.length, passes ? 1 : 0);
  }
});

test('a REST change request blocks only when its reviewer has write access', async () => {
  const request = {
    id: 2,
    state: 'CHANGES_REQUESTED',
    user: { id: 8, login: 'reader' },
    submitted_at: '2026-12-01T00:00:00Z',
  };
  const permission = (value, id = 8) => [
    { permission: value, user: { id, login: 'reader' } },
  ];
  for (const [permissions, outcome] of [
    // A confirmed nonwriter matches the GraphQL writersOnly scope.
    [{ reader: permission('read') }, 'merges'],
    [{ reader: permission('none') }, 'merges'],
    [{ reader: permission('write') }, /requested changes/i],
    [{ reader: permission('admin') }, /requested changes/i],
    // Unestablished access refuses and says why.
    [{}, /could not confirm whether reader.*write access/i],
    [{ reader: new Error('403') }, /could not confirm whether reader/i],
    [{ reader: permission('read', 9) }, /could not confirm whether reader/i],
    [{ reader: permission('custom') }, /could not confirm whether reader/i],
  ]) {
    const state = restState([], []);
    state.rest.reviews = [[request]];
    state.rest.permissions = permissions;
    const { api, writes } = fixture([state]);
    const merge = runGuard({
      api,
      number: '273',
      expectedHead: head,
      merge: true,
    });
    if (outcome === 'merges') assert.equal((await merge).merged, true);
    else await assert.rejects(merge, outcome);
    assert.equal(writes.length, outcome === 'merges' ? 1 : 0);
  }
  // Without a login the reviewer's access cannot be checked: still blocks.
  const state = restState([], []);
  state.rest.reviews = [[{ ...request, user: { id: 8 } }]];
  state.rest.permissions = { reader: permission('read') };
  const { api, writes } = fixture([state]);
  await assert.rejects(
    runGuard({ api, number: '273', expectedHead: head, merge: true }),
    /requested changes/i
  );
  assert.equal(writes.length, 0);
});

test('incomplete, duplicated, malformed or failed REST thread evidence fails closed', async () => {
  const resolved = ids => restThread(ids, { resolved: true });
  for (const [threads, comments] of [
    // A review comment no listed thread covers: a thread is missing.
    [[resolved([11])], [restComment(11), restComment(12)]],
    // A thread naming a comment the PR does not have.
    [[resolved([11, 99])], [restComment(11)]],
    // One comment claimed by two threads.
    [[resolved([11]), resolved([11])], [restComment(11)]],
    // Duplicate comments in the comment listing.
    [[resolved([11])], [restComment(11), restComment(11)]],
    [[{ comment_ids: [11] }], [restComment(11)]],
    [[resolved([])], []],
    [[resolved(['11'])], [restComment(11)]],
    [[resolved([11])], [{ id: 0 }]],
  ]) {
    const { api, writes } = fixture([restState(threads, comments)]);
    await assert.rejects(
      runGuard({ api, number: '273', expectedHead: head, merge: true }),
      /review threads/i
    );
    assert.equal(writes.length, 0);
  }
  // Valid review evidence, so only the thread evidence can cause the refusal.
  for (const [rest, error] of [
    [
      { threads: new Error('REST unavailable'), comments: [[]] },
      /REST unavailable/,
    ],
    [{ threads: null, comments: [[]] }, /Malformed REST review threads/],
    [{ threads: [[]], comments: [{}] }, /Malformed REST review threads/],
  ]) {
    const state = green();
    state.rest = { ...rest, reviews: [[]] };
    const { api, writes } = fixture([state]);
    await assert.rejects(
      runGuard({ api, number: '273', expectedHead: head, merge: true }),
      error
    );
    assert.equal(writes.length, 0);
  }
});

test('the REST fallback re-reads the PR head when one is expected', async () => {
  const api = async endpoint => {
    if (endpoint === 'graphql') throw new Error('GraphQL unavailable');
    if (endpoint.endsWith('/ccr/review_threads')) return [[]];
    if (endpoint.endsWith('/comments?per_page=100')) return [[]];
    if (endpoint.endsWith('/pulls/273'))
      return [{ head: { sha: '4'.repeat(40) } }];
    throw new Error('Unexpected API endpoint');
  };
  await assert.rejects(
    reviewThreads(api, '273', head),
    /PR head changed while checking review threads/
  );
  assert.deepEqual(await reviewThreads(api, '273'), []);
});

test('GraphQL-only callers and failures after the first page never use REST', async () => {
  let restCalls = 0;
  const failing = async endpoint => {
    if (endpoint === 'graphql') throw new Error('GraphQL unavailable');
    restCalls++;
    return [[]];
  };
  await assert.rejects(
    reviewThreads(failing, '273', head, () => {}),
    /GraphQL unavailable/
  );
  let graphqlCalls = 0;
  const failsLater = async endpoint => {
    if (endpoint !== 'graphql') {
      restCalls++;
      return [[]];
    }
    if (graphqlCalls++ === 0)
      return threadPage([thread({ isResolved: true })], {
        total: 2,
        next: 'c1',
      });
    throw new Error('GraphQL unavailable');
  };
  await assert.rejects(reviewThreads(failsLater, '273'), /GraphQL unavailable/);
  assert.equal(restCalls, 0);
});

test('a REST thread reopened while the comments and head are read prevents mutation', async () => {
  // The first thread response says resolved; the thread is reopened before
  // the comment listing returns, with the same comment ids and head.
  let threadReads = 0;
  const state = restState([], [restComment(11)]);
  state.rest.threads = () => [
    [restThread([11], { resolved: threadReads++ === 0 })],
  ];
  const { api, writes } = fixture([state]);
  await assert.rejects(
    runGuard({ api, number: '273', expectedHead: head, merge: true }),
    /Incomplete or changing review threads/
  );
  assert.equal(writes.length, 0);
  assert.equal(threadReads, 2);
});

// A REST-only api that logs each request's start and end, so a test can
// assert the order of reads rather than just how many there were.
const orderedRestApi = ({ threads, headFor }) => {
  const log = [];
  let threadReads = 0;
  const api = async endpoint => {
    if (endpoint === 'graphql') throw new Error('GraphQL unavailable');
    const name = endpoint.endsWith('/ccr/review_threads')
      ? 'threads'
      : endpoint.endsWith('/comments?per_page=100')
        ? 'comments'
        : endpoint.endsWith('/pulls/273')
          ? 'head'
          : null;
    if (!name) throw new Error('Unexpected API endpoint');
    log.push('start ' + name);
    await new Promise(resolve => setImmediate(resolve));
    log.push('end ' + name);
    if (name === 'threads') return threads(threadReads++);
    if (name === 'comments') return [[restComment(11)]];
    return [{ head: { sha: headFor(threadReads) } }];
  };
  return { api, log };
};

test('the second REST thread read starts after the comments, and the head is read last', async () => {
  const { api, log } = orderedRestApi({
    threads: () => [[restThread([11], { resolved: true })]],
    headFor: () => head,
  });
  assert.equal((await reviewThreads(api, '273', head)).length, 1);
  const second = log.lastIndexOf('start threads');
  assert.ok(second > log.indexOf('end comments'));
  assert.ok(log.indexOf('start head') > log.lastIndexOf('end threads'));
  assert.ok(second > log.indexOf('end threads'));
});

test('a push during the final REST thread read refuses, even with unchanged threads', async () => {
  // Identical thread rows on both reads; the head moves once the second
  // thread read has been issued.
  const { api } = orderedRestApi({
    threads: () => [[restThread([11], { resolved: true })]],
    headFor: threadReads => (threadReads >= 2 ? '4'.repeat(40) : head),
  });
  await assert.rejects(
    reviewThreads(api, '273', head),
    /PR head changed while checking review threads/
  );
});

test('unsupported workflow path patterns are refused before comparing', () => {
  const config = { paths: ['docs/**', '!docs/private/**'] };
  assert.deepEqual(prTriggerProblems(config, ['docs/**', '!docs/private/**']), [
    'unsupported path patterns: !docs/private/**, !docs/private/**',
  ]);
  assert.deepEqual(prTriggerProblems({ paths: ['docs/**'] }, ['docs/**']), []);
  // The guard validates every gate pattern, even with no matching path.
  const gates = [
    { paths: ['apps/a/**'], checks: ['a'] },
    { paths: ['!docs/**'], checks: ['b'] },
  ];
  assert.throws(
    () => requiredWorkflowChecks(['apps/a/x'], gates),
    /Unsupported workflow path pattern: !docs/
  );
  assert.throws(() => requiredWorkflowChecks([], gates), /Unsupported/);
  assert.deepEqual(
    requiredWorkflowChecks(
      ['apps/a/x'],
      [gates[0], { paths: null, checks: ['c'] }]
    ),
    ['a', 'c']
  );
  for (const gate of WORKFLOW_GATES)
    for (const glob of gate.paths ?? [])
      assert.doesNotThrow(() => matchesWorkflowPath('', glob), glob);
});

test('REST reviews that change while their pages are read refuse the merge', async () => {
  const request = {
    id: 1,
    state: 'CHANGES_REQUESTED',
    submitted_at: '2026-11-27T10:00:00Z',
    user: { id: 7, login: 'writer' },
  };
  const approval = {
    ...request,
    id: 2,
    state: 'APPROVED',
    submitted_at: '2026-11-27T11:00:00Z',
  };
  const later = { ...approval, id: 3, state: 'COMMENTED' };
  for (const dismissed of [false, true]) {
    const state = restState([], []);
    state.rest.reviews = [[request, approval], [later]];
    const good = fixture([state]);
    let reads = 0;
    const api = async (endpoint, options) =>
      endpoint.endsWith('/reviews?per_page=100') && ++reads > 1 && dismissed
        ? [[request, { ...approval, state: 'DISMISSED' }], [later]]
        : good.api(endpoint, options);
    const run = runGuard({ api, number: '273', expectedHead: head, merge: true });
    if (dismissed) await assert.rejects(run, /Reviews changed while/);
    else assert.equal((await run).merged, true);
    assert.equal(good.writes.length, dismissed ? 0 : 1);
  }
});
