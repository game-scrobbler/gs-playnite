#!/usr/bin/env node

// This guards the agent merge path. Only GitHub branch protection can enforce
// the same policy against the web UI and clients that do not use this script.
import { execFileSync } from 'node:child_process';

import { isMainModule } from './lib/is-main.mjs';

// Ported from game-scrobbler/gs-mono scripts/merge-pr.mjs. Only the repository,
// the workflow gates and the gs-mono Vercel exception differ.
export const REPOSITORY = 'game-scrobbler/gs-playnite';
const SHA = /^[a-f0-9]{40}$/;

// Keep these in sync with the PR workflows; the policy test checks that every
// workflow with a pull_request trigger is listed and defines these jobs. A
// missing check is a refusal, never a green run. SonarCloud's `analyze` job is
// skipped for fork PRs (no SONAR_TOKEN), so a fork PR is refused here and needs
// a person.
export const WORKFLOW_GATES = [
  { workflow: 'build.yml', checks: ['build'], paths: null },
  {
    workflow: 'codeql.yml',
    checks: ['Analyze (actions)', 'Analyze (csharp)'],
    paths: null,
  },
  { workflow: 'sonarcloud.yml', checks: ['analyze'], paths: null },
];

export class MergeGuardError extends Error {}

// The checked-in filters use only literal paths, * and **. GitHub path filters
// include dotfiles; Node's filesystem glob matcher excludes them by default.
// Refuse unsupported syntax if the workflow policy changes in the future.
export function matchesWorkflowPath(path, glob) {
  if (['!', '?', '[', ']', '{', '}', '\\'].some(char => glob.includes(char)))
    throw new MergeGuardError('Unsupported workflow path pattern: ' + glob);
  let pattern = '^';
  for (let index = 0; index < glob.length; index++) {
    const character = glob[index];
    if (character === '*') {
      if (glob[index + 1] === '*') {
        index++;
        if (glob[index + 1] === '/') {
          index++;
          pattern += '(?:.*/)?';
        } else pattern += '.*';
      } else pattern += '[^/]*';
    } else {
      pattern += '^$+?.()|'.includes(character) ? '\\' + character : character;
    }
  }
  // `s`: Git filenames may contain a line feed, which `.` must match.
  return new RegExp(pattern + '$', 's').test(path);
}

export function parseArgs(args) {
  const options = { merge: false };
  for (let index = 0; index < args.length; index++) {
    const flag = args[index];
    if (flag === '--merge' && !options.merge) {
      options.merge = true;
    } else if (
      (flag === '--pr' || flag === '--expected-head') &&
      !Object.hasOwn(options, flag)
    ) {
      const value = args[++index];
      if (!value || value.startsWith('--'))
        throw new MergeGuardError(flag + ' requires a value');
      options[flag] = value;
    } else {
      throw new MergeGuardError('Unknown or repeated argument: ' + flag);
    }
  }
  if (!/^[1-9][0-9]*$/.test(options['--pr'] ?? ''))
    throw new MergeGuardError('--pr requires a positive pull request number');
  if (!SHA.test(options['--expected-head'] ?? ''))
    throw new MergeGuardError('--expected-head requires the reviewed full SHA');
  return {
    number: options['--pr'],
    expectedHead: options['--expected-head'],
    merge: options.merge,
  };
}

// REPOSITORY lives on github.com. Pin the host so GH_HOST or the current
// checkout's remote cannot send the request to another GitHub instance.
export function ghApiArgs(endpoint, method = 'GET') {
  const args = ['api', '--hostname', 'github.com', '--method', method];
  if (method === 'GET') args.push('--paginate', '--slurp');
  else args.push('--input', '-');
  args.push(endpoint);
  return args;
}

export function ghApi(endpoint, { method = 'GET', body } = {}) {
  const args = ghApiArgs(endpoint, method);
  let raw;
  try {
    raw = execFileSync('gh', args, {
      input: body === undefined ? undefined : JSON.stringify(body),
      encoding: 'utf8',
      maxBuffer: 32 * 1024 * 1024,
      windowsHide: true,
    });
  } catch {
    throw new MergeGuardError('GitHub API request failed: ' + endpoint);
  }
  try {
    return JSON.parse(raw);
  } catch {
    throw new MergeGuardError('GitHub returned invalid JSON: ' + endpoint);
  }
}

function pages(value, label) {
  if (!Array.isArray(value) || value.length === 0)
    throw new MergeGuardError('Incomplete ' + label + ' response');
  return value;
}

