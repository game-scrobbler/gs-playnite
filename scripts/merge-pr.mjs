#!/usr/bin/env node

// This guards the agent merge path. Only GitHub branch protection can enforce
// the same policy against the web UI and clients that do not use this script.
import { execFileSync } from 'node:child_process';

import { evaluateCrossModelReview } from './lib/cross-model-review.mjs';
import { isMainModule } from './lib/is-main.mjs';

export const REPOSITORY = 'game-scrobbler/gs-playnite';
const SHA = /^[a-f0-9]{40}$/;

// Keep these in sync with the PR workflows; the policy test checks both their
// job names and path filters. A missing check is a refusal, never a green run.
// gs-playnite's PR workflows have no path filters. SonarCloud's `analyze` job
// is skipped for fork PRs (no SONAR_TOKEN), so a fork PR is refused here and
// needs a person.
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

// The checks the changed paths require. Every gate pattern is validated first,
// so an unsupported pattern refuses even when no changed path reaches it.
export function requiredWorkflowChecks(paths, gates = WORKFLOW_GATES) {
  for (const gate of gates)
    for (const glob of gate.paths ?? []) matchesWorkflowPath('', glob);
  return gates
    .filter(
      gate =>
        gate.paths === null ||
        paths.some(path =>
          gate.paths.some(glob => matchesWorkflowPath(path, glob))
        )
    )
    .flatMap(gate => gate.checks);
}

