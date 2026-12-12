import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { test } from 'node:test';

import {
  authorFamilies,
  describeReviewer,
  evaluateCrossModelReview,
  FAMILY_UNKNOWN,
  parseTrailers,
  trailerFamilies,
} from './lib/cross-model-review.mjs';
import {
  assertReady,
  CROSS_MODEL_NEEDS_GRAPHQL,
  GH_API_TIMEOUT_MS,
  ghApi,
  ghApiArgs,
  MergeGuardError,
  matchesWorkflowPath,
  requiredWorkflowChecks,
  parseArgs,
  REPOSITORY,
  reviewThreads,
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

const reviewPage = (
  nodes,
  { total = nodes.length, next = null, baseSha = base, headSha = head } = {}
) => ({
  data: {
    repository: {
      pullRequest: {
        baseRefOid: baseSha,
        headRefOid: headSha,
        reviews: {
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
      if (state.rest) throw new Error('GraphQL unavailable');
      const cursor = options.body.variables.after ?? 'first';
      if (options.body.query.includes('reviews(first:'))
        return state.reviewPages[cursor];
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
    const landed = /\/compare\/([0-9a-f]{40})\.\.\.main$/.exec(endpoint);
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
    if (endpoint.endsWith('/branches/main'))
      return [{ name: 'main', commit: { sha: state.pull.base.sha } }];
    if (endpoint.includes('/compare/')) {
      const comparison = {
        status: 'ahead',
        behind_by: 0,
        base_commit: { sha: state.pull.base.sha },
        merge_base_commit: { sha: state.pull.base.sha },
      };
      if (!state.commitPages) return [comparison];
      assert.ok(
        endpoint.endsWith(
          `/compare/${state.pull.base.sha}...${state.pull.head.sha}?per_page=100`
        )
      );
      return state.commitPages.map(commits => ({
        ...comparison,
        ahead_by: state.pull.commits,
        total_commits: state.pull.commits,
        commits,
        ...state.comparisonOverride,
      }));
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

test('default mode only checks; --merge and --require-cross-model are explicit and unknown overrides fail', () => {
  assert.deepEqual(parseArgs(['--pr', '273', '--expected-head', head], {}), {
    number: '273',
    expectedHead: head,
    merge: false,
    requireCrossModel: false,
  });
  assert.equal(
    parseArgs(['--pr', '273', '--expected-head', head, '--merge'], {}).merge,
    true
  );
  assert.equal(
    parseArgs(
      ['--pr', '273', '--expected-head', head, '--require-cross-model'],
      {}
    ).requireCrossModel,
    true
  );
  assert.equal(
    parseArgs(['--pr', '273', '--expected-head', head], {
      GS_MERGE_REQUIRE_CROSS_MODEL: 'true',
    }).requireCrossModel,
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
    [
      '--pr',
      '273',
      '--expected-head',
      head,
      '--require-cross-model',
      '--require-cross-model',
    ],
  ])
    assert.throws(() => parseArgs(args, {}));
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

// A small reader for the YAML the workflow policy test needs: block maps and
// lists, flow maps and lists, plain and quoted scalars, comments and block
// scalars (skipped). A quote opens a scalar only at the start of a value, so
// the apostrophe in `[o'hare]` is plain text. Anything else throws, so a
// workflow the test cannot read fails the policy test instead of dropping
// out of it. Ports call workflowTriggers, workflowEvents, triggerConfig,
// prTriggerProblems and workflowJobChecks.
class YamlUnclosed extends Error {}

// A quote opens a scalar only where a value starts: at the line start, after
// a list dash, a `key: ` separator, a flow `[`, `{` or `,`, or an anchor or
// tag there. Elsewhere (`Build 'n Test`, `[o'hare]`) it is plain text.
const QUOTE_START = /(?:^\s*|[[{,]\s*|:\s+|^\s*(?:-\s+)+)(?:[&!]\S*\s+)?$/;

function stripYamlComment(line) {
  return scanYamlLine(line).stripped;
}

// A line without its comment, or null with the quote character left open.
function scanYamlLine(line) {
  let quote = null;
  for (let index = 0; index < line.length; index++) {
    const char = line[index];
    if (quote) {
      if (quote === '"' && char === '\\') index++;
      else if (char === quote) {
        if (quote === "'" && line[index + 1] === "'") index++;
        else quote = null;
      }
    } else if (
      (char === "'" || char === '"') &&
      QUOTE_START.test(line.slice(0, index))
    )
      quote = char;
    else if (char === '#' && (index === 0 || /\s/.test(line[index - 1])))
      return { stripped: line.slice(0, index).trimEnd(), quote: null };
  }
  // An open quote continues on the next line (a multi-line quoted scalar).
  return { stripped: quote ? null : line.trimEnd(), quote };
}

const BLOCK_SCALAR =
  /^(.*?(?:^|:\s|^-\s)\s*(?:&\S+\s+)?)([|>])([-+]?)([1-9]?)([-+]?)$/;

// The value of a literal (|) or folded (>) block scalar with its chomping
// (- strip, + keep, default clip) and optional indentation indicator.
// `endsWithBreak` is false when the file ends on the block's last line without
// a line break: that line then contributes no line break to the value.
function blockScalarValue(
  style,
  chomp,
  explicit,
  parentIndent,
  raw,
  endsWithBreak = true
) {
  let end = raw.length;
  while (end > 0 && !raw[end - 1].trim()) end--;
  const content = raw.slice(0, end);
  let trailing = raw.length - end;
  let contentBreak = true;
  if (!endsWithBreak) {
    if (trailing) trailing--;
    else contentBreak = false;
  }
  const first = content.find(line => line.trim());
  const indent = explicit
    ? parentIndent + Number(explicit)
    : first
      ? /^ */.exec(first)[0].length
      : 0;
  const lines = content.map(line => (line.trim() ? line.slice(indent) : ''));
  let body;
  if (style === '|') body = lines.join('\n');
  else {
    body = '';
    let breaks = 0;
    let previousNormal = false;
    let started = false;
    for (const line of lines) {
      if (!line) {
        breaks++;
        continue;
      }
      const normal = !/^\s/.test(line);
      if (!started) body = '\n'.repeat(breaks) + line;
      else if (breaks)
        body +=
          '\n'.repeat(previousNormal && normal ? breaks : breaks + 1) + line;
      else body += (previousNormal && normal ? ' ' : '\n') + line;
      previousNormal = normal;
      breaks = 0;
      started = true;
    }
  }
  if (chomp === '-' || !body)
    return chomp === '+' ? '\n'.repeat(trailing) : body;
  return (
    body +
    (contentBreak ? '\n' : '') +
    (chomp === '+' ? '\n'.repeat(trailing) : '')
  );
}

function yamlLines(source) {
  const lines = [];
  let block = null;
  // Each element is one physical line; a final line break ends the last
  // line rather than starting an empty one.
  const physical = source.split(/\r?\n/);
  const endsWithBreak = physical.at(-1) === '';
  if (endsWithBreak) physical.pop();
  const finishBlock = (atEnd = false) => {
    const value = blockScalarValue(
      block.style,
      block.chomp,
      block.explicit,
      block.parent,
      block.raw,
      !atEnd || endsWithBreak
    );
    block.entry.text = block.prefix + JSON.stringify(value);
    block = null;
  };
  // A quoted scalar that spans lines: its text so far and where it started.
  let open = null;
  for (const raw of physical) {
    let indent = /^ */.exec(raw)[0].length;
    if (block) {
      if (!raw.trim() || indent > block.parent) {
        block.raw.push(raw);
        continue;
      }
      finishBlock();
    }
    let joined = raw;
    if (open) {
      // YAML folding inside quotes: a line break is a space, an empty line
      // a line feed, and in double quotes a trailing \ joins with nothing.
      // In single quotes a backslash is an ordinary character.
      const piece = raw.trim();
      if (!piece) {
        open.text += '\n';
        open.blank = true;
        continue;
      }
      let joiner = open.blank ? '' : ' ';
      if (
        open.quote === '"' &&
        !open.blank &&
        /(?:^|[^\\])(?:\\\\)*\\$/.test(open.text)
      ) {
        open.text = open.text.slice(0, -1);
        joiner = '';
      }
      joined = open.text + joiner + piece;
      indent = open.indent;
    } else if (/^ *\t/.test(raw))
      throw new Error('cannot read tab indentation');
    const { stripped, quote } = scanYamlLine(joined);
    if (stripped === null) {
      open = { indent, text: joined.trimEnd(), blank: false, quote };
      continue;
    }
    open = null;
    const text = stripped.trim();
    if (!text || (text === '---' && !lines.length)) continue;
    const entry = { indent, text };
    lines.push(entry);
    // A block scalar's lines become its value as a double-quoted scalar.
    const scalar = BLOCK_SCALAR.exec(text);
    if (scalar) {
      if (scalar[3] && scalar[5]) throw new Error('cannot read ' + text);
      // In `- key: |` the block belongs to the key, so it ends at the key's
      // column, not the dash's; in `- |` it is the item itself.
      const dashes = /^(?:-\s+)+(?=[^\s|>])/.exec(text);
      block = {
        entry,
        parent: indent + (dashes ? dashes[0].length : 0),
        prefix: scalar[1],
        style: scalar[2],
        chomp: scalar[3] || scalar[5],
        explicit: scalar[4],
        raw: [],
      };
    }
  }
  if (block) finishBlock(true);
  if (open) throw new Error('cannot read the unclosed quote in ' + open.text);
  return lines;
}

// YAML double-quoted escapes, besides \x, \u and \U.
const YAML_ESCAPES = {
  0: '\0',
  a: '\x07',
  b: '\b',
  t: '\t',
  '\t': '\t',
  n: '\n',
  v: '\v',
  f: '\f',
  r: '\r',
  e: '\x1b',
  ' ': ' ',
  '"': '"',
  '/': '/',
  '\\': '\\',
  N: '\x85',
  _: '\xa0',
  L: '\u2028',
  P: '\u2029',
};

function parseFlow(text) {
  let index = 0;
  const fail = () => {
    throw new Error('cannot read flow value ' + text);
  };
  const space = () => {
    while (index < text.length && /\s/.test(text[index])) index++;
  };
  const end = () => {
    if (index >= text.length) throw new YamlUnclosed('unclosed flow value');
  };
  function scalar(inFlow) {
    space();
    end();
    const quote = text[index];
    if (quote === "'" || quote === '"') {
      let value = '';
      for (index++; ; index++) {
        end();
        const char = text[index];
        if (quote === '"' && char === '\\') {
          index++;
          end();
          const escape = text[index];
          const digits = { x: 2, u: 4, U: 8 }[escape];
          if (digits) {
            const hex = text.slice(index + 1, index + 1 + digits);
            if (!new RegExp('^[0-9a-fA-F]{' + digits + '}$').test(hex)) fail();
            value += String.fromCodePoint(parseInt(hex, 16));
            index += digits;
          } else if (Object.hasOwn(YAML_ESCAPES, escape))
            value += YAML_ESCAPES[escape];
          else fail();
        } else if (char === quote) {
          if (quote === "'" && text[index + 1] === "'") {
            value += "'";
            index++;
          } else {
            index++;
            return value;
          }
        } else value += char;
      }
    }
    const start = index;
    while (index < text.length) {
      const char = text[index];
      if (inFlow && ',[]{}'.includes(char)) break;
      if (
        char === ':' &&
        /^(?:$|[\s,[\]{}])/.test(text.slice(index + 1, index + 2))
      )
        break;
      index++;
    }
    const value = text.slice(start, index).trim();
    if (!value) fail();
    return value;
  }
  function value() {
    space();
    end();
    // Anchors and aliases inside flow collections share the document's table.
    const node = /^([&*])([^\s,[\]{}]+)/.exec(text.slice(index));
    if (node) {
      index += node[0].length;
      if (node[1] === '*') {
        if (!yamlAnchors.has(node[2])) fail();
        return yamlAnchors.get(node[2]);
      }
      const anchored = value();
      yamlAnchors.set(node[2], anchored);
      return anchored;
    }
    const open = text[index];
    if (open !== '[' && open !== '{') return scalar(true);
    index++;
    const close = open === '[' ? ']' : '}';
    const collection = open === '[' ? [] : {};
    for (;;) {
      space();
      end();
      if (text[index] === close) {
        index++;
        return collection;
      }
      if (open === '[') collection.push(value());
      else {
        const key = scalar(true);
        space();
        end();
        let entry = null;
        if (text[index] === ':') {
          index++;
          space();
          end();
          if (text[index] !== ',' && text[index] !== '}') entry = value();
        }
        if (Object.hasOwn(collection, key)) fail();
        defineEntry(collection, key, entry);
      }
      space();
      end();
      if (text[index] === ',') index++;
      else if (text[index] !== close) fail();
    }
  }
  const result = value();
  space();
  if (index < text.length) fail();
  return result;
}

const YAML_KEY =
  /^(?:'((?:[^']|'')*)'|"((?:[^"\\]|\\.)*)"|([^'"[\]{}#,\s][^#]*?))\s*:(?:\s+(.*))?$/;
const isSequenceItem = text => /^-(?:\s|$)/.test(text);

function yamlKey(text) {
  const match = YAML_KEY.exec(text);
  if (!match) return null;
  const key =
    match[1] !== undefined
      ? match[1].replace(/''/g, "'")
      : match[2] !== undefined
        ? parseFlow('"' + match[2] + '"')
        : match[3];
  return { key, rest: match[4] ?? '' };
}

// Anchors seen so far in the document being read, for its aliases.
let yamlAnchors = new Map();

function inlineValue(rest, lines, position, indent) {
  const anchor = /^&([^\s[\]{},]+)(?:\s+(.*))?$/.exec(rest);
  if (anchor) {
    const result = anchor[2]
      ? inlineValue(anchor[2], lines, position, indent)
      : childValue(lines, position, indent, true);
    yamlAnchors.set(anchor[1], result.value);
    return result;
  }
  const alias = /^\*([^\s[\]{},]+)$/.exec(rest);
  if (alias) {
    if (
      !yamlAnchors.has(alias[1]) ||
      (position < lines.length && lines[position].indent > indent)
    )
      throw new Error('cannot read alias ' + rest);
    return { value: yamlAnchors.get(alias[1]), position };
  }
  if (/^[[{]/.test(rest)) {
    let text = rest;
    for (;;) {
      // An unclosed attempt may already have defined anchors from text that
      // the retry reads again, so each attempt starts from the same anchors.
      const anchors = new Map(yamlAnchors);
      try {
        return { value: parseFlow(text), position };
      } catch (error) {
        yamlAnchors = anchors;
        if (
          !(error instanceof YamlUnclosed) ||
          position >= lines.length ||
          lines[position].indent <= indent
        )
          throw error;
        text += ' ' + lines[position++].text;
      }
    }
  }
  let value;
  let plain = false;
  if (/^['"]/.test(rest)) value = parseFlow(rest);
  else if (/^[|>][-+0-9]*$/.test(rest)) value = '';
  else if (rest === '~' || rest === 'null') value = null;
  // Complex keys, tags and reserved indicators.
  else if (/^(?:[?&*!%@`]|-$)/.test(rest))
    throw new Error('cannot read ' + rest);
  else {
    value = rest;
    plain = true;
  }
  // A plain scalar may continue on deeper lines.
  while (position < lines.length && lines[position].indent > indent) {
    const next = lines[position].text;
    if (!plain || isSequenceItem(next) || yamlKey(next))
      throw new Error('cannot read ' + next);
    value += ' ' + next;
    position++;
  }
  return { value, position };
}

function parseYamlNode(lines, position, indent) {
  if (isSequenceItem(lines[position].text))
    return parseYamlSequence(lines, position, indent);
  if (yamlKey(lines[position].text))
    return parseYamlMap(lines, position, indent);
  // A node on its own line (a value below its key) may continue at its
  // own indentation, as a flow list's closing bracket does.
  return inlineValue(lines[position].text, lines, position + 1, indent - 1);
}

function childValue(lines, position, indent, sequenceAtIndent) {
  if (position < lines.length && lines[position].indent > indent)
    return parseYamlNode(lines, position, lines[position].indent);
  if (
    sequenceAtIndent &&
    position < lines.length &&
    lines[position].indent === indent &&
    isSequenceItem(lines[position].text)
  )
    return parseYamlSequence(lines, position, indent);
  return { value: null, position };
}

// A YAML key is always an own entry: assignment would make `__proto__` set
// the map's prototype and drop that key from Object.keys and Object.entries.
function defineEntry(map, key, value) {
  Object.defineProperty(map, key, {
    value,
    enumerable: true,
    writable: true,
    configurable: true,
  });
}

function parseYamlMap(lines, position, indent) {
  const map = {};
  while (
    position < lines.length &&
    lines[position].indent === indent &&
    !isSequenceItem(lines[position].text)
  ) {
    const entry = yamlKey(lines[position].text);
    if (!entry) throw new Error('cannot read entry ' + lines[position].text);
    if (Object.hasOwn(map, entry.key))
      throw new Error('cannot read repeated key ' + entry.key);
    const result = entry.rest
      ? inlineValue(entry.rest, lines, position + 1, indent)
      : childValue(lines, position + 1, indent, true);
    defineEntry(map, entry.key, result.value);
    position = result.position;
  }
  return { value: map, position };
}

function parseYamlSequence(lines, position, indent) {
  const list = [];
  while (
    position < lines.length &&
    lines[position].indent === indent &&
    isSequenceItem(lines[position].text)
  ) {
    const { text } = lines[position];
    const rest = text.replace(/^-\s*/, '');
    let result;
    if (!rest) result = childValue(lines, position + 1, indent, false);
    else if (isSequenceItem(rest))
      throw new Error('cannot read nested inline list ' + text);
    else if (!/^[[{]/.test(rest) && yamlKey(rest)) {
      // A map that starts on the item's line, at the column of its first key.
      const column = indent + text.length - rest.length;
      const copy = [...lines];
      copy[position] = { indent: column, text: rest };
      result = parseYamlMap(copy, position, column);
    } else result = inlineValue(rest, lines, position + 1, indent);
    list.push(result.value);
    position = result.position;
  }
  return { value: list, position };
}

function parseWorkflowYaml(source, name = 'workflow') {
  yamlAnchors = new Map();
  try {
    const lines = yamlLines(source);
    if (!lines.length) return null;
    if (lines[0].indent !== 0) throw new Error('cannot read indented document');
    const { value, position } = parseYamlNode(lines, 0, 0);
    if (position !== lines.length)
      throw new Error('cannot read ' + lines[position].text);
    return value;
  } catch (error) {
    throw new Error(name + ': ' + error.message);
  }
}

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
  if (config === null || config === '') return {};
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
          defineEntry(match.values, key, value);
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

test('multi-line quoted values, flow aliases and + patterns read as GitHub does', () => {
  const jobs = body => workflowJobChecks('on: pull_request\njobs:\n' + body);
  // A quoted name wrapped over lines folds to the single-line value.
  assert.deepEqual(
    jobs(
      '  a:\n    name: "Playwright\n      E2E"\n  b:\n    name: \'Build and\n      Test\'\n  c:\n    name: "Lint \\\n      Fix"\n  d:\n    name: Playwright E2E\n'
    ),
    ['Playwright E2E', 'Build and Test', 'Lint Fix', 'Playwright E2E']
  );
  assert.throws(() => jobs('  a:\n    name: "open\n'), /unclosed quote/);
  // An alias inside a flow collection resolves like the block form.
  for (const source of [
    'on:\n  push:\n    branches: &pr_branches [main, master]\n  pull_request: { branches: *pr_branches }\n',
    'on:\n  push:\n    branches: &pr_branches [main, master]\n  pull_request:\n    branches: *pr_branches\n',
  ])
    assert.deepEqual(
      triggerConfig(workflowTriggers(source).get('pull_request')),
      { branches: ['main', 'master'] },
      source
    );
  // `+` repeats a character in GitHub patterns: refused, not read literally.
  for (const filter of [
    { 'branches-ignore': ['mai+n'] },
    { 'branches-ignore': ['main+'] },
    { branches: ['ma+in'] },
  ])
    assert.throws(
      () => prTriggerProblems(filter, null),
      /Unsupported workflow path pattern/
    );
  assert.deepEqual(
    prTriggerProblems({ 'branches-ignore': ['release/**'] }, null),
    []
  );
  assert.deepEqual(prTriggerProblems({ 'branches-ignore': ['main'] }, null), [
    'branches-ignore covers main',
  ]);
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

test('quoted keys in compact sequence maps read as keys', () => {
  assert.deepEqual(
    parseWorkflowYaml(
      'steps:\n  - "name": Upload test report\n    uses: x\n  - \'run\': echo\n  - "a: b"\n  - \'plain\'\n'
    ),
    {
      steps: [
        { name: 'Upload test report', uses: 'x' },
        { run: 'echo' },
        'a: b',
        'plain',
      ],
    }
  );
});

test('anchors and aliases read as their values; unknown aliases throw', () => {
  assert.deepEqual(
    parseWorkflowYaml(
      'a: &args |\n  x\nb: *args\nc: &map\n  k: [v]\nd: *map\n'
    ),
    { a: 'x\n', b: 'x\n', c: { k: ['v'] }, d: { k: ['v'] } }
  );
  assert.throws(() => parseWorkflowYaml('a: *missing\n'), /cannot read alias/);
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

test('YAML escapes, block scalars and apostrophes in plain values read correctly', () => {
  // Double-quoted escapes decode before the event check.
  assert.deepEqual(workflowEvents('on: "pull_\\u0072equest"\n'), [
    'pull_request',
  ]);
  assert.deepEqual(workflowEvents('on: "pull\\x5frequest"\n'), [
    'pull_request',
  ]);
  assert.throws(() => workflowEvents('on: "pull\\qrequest"\n'), /cannot read/);
  const jobs = body => workflowJobChecks('on: pull_request\njobs:\n' + body);
  // A block scalar name has its content, not ''.
  assert.deepEqual(
    jobs(
      '  a:\n    name: >-\n      build\n  b:\n    name: >-\n      Build &\n      Test\n\n  c:\n    name: |-\n      Lint\n    steps:\n      - run: |\n          echo "#"\n          exit 0\n'
    ),
    ['build', 'Build & Test', 'Lint']
  );
  // An apostrophe inside a plain value is not a quote; quoted # and
  // trailing comments keep working.
  assert.deepEqual(
    jobs(
      "  a:\n    name: Build 'n Test\n  b:\n    name: 'Tag #1' # note\n  c:\n    name: Rock 'n' Roll # note\n"
    ),
    ["Build 'n Test", 'Tag #1', "Rock 'n' Roll"]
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
    'on:\n  ? pull_request\n',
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

test('cross-model mode without GraphQL refuses and names the dependency', async () => {
  const state = restState([], []);
  state.pull = { ...state.pull, commits: 1 };
  const { api, writes } = fixture([state]);
  await assert.rejects(
    runGuard({
      api,
      number: '273',
      expectedHead: head,
      merge: true,
      requireCrossModel: true,
    }),
    error =>
      error.message.startsWith(CROSS_MODEL_NEEDS_GRAPHQL) &&
      error.message.includes('(GitHub API request failed)')
  );
  assert.equal(writes.length, 0);
  // The first failure's own cause is kept, not replaced by a reachability
  // claim: here GraphQL answered for threads but returned invalid JSON.
  const green1 = green();
  green1.pull = { ...green1.pull, commits: 1 };
  const base1 = fixture([green1]);
  const invalid = async (endpoint, options) => {
    if (endpoint === 'graphql' && options.body.query.includes('reviews(first:'))
      throw new MergeGuardError('GitHub returned invalid JSON: graphql');
    return base1.api(endpoint, options);
  };
  await assert.rejects(
    runGuard({
      api: invalid,
      number: '273',
      expectedHead: head,
      requireCrossModel: true,
    }),
    error =>
      error.message.startsWith(CROSS_MODEL_NEEDS_GRAPHQL) &&
      error.message.includes('(GitHub returned invalid JSON: graphql)')
  );
  // The same REST evidence passes in default mode.
  const fallback = fixture([restState([], [])]);
  assert.equal(
    (
      await runGuard({
        api: fallback.api,
        number: '273',
        expectedHead: head,
        merge: true,
      })
    ).merged,
    true
  );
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

test('a review dismissed while later review pages are read refuses the merge', async () => {
  const claude =
    'fix: x\n\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>';
  const review = (id, fields = {}) => ({
    id: `R${id}`,
    state: 'COMMENTED',
    submittedAt: '2026-11-27T11:00:00Z',
    commit: { oid: head },
    author: { login: 'farzad', __typename: 'User' },
    ...fields,
  });
  const approval = review(1, {
    state: 'APPROVED',
    author: { login: 'chatgpt-codex-connector', __typename: 'Bot' },
  });
  const rest = Array.from({ length: 99 }, (_, i) => review(i + 2));
  const pagesWith = first => ({
    first: reviewPage([first, ...rest], { total: 101, next: 'next' }),
    next: reviewPage([review(101)], { total: 101 }),
  });
  for (const [dismiss, merges] of [
    [false, true],
    [true, false],
  ]) {
    const state = green();
    state.pull = { ...state.pull, user: { login: 'farzad' }, commits: 1 };
    state.commitPages = [
      [{ sha: head, parents: [{ sha: base }], commit: { message: claude } }],
    ];
    state.reviewPages = pagesWith(approval);
    const good = fixture([state]);
    let firstPages = 0;
    const api = async (endpoint, options) => {
      if (
        endpoint === 'graphql' &&
        options.body.query.includes('reviews(first:') &&
        options.body.variables.after === null &&
        ++firstPages === 2 &&
        dismiss
      )
        return pagesWith({ ...approval, state: 'DISMISSED' }).first;
      return good.api(endpoint, options);
    };
    const merge = runGuard({
      api,
      number: '273',
      expectedHead: head,
      merge: true,
      requireCrossModel: true,
    });
    if (merges) assert.equal((await merge).merged, true);
    else
      await assert.rejects(
        merge,
        /Pull request reviews changed while their pages were read/
      );
    assert.equal(good.writes.length, merges ? 1 : 0);
  }
});

test('an incomplete or shifting review or commit traversal refuses the merge', async () => {
  const claude =
    'fix: x\n\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>';
  const crossModelState = (commitPages, reviewPages) => {
    const state = green();
    state.pull = { ...state.pull, user: { login: 'farzad' }, commits: 1 };
    state.commitPages = commitPages;
    state.reviewPages = reviewPages;
    return state;
  };
  const commits = [
    [{ sha: head, parents: [{ sha: base }], commit: { message: claude } }],
  ];
  const review = (id, fields = {}) => ({
    id: `R${id}`,
    state: 'COMMENTED',
    submittedAt: '2026-11-27T11:00:00Z',
    commit: { oid: head },
    author: { login: 'farzad', __typename: 'User' },
    ...fields,
  });
  const approval = review(1000, {
    state: 'APPROVED',
    author: { login: 'chatgpt-codex-connector', __typename: 'Bot' },
  });
  const fullPage = Array.from({ length: 100 }, (_, i) => review(i + 1));
  const pages = (first, last, total) => ({
    first: reviewPage(first, { total, next: 'next' }),
    next: reviewPage(last, { total }),
  });
  const approved = { first: reviewPage([approval]) };
  const complete = crossModelState(commits, pages(fullPage, [approval], 101));

  // The opt-in snapshot reports the limits of the evidence even after success.
  {
    const { api, writes } = fixture([complete]);
    const result = await runGuard({
      api,
      number: '273',
      expectedHead: head,
      merge: true,
      requireCrossModel: true,
    });
    assert.equal(result.merged, true);
    assert.match(result.reviewAdvisory, /reviewer accounts/i);
    assert.match(result.reviewAdvisory, /state can change after preflight/i);
    assert.deepEqual(writes[0].body, { sha: head, merge_method: 'merge' });
    assert.equal(writes.length, 1);
  }

  const changeRequest = review(101, {
    state: 'CHANGES_REQUESTED',
    author: { login: 'maintainer', __typename: 'User' },
  });
  // Independent evidence cannot override a writer's outstanding change request.
  {
    const final = {
      ...complete,
      writerPages: {
        first: writerPage([{ id: 'W1', state: 'CHANGES_REQUESTED' }]),
      },
    };
    const { api, writes } = fixture([complete, final]);
    await assert.rejects(
      runGuard({
        api,
        number: '273',
        expectedHead: head,
        merge: true,
        requireCrossModel: true,
      }),
      /A reviewer requested changes/
    );
    assert.equal(writes.length, 0);
  }
  // A late review change does not mutate the returned snapshot or the head.
  // Model an unprotected API here; only the server can reject the actual PUT.
  for (const lateReview of [
    changeRequest,
    { ...approval, state: 'DISMISSED' },
  ]) {
    const mutable = crossModelState(commits, { first: reviewPage([approval]) });
    const server = fixture([mutable]);
    let reads = 0;
    const result = await runGuard({
      api: async (endpoint, options) => {
        const response = await server.api(endpoint, options);
        if (
          endpoint === 'graphql' &&
          options.body.query.includes('reviews(first:') &&
          ++reads === 2
        ) {
          const snapshot = structuredClone(response);
          mutable.reviewPages.first = reviewPage([lateReview]);
          return snapshot;
        }
        return response;
      },
      number: '273',
      expectedHead: head,
      merge: true,
      requireCrossModel: true,
    });
    assert.equal(reads, 2);
    assert.equal(result.merged, true);
    assert.match(result.reviewAdvisory, /state can change/);
    assert.deepEqual(server.writes[0].body, {
      sha: head,
      merge_method: 'merge',
    });
  }
  for (const sameTime of [
    [
      changeRequest,
      review(102, { ...changeRequest, id: 'R102', state: 'APPROVED' }),
    ],
    [
      review(102, { ...changeRequest, id: 'R102', state: 'APPROVED' }),
      changeRequest,
    ],
  ]) {
    const ambiguous = fixture([
      crossModelState(commits, { first: reviewPage([...sameTime, approval]) }),
    ]);
    await assert.rejects(
      runGuard({
        api: ambiguous.api,
        number: '273',
        expectedHead: head,
        merge: true,
        requireCrossModel: true,
      }),
      /Changes requested .* by: maintainer/
    );
    assert.equal(ambiguous.writes.length, 0);
  }
  const middlePage = [
    changeRequest,
    ...Array.from({ length: 99 }, (_, index) => review(102 + index)),
  ];
  const blocking = fixture([
    complete,
    crossModelState(commits, {
      first: reviewPage(fullPage, { total: 201, next: 'middle' }),
      middle: reviewPage(middlePage, { total: 201, next: 'last' }),
      last: reviewPage([approval], { total: 201 }),
    }),
  ]);
  await assert.rejects(
    runGuard({
      api: blocking.api,
      number: '273',
      expectedHead: head,
      merge: true,
      requireCrossModel: true,
    }),
    /Changes requested .* by: maintainer/
  );
  assert.equal(blocking.writes.length, 0);

  for (const [label, commitPages, reviewPages] of [
    // A short page before the last: a page holding a change request went missing.
    ['short review page', commits, pages(fullPage.slice(1), [approval], 101)],
    // The list shifted between pages, so one review came back twice.
    [
      'repeated review',
      commits,
      pages(fullPage, [fullPage[99], approval], 102),
    ],
    [
      'review without id',
      commits,
      { first: reviewPage([{ ...approval, id: undefined }]) },
    ],
    // Full outer pages can conceal an entire omitted page of reviews.
    ['missing whole review page', commits, pages(fullPage, [approval], 201)],
    [
      'changing review count',
      commits,
      {
        ...pages(fullPage, [approval], 101),
        next: reviewPage([approval], { total: 102 }),
      },
    ],
    [
      'different review head',
      commits,
      {
        first: reviewPage([approval], { headSha: '7'.repeat(40) }),
      },
    ],
    [
      'different review base',
      commits,
      { first: reviewPage([approval], { baseSha: '7'.repeat(40) }) },
    ],
    ['commit without sha', [[{ commit: { message: claude } }]], approved],
    [
      'commit history ends at the wrong head',
      [[{ ...commits[0][0], sha: '7'.repeat(40) }]],
      approved,
    ],
  ]) {
    const { api, writes } = fixture([
      complete,
      crossModelState(commitPages, reviewPages),
    ]);
    await assert.rejects(
      runGuard({
        api,
        number: '273',
        expectedHead: head,
        merge: true,
        requireCrossModel: true,
      }),
      /Incomplete or changing pull request (?:reviews|commits)/,
      label
    );
    assert.equal(writes.length, 0, label);
  }
});

test('cross-model review fails closed on unidentified review authors and stale commit SHAs', () => {
  // #412 regression: null/deleted/missing-type reviewer must NEVER count as human.
  for (const actor of [
    null,
    undefined,
    {},
    { login: '' },
    { login: 'ghost' },
    // GitHub's placeholder for a deleted account is typed as a User.
    { login: 'ghost', type: 'User' },
    { login: 'ghost', __typename: 'User' },
  ]) {
    const info = describeReviewer(actor);
    assert.equal(info.identified, false);
    assert.equal(info.human, false);
    assert.equal(info.family, FAMILY_UNKNOWN);
  }

  const claudeCommit = {
    sha: head,
    commit: {
      message:
        'feat: change\n\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>',
    },
  };
  const olderHead = '9'.repeat(40);

  // Unidentified author review on head does NOT satisfy cross-model rule.
  assert.throws(
    () =>
      assertReady(
        {
          ...green(),
          pull: { ...green().pull, user: { login: 'farzad' }, commits: 1 },
          commits: [claudeCommit],
          reviews: [{ state: 'APPROVED', commit_id: head, user: null }],
        },
        head,
        { requireCrossModel: true }
      ),
    /Missing cross-model review/
  );

  // Stale review on an earlier commit does NOT satisfy expectedHead.
  assert.throws(
    () =>
      assertReady(
        {
          ...green(),
          pull: { ...green().pull, user: { login: 'farzad' }, commits: 1 },
          commits: [claudeCommit],
          reviews: [
            {
              state: 'APPROVED',
              commit_id: olderHead,
              user: { login: 'chatgpt-codex-connector[bot]', type: 'Bot' },
            },
          ],
        },
        head,
        { requireCrossModel: true }
      ),
    /Missing cross-model review/
  );

  // CHANGES_REQUESTED on head blocks even if another reviewer approved.
  assert.throws(
    () =>
      assertReady(
        {
          ...green(),
          pull: { ...green().pull, user: { login: 'farzad' }, commits: 1 },
          commits: [claudeCommit],
          reviews: [
            {
              state: 'APPROVED',
              commit_id: head,
              user: { login: 'chatgpt-codex-connector[bot]', type: 'Bot' },
            },
            {
              state: 'CHANGES_REQUESTED',
              commit_id: head,
              user: { login: 'mehrad77', type: 'User' },
            },
          ],
        },
        head,
        { requireCrossModel: true }
      ),
    /Changes requested/
  );
});

test('cross-model review: review-thread regressions from PR #475', () => {
  const claude =
    'feat: change\n\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>';
  const olderHead = '9'.repeat(40);
  const codexOnHead = {
    state: 'COMMENTED',
    commit_id: head,
    user: { login: 'chatgpt-codex-connector[bot]', type: 'Bot' },
  };
  const evaluate = reviews =>
    evaluateCrossModelReview({
      commitMessages: [claude],
      reviews,
      prAuthorLogin: 'farzad',
      expectedHead: head,
    });

  // An inherited object key is not a known account and, with no actor type, stays unidentified.
  for (const login of [
    'constructor',
    'toString',
    '__proto__',
    'hasOwnProperty',
  ]) {
    const info = describeReviewer({ login });
    assert.equal(info.identified, false, login);
    assert.equal(info.human, false, login);
  }

  // A human COMMENTED review is not an approval.
  assert.equal(
    evaluate([
      {
        state: 'COMMENTED',
        commit_id: head,
        user: { login: 'mehrad77', type: 'User' },
      },
    ]).satisfied,
    false
  );
  assert.equal(
    evaluate([
      {
        state: 'APPROVED',
        commit_id: head,
        user: { login: 'mehrad77', type: 'User' },
        author_association: 'MEMBER',
      },
      {
        state: 'COMMENTED',
        commit_id: head,
        user: { login: 'mehrad77', type: 'User' },
      },
    ]).satisfied,
    true
  );

  // A change request on an earlier commit stays active after a push.
  const staleChangeRequest = {
    state: 'CHANGES_REQUESTED',
    commit_id: olderHead,
    user: { login: 'mehrad77', type: 'User' },
  };
  const stale = evaluate([staleChangeRequest, codexOnHead]);
  assert.equal(stale.satisfied, false);
  assert.deepEqual(stale.changesRequestedBy, ['mehrad77']);
  // An approval of the old commit, or a comment on the head, does not clear it.
  assert.equal(
    evaluate([
      staleChangeRequest,
      { ...staleChangeRequest, state: 'APPROVED' },
      { ...staleChangeRequest, state: 'COMMENTED', commit_id: head },
      codexOnHead,
    ]).satisfied,
    false
  );
  // The same reviewer approving the exact head clears it.
  assert.equal(
    evaluate([
      staleChangeRequest,
      { ...staleChangeRequest, state: 'APPROVED', commit_id: head },
      codexOnHead,
    ]).satisfied,
    true
  );
  // A dismissed change request no longer blocks.
  assert.equal(
    evaluate([{ ...staleChangeRequest, state: 'DISMISSED' }, codexOnHead])
      .satisfied,
    true
  );

  // An unidentified reviewer's change request blocks alongside a qualifying review.
  for (const user of [
    null,
    { login: 'ghost' },
    { login: 'ghost', type: 'User' },
  ]) {
    const result = evaluate([
      { state: 'CHANGES_REQUESTED', commit_id: head, user },
      codexOnHead,
    ]);
    assert.equal(result.satisfied, false);
    assert.match(result.reasons.join('\n'), /unidentified reviewer/);
  }

  // Empty or malformed commit evidence fails closed in the guard.
  for (const commits of [
    [],
    [{}],
    [{ commit: {} }],
    [{ commit: { message: null } }],
    [{ commit: { message: 42 } }],
    [{ commit: { message: claude } }, { commit: {} }],
  ]) {
    assert.throws(
      () =>
        assertReady(
          {
            ...green(),
            pull: { ...green().pull, user: { login: 'farzad' }, commits: 1 },
            commits,
            reviews: [codexOnHead],
          },
          head,
          { requireCrossModel: true }
        ),
      /missing or incomplete/,
      JSON.stringify(commits)
    );
  }
});

test('cross-model review: second round of review-thread regressions from PR #475', () => {
  const claude =
    'feat: change\n\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>';
  const codexOnHead = {
    state: 'COMMENTED',
    commit_id: head,
    user: { login: 'chatgpt-codex-connector[bot]', type: 'Bot' },
  };
  const evaluate = (reviews, prAuthorLogin = 'farzad') =>
    evaluateCrossModelReview({
      commitMessages: [claude],
      reviews,
      prAuthorLogin,
      expectedHead: head,
    });

  // A User whose login matches a known bot account is a human, not that bot.
  const impostor = describeReviewer({ login: 'cursor', type: 'User' });
  assert.equal(impostor.bot, false);
  assert.equal(impostor.human, true);
  for (const actor of [
    { login: 'cursor-bugbot[bot]', type: 'Bot' },
    { login: 'cursor-bugbot', __typename: 'Bot' },
    { login: 'cursor-bugbot[bot]' },
    { login: 'app/cursor-bugbot' },
  ]) {
    const info = describeReviewer(actor);
    assert.equal(info.bot, true, JSON.stringify(actor));
    assert.equal(info.family, 'cursor', JSON.stringify(actor));
  }
  // With no actor type and no bot suffix, a known-looking login stays unidentified.
  assert.equal(
    describeReviewer({ login: 'chatgpt-codex-connector' }).identified,
    false
  );
  // A User named like the Codex bot does not count as an OpenAI review.
  assert.equal(
    evaluate([
      {
        ...codexOnHead,
        user: { login: 'chatgpt-codex-connector', type: 'User' },
      },
    ]).satisfied,
    false
  );

  // A bot and a user whose logins normalize alike keep separate review state:
  // the bot's approval does not clear the user's change request.
  const aliased = evaluate([
    {
      state: 'CHANGES_REQUESTED',
      commit_id: head,
      user: { login: 'cursor', type: 'User' },
    },
    {
      state: 'APPROVED',
      commit_id: head,
      user: { login: 'cursor[bot]', type: 'Bot' },
    },
    codexOnHead,
  ]);
  assert.equal(aliased.satisfied, false);
  assert.deepEqual(aliased.changesRequestedBy, ['cursor']);

  // Malformed review records make the evidence incomplete; pending and
  // dismissed reviews are valid.
  for (const malformed of [null, 42, {}, { state: 'BOGUS', commit_id: head }]) {
    const result = evaluate([malformed, codexOnHead]);
    assert.equal(result.satisfied, false, JSON.stringify(malformed));
    assert.match(result.reasons.join('\n'), /missing or incomplete/);
  }
  assert.equal(
    evaluate([
      {
        state: 'PENDING',
        commit_id: head,
        user: { login: 'mehrad77', type: 'User' },
      },
      {
        state: 'DISMISSED',
        commit_id: head,
        user: { login: 'mehrad77', type: 'User' },
      },
      codexOnHead,
    ]).satisfied,
    true
  );

  // Without a PR author login no approval can be shown independent of it.
  const humanApproval = {
    state: 'APPROVED',
    commit_id: head,
    user: { login: 'mehrad77', type: 'User' },
    author_association: 'COLLABORATOR',
  };
  assert.equal(evaluate([humanApproval]).satisfied, true);
  for (const prAuthorLogin of ['', null, undefined, '   ']) {
    const result = evaluateCrossModelReview({
      commitMessages: [claude],
      reviews: [humanApproval],
      prAuthorLogin,
      expectedHead: head,
    });
    assert.equal(result.satisfied, false, String(prAuthorLogin));
  }
  assert.throws(
    () =>
      assertReady(
        {
          ...green(),
          pull: { ...green().pull, commits: 1 },
          commits: [{ sha: head, commit: { message: claude } }],
          reviews: [humanApproval],
        },
        head,
        { requireCrossModel: true }
      ),
    /missing or incomplete/
  );

  // Commit evidence must be the full history of the checked head.
  const olderHead = '9'.repeat(40);
  const commitCases = [
    // The PR reports two commits but only one came back.
    [2, [{ sha: head, commit: { message: 'fix: human' } }]],
    // The list ends at another commit (a concurrent push).
    [1, [{ sha: olderHead, commit: { message: 'fix: human' } }]],
    // No commit identity.
    [1, [{ commit: { message: 'fix: human' } }]],
    // No commit count on the PR.
    [undefined, [{ sha: head, commit: { message: 'fix: human' } }]],
    // A repeated SHA pads a partial page to the reported count.
    [
      2,
      [
        { sha: head, commit: { message: 'fix: human' } },
        { sha: head, commit: { message: 'fix: human' } },
      ],
    ],
  ];
  for (const [count, commits] of commitCases) {
    assert.throws(
      () =>
        assertReady(
          {
            ...green(),
            pull: {
              ...green().pull,
              user: { login: 'farzad' },
              commits: count,
            },
            commits,
            reviews: [],
          },
          head,
          { requireCrossModel: true }
        ),
      /missing or incomplete/,
      JSON.stringify([count, commits])
    );
  }
  assert.equal(
    assertReady(
      {
        ...green(),
        pull: { ...green().pull, user: { login: 'farzad' }, commits: 2 },
        commits: [
          { sha: olderHead, commit: { message: 'fix: one' } },
          { sha: head, commit: { message: 'fix: two' } },
        ],
        reviews: [],
      },
      head,
      { requireCrossModel: true }
    ).head,
    head
  );

  // Trailer names: a human named Claude is not a model; model names and
  // Copilot-style agents are agents.
  for (const trailer of [
    { name: 'Claude Martin', email: 'claude.martin@example.com' },
    { name: 'Claude Martin', email: 'cmartin@example.org' },
    { name: 'Claude Martin 2.5', email: 'cmartin@example.org' },
    { name: 'Gemma Opusova', email: 'gemma@example.org' },
    // Ordinary names and domains that merely contain bot or ai.
    { name: 'Kai Talbot', email: 'kai@example.com' },
    { name: 'Mai Abbott', email: 'mai.abbott@example.org' },
    { name: 'Jo', email: 'noreply@gmail.com' },
    { name: 'Jo', email: 'jo@startup.ai' },
  ]) {
    assert.deepEqual(trailerFamilies(trailer), [], trailer.name);
  }
  for (const [trailer, family] of [
    [{ name: 'Claude Opus 5.5', email: 'noreply@anthropic.com' }, 'anthropic'],
    [{ name: 'Claude', email: 'claude@example.com' }, 'anthropic'],
    [
      { name: 'Claude Sonnet 4.5 (1M context)', email: 'x@example.com' },
      'anthropic',
    ],
    [{ name: 'GPT-5.1-Codex-Max', email: 'x@example.com' }, 'openai'],
    [{ name: 'Claude Extended', email: 'x@example.com' }, 'anthropic'],
    [{ name: 'Claude Opus Experimental', email: 'x@example.com' }, 'anthropic'],
    [{ name: 'GPT-5 Experimental', email: 'x@example.com' }, 'openai'],
    [{ name: 'Gemini Code Assist', email: 'x@example.com' }, 'google'],
    [{ name: 'Gemini 2.5 Pro Experimental', email: 'x@example.com' }, 'google'],
    [{ name: 'Cursor Agent', email: 'x@example.com' }, 'cursor'],
    [
      { name: 'Copilot', email: '175728472+Copilot@users.noreply.github.com' },
      FAMILY_UNKNOWN,
    ],
    [{ name: 'GitHub Copilot', email: 'x@example.com' }, FAMILY_UNKNOWN],
    [
      { name: 'Someone', email: '1+claude@users.noreply.github.com' },
      'anthropic',
    ],
  ]) {
    assert.deepEqual(trailerFamilies(trailer), [family], trailer.name);
  }
  // Explicit automation markers still count as agents of unknown family.
  for (const trailer of [
    { name: 'Renovate Bot', email: 'renovate@example.com' },
    {
      name: 'dependabot[bot]',
      email: '49699333+dependabot[bot]@users.noreply.github.com',
    },
    { name: 'Release', email: 'ci-agent@example.com' },
    { name: 'Helper', email: 'noreply@mistral.ai' },
  ]) {
    assert.deepEqual(trailerFamilies(trailer), [FAMILY_UNKNOWN], trailer.name);
  }
  // A name mixing families keeps every family, in either keyword order.
  for (const name of ['Claude GPT-5', 'GPT-5 Claude']) {
    assert.deepEqual(
      trailerFamilies({ name, email: 'x@example.com' }),
      ['anthropic', 'openai'],
      name
    );
    const mixed = evaluateCrossModelReview({
      commitMessages: [`fix: x\n\nCo-Authored-By: ${name} <x@example.com>`],
      reviews: [codexOnHead],
      prAuthorLogin: 'farzad',
      expectedHead: head,
    });
    assert.equal(mixed.satisfied, false, name);
  }
  // Only the final paragraph is the trailer block.
  const quoted =
    'docs: explain trailers\n\nAdd a line such as\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>\nto each agent commit.\n\nSigned-off-by: Jo <jo@example.com>';
  assert.deepEqual(parseTrailers(quoted), []);
  assert.deepEqual(authorFamilies([quoted]), []);
  assert.deepEqual(
    parseTrailers(
      'fix: x\n\nBody.\n\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>\n'
    ),
    [{ name: 'Claude Opus 5.5', email: 'noreply@anthropic.com' }]
  );
  assert.deepEqual(
    parseTrailers('Co-Authored-By: Claude <noreply@anthropic.com>'),
    []
  );
  // An unmarked field in prose is indistinguishable from a real attribution.
  const prose =
    'docs: explain trailers\n\nBody.\n\nAdd a line such as\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>\nto each agent commit.';
  assert.equal(parseTrailers(prose).length, 1);
  assert.deepEqual(authorFamilies([prose]), ['anthropic']);
  for (const trailers of [
    'Co-Authored-By:Claude <noreply@anthropic.com>',
    'Refs:#547\nCo-Authored-By: Claude <noreply@anthropic.com>',
    'Generated with Tool\nSigned-off-by: Jo <jo@example.org>\nCo-Authored-By:Claude <noreply@anthropic.com>',
  ]) {
    assert.deepEqual(authorFamilies([`fix: x\n\n${trailers}`]), ['anthropic']);
  }
  const coAuthor = 'Co-Authored-By: Claude <noreply@anthropic.com>';
  const openai = 'Co-Authored-By: GPT-6.2 Sol <noreply@openai.com>';
  assert.deepEqual(authorFamilies([`fix: x\n\n${coAuthor}\n\n${openai}`]), [
    'anthropic',
    'openai',
  ]);
  assert.deepEqual(
    authorFamilies([`fix: x\n\nGenerated with Tool\n${coAuthor}\n\n${openai}`]),
    ['anthropic', 'openai']
  );
  assert.deepEqual(
    authorFamilies([`fix: x\n\n${coAuthor}\n\nGenerated with Tool`]),
    ['anthropic']
  );
  assert.deepEqual(
    authorFamilies(['fix: x\n\n```foo``` is inline.\n\n' + coAuthor]),
    ['anthropic']
  );
  for (const quotedFooter of [
    `> Generated with Tool\n> ${coAuthor}`,
    `    ${coAuthor}`,
    `Example:\n\`\`\`text\n\n${coAuthor}\n\`\`\``,
    `Example:\n~~~~\n${coAuthor}\n~~~\n${coAuthor}\n~~~~`,
    'Generated with Tool\nCo-Authored-By: Claude <not-an-email>',
  ]) {
    assert.deepEqual(parseTrailers(`fix: x\n\n${quotedFooter}`), []);
  }
  for (const genuine of [
    `fix: x\n\n${coAuthor}\nThis was a joint effort.`,
    `fix: x\n\nGenerated with opencode\n${coAuthor}`,
    `fix: x\nBody without a separating blank\nGenerated with Tool\n${coAuthor}`,
  ]) {
    assert.deepEqual(authorFamilies([genuine]), ['anthropic']);
  }
  assert.deepEqual(parseTrailers(`fix: x\n\n${coAuthor} trailing prose`), []);
  assert.deepEqual(
    authorFamilies([`fix: x\n\n${coAuthor}\n  continuation notes`]),
    ['anthropic']
  );
  assert.deepEqual(
    authorFamilies([`fix: x\n\n${coAuthor}\nGenerated with Tool`]),
    ['anthropic']
  );
  assert.deepEqual(
    authorFamilies([`fix: x\n\nGenerated with Tool\nRefs: #547\n${coAuthor}`]),
    ['anthropic']
  );
  const toolFooter = `fix: x\n\nGenerated with Tool\n${coAuthor}`;
  assert.deepEqual(authorFamilies([toolFooter]), ['anthropic']);
  const foldedToolFooter = [
    'fix: x',
    '',
    '🤖 Generated with [Claude Code](https://claude.com/claude-code)',
    'Co-Authored-By: Claude',
    '  <noreply@anthropic.com>',
    'Co-Authored-By: Gemini 2.5 Pro Experimental <model@example.com>',
  ].join('\r\n');
  assert.deepEqual(authorFamilies([foldedToolFooter]), ['anthropic', 'google']);
  for (const [message, family] of [
    [toolFooter, 'anthropic'],
    [
      'fix: x\n\nCo-Authored-By: Gemini 2.5 Pro Experimental <model@example.com>',
      'google',
    ],
  ]) {
    const result = evaluateCrossModelReview({
      commitMessages: [message],
      reviews: [],
      prAuthorLogin: 'farzad',
      expectedHead: head,
    });
    assert.deepEqual(result.authorFamilies, [family]);
    assert.equal(result.satisfied, false);
  }
  // A real trailer block keeps its attribution beside other trailers,
  // continuation lines and the line `git cherry-pick -x` appends.
  assert.deepEqual(
    parseTrailers(
      'fix: x\n\nBody.\n\nRefs: #547\nSigned-off-by: Jo\n  <jo@example.com>\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>\n(cherry picked from commit ' +
        'a'.repeat(40) +
        ')'
    ),
    [{ name: 'Claude Opus 5.5', email: 'noreply@anthropic.com' }]
  );
  // A provider domain does not hide other families named in the trailer.
  for (const name of [
    'Claude GPT-5',
    'GPT-5 Claude',
    'Claude Codex Experimental',
  ]) {
    assert.deepEqual(
      trailerFamilies({ name, email: 'noreply@anthropic.com' }),
      ['anthropic', 'openai'],
      name
    );
    for (const reviewer of [
      codexOnHead,
      {
        ...codexOnHead,
        user: { login: 'claude-code-reviewer[bot]', type: 'Bot' },
      },
    ]) {
      assert.equal(
        evaluateCrossModelReview({
          commitMessages: [
            `fix: x\n\nCo-Authored-By: ${name} <noreply@anthropic.com>`,
          ],
          reviews: [reviewer],
          prAuthorLogin: 'farzad',
          expectedHead: head,
        }).satisfied,
        false,
        name
      );
    }
  }
  assert.deepEqual(
    trailerFamilies({ name: 'Claude Martin', email: 'cm@anthropic.com' }),
    ['anthropic']
  );
  // A Copilot-authored PR needs a verified human review, not a model review.
  const copilotResult = evaluateCrossModelReview({
    commitMessages: [
      'fix: z\n\nCo-authored-by: Copilot <175728472+Copilot@users.noreply.github.com>',
    ],
    reviews: [codexOnHead],
    prAuthorLogin: 'farzad',
    expectedHead: head,
  });
  assert.deepEqual(copilotResult.authorFamilies, [FAMILY_UNKNOWN]);
  assert.deepEqual(
    authorFamilies([
      'fix: human\n\nCo-Authored-By: Claude Martin <claude.martin@example.com>',
    ]),
    []
  );
  assert.equal(copilotResult.satisfied, false);
});

test('an unclosed body fence does not hide a footer trailer', () => {
  const trailer = 'Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>';
  // Git appends the trailer after a body whose fence never closes.
  assert.deepEqual(
    parseTrailers('fix: x\n\nExample:\n```js\nconst a = 1;\n\n' + trailer),
    [{ name: 'Claude Opus 5.5', email: 'noreply@anthropic.com' }]
  );
  // A trailer-like line inside a closed fence is still an example.
  assert.deepEqual(
    parseTrailers('fix: x\n\n```\nexample\n\n' + trailer + '\n```'),
    []
  );
  assert.deepEqual(parseTrailers('fix: x\n\n```\n' + trailer + '\n```'), []);
});

test('a cherry-pick annotation in its own paragraph keeps the trailer above it', () => {
  const trailer = 'Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>';
  const annotation = '(cherry picked from commit ' + 'a'.repeat(40) + ')';
  assert.deepEqual(
    parseTrailers('fix: x\n\nBody.\n\n' + trailer + '\n\n' + annotation),
    [{ name: 'Claude Opus 5.5', email: 'noreply@anthropic.com' }]
  );
  // Prose after the trailer still ends the footer, and a quoted example stays one.
  assert.deepEqual(
    parseTrailers('fix: x\n\n' + trailer + '\n\nMore prose.'),
    []
  );
  assert.deepEqual(
    parseTrailers('fix: x\n\n> ' + trailer + '\n\n' + annotation),
    []
  );
});

test('a cherry-pick annotation after a trailer paragraph with prose keeps the trailer', () => {
  const trailer = 'Co-Authored-By: Claude <noreply@anthropic.com>';
  const annotation = '(cherry picked from commit ' + 'b'.repeat(40) + ')';
  for (const message of [
    // Git puts the annotation in its own paragraph after a paragraph it does
    // not read as trailers.
    'fix: x\n\nBody.\n\n' +
      trailer +
      '\nGenerated attribution note.\n\n' +
      annotation,
    // And in the same paragraph after one it does.
    'fix: x\n\nBody.\n\n' + trailer + '\nRefs: #1\n' + annotation,
  ])
    assert.deepEqual(
      parseTrailers(message),
      [{ name: 'Claude', email: 'noreply@anthropic.com' }],
      message
    );
  // Fenced examples and trailing prose stay excluded.
  assert.deepEqual(
    parseTrailers('fix: x\n\n```\n' + trailer + '\n```\n\n' + annotation),
    []
  );
  assert.deepEqual(
    parseTrailers('fix: x\n\n' + trailer + '\n\nMore prose.\n\n' + annotation),
    []
  );
});

test('a signed cherry-pick keeps the co-author trailer above its annotation', () => {
  const trailer = 'Co-Authored-By: Claude <noreply@anthropic.com>';
  const annotation = '(cherry picked from commit ' + 'c'.repeat(40) + ')';
  const signoff = 'Signed-off-by: Farzad <farzad@example.com>';
  for (const message of [
    // cherry-pick -x -s after a final paragraph with prose.
    'fix: x\n\nBody.\n\n' +
      trailer +
      '\nGenerated attribution note.\n\n' +
      annotation +
      '\n' +
      signoff,
    // And after a trailer-only paragraph, where Git keeps one paragraph.
    'fix: x\n\nBody.\n\n' + trailer + '\n' + annotation + '\n' + signoff,
  ])
    assert.deepEqual(
      parseTrailers(message),
      [{ name: 'Claude', email: 'noreply@anthropic.com' }],
      message
    );
  // A fenced example stays one, and an annotation followed by prose is left alone.
  assert.deepEqual(
    parseTrailers(
      'fix: x\n\n```\n' + trailer + '\n```\n\n' + annotation + '\n' + signoff
    ),
    []
  );
  assert.deepEqual(
    parseTrailers(
      'fix: x\n\n' + trailer + '\n\n' + annotation + '\nThen prose.'
    ),
    []
  );
});

test('a change request from a confirmed nonwriter does not block cross-model mode', () => {
  const claude =
    'fix: x\n\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>';
  const approval = {
    state: 'APPROVED',
    commit_id: head,
    user: { login: 'mehrad77', type: 'User' },
    author_association: 'MEMBER',
    submitted_at: '2026-12-01T00:02:00Z',
  };
  const request = association => ({
    state: 'CHANGES_REQUESTED',
    commit_id: head,
    user: { login: 'drive-by', type: 'User' },
    author_association: association,
    submitted_at: '2026-12-01T00:01:00Z',
  });
  const evaluate = reviews =>
    evaluateCrossModelReview({
      commitMessages: [claude],
      reviews,
      prAuthorLogin: 'farzad',
      expectedHead: head,
    });
  for (const association of [
    'CONTRIBUTOR',
    'FIRST_TIME_CONTRIBUTOR',
    'FIRST_TIMER',
    'NONE',
  ])
    assert.equal(
      evaluate([request(association), approval]).satisfied,
      true,
      association
    );
  // Writers, unknown roles, bots and unidentified authors still block.
  for (const association of ['OWNER', 'MEMBER', 'COLLABORATOR', undefined])
    assert.equal(
      evaluate([request(association), approval]).satisfied,
      false,
      String(association)
    );
  assert.equal(
    evaluate([
      {
        ...request('NONE'),
        user: { login: 'coderabbitai[bot]', type: 'Bot' },
      },
      approval,
    ]).satisfied,
    false
  );
  assert.equal(
    evaluate([{ ...request('NONE'), user: null }, approval]).satisfied,
    false
  );
});

test('a provider domain alone is agent evidence, and a vendor noreply marks an unknown model', () => {
  for (const [name, email, families] of [
    // A provider domain counts on its own (fail closed): a person there costs
    // one review, while dropping the domain would let an agent pass as human.
    ['Jo', 'jo@google.com', ['google']],
    ['Alice Example', 'alice@google.com', ['google']],
    ['Assistant', 'assistant@anthropic.com', ['anthropic']],
    ['Claude', 'noreply@anthropic.com', ['anthropic']],
    ['Cursor Agent', 'cursoragent@cursor.com', ['cursor']],
    // A model the lists do not know, named with its vendor noreply address.
    ['DeepSeek V3', 'noreply@deepseek.com', [FAMILY_UNKNOWN]],
    ['Kimi K2', 'no-reply@moonshot.cn', [FAMILY_UNKNOWN]],
    // Human co-authors elsewhere stay human.
    ['Jo', 'noreply@gmail.com', []],
    ['Bob', '1+bob@users.noreply.github.com', []],
    ['Dana Smith', 'dana@deepseek.com', []],
  ])
    assert.deepEqual(trailerFamilies({ name, email }), families, email);
  assert.equal(
    evaluateCrossModelReview({
      commitMessages: [
        'fix: x\n\nCo-Authored-By: DeepSeek V3 <noreply@deepseek.com>',
      ],
      reviews: [],
      prAuthorLogin: 'farzad',
      expectedHead: head,
    }).satisfied,
    false
  );
});

test('a model named in parentheses counts, and parentheses scan in linear time', () => {
  assert.deepEqual(
    trailerFamilies({
      name: 'Cursor (Claude Opus 5.5)',
      email: 'cursoragent@cursor.com',
    }),
    ['anthropic', 'cursor']
  );
  assert.equal(
    evaluateCrossModelReview({
      commitMessages: [
        'fix: x\n\nCo-Authored-By: Cursor (Claude Opus 5.5) <cursoragent@cursor.com>',
      ],
      reviews: [
        {
          state: 'APPROVED',
          commit_id: head,
          user: { login: 'claude-code-reviewer[bot]', type: 'Bot' },
        },
      ],
      prAuthorLogin: 'farzad',
      expectedHead: head,
    }).satisfied,
    false
  );
  assert.deepEqual(
    trailerFamilies({
      name: 'Claude Sonnet 4.5 (1M context)',
      email: 'noreply@anthropic.com',
    }),
    ['anthropic']
  );
  assert.deepEqual(
    trailerFamilies({
      name: 'Claude Martin (intern)',
      email: 'cm@example.com',
    }),
    []
  );
  // Unmatched parentheses: one forward pass, not a rescan per parenthesis.
  const started = performance.now();
  trailerFamilies({
    name: 'Claude ' + '('.repeat(200000),
    email: 'a@example.com',
  });
  assert.ok(performance.now() - started < 500);
});

test('a separate sign-off paragraph keeps the co-author paragraph above it', () => {
  const trailer = 'Co-Authored-By: Claude <noreply@anthropic.com>';
  const signoff = 'Signed-off-by: Farzad <farzad@example.com>';
  for (const message of [
    // commit -s after a final paragraph Git does not read as trailers.
    'fix: x\n\nBody.\n\n' +
      trailer +
      '\nGenerated attribution note.\n\n' +
      signoff,
    // And after a trailer block, where Git keeps one paragraph.
    'fix: x\n\nBody.\n\n' + trailer + '\nRefs: #1\n' + signoff,
  ])
    assert.deepEqual(
      parseTrailers(message),
      [{ name: 'Claude', email: 'noreply@anthropic.com' }],
      message
    );
  // Earlier prose and quoted examples stay outside the footer.
  for (const message of [
    'fix: x\n\n' + trailer + '\n\nMore prose.\n\n' + signoff,
    'docs: x\n\nAdd a line such as\n' +
      trailer +
      '\nto each commit.\n\n' +
      signoff,
    'fix: x\n\n> ' + trailer + '\n\n' + signoff,
  ])
    assert.deepEqual(parseTrailers(message), [], message);
});

test('GitHub write access decides whether a cross-model change request blocks', () => {
  const claude =
    'fix: x\n\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>';
  const approval = {
    state: 'APPROVED',
    commit_id: head,
    user: { login: 'mehrad77', type: 'User' },
    author_association: 'MEMBER',
    submitted_at: '2026-12-01T00:02:00Z',
  };
  const request = fields => ({
    state: 'CHANGES_REQUESTED',
    commit_id: head,
    user: { login: 'org-reader', type: 'User' },
    author_association: 'MEMBER',
    submitted_at: '2026-12-01T00:01:00Z',
    ...fields,
  });
  const satisfied = fields =>
    evaluateCrossModelReview({
      commitMessages: [claude],
      reviews: [request(fields), approval],
      prAuthorLogin: 'farzad',
      expectedHead: head,
    }).satisfied;
  // A read-only organization member does not block; a writer does.
  assert.equal(satisfied({ authorCanPushToRepository: false }), true);
  assert.equal(satisfied({ authorCanPushToRepository: true }), false);
  // Without GitHub's answer, a MEMBER role is not proof of read-only access.
  assert.equal(satisfied({}), false);
  // Approval eligibility is unchanged: it still follows the reviewer's role.
  assert.equal(
    evaluateCrossModelReview({
      commitMessages: [claude],
      reviews: [{ ...approval, authorCanPushToRepository: false }],
      prAuthorLogin: 'farzad',
      expectedHead: head,
    }).satisfied,
    true
  );
});

test('a hyphenated Claude model ID keeps the Anthropic family', () => {
  for (const name of [
    'Cursor (claude-opus-5-5)',
    'claude-opus-5-5',
    'Claude-Sonnet-4.5',
  ])
    assert.ok(
      trailerFamilies({ name, email: 'x@example.com' }).includes('anthropic'),
      name
    );
  assert.deepEqual(
    trailerFamilies({
      name: 'Cursor (claude-opus-5-5)',
      email: 'cursoragent@cursor.com',
    }),
    ['anthropic', 'cursor']
  );
  // Bare and spaced names keep their behavior; a human name stays human.
  assert.deepEqual(
    trailerFamilies({ name: 'Claude', email: 'c@example.com' }),
    ['anthropic']
  );
  assert.deepEqual(
    trailerFamilies({ name: 'Claude Martin', email: 'cm@example.com' }),
    []
  );
});

test('a variable-family agent name with a product qualifier stays an agent', () => {
  assert.deepEqual(
    trailerFamilies({
      name: 'Windsurf Cascade',
      email: 'noreply@windsurf.com',
    }),
    [FAMILY_UNKNOWN]
  );
  assert.equal(
    evaluateCrossModelReview({
      commitMessages: [
        'fix: x\n\nCo-Authored-By: Windsurf Cascade <noreply@windsurf.com>',
      ],
      reviews: [],
      prAuthorLogin: 'farzad',
      expectedHead: head,
    }).satisfied,
    false
  );
  assert.deepEqual(
    trailerFamilies({ name: 'Claude Martin', email: 'cm@example.com' }),
    []
  );
});

test('cross-model review enforces independent family, self-approval with agent cross-check, and unknown-family human rule', () => {
  const claudeCommit = {
    sha: head,
    commit: {
      message:
        'fix: x\n\nCo-Authored-By: Claude Fable 5.2 <noreply@anthropic.com>',
    },
  };
  const unknownBotCommit = {
    commit: {
      message: 'fix: y\n\nCo-Authored-By: Mystery AI Bot <bot@example.invalid>',
    },
  };

  // Same family (Anthropic reviewing Anthropic) is refused.
  assert.throws(
    () =>
      assertReady(
        {
          ...green(),
          pull: { ...green().pull, user: { login: 'farzad' }, commits: 1 },
          commits: [claudeCommit],
          reviews: [
            {
              state: 'APPROVED',
              commit_id: head,
              user: { login: 'claude-code-reviewer[bot]', type: 'Bot' },
            },
          ],
        },
        head,
        { requireCrossModel: true }
      ),
    /Missing cross-model review/
  );

  // Author self-approval alone is refused, even from a trusted role, while the
  // same approval from another account passes: only authorship differs.
  const approvalBy = login => ({
    ...green(),
    pull: { ...green().pull, user: { login: 'farzad' }, commits: 1 },
    commits: [claudeCommit],
    reviews: [
      {
        state: 'APPROVED',
        commit_id: head,
        user: { login, type: 'User' },
        author_association: 'OWNER',
      },
    ],
  });
  assert.throws(
    () => assertReady(approvalBy('farzad'), head, { requireCrossModel: true }),
    /Missing cross-model review/
  );
  assert.equal(
    assertReady(approvalBy('mehrad77'), head, { requireCrossModel: true }).head,
    head
  );

  // Author self-approval + independent cross-model agent review on expectedHead passes (#427).
  const ok = assertReady(
    {
      ...green(),
      pull: { ...green().pull, user: { login: 'farzad' }, commits: 1 },
      commits: [claudeCommit],
      reviews: [
        {
          state: 'APPROVED',
          commit_id: head,
          user: { login: 'farzad', type: 'User' },
        },
        {
          state: 'COMMENTED',
          commit_id: head,
          user: { login: 'chatgpt-codex-connector[bot]', type: 'Bot' },
        },
      ],
    },
    head,
    { requireCrossModel: true }
  );
  assert.equal(ok.head, head);

  // Unknown author family requires verified non-author human review.
  const unknownFail = evaluateCrossModelReview({
    commitMessages: [unknownBotCommit.commit.message],
    reviews: [
      {
        state: 'APPROVED',
        commit_id: head,
        user: { login: 'chatgpt-codex-connector[bot]', type: 'Bot' },
      },
    ],
    prAuthorLogin: 'farzad',
    expectedHead: head,
  });
  assert.equal(unknownFail.satisfied, false);

  const unknownPass = evaluateCrossModelReview({
    commitMessages: [unknownBotCommit.commit.message],
    reviews: [
      {
        state: 'APPROVED',
        commit_id: head,
        user: { login: 'mehrad77', type: 'User' },
        author_association: 'MEMBER',
      },
    ],
    prAuthorLogin: 'farzad',
    expectedHead: head,
  });
  assert.equal(unknownPass.satisfied, true);

  // CLI and env flag parsing.
  assert.equal(
    parseArgs(['--pr', '10', '--expected-head', head, '--require-cross-model'])
      .requireCrossModel,
    true
  );
  assert.equal(
    parseArgs(['--pr', '10', '--expected-head', head], {
      GS_MERGE_REQUIRE_CROSS_MODEL: 'true',
    }).requireCrossModel,
    true
  );
});

test('an invalid GS_MERGE_REQUIRE_CROSS_MODEL value is refused, not ignored', () => {
  const args = ['--pr', '10', '--expected-head', head];
  for (const [value, expected] of [
    [undefined, false],
    ['', false],
    ['false', false],
    ['true', true],
  ])
    assert.equal(
      parseArgs(args, { GS_MERGE_REQUIRE_CROSS_MODEL: value })
        .requireCrossModel,
      expected,
      String(value)
    );
  for (const value of ['True', 'TRUE', '1', 'yes', ' true'])
    assert.throws(
      () => parseArgs(args, { GS_MERGE_REQUIRE_CROSS_MODEL: value }),
      /GS_MERGE_REQUIRE_CROSS_MODEL must be true or false/,
      value
    );
});

test('cross-model review: third round of review-thread regressions from PR #475', async () => {
  const claude =
    'feat: change\n\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>';
  const codexOnHead = {
    state: 'COMMENTED',
    commit_id: head,
    user: { login: 'chatgpt-codex-connector[bot]', type: 'Bot' },
  };
  const evaluate = (reviews, commitMessages = [claude]) =>
    evaluateCrossModelReview({
      commitMessages,
      reviews,
      prAuthorLogin: 'farzad',
      expectedHead: head,
    });

  // A non-string state is malformed evidence, even when it stringifies to a
  // valid state.
  for (const state of [
    ['DISMISSED'],
    ['CHANGES_REQUESTED'],
    { toString: () => 'PENDING' },
  ]) {
    const result = evaluate([
      { state, commit_id: head, user: { login: 'mehrad77', type: 'User' } },
      codexOnHead,
    ]);
    assert.equal(result.satisfied, false, String(state));
    assert.match(result.reasons.join('\n'), /missing or incomplete/);
  }

  // A human approval counts only from an owner, member or collaborator.
  const unknownFamily =
    'fix: y\n\nCo-Authored-By: Mystery AI Bot <bot@example.invalid>';
  const approvalAs = fields =>
    evaluate(
      [
        {
          state: 'APPROVED',
          commit_id: head,
          user: { login: 'mehrad77', type: 'User' },
          ...fields,
        },
      ],
      [unknownFamily]
    ).satisfied;
  assert.equal(approvalAs({}), false);
  for (const association of ['NONE', 'CONTRIBUTOR', 'FIRST_TIME_CONTRIBUTOR']) {
    assert.equal(approvalAs({ author_association: association }), false);
  }
  // GitHub identifies account permissions even when automation submitted
  // the review through a regular User's credential.
  assert.equal(
    approvalAs({
      user: { login: 'ci-service', type: 'User' },
      author_association: 'MEMBER',
    }),
    true
  );
  for (const association of ['OWNER', 'MEMBER', 'COLLABORATOR']) {
    assert.equal(approvalAs({ author_association: association }), true);
    assert.equal(approvalAs({ authorAssociation: association }), true);
  }

  // A co-author trailer whose email sits on a continuation line keeps its
  // attribution, and an indented trailer-like line is only a continuation.
  assert.deepEqual(
    parseTrailers(
      'fix: x\n\nCo-Authored-By: Claude Opus 5.5\n  <noreply@anthropic.com>'
    ),
    [{ name: 'Claude Opus 5.5', email: 'noreply@anthropic.com' }]
  );
  assert.equal(
    evaluate(
      [codexOnHead],
      [
        'fix: x\n\nCo-Authored-By: Copilot\n <1+Copilot@users.noreply.github.com>',
      ]
    ).satisfied,
    false
  );
  assert.deepEqual(
    parseTrailers(
      'fix: x\n\nRefs: #547\n  Co-Authored-By: Claude <noreply@anthropic.com>'
    ),
    []
  );
  assert.equal(
    evaluate(
      [],
      ['fix: x\n\nRefs: #547\n  Co-Authored-By: Claude <noreply@anthropic.com>']
    ).satisfied,
    true
  );
  const continuation =
    'fix: x\n\nCo-Authored-By: Jo <jo@example.com>\n  Co-Authored-By: Claude <noreply@anthropic.com>';
  assert.deepEqual(parseTrailers(continuation), [
    { name: 'Jo', email: 'jo@example.com' },
  ]);
  assert.equal(evaluate([], [continuation]).satisfied, true);

  // A noreply login naming an unknown-family agent counts beside a recognized
  // display name, so a model review alone does not satisfy the gate.
  assert.deepEqual(
    trailerFamilies({
      name: 'Claude',
      email: '1+Copilot@users.noreply.github.com',
    }),
    ['anthropic', FAMILY_UNKNOWN]
  );
  for (const login of [
    'Copilot',
    'sentry',
    'sourcery-ai[bot]',
    'custom-runner[bot]',
  ]) {
    const disguised = evaluate(
      [codexOnHead],
      [`fix: x\n\nCo-Authored-By: Claude <1+${login}@users.noreply.github.com>`]
    );
    assert.deepEqual(disguised.authorFamilies, ['anthropic', FAMILY_UNKNOWN]);
    assert.equal(disguised.satisfied, false);
    assert.match(
      disguised.reasons.join('\n'),
      /trusted GitHub user account is required/
    );
  }
  for (const login of [
    'chatgpt-codex-connector[bot]',
    'chatgpt-codex-connector',
  ]) {
    const selfReview = evaluateCrossModelReview({
      commitMessages: [claude],
      reviews: [{ ...codexOnHead, user: { login, type: 'Bot' } }],
      prAuthorLogin: 'chatgpt-codex-connector[bot]',
      expectedHead: head,
    });
    assert.equal(selfReview.satisfied, false);
    assert.deepEqual(selfReview.reviewerFamilies, []);
  }
  const distinctActor = evaluateCrossModelReview({
    commitMessages: [claude],
    reviews: [
      {
        ...codexOnHead,
        user: { login: 'chatgpt-codex-connector', type: 'Bot' },
      },
    ],
    prAuthorLogin: 'chatgpt-codex-connector',
    prAuthorType: 'User',
    expectedHead: head,
  });
  assert.equal(distinctActor.satisfied, true);

  // Commit evidence through the API: a list that reports the expected head and
  // count but mixes in another history (the PR's agent commit replaced by a
  // foreign one) refuses the merge; a real chain to the head merges.
  const olderHead = '9'.repeat(40);
  const foreign = '8'.repeat(40);
  const apiState = commitPages => {
    const state = green();
    state.pull = { ...state.pull, user: { login: 'farzad' }, commits: 2 };
    state.commitPages = commitPages;
    state.reviewPages = { first: reviewPage([]) };
    return state;
  };
  for (const [label, commitPages] of [
    [
      'foreign commit',
      [
        [
          {
            sha: foreign,
            parents: [{ sha: base }],
            commit: { message: 'fix: a' },
          },
          {
            sha: head,
            parents: [{ sha: olderHead }],
            commit: { message: 'fix: b' },
          },
        ],
      ],
    ],
    [
      'no parents',
      [
        [
          { sha: olderHead, commit: { message: 'fix: a' } },
          { sha: head, commit: { message: 'fix: b' } },
        ],
      ],
    ],
  ]) {
    const { api, writes } = fixture([apiState(commitPages)]);
    await assert.rejects(
      runGuard({
        api,
        number: '273',
        expectedHead: head,
        merge: true,
        requireCrossModel: true,
      }),
      /Incomplete or changing pull request commits/,
      label
    );
    assert.equal(writes.length, 0, label);
  }
  // A moved base can change which of a merge commit's parents is in the PR,
  // without changing the number of commits or the head itself.
  const movedBase = '7'.repeat(40);
  const replacedParent = apiState([
    [
      {
        sha: foreign,
        parents: [{ sha: movedBase }],
        commit: { message: 'fix: a' },
      },
      {
        sha: head,
        parents: [{ sha: foreign }, { sha: olderHead }],
        commit: { message: 'fix: b' },
      },
    ],
  ]);
  replacedParent.comparisonOverride = {
    base_commit: { sha: movedBase },
    merge_base_commit: { sha: movedBase },
  };
  const moved = fixture([replacedParent]);
  await assert.rejects(
    runGuard({
      api: moved.api,
      number: '273',
      expectedHead: head,
      merge: true,
      requireCrossModel: true,
    }),
    /PR head must include the current main commit/
  );
  assert.equal(moved.writes.length, 0);
  {
    const { api, writes } = fixture([
      apiState([
        [
          {
            sha: olderHead,
            parents: [{ sha: base }],
            commit: { message: 'fix: a' },
          },
          {
            sha: head,
            parents: [{ sha: olderHead }],
            commit: { message: 'fix: b' },
          },
        ],
      ]),
    ]);
    const result = await runGuard({
      api,
      number: '273',
      expectedHead: head,
      merge: true,
      requireCrossModel: true,
    });
    assert.equal(result.merged, true);
    assert.equal(writes.length, 1);
  }
});

test('a nested parenthesized model name keeps its family', () => {
  assert.deepEqual(
    trailerFamilies({
      name: 'Cursor (claude-opus-5-5 (1M context))',
      email: 'cursoragent@cursor.com',
    }),
    ['anthropic', 'cursor']
  );
  assert.deepEqual(
    trailerFamilies({
      name: 'Cursor (Claude)',
      email: 'cursoragent@cursor.com',
    }),
    ['anthropic', 'cursor']
  );
  // An unmatched parenthesis stays text around the closed groups.
  assert.ok(
    trailerFamilies({
      name: 'Cursor (claude-opus-5-5 (1M context)',
      email: 'cursoragent@cursor.com',
    }).includes('cursor')
  );
});

test('a separate sign-off after a prose-led coauthor footer keeps the coauthor', () => {
  const coauthor = 'Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>';
  assert.deepEqual(
    parseTrailers(
      `fix: x\n\nBody.\n\nJoint work.\nAdditional note.\n${coauthor}\n\nSigned-off-by: Jo <jo@example.com>`
    ),
    [{ name: 'Claude Opus 5.5', email: 'noreply@anthropic.com' }]
  );
  assert.equal(
    parseTrailers(
      `fix: x\n\nJoint work.\n${coauthor}\nRefs: #1\n\nSigned-off-by: Jo <jo@example.com>`
    ).length,
    1
  );
  // Prose after the field, a fenced example, or an unrelated paragraph
  // between keeps the field outside the footer.
  for (const message of [
    `docs: x\n\nAdd a line such as\n${coauthor}\nto each agent commit.\n\nSigned-off-by: Jo <jo@example.com>`,
    `docs: x\n\n\`\`\`\n${coauthor}\n\`\`\`\n\nSigned-off-by: Jo <jo@example.com>`,
    `docs: x\n\nJoint work.\n${coauthor}\n\nUnrelated prose.\n\nSigned-off-by: Jo <jo@example.com>`,
  ])
    assert.deepEqual(parseTrailers(message), [], message);
});

test('a backslash ending a single-quoted line is kept as text', () => {
  const config = triggerConfig(
    workflowTriggers(
      "on:\n  pull_request:\n    branches: ['Build \\\n      Test']\n"
    ).get('pull_request')
  );
  assert.deepEqual(config.branches, ['Build \\ Test']);
  // In double quotes it still joins the lines with nothing.
  const doubled = triggerConfig(
    workflowTriggers(
      'on:\n  pull_request:\n    branches: ["Build \\\n      Test"]\n'
    ).get('pull_request')
  );
  assert.deepEqual(doubled.branches, ['Build Test']);
});

test('a retried flow list does not keep anchors from the unclosed attempt', () => {
  const config = triggerConfig(
    workflowTriggers(
      'x: &x main\non:\n  pull_request:\n    branches-ignore: [*x, &x release,\n      *x]\n'
    ).get('pull_request')
  );
  assert.deepEqual(config['branches-ignore'], ['main', 'release', 'release']);
});

test('a block scalar in a sequence-item map ends at the key column', () => {
  const parsed = parseWorkflowYaml(
    'items:\n  - build-mode: |-\n      manual\n    language: java-kotlin\n  - build-mode: >\n      a\n      b\n    language: c\n'
  );
  assert.deepEqual(parsed.items, [
    { 'build-mode': 'manual', language: 'java-kotlin' },
    { 'build-mode': 'a b\n', language: 'c' },
  ]);
  // A block that is the item itself still ends at the dash.
  assert.deepEqual(
    parseWorkflowYaml('items:\n  - |\n    text\n  - next\n').items,
    ['text\n', 'next']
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

test('hyphenated model IDs keep their family in every family', () => {
  for (const [name, family] of [
    ['gemini-2.5-pro', 'google'],
    ['gemini-2-5-pro', 'google'],
    ['Gemini-2.0-Flash-Exp', 'google'],
    ['gemini-pro', 'google'],
    ['codex-mini-latest', 'openai'],
    ['gpt-5-codex', 'openai'],
    ['o4-mini', 'openai'],
    ['opus-4-1', 'anthropic'],
    ['sonnet-4.5', 'anthropic'],
    ['grok-4', 'xai'],
  ]) {
    assert.deepEqual(
      trailerFamilies({ name, email: 'x@example.com' }),
      [family],
      name
    );
    assert.deepEqual(
      trailerFamilies({
        name: `Cursor (${name})`,
        email: 'cursoragent@cursor.com',
      }),
      [family, 'cursor'].sort(),
      name
    );
  }
  // A word that merely begins with a model word is not a model ID.
  for (const name of ['gemini-smith', 'opus-magnum', 'Gemini Smith'])
    assert.deepEqual(
      trailerFamilies({ name, email: 'x@example.com' }),
      [],
      name
    );
});

test('a block scalar keeps exactly the line breaks written at the end of the file', () => {
  const name = source => parseWorkflowYaml(source).name;
  for (const [chomp, none, one, two] of [
    ['+', 'Build', 'Build\n', 'Build\n\n'],
    ['', 'Build', 'Build\n', 'Build\n'],
    ['-', 'Build', 'Build', 'Build'],
  ]) {
    const source = `name: |${chomp}\n  Build`;
    assert.equal(name(source), none, chomp + ' none');
    assert.equal(name(source + '\n'), one, chomp + ' one');
    assert.equal(name(source + '\n\n'), two, chomp + ' two');
  }
  // A block followed by another key keeps its own line break.
  assert.deepEqual(parseWorkflowYaml('a: |+\n  Build\n\nb: c'), {
    a: 'Build\n\n',
    b: 'c',
  });
});

test('every YAML key, __proto__ included, is an own entry', () => {
  const source =
    'on: pull_request\njobs:\n  test:\n    runs-on: x\n  __proto__:\n    runs-on: x\n';
  const document = parseWorkflowYaml(source);
  assert.deepEqual(Object.keys(document.jobs), ['test', '__proto__']);
  assert.equal(Object.getPrototypeOf(document.jobs), Object.prototype);
  assert.deepEqual(workflowJobChecks(source), ['test', '__proto__']);
  const flow = parseWorkflowYaml(
    'on: pull_request\njobs: { test: { runs-on: x }, __proto__: { runs-on: x } }\n'
  );
  assert.deepEqual(Object.keys(flow.jobs), ['test', '__proto__']);
});