function collection(value, key) {
  const chunks = pages(value, key);
  const total = chunks[0]?.total_count;
  if (
    !Number.isSafeInteger(total) ||
    total < 0 ||
    chunks.some(chunk => !Array.isArray(chunk[key]))
  )
    throw new MergeGuardError('Malformed ' + key + ' response');
  const rows = chunks.flatMap(chunk => chunk[key]);
  if (
    rows.length !== total ||
    chunks.some(chunk => chunk.total_count !== total) ||
    rows.some(row => !Number.isSafeInteger(row.id) || row.id <= 0) ||
    new Set(rows.map(row => row.id)).size !== rows.length
  )
    throw new MergeGuardError('Incomplete or changing ' + key + ' response');
  return rows;
}

const REVIEW_THREADS_QUERY = `query($owner: String!, $name: String!, $number: Int!, $after: String) {
  repository(owner: $owner, name: $name) {
    pullRequest(number: $number) {
      reviewThreads(first: 100, after: $after) {
        totalCount
        pageInfo { hasNextPage endCursor }
        nodes { id isResolved path line comments(first: 1) { nodes { author { login } } } }
      }
    }
  }
}`;

// Unresolved review threads block a merge whoever opened them, bots included:
// on 2026-11-11 three PRs merged past open Sourcery threads. Outdated threads
// still count; resolve them on GitHub once they are handled.
export async function reviewThreads(api, number) {
  const [owner, name] = REPOSITORY.split('/');
  const threads = [];
  let after = null;
  let total;
  for (let page = 0; page < 50; page++) {
    const response = await api('graphql', {
      method: 'POST',
      body: {
        query: REVIEW_THREADS_QUERY,
        variables: { owner, name, number: Number(number), after },
      },
    });
    const connection = response?.data?.repository?.pullRequest?.reviewThreads;
    if (
      !connection ||
      !Array.isArray(connection.nodes) ||
      !Number.isSafeInteger(connection.totalCount) ||
      (total !== undefined && connection.totalCount !== total) ||
      connection.nodes.some(
        thread =>
          typeof thread?.id !== 'string' ||
          typeof thread.isResolved !== 'boolean'
      )
    )
      throw new MergeGuardError('Malformed review threads response');
    total = connection.totalCount;
    threads.push(...connection.nodes);
    if (!connection.pageInfo?.hasNextPage) {
      if (
        threads.length !== total ||
        new Set(threads.map(thread => thread.id)).size !== threads.length
      )
        throw new MergeGuardError('Incomplete or changing review threads');
      return threads;
    }
    after = connection.pageInfo.endCursor;
    if (typeof after !== 'string')
      throw new MergeGuardError('Malformed review threads pagination');
  }
  throw new MergeGuardError('Too many review thread pages');
}

export async function snapshot(api, number) {
  const root = 'repos/' + REPOSITORY;
  const [pull] = pages(await api(root + '/pulls/' + number), 'pull request');
  if (
    !pull ||
    !SHA.test(pull.head?.sha ?? '') ||
    !SHA.test(pull.base?.sha ?? '')
  )
    throw new MergeGuardError('Malformed pull request identity');
  // Query the branch itself instead of trusting the PR's cached base identity.
  // A mismatch is a refusal, never permission to merge against a stale base.
  const [main] = pages(await api(root + '/branches/main'), 'main branch');
  if (main?.name !== 'main' || !SHA.test(main.commit?.sha ?? ''))
    throw new MergeGuardError('Malformed main branch identity');
  const base = main.commit.sha;
  if (pull.base.sha !== base)
    throw new MergeGuardError('PR base differs from the current main commit');
  const commit = root + '/commits/' + pull.head.sha;
  const [
    filesResponse,
    runsResponse,
    statusResponse,
    compareResponse,
    threads,
  ] = await Promise.all([
    api(root + '/pulls/' + number + '/files?per_page=100'),
    api(commit + '/check-runs?filter=latest&per_page=100'),
    api(commit + '/status?per_page=100'),
    api(root + '/compare/' + base + '...' + pull.head.sha),
    reviewThreads(api, number),
  ]);
  const filePages = pages(filesResponse, 'changed files');
  if (filePages.some(chunk => !Array.isArray(chunk)))
    throw new MergeGuardError('Malformed changed files response');
  const files = filePages.flat();
  if (
    !Number.isSafeInteger(pull.changed_files) ||
    files.length !== pull.changed_files ||
    files.some(file => typeof file.filename !== 'string') ||
    new Set(files.map(file => file.filename)).size !== files.length
  )
    throw new MergeGuardError('Incomplete or changing changed files response');
  const statuses = collection(statusResponse, 'statuses');
  if (statusResponse.some(page => page.sha !== pull.head.sha))
    throw new MergeGuardError('Commit status response has a different head');
  const [comparison] = pages(compareResponse, 'branch comparison');
  if (
    comparison?.status !== 'ahead' ||
    comparison.behind_by !== 0 ||
    comparison.base_commit?.sha !== base ||
    comparison.merge_base_commit?.sha !== base
  )
    throw new MergeGuardError('PR head must include the current main commit');
  return {
    pull,
    files,
    checks: collection(runsResponse, 'check_runs'),
    statuses,
    threads,
  };
}