// The checked-in filters use only literal paths, * and **. GitHub path filters
// include dotfiles; Node's filesystem glob matcher excludes them by default.
// Refuse unsupported syntax if the workflow policy changes in the future.
export function matchesWorkflowPath(path, glob) {
  // `+` repeats the previous character in GitHub patterns; it is refused too.
  if (
    ['!', '?', '+', '[', ']', '{', '}', '\\'].some(char => glob.includes(char))
  )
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

export function parseArgs(args, env = process.env) {
  // Unset (or empty) keeps the default. Any other value than true or false is
  // refused, so a misspelled opt-in ("True", "1") cannot silently drop the gate.
  const crossModelEnv = env?.GS_MERGE_REQUIRE_CROSS_MODEL;
  if (![undefined, '', 'true', 'false'].includes(crossModelEnv))
    throw new MergeGuardError(
      'GS_MERGE_REQUIRE_CROSS_MODEL must be true or false, not ' +
        JSON.stringify(crossModelEnv)
    );
  const options = {
    merge: false,
    requireCrossModel: crossModelEnv === 'true',
  };
  let flagSet = false;
  for (let index = 0; index < args.length; index++) {
    const flag = args[index];
    if (flag === '--merge' && !options.merge) {
      options.merge = true;
    } else if (flag === '--require-cross-model' && !flagSet) {
      options.requireCrossModel = true;
      flagSet = true;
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
    requireCrossModel: options.requireCrossModel,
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

// A stalled `gh` process must not hold the guard forever: each call is killed
// after this bound. A timed-out read fails the check; a timed-out merge
// request is resolved by reading the PR, or reported as unknown.
export const GH_API_TIMEOUT_MS = 120_000;

export function ghApi(
  endpoint,
  { method = 'GET', body } = {},
  exec = execFileSync
) {
  const args = ghApiArgs(endpoint, method);
  let raw;
  try {
    raw = exec('gh', args, {
      input: body === undefined ? undefined : JSON.stringify(body),
      encoding: 'utf8',
      maxBuffer: 32 * 1024 * 1024,
      windowsHide: true,
      timeout: GH_API_TIMEOUT_MS,
      killSignal: 'SIGKILL',
    });
  } catch (error) {
    throw new MergeGuardError(
      'GitHub API request ' +
        (error?.code === 'ETIMEDOUT' ? 'timed out' : 'failed') +
        ': ' +
        endpoint
    );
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
      headRefOid
      reviewDecision
      reviewThreads(first: 100, after: $after) {
        totalCount
        pageInfo { hasNextPage endCursor }
        nodes { id isResolved path line comments(first: 1) { nodes { author { login } } } }
      }
    }
  }
}`;

const POSITIVE_ID = id => Number.isSafeInteger(id) && id > 0;

// Claude Code cloud sessions cannot reach GraphQL, but they have a REST route
// that lists threads without pagination metadata or authors. Its list counts
// as evidence only when every review comment on the PR belongs to exactly one
// listed thread; anything else is a refusal. Authors come from the first
// comment of each thread. Thread ids carry a prefix so they never collide
// with GraphQL node ids. The thread list is read again after the comments,
// and each thread's comment ids and resolved state must match the first read,
// so a thread reopened meanwhile is not reported with its earlier resolved
// state. The head is checked after that second read.
async function restThreadRows(api, root) {
  const threadPages = await api(root + '/ccr/review_threads');
  if (
    !Array.isArray(threadPages) ||
    threadPages.some(chunk => !Array.isArray(chunk))
  )
    throw new MergeGuardError('Malformed REST review threads response');
  const rows = threadPages.flat();
  if (
    rows.some(
      thread =>
        typeof thread?.resolved !== 'boolean' ||
        !Array.isArray(thread.comment_ids) ||
        thread.comment_ids.length === 0 ||
        !thread.comment_ids.every(POSITIVE_ID) ||
        (thread.path !== null && typeof thread.path !== 'string') ||
        (thread.line !== null && !Number.isSafeInteger(thread.line))
    )
  )
    throw new MergeGuardError('Malformed REST review threads response');
  return rows;
}

const restThreadStates = rows =>
  rows
    .map(thread => JSON.stringify([thread.comment_ids, thread.resolved]))
    .sort()
    .join('\n');

export async function restReviewThreads(api, number, expectedHead) {
  const root = 'repos/' + REPOSITORY + '/pulls/' + number;
  const [rows, commentPages] = await Promise.all([
    restThreadRows(api, root),
    api(root + '/comments?per_page=100'),
  ]);
  if (
    !Array.isArray(commentPages) ||
    commentPages.some(chunk => !Array.isArray(chunk))
  )
    throw new MergeGuardError('Malformed REST review threads response');
  const comments = commentPages.flat();
  if (comments.some(comment => !POSITIVE_ID(comment?.id)))
    throw new MergeGuardError('Malformed REST review threads response');
  const authors = new Map(
    comments.map(comment => [comment.id, comment.user?.login])
  );
  const threaded = rows.flatMap(thread => thread.comment_ids);
  if (
    authors.size !== comments.length ||
    new Set(threaded).size !== threaded.length ||
    threaded.length !== comments.length ||
    threaded.some(id => !authors.has(id))
  )
    throw new MergeGuardError('Incomplete or changing review threads');
  if (
    restThreadStates(await restThreadRows(api, root)) !== restThreadStates(rows)
  )
    throw new MergeGuardError('Incomplete or changing review threads');
  // The head is read last, after every thread read, so a push that lands
  // while the threads are being read is not missed.
  if (expectedHead !== undefined) {
    const [pull] = pages(await api(root), 'pull request');
    if (pull?.head?.sha !== expectedHead)
      throw new MergeGuardError(
        'PR head changed while checking review threads'
      );
  }
  return rows.map(thread => {
    const login = authors.get(thread.comment_ids[0]);
    return {
      id: 'rest:' + thread.comment_ids[0],
      isResolved: thread.resolved,
      path: thread.path,
      line: thread.line,
      comments: {
        nodes: [{ author: typeof login === 'string' ? { login } : null }],
      },
    };
  });
}

const threadStates = threads =>
  threads
    .map(thread => JSON.stringify([thread.id, thread.isResolved]))
    .sort()
    .join('\n');

// Unresolved review threads block a merge whoever opened them, bots included:
// on 2026-11-11 three PRs merged past open Sourcery threads. Outdated threads
// still count; resolve them on GitHub once they are handled.
export async function reviewThreads(
  api,
  number,
  expectedHead,
  inspectPull,
  readRest = inspectPull ? undefined : restReviewThreads,
  confirm = true
) {
  const [owner, name] = REPOSITORY.split('/');
  const threads = [];
  const cursors = new Set();
  let after = null;
  let total;
  for (let page = 0; page < 50; page++) {
    const request = {
      method: 'POST',
      body: {
        query: REVIEW_THREADS_QUERY,
        variables: { owner, name, number: Number(number), after },
      },
    };
    let response;
    if (page > 0 || !readRest) response = await api('graphql', request);
    else {
      // Only a failed first request switches to REST: a caller that needs
      // GraphQL-only fields and a failure partway through the
      // pages still refuse.
      try {
        response = await api('graphql', request);
      } catch {
        return readRest(api, number, expectedHead);
      }
    }
    const pull = response?.data?.repository?.pullRequest;
    if (expectedHead !== undefined && pull?.headRefOid !== expectedHead)
      throw new MergeGuardError(
        'PR head changed while checking review threads'
      );
    inspectPull?.(pull);
    const connection = pull?.reviewThreads;
    if (
      response?.errors ||
      !connection ||
      !Array.isArray(connection.nodes) ||
      !Number.isSafeInteger(connection.totalCount) ||
      typeof connection.pageInfo?.hasNextPage !== 'boolean' ||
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
    if (!connection.pageInfo.hasNextPage) {
      if (
        threads.length !== total ||
        new Set(threads.map(thread => thread.id)).size !== threads.length
      )
        throw new MergeGuardError('Incomplete or changing review threads');
      // A thread on an earlier page can be reopened while later pages are
      // read. Read every page once more (GraphQL only) and refuse unless
      // each thread's resolution is unchanged, as the REST route does.
      if (page > 0 && confirm) {
        const again = await reviewThreads(
          api,
          number,
          expectedHead,
          inspectPull,
          null,
          false
        );
        if (threadStates(again) !== threadStates(threads))
          throw new MergeGuardError(
            'Review threads changed while their pages were read'
          );
      }
      return threads;
    }
    after = connection.pageInfo.endCursor;
    if (typeof after !== 'string' || !after || cursors.has(after))
      throw new MergeGuardError('Malformed review threads pagination');
    cursors.add(after);
  }
  throw new MergeGuardError('Too many review thread pages');
}

export async function reviewThreadSnapshot(
  api,
  number,
  expectedHead,
  readRest
) {
  let reviewDecision;
  let decisionChanged = false;
  const threads = await reviewThreads(
    api,
    number,
    expectedHead,
    pull => {
      if (
        ![null, 'APPROVED', 'CHANGES_REQUESTED', 'REVIEW_REQUIRED'].includes(
          pull.reviewDecision
        )
      )
        throw new MergeGuardError('GitHub returned an unknown review decision');
      decisionChanged ||=
        reviewDecision !== undefined && reviewDecision !== pull.reviewDecision;
      reviewDecision = pull.reviewDecision;
    },
    readRest
  );
  return { threads, reviewDecision, decisionChanged };
}

const LATEST_WRITER_REVIEWS_QUERY = `query($owner: String!, $name: String!, $number: Int!, $after: String) {
  repository(owner: $owner, name: $name) {
    pullRequest(number: $number) {
      headRefOid
      reviewDecision
      latestOpinionatedReviews(first: 100, after: $after, writersOnly: true) {
        totalCount
        pageInfo { hasNextPage endCursor }
        nodes { id state }
      }
    }
  }
}`;

export async function writerRequestedChanges(api, number, expectedHead) {
  const [owner, name] = REPOSITORY.split('/');
  const seen = new Set();
  const cursors = new Set();
  let total;
  let after = null;
  for (let page = 0; page < 20; page++) {
    const response = await api('graphql', {
      method: 'POST',
      body: {
        query: LATEST_WRITER_REVIEWS_QUERY,
        variables: { owner, name, number: Number(number), after },
      },
    });
    const pull = response?.data?.repository?.pullRequest;
    const reviews = pull?.latestOpinionatedReviews;
    if (
      response?.errors ||
      pull?.headRefOid !== expectedHead ||
      pull?.reviewDecision !== null ||
      !Array.isArray(reviews?.nodes) ||
      !Number.isSafeInteger(reviews.totalCount) ||
      (total !== undefined && reviews.totalCount !== total) ||
      typeof reviews.pageInfo?.hasNextPage !== 'boolean'
    )
      throw new MergeGuardError(
        'GitHub returned incomplete or changing writer reviews'
      );
    total = reviews.totalCount;
    for (const review of reviews.nodes) {
      if (
        typeof review?.id !== 'string' ||
        !review.id ||
        seen.has(review.id) ||
        ![
          'APPROVED',
          'CHANGES_REQUESTED',
          'COMMENTED',
          'DISMISSED',
          'PENDING',
        ].includes(review.state)
      )
        throw new MergeGuardError('GitHub returned malformed writer reviews');
      if (review.state === 'CHANGES_REQUESTED') return true;
      seen.add(review.id);
    }
    if (!reviews.pageInfo.hasNextPage && seen.size === total) return false;
    const next = reviews.pageInfo.endCursor;
    if (
      !reviews.pageInfo.hasNextPage ||
      seen.size >= total ||
      typeof next !== 'string' ||
      !next ||
      cursors.has(next)
    )
      throw new MergeGuardError(
        'GitHub returned incomplete writer review pagination'
      );
    cursors.add(next);
    after = next;
  }
  throw new MergeGuardError('Too many writer review pages');
}

async function restChangesRequested(api, number) {
  const result = await api(
    'repos/' + REPOSITORY + '/pulls/' + number + '/reviews?per_page=100'
  );
  const chunks = pages(result, 'REST reviews');
  if (chunks.some(chunk => !Array.isArray(chunk)))
    throw new MergeGuardError('Malformed REST reviews');
  const seen = new Set();
  const approvals = new Map();
  const requests = [];
  for (const review of chunks.flat()) {
    if (
      !POSITIVE_ID(review?.id) ||
      seen.has(review.id) ||
      ![
        'APPROVED',
        'CHANGES_REQUESTED',
        'COMMENTED',
        'DISMISSED',
        'PENDING',
      ].includes(review.state)
    )
      throw new MergeGuardError('Malformed REST reviews');
    seen.add(review.id);
    if (review.state === 'CHANGES_REQUESTED') requests.push(review);
    if (review.state === 'APPROVED' && POSITIVE_ID(review.user?.id)) {
      const submittedAt = Date.parse(review.submitted_at);
      if (Number.isFinite(submittedAt)) {
        const reviewer = review.user.id;
        approvals.set(
          reviewer,
          Math.max(submittedAt, approvals.get(reviewer) ?? -Infinity)
        );
      }
    }
  }
  // If author identity or order is ambiguous, keep the change request active.
  const outstanding = requests.filter(review => {
    const submittedAt = Date.parse(review.submitted_at);
    return (
      !POSITIVE_ID(review.user?.id) ||
      !Number.isFinite(submittedAt) ||
      !(approvals.get(review.user.id) > submittedAt)
    );
  });
  // GraphQL counts only reviewers with write access (writersOnly), and GitHub
  // lets read-only users request changes. Match that here: a confirmed
  // nonwriter's request does not block. A request whose author cannot be
  // identified, or whose write access cannot be confirmed either way, still
  // refuses the merge.
  const reviewers = new Map();
  for (const review of outstanding) {
    const login = review.user?.login;
    if (!POSITIVE_ID(review.user?.id) || typeof login !== 'string' || !login)
      return true;
    reviewers.set(review.user.id, login);
  }
  const access = await Promise.all(
    [...reviewers].map(([id, login]) => reviewerCanWrite(api, id, login))
  );
  return access.includes(true);
}

const WRITE_PERMISSIONS = new Set(['admin', 'maintain', 'write']);
const NONWRITE_PERMISSIONS = new Set(['triage', 'read', 'none']);

async function reviewerCanWrite(api, id, login) {
  const unknown =
    'Could not confirm whether ' +
    login +
    ', who requested changes, has write access; GraphQL or the collaborator permission API is required';
  let response;
  try {
    response = await api(
      'repos/' +
        REPOSITORY +
        '/collaborators/' +
        encodeURIComponent(login) +
        '/permission'
    );
  } catch {
    throw new MergeGuardError(unknown);
  }
  const [entry] = Array.isArray(response) ? response : [];
  if (entry?.user?.id !== id) throw new MergeGuardError(unknown);
  if (WRITE_PERMISSIONS.has(entry.permission)) return true;
  if (NONWRITE_PERMISSIONS.has(entry.permission)) return false;
  throw new MergeGuardError(unknown);
}

export async function readReviewState(api, number, expectedHead) {
  let restRequested;
  const readRest = async () => {
    const [threads, requested] = await Promise.all([
      restReviewThreads(api, number, expectedHead),
      restChangesRequested(api, number),
    ]);
    restRequested = requested;
    return threads;
  };
  const { threads, reviewDecision, decisionChanged } =
    await reviewThreadSnapshot(api, number, expectedHead, readRest);
  if (decisionChanged)
    throw new MergeGuardError('Review decision changed while reading threads');
  const changesRequested =
    restRequested === true ||
    reviewDecision === 'CHANGES_REQUESTED' ||
    (reviewDecision === null &&
      (await writerRequestedChanges(api, number, expectedHead)));
  return { threads, changesRequested };
}

const REVIEWS_QUERY = `query($owner: String!, $name: String!, $number: Int!, $after: String) {
  repository(owner: $owner, name: $name) {
    pullRequest(number: $number) {
      baseRefOid
      headRefOid
      reviews(first: 100, after: $after) {
        totalCount
        pageInfo { hasNextPage endCursor }
        nodes {
          id state submittedAt authorAssociation authorCanPushToRepository
          author { login __typename ... on Node { id } }
          commit { oid }
        }
      }
    }
  }
}`;

// The cross-model gate reads reviews through GraphQL only. Unlike the
// review threads, it has no REST fallback, so a session without GraphQL
// (Claude Code cloud sessions) cannot run with --require-cross-model.
export const CROSS_MODEL_NEEDS_GRAPHQL =
  'Cross-model review reads reviews only through GitHub GraphQL, and the first reviews request failed';

// Every field the cross-model evaluation reads from a review.
const reviewStates = reviews =>
  reviews
    .map(review =>
      JSON.stringify([
        review.id,
        review.state,
        review.submittedAt ?? null,
        review.authorAssociation ?? null,
        review.authorCanPushToRepository ?? null,
        review.author?.login ?? null,
        review.author?.__typename ?? null,
        review.author?.id ?? null,
        review.commit?.oid ?? null,
      ])
    )
    .sort()
    .join('\n');

// A review on an earlier page can be dismissed or replaced while later pages
// are read. A multi-page read is repeated once and refuses unless every
// review is unchanged, as the thread read does.
async function pullRequestReviews(api, number, base, head) {
  const first = await pullRequestReviewPages(api, number, base, head);
  if (first.pages > 1) {
    const again = await pullRequestReviewPages(api, number, base, head);
    if (reviewStates(again.reviews) !== reviewStates(first.reviews))
      throw new MergeGuardError(
        'Pull request reviews changed while their pages were read'
      );
  }
  return first.reviews;
}

async function pullRequestReviewPages(api, number, base, head) {
  const [owner, name] = REPOSITORY.split('/');
  const reviews = [];
  const cursors = new Set();
  let after = null;
  let total;
  const incomplete = 'Incomplete or changing pull request reviews response';
  for (let page = 0; page < 50; page++) {
    let response;
    try {
      response = await api('graphql', {
        method: 'POST',
        body: {
          query: REVIEWS_QUERY,
          variables: { owner, name, number: Number(number), after },
        },
      });
    } catch (error) {
      if (page > 0) throw error;
      // Keep the cause: a failed request does not prove GraphQL is out of
      // reach, and invalid JSON or an outage needs a different response.
      throw new MergeGuardError(
        CROSS_MODEL_NEEDS_GRAPHQL +
          ' (' +
          (error instanceof MergeGuardError
            ? error.message
            : 'GitHub API request failed') +
          '). Fix that cause, or run the opt-in merge from a session that can reach GraphQL.'
      );
    }
    const pull = response?.data?.repository?.pullRequest;
    const connection = pull?.reviews;
    const pageInfo = connection?.pageInfo;
    if (
      response?.errors?.length ||
      pull?.baseRefOid !== base ||
      pull?.headRefOid !== head ||
      !Number.isSafeInteger(connection?.totalCount) ||
      connection.totalCount < 0 ||
      (total !== undefined && connection.totalCount !== total) ||
      typeof pageInfo?.hasNextPage !== 'boolean' ||
      !Array.isArray(connection.nodes) ||
      connection.nodes.length > 100 ||
      connection.nodes.some(
        review =>
          typeof review?.id !== 'string' ||
          !review.id ||
          (['APPROVED', 'COMMENTED', 'CHANGES_REQUESTED'].includes(
            review.state
          ) &&
            (typeof review.submittedAt !== 'string' ||
              !Number.isFinite(Date.parse(review.submittedAt))))
      )
    )
      throw new MergeGuardError(incomplete);
    total = connection.totalCount;
    reviews.push(...connection.nodes);
    if (!pageInfo.hasNextPage) {
      if (
        reviews.length !== total ||
        new Set(reviews.map(review => review.id)).size !== total
      )
        throw new MergeGuardError(incomplete);
      // Keep submission order, even if a review was created as a draft earlier.
      return {
        pages: page + 1,
        reviews: reviews.sort(
          (a, b) =>
            (Date.parse(a.submittedAt) || 0) - (Date.parse(b.submittedAt) || 0)
        ),
      };
    }
    after = pageInfo.endCursor;
    if (
      connection.nodes.length !== 100 ||
      reviews.length >= total ||
      typeof after !== 'string' ||
      !after ||
      cursors.has(after)
    )
      throw new MergeGuardError(incomplete);
    cursors.add(after);
  }
  throw new MergeGuardError('Too many pull request review pages');
}

function comparisonIncludesBase(comparison, base) {
  return (
    comparison?.status === 'ahead' &&
    comparison.behind_by === 0 &&
    comparison.base_commit?.sha === base &&
    comparison.merge_base_commit?.sha === base
  );
}

function comparisonCommits(chunks, pull) {
  const { sha: base } = pull.base;
  const { sha: head } = pull.head;
  const total = pull.commits;
  const incomplete = 'Incomplete or changing pull request commits response';
  if (
    !Number.isSafeInteger(total) ||
    total < 1 ||
    chunks.some(
      (page, index) =>
        !comparisonIncludesBase(page, base) ||
        page.total_commits !== total ||
        page.ahead_by !== total ||
        !Array.isArray(page.commits) ||
        page.commits.length !== Math.min(100, total - index * 100)
    )
  )
    throw new MergeGuardError(incomplete);

  const commits = chunks.flatMap(page => page.commits);
  if (
    commits.length !== total ||
    commits.at(-1)?.sha !== head ||
    commits.some(
      entry =>
        typeof entry?.sha !== 'string' ||
        !SHA.test(entry.sha) ||
        entry.sha === base ||
        !Array.isArray(entry.parents) ||
        (entry.sha === head && entry.parents.length === 0) ||
        entry.parents.some(parent => !SHA.test(parent?.sha ?? ''))
    )
  )
    throw new MergeGuardError(incomplete);

  const bySha = new Map(commits.map(entry => [entry.sha, entry]));
  const reached = new Set();
  const pending = [head];
  while (pending.length) {
    const sha = pending.pop();
    if (reached.has(sha) || !bySha.has(sha)) continue;
    reached.add(sha);
    for (const parent of bySha.get(sha).parents) pending.push(parent.sha);
  }
  if (reached.size !== total) throw new MergeGuardError(incomplete);
  return commits;
}

export async function snapshot(
  api,
  number,
  { requireCrossModel = false } = {}
) {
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
    review,
    reviews,
  ] = await Promise.all([
    api(root + '/pulls/' + number + '/files?per_page=100'),
    api(commit + '/check-runs?filter=latest&per_page=100'),
    api(commit + '/status?per_page=100'),
    // The comparison is an immutable BASE..HEAD range even if the PR's
    // branches move while commit pages are collected.
    api(
      root +
        '/compare/' +
        base +
        '...' +
        pull.head.sha +
        (requireCrossModel ? '?per_page=100' : '')
    ),
    readReviewState(api, number, pull.head.sha),
    requireCrossModel
      ? pullRequestReviews(api, number, base, pull.head.sha)
      : Promise.resolve(null),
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
  const comparisons = pages(compareResponse, 'branch comparison');
  if (!comparisonIncludesBase(comparisons[0], base))
    throw new MergeGuardError('PR head must include the current main commit');
  const result = {
    pull,
    files,
    checks: collection(runsResponse, 'check_runs'),
    statuses,
    ...review,
  };
  if (requireCrossModel) {
    result.commits = comparisonCommits(comparisons, pull);
    result.reviews = reviews;
  }
  return result;
}

// Vercel builds a preview only for commits whose git author has a seat on
// the Vercel project. For anyone else it reports exactly this status and
// builds nothing. That is "no preview was attempted", not a failed build,
// so it does not block: the owner decided on 2026-11-23 not to buy seats
// (issue 427). The match is exact on purpose. A real Vercel build failure
// has another description and still blocks, as does this description
// under any other context.
export function isBlockedVercelPreview(status) {
  return (
    status?.context === 'Vercel' &&
    status.state === 'failure' &&
    status.description === 'Deployment was blocked'
  );
}

export function assertReady(
  state,
  expectedHead,
  { requireCrossModel = false } = {}
) {
  const {
    pull,
    files,
    checks,
    statuses,
    threads,
    changesRequested,
    commits,
    reviews,
  } = state;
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
  // GitHub reports `unstable` for a failing commit status, so the exempt
  // blocked Vercel preview never lets a PR reach `clean`. Accept `unstable`
  // only when that status is present; the loops below still refuse every
  // other failing or pending check and status.
  const mergeStateOk =
    pull.mergeable_state === 'clean' ||
    (pull.mergeable_state === 'unstable' &&
      Array.isArray(statuses) &&
      statuses.some(isBlockedVercelPreview));
  if (pull.mergeable !== true || !mergeStateOk)
    reasons.push('GitHub merge state is not clean: ' + pull.mergeable_state);
  if (changesRequested === true) reasons.push('A reviewer requested changes');
  const paths = files.flatMap(file =>
    file.previous_filename
      ? [file.filename, file.previous_filename]
      : [file.filename]
  );
  const required = requiredWorkflowChecks(paths);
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
    if (isBlockedVercelPreview(status)) continue;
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
  if (requireCrossModel) {
    // A PR always has at least one commit, and every commit has a message. An
    // empty list or a missing message would hide agent trailers, so fail closed.
    // The list must also be the whole history of the checked head: as many
    // commits as the PR reports, ending at expectedHead, so a partial page or a
    // concurrent push cannot leave an agent trailer out. A repeated SHA would
    // let a partial page match the count, so every SHA must be distinct.
    const commitMessages = Array.isArray(commits)
      ? commits.map(entry => entry?.commit?.message ?? entry?.message)
      : [];
    const hasEvidence =
      Array.isArray(reviews) &&
      commitMessages.length > 0 &&
      commitMessages.every(message => typeof message === 'string') &&
      commits.every(entry => typeof entry?.sha === 'string') &&
      new Set(commits.map(entry => entry.sha)).size === commits.length &&
      commits.at(-1).sha === expectedHead &&
      Number.isSafeInteger(pull.commits) &&
      pull.commits === commits.length;
    const crossModel = evaluateCrossModelReview({
      commitMessages: hasEvidence ? commitMessages : [],
      reviews: hasEvidence ? reviews : null,
      prAuthorLogin: pull.user?.login ?? '',
      prAuthorId: pull.user?.node_id,
      prAuthorType: pull.user?.type,
      expectedHead,
      complete: hasEvidence,
    });
    if (!crossModel.satisfied) {
      reasons.push(...crossModel.reasons);
    }
  }
  if (reasons.length)
    throw new MergeGuardError('Merge refused:\n- ' + reasons.join('\n- '));
  const result = { head: pull.head.sha, base: pull.base.sha, required };
  if (requireCrossModel) {
    result.reviewAdvisory =
      'GitHub identifies reviewer accounts. Automation can use a trusted account. Review state can change after preflight while the head SHA stays unchanged.';
  }
  return result;
}

// After a merge request failed, read the PR to learn whether GitHub merged
// it anyway. Unknown stays unknown: the operator must check before retrying.
async function mergeOutcome(api, root, number) {
  let pull;
  try {
    [pull] = pages(await api(root + '/pulls/' + number), 'pull request');
  } catch {
    pull = undefined;
  }
  if (pull?.merged === true && SHA.test(pull.merge_commit_sha ?? ''))
    return { merged: true, sha: pull.merge_commit_sha };
  // An open, unmerged PR does not prove the merge failed: GitHub may still
  // be processing a request whose response was lost. Only a merge is proof.
  if (pull?.merged === false && pull.state === 'open')
    throw new MergeGuardError(
      'MERGE OUTCOME UNKNOWN: the merge request failed and GitHub still reports the PR as open and not merged, which may change while GitHub processes the request. Check PR ' +
        number +
        ' on GitHub before retrying'
    );
  throw new MergeGuardError(
    'MERGE OUTCOME UNKNOWN: the merge request failed and the PR state could not be confirmed. Check PR ' +
      number +
      ' on GitHub before retrying'
  );
}

export async function runGuard({
  api = ghApi,
  number,
  expectedHead,
  merge,
  requireCrossModel = false,
}) {
  const first = assertReady(
    await snapshot(api, number, { requireCrossModel }),
    expectedHead,
    { requireCrossModel }
  );
  if (!merge) return { ready: true, merged: false, ...first };
  // Re-read the full evidence immediately before mutation. Never silently
  // substitute another head/base after CI was checked.
  const final = assertReady(
    await snapshot(api, number, { requireCrossModel }),
    expectedHead,
    { requireCrossModel }
  );
  if (first.base !== final.base)
    throw new MergeGuardError('Base changed during the merge preflight');
  // The merge API pins only the head (`sha`); it has no base parameter, and
  // GitHub merges into whatever base the PR has when it processes the
  // request. Right before the request, read the PR and main once more: a
  // retarget, a head push or a move of main after the final snapshot
  // refuses. The window while GitHub processes the request remains; only
  // branch protection that requires up-to-date branches closes it. The merge
  // commit is checked afterwards and a mismatch is reported loudly.
  const root = 'repos/' + REPOSITORY;
  const [current] = pages(await api(root + '/pulls/' + number), 'pull request');
  if (
    current?.head?.sha !== expectedHead ||
    current.base?.ref !== 'main' ||
    current.base.repo?.full_name !== REPOSITORY ||
    current.state !== 'open' ||
    current.draft !== false ||
    !Object.hasOwn(current, 'auto_merge') ||
    current.auto_merge !== null
  )
    throw new MergeGuardError(
      'PR head, base or state changed after the final merge preflight'
    );
  const [main] = pages(await api(root + '/branches/main'), 'main branch');
  if (main?.name !== 'main' || main.commit?.sha !== final.base)
    throw new MergeGuardError('main moved after the final merge preflight');
  let result;
  try {
    result = await api(root + '/pulls/' + number + '/merge', {
      method: 'PUT',
      body: { sha: expectedHead, merge_method: 'merge' },
    });
  } catch {
    // A failed request may still have merged (a lost response). Ask GitHub
    // which it was instead of reporting a failure that may be false.
    result = await mergeOutcome(api, root, number);
  }
  if (result?.merged !== true || !SHA.test(result.sha ?? ''))
    throw new MergeGuardError('GitHub did not confirm a completed merge');
  const unverified =
    'MERGED, BUT NOT AS CHECKED: merge commit ' +
    result.sha +
    ' must have parents ' +
    final.base +
    ' (checked main) and ' +
    expectedHead +
    ' (reviewed head). Inspect main now and revert the merge if it landed elsewhere or on a newer main';
  let landed;
  try {
    [landed] = pages(
      await api(root + '/commits/' + result.sha),
      'merge commit'
    );
  } catch {
    throw new MergeGuardError(
      unverified + ' (the merge commit could not be read)'
    );
  }
  const parents = Array.isArray(landed?.parents)
    ? landed.parents.map(parent => parent?.sha)
    : [];
  if (
    landed?.sha !== result.sha ||
    parents.length !== 2 ||
    parents[0] !== final.base ||
    parents[1] !== expectedHead
  )
    throw new MergeGuardError(
      unverified + ' (found parents ' + (parents.join(', ') || 'none') + ')'
    );
  // The same parents also fit a merge into another branch at the same commit
  // after a retarget, so the merge commit must be on main too: main equals
  // it or descends from it.
  let onMain;
  try {
    [onMain] = pages(
      await api(root + '/compare/' + result.sha + '...main'),
      'merge destination'
    );
  } catch {
    throw new MergeGuardError(
      unverified + ' (could not confirm that main contains the merge commit)'
    );
  }
  if (
    onMain?.base_commit?.sha !== result.sha ||
    !['identical', 'ahead'].includes(onMain.status) ||
    onMain.behind_by !== 0
  )
    throw new MergeGuardError(
      unverified + ' (main does not contain the merge commit)'
    );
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
