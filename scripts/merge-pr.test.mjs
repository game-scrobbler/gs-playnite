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
  ghApiArgs,
  matchesWorkflowPath,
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
// Split a flow collection's body at commas outside nested values and quotes.
function topLevelEntries(text) {
  const entries = [];
  let depth = 0;
  let quote = null;
  let current = '';
  for (const char of text) {
    if (quote) {
      if (char === quote) quote = null;
    } else if (char === "'" || char === '"') quote = char;
    else if ('[{'.includes(char)) depth++;
    else if (']}'.includes(char)) depth--;
    else if (char === ',' && depth === 0) {
      entries.push(current.trim());
      current = '';
      continue;
    }
    current += char;
  }
  entries.push(current.trim());
  return entries.filter(Boolean);
}

const unquoteYaml = value => value.trim().replace(/^(['"])(.*)\1$/, '$2');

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
    return topLevelEntries(inline.replace(/^\[|\]$/g, ''))
      .map(unquote)
      .filter(Boolean)
      .map(word);
  if (inline.startsWith('{'))
    return topLevelEntries(inline.replace(/^\{|\}$/g, ''))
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
    const value = [inline, ...rest.slice(0, end < 0 ? rest.length : end)]
      .join('\n')
      .trimEnd();
    // A flow map configures each event in its own entry: return only the PR
    // events', so another event's filter is not read as theirs.
    if (value.startsWith('{'))
      return topLevelEntries(value.replace(/^\{|\}$/g, '')).filter(entry =>
        PR_EVENTS.has(unquoteYaml(entry.split(':')[0]))
      );
    return [value];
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

// The patterns of a trigger's list filter (`branches`, `paths`, ...), in flow
// or block list form; null when the trigger has no such filter. A filter in
// any other form throws, so the policy test cannot skip it.
function listFilter(section, key) {
  const name = `(['"]?)${key}\\1\\s*:`;
  const flow = new RegExp(name + '\\s*\\[([^\\]]*)\\]').exec(section);
  if (flow) return topLevelEntries(flow[2]).map(unquoteYaml);
  // A block list: the key alone on its line (a comment may follow), then its
  // items. Blank and comment lines inside the list do not end it.
  const lines = section.split(/\r?\n/);
  const keyLine = new RegExp('^[ \\t]*' + name + '[ \\t]*(?:#.*)?$');
  const start = lines.findIndex(line => keyLine.test(line));
  if (start !== -1) {
    const items = [];
    for (const line of lines.slice(start + 1)) {
      if (/^[ \t]*(?:#.*)?$/.test(line)) continue;
      const item = /^[ \t]*-[ \t]+(.+?)(?:[ \t]+#.*)?$/.exec(line);
      if (!item) break;
      items.push(unquoteYaml(item[1]));
    }
    if (items.length) return items;
  }
  if (new RegExp(name).test(section))
    throw new Error('cannot read the ' + key + ' filter: ' + section);
  return null;
}

// Whether a PR trigger starts for a PR that targets main. The guard demands
// every gate's checks on main PRs, so a gate whose workflow skips them would
// refuse every such PR.
function runsForMain(section) {
  const matches = patterns =>
    patterns.some(pattern => matchesWorkflowPath('main', pattern));
  const branches = listFilter(section, 'branches');
  const ignored = listFilter(section, 'branches-ignore');
  return (
    (branches === null || matches(branches)) &&
    (ignored === null || !matches(ignored))
  );
}

// The check names of a workflow's jobs: each job's `name`, or its id when it
// has none, as GitHub names the check. Every job key, quoted or not, counts;
// an entry under `jobs` the test cannot read throws.
function workflowJobChecks(source, name = 'workflow') {
  const lines = source.split(/\r?\n/);
  const start = lines.findIndex(line => /^jobs:\s*(?:#.*)?$/.test(line));
  if (start === -1) throw new Error(name + ': no block jobs key');
  const jobs = [];
  for (const line of lines.slice(start + 1)) {
    if (/^\s*(?:#.*)?$/.test(line)) continue;
    if (/^\S/.test(line)) break;
    const indent = /^ */.exec(line)[0].length;
    if (indent === 2) {
      const key = /^ {2}(['"]?)([A-Za-z_][\w-]*)\1:\s*(?:#.*)?$/.exec(line);
      if (!key) throw new Error(name + ': cannot read job ' + line.trim());
      jobs.push({ id: key[2], name: null });
    } else if (indent === 4 && jobs.length) {
      const named = /^ {4}(['"]?)name\1:\s*(.+?)\s*$/.exec(line);
      if (named) jobs.at(-1).name = unquoteYaml(named[2]);
    } else if (indent < 2 || !jobs.length)
      throw new Error(name + ': cannot read jobs entry ' + line.trim());
  }
  return jobs.map(job => job.name ?? job.id);
}

test('job discovery counts every job key, quoted or unnamed', () => {
  assert.deepEqual(
    workflowJobChecks(
      'on: pull_request\njobs:\n  # note\n  build:\n    name: Build & Test\n    steps:\n      - name: step\n  "validate-metadata":\n    runs-on: x\n  \'lint\':\n    name: "Lint"\n'
    ),
    ['Build & Test', 'validate-metadata', 'Lint']
  );
  assert.throws(() => workflowJobChecks('jobs:\n  ? odd\n'), /cannot read job/);
  assert.throws(() => workflowJobChecks('jobs: {}\n'), /no block jobs key/);
});

test('a PR trigger must run for PRs that target main', () => {
  for (const [section, runs] of [
    ['  pull_request:', true],
    ['  pull_request:\n    paths:\n      - a/**', true],
    ['  pull_request:\n    branches: [main, master]', true],
    [
      "  pull_request:\n    branches:\n      - 'release/**'\n      - main",
      true,
    ],
    ['  pull_request:\n    branches: ["**"]', true],
    ['  pull_request:\n    branches: [master]', false],
    ['  pull_request:\n    branches:\n      - master', false],
    ['  pull_request:\n    branches-ignore: [main]', false],
    ['  pull_request:\n    branches-ignore: [release/**]', true],
    ['pull_request: { branches: [master] }', false],
  ])
    assert.equal(runsForMain(section), runs, section);
  assert.throws(
    () => runsForMain('  pull_request:\n    branches: main'),
    /cannot read the branches filter/
  );
});

test('comment and blank lines inside a block path list do not end it', () => {
  // Comment and blank lines inside a block list do not end it.
  assert.deepEqual(
    listFilter(
      "  pull_request:\n    paths: # gate\n      # pages\n      - 'a/**'\n\n      # more\n      - 'b/**' # trailing\n    branches: [main]",
      'paths'
    ),
    ['a/**', 'b/**']
  );
});

test('a path filter reads the same in flow and block list form', () => {
  for (const section of [
    "  pull_request:\n    paths: [docs/**, 'apps/a/**']",
    "  pull_request:\n    paths:\n      - docs/**\n      - 'apps/a/**'",
    "pull_request: { paths: [docs/**, 'apps/a/**'] }",
  ])
    assert.deepEqual(
      listFilter(section, 'paths'),
      ['docs/**', 'apps/a/**'],
      section
    );
  assert.equal(listFilter('  pull_request:', 'paths'), null);
  assert.equal(
    listFilter('  pull_request:\n    paths-ignore: [a]', 'paths'),
    null
  );
  assert.deepEqual(
    listFilter('  pull_request:\n    paths-ignore: [a]', 'paths-ignore'),
    ['a']
  );
});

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
  // Another event's filter in a flow map is not the PR event's.
  assert.deepEqual(
    prTriggerSections('on: { push: { paths: [docs/**] }, pull_request: {} }\n'),
    ['pull_request: {}']
  );
  assert.deepEqual(
    prTriggerSections(
      'on: { push: { branches: [main, master] }, pull_request: { branches: [main, master] } }\n'
    ),
    ['pull_request: { branches: [main, master] }']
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
    const jobs = workflowJobChecks(source, gate.workflow).flatMap(name =>
      name.includes('${{ matrix.language }}')
        ? [...source.matchAll(/^\s+- language: (\w+)/gm)].map(lang =>
            name.replace('${{ matrix.language }}', lang[1])
          )
        : [name]
    );
    assert.deepEqual(
      jobs.sort((a, b) => a.localeCompare(b)),
      [...gate.checks].sort((a, b) => a.localeCompare(b)),
      gate.workflow
    );
    // Only the pull_request trigger may carry the gate's path filter; any
    // other PR trigger (pull_request_target, or a scalar or flow form) with
    // a filter would leave the guard demanding a check that never ran.
    const sections = prTriggerSections(source);
    assert.ok(sections.length, gate.workflow);
    for (const section of sections)
      assert.ok(runsForMain(section), gate.workflow + ' must run for main PRs');
    for (const section of sections)
      if (!/^\s*['"]?pull_request['"]?:\s*(?:\{\})?\s*(?:\n|$)/.test(section))
        assert.doesNotMatch(section, PATH_FILTER, gate.workflow);
    // The pull_request path filter, in flow or block list form, must be the
    // gate's paths exactly; paths-ignore would skip runs the guard requires.
    const pullRequest = sections.find(section =>
      /^\s*['"]?pull_request['"]?\s*:/.test(section)
    );
    assert.ok(pullRequest, gate.workflow + ' needs a pull_request trigger');
    assert.equal(listFilter(pullRequest, 'paths-ignore'), null, gate.workflow);
    assert.deepEqual(listFilter(pullRequest, 'paths'), gate.paths);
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
    error => error.message === CROSS_MODEL_NEEDS_GRAPHQL
  );
  assert.equal(writes.length, 0);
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