export function assertReady(state, expectedHead) {
  const { pull, files, checks, statuses, threads } = state;
  const reasons = [];
  if (pull.state !== 'open' || pull.draft !== false)
    reasons.push('PR must be open and ready for review');
  if (!Object.hasOwn(pull, 'auto_merge') || pull.auto_merge !== null)
    reasons.push(
      'Auto-merge must be confirmed disabled before guarded merging'
    );
  if (pull.head.sha !== expectedHead)
    reasons.push('PR head differs from the reviewed SHA');
  if (pull.base.ref !== 'main' || pull.base.repo?.full_name !== REPOSITORY)
    reasons.push('PR must target ' + REPOSITORY + ':main');
  if (pull.mergeable !== true || pull.mergeable_state !== 'clean')
    reasons.push('GitHub merge state is not clean: ' + pull.mergeable_state);
  const paths = files.flatMap(file =>
    file.previous_filename
      ? [file.filename, file.previous_filename]
      : [file.filename]
  );
  const required = WORKFLOW_GATES.filter(
    gate =>
      gate.paths === null ||
      paths.some(path =>
        gate.paths.some(glob => matchesWorkflowPath(path, glob))
      )
  ).flatMap(gate => gate.checks);
  for (const name of required) {
    const trusted = checks.filter(
      check => check.name === name && check.app?.slug === 'github-actions'
    );
    if (
      trusted.length === 0 ||
      trusted.some(
        check =>
          check.head_sha !== expectedHead ||
          check.status !== 'completed' ||
          check.conclusion !== 'success'
      )
    )
      reasons.push('Required GitHub Actions check is not successful: ' + name);
  }
  for (const check of checks) {
    if (
      typeof check.name !== 'string' ||
      check.head_sha !== expectedHead ||
      check.status !== 'completed' ||
      !['success', 'neutral', 'skipped'].includes(check.conclusion)
    )
      reasons.push('Check is not green: ' + (check.name ?? '(unnamed)'));
  }
  for (const status of statuses) {
    if (typeof status.context !== 'string' || status.state !== 'success')
      reasons.push('Commit status is not successful: ' + status.context);
  }
  if (!Array.isArray(threads))
    reasons.push('Review thread evidence is missing');
  else
    for (const thread of threads.filter(row => row.isResolved !== true)) {
      const author = thread.comments?.nodes?.[0]?.author?.login ?? 'unknown';
      const where = thread.path
        ? thread.path + (thread.line ? ':' + thread.line : '')
        : 'conversation';
      reasons.push('Unresolved review thread (' + author + ') at ' + where);
    }
  if (reasons.length)
    throw new MergeGuardError('Merge refused:\n- ' + reasons.join('\n- '));
  return { head: pull.head.sha, base: pull.base.sha, required };
}

export async function runGuard({ api = ghApi, number, expectedHead, merge }) {
  const first = assertReady(await snapshot(api, number), expectedHead);
  if (!merge) return { ready: true, merged: false, ...first };
  // Re-read the full evidence immediately before mutation. Never silently
  // substitute another head/base after CI was checked.
  const final = assertReady(await snapshot(api, number), expectedHead);
  if (first.base !== final.base)
    throw new MergeGuardError('Base changed during the merge preflight');
  const result = await api(
    'repos/' + REPOSITORY + '/pulls/' + number + '/merge',
    {
      method: 'PUT',
      body: { sha: expectedHead, merge_method: 'merge' },
    }
  );
  if (result?.merged !== true || !SHA.test(result.sha ?? ''))
    throw new MergeGuardError('GitHub did not confirm a completed merge');
  return { ready: true, merged: true, sha: result.sha, ...final };
}

if (isMainModule(import.meta.url)) {
  try {
    console.log(
      JSON.stringify(await runGuard(parseArgs(process.argv.slice(2))))
    );
  } catch (error) {
    console.error(
      error instanceof MergeGuardError
        ? error.message
        : 'Merge guard failed; no merge readiness is established'
    );
    process.exitCode = 1;
  }
}
