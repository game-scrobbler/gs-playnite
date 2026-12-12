/**
 * Cross-model review evaluation for the repository merge guard (`scripts/merge-pr.mjs`).
 *
 * Enforces the #427 and #412 review invariants:
 * - Unidentified / null / deleted review authors NEVER count as human (fail closed).
 * - Approvals are bound to the exact reviewed head commit (`expectedHead`); a push
 *   invalidates earlier approvals.
 * - `CHANGES_REQUESTED` on any commit blocks until superseded by a later
 *   `APPROVED` from the same identified reviewer on `expectedHead` (or dismissed,
 *   which GitHub reports as `DISMISSED`). A change request from an unidentified
 *   author can never be superseded, so it blocks until dismissed.
 * - An agent-authored PR (identified by `Co-Authored-By` trailers) requires either
 *   a non-author GitHub User's `APPROVED` review (from an owner, member or
 *   collaborator of the repository) or a review from a known
 *   different model family on `expectedHead`. Unknown author families require an
 *   approval from a trusted user account. GitHub identifies the account, which
 *   may be operated by a person or by a process using its credentials.
 */

export const FAMILY_UNKNOWN = 'unknown';

export const TRAILER_DOMAINS = {
  'anthropic.com': 'anthropic',
  'openai.com': 'openai',
  'google.com': 'google',
  'cursor.com': 'cursor',
  'cursor.sh': 'cursor',
  'x.ai': 'xai',
};

/**
 * Model keywords, matched against whole words of a trailer name. Agents whose
 * model family varies per run (Copilot, Windsurf, Devin) map to `FAMILY_UNKNOWN`,
 * so they still count as agent authors and need a trusted user account approval.
 */
// Hyphenated model IDs (`claude-opus-5-5`, `gemini-2.5-pro`, `gpt-5-codex`,
// `codex-mini-latest`, `grok-4`) count as their family. A word that only
// begins with a shared model word, such as `gemini-smith` or `opus-magnum`,
// is not a model ID: those words take a version or a known tier first.
export const TRAILER_NAMES = [
  [
    /^(?:claude(?:-[\w.]+)*|anthropic|(?:sonnet|opus|haiku)(?:-\d[\w.]*(?:-[\w.]+)*)?|fable)$/i,
    'anthropic',
  ],
  [
    /^(?:gpt(?:-[\w.]+)*|chatgpt|codex(?:-[\w.]+)*|openai|o[134](?:-[\w]+)*)$/i,
    'openai',
  ],
  [
    /^(?:gemini(?:-(?:\d[\w.]*|pro|flash|ultra|nano|exp)(?:-[\w.]+)*)?|google|antigravity|jules)$/i,
    'google',
  ],
  [/^cursor$/i, 'cursor'],
  [/^(?:grok(?:-[\w.]+)*|xai)$/i, 'xai'],
  [/^(?:copilot|windsurf|devin)$/i, FAMILY_UNKNOWN],
];

// Words that may follow a model keyword in a model name ("Claude Opus 5.5",
// "GPT-5 Codex", "Gemini Code Assist", "GitHub Copilot", "Windsurf Cascade").
// A single bare keyword with an unfamiliar word may be a person's name
// ("Claude Martin").
const MODEL_QUALIFIER =
  /^(?:code|assist|agent|assistant|cli|github|cascade|pro|flash|lite|mini|nano|turbo|max|preview|thinking|extended|deep|think|neon|v?\d[\w.-]*)$/i;

const UNAMBIGUOUS_MODEL =
  /^(?:chatgpt|gpt-[\w.]+|grok-[\w.]+|o[134]-[\w-]+|(?:claude|gemini|sonnet|opus|haiku)-\d[\w.-]*)$/i;
const MODEL_VERSION = /^v?\d+(?:\.\d+)+$/i;

function keywordFamily(word) {
  for (const [pattern, family] of TRAILER_NAMES) {
    if (pattern.test(word)) {
      return family;
    }
  }
  return null;
}

/**
 * Keep all named families when the name supplies model evidence or the address
 * independently identifies an agent. Ignore ambiguous standalone human names.
 */
function modelNameFamilies(name, knownAddress) {
  // Each closed parenthesized part is read as a name of its own, so
  // `Cursor (Claude Opus 5.5)` names both families while `(1M context)` adds
  // nothing; the rest of the name is read without it.
  const { outer, groups } = nameParts(String(name ?? ''));
  const families = new Set();
  for (const part of [outer, ...groups])
    for (const family of partFamilies(part, knownAddress)) families.add(family);
  return [...families];
}

// Split a name into its text outside parentheses and each closed
// parenthesized group, in one forward pass, nested groups included. An
// unmatched `(` stays text.
function nameParts(name) {
  let outer = '';
  const groups = [];
  // Each open parenthesis starts a group; a nested group is a part of its
  // own, so `Cursor (claude-opus-5-5 (1M context))` yields `claude-opus-5-5`
  // and `1M context`. A parenthesis never closed stays in the text around it.
  const open = [];
  for (const char of name) {
    if (char === '(') {
      open.push('');
    } else if (char === ')' && open.length) {
      groups.push(open.pop());
      if (open.length) open[open.length - 1] += ' ';
      else outer += ' ';
    } else if (open.length) open[open.length - 1] += char;
    else outer += char;
  }
  for (const text of open) outer += '(' + text;
  return { outer, groups };
}

function partFamilies(text, knownAddress) {
  const words = text.split(/\s+/).filter(Boolean);
  const matches = words.map(keywordFamily);
  const families = matches.filter(Boolean);
  if (
    knownAddress ||
    families.length > 1 ||
    (matches[0] && MODEL_VERSION.test(words[1] ?? '')) ||
    words.some(word => UNAMBIGUOUS_MODEL.test(word)) ||
    words.every((word, index) => matches[index] || MODEL_QUALIFIER.test(word))
  ) {
    return families;
  }
  return [];
}

/**
 * Known automated reviewer accounts (login without `[bot]` or `app/`, lowercase).
 * `FAMILY_UNKNOWN` means the account is a bot whose model family cannot be
 * relied on for cross-model independence.
 */
export const REVIEWER_ACCOUNTS = {
  'chatgpt-codex-connector': { bot: true, family: 'openai' },
  cursor: { bot: true, family: 'cursor' },
  'cursor-bugbot': { bot: true, family: 'cursor' },
  'claude-code-reviewer': { bot: true, family: 'anthropic' },
  'gemini-code-assist': { bot: true, family: 'google' },
  'copilot-pull-request-reviewer': { bot: true, family: FAMILY_UNKNOWN },
  copilot: { bot: true, family: FAMILY_UNKNOWN },
  'sourcery-ai': { bot: true, family: FAMILY_UNKNOWN },
  'revix-ai-review': { bot: true, family: FAMILY_UNKNOWN },
  sentry: { bot: true, family: FAMILY_UNKNOWN },
  'sentry-io': { bot: true, family: FAMILY_UNKNOWN },
};

const accountLogin = login =>
  String(login ?? '')
    .trim()
    .toLowerCase()
    .replace(/^app\/(.+?)(?:\[bot\])?$/, '$1[bot]');

export const normalizeLogin = login =>
  accountLogin(login).replace(/\[bot\]$/, '');

const CHERRY_PICK_NOTE = /^\(cherry picked from commit [0-9a-f]{40}\)[ \t]*$/;
const SIGN_OFF = /^Signed-off-by[ \t]*:/i;
const CO_AUTHOR_FIELD = /^Co-Authored-By[ \t]*:[ \t]*(.*)$/i;
const CO_AUTHOR_IDENTITY = /^([^<>]+?)[ \t]*<([^<>\s@]+@[^<>\s@]+)>[ \t]*$/;

/**
 * An unquoted coauthor field in a commit's final paragraph declares attribution,
 * even with adjacent prose or generator metadata. Inline prose on the address
 * line is malformed. Preserve indentation when recognizing Git continuations
 * and Markdown examples.
 */
export function parseTrailers(message) {
  const lines = String(message ?? '')
    .trimEnd()
    .split(/\r?\n/);
  // Git tools may append a trailer in its own paragraph. Include preceding
  // trailer paragraphs and generator credits without consuming unrelated prose.
  const footerField =
    /^(?:[A-Za-z0-9-]+[ \t]*:|(?:\u{1F916}[ \t]+)?Generated with[ \t]+\S)/iu;
  // `git cherry-pick -x` appends its annotation in the trailer paragraph or,
  // after a paragraph Git does not read as trailers, in a paragraph of its
  // own; `-s` then adds a sign-off below it. Remove each annotation that only
  // trailers follow, and join its paragraph to the one before, restoring the
  // message's own final paragraph with Git's additions appended.
  // Git also appends `Signed-off-by` (`commit -s`, `cherry-pick -s`), in a
  // paragraph of its own when the final paragraph is not a trailer block,
  // such as a coauthor field followed by a generator note. When the message
  // ends in such a paragraph of sign-offs and annotations and the paragraph
  // before it opens with a field or ends in coauthor and other fields, drop
  // the appended paragraph so the
  // message's own final paragraph is read as written. A prose paragraph
  // that merely quotes a field stays outside the footer.
  const lastBlank = lines.findLastIndex(line => !line.trim());
  if (
    lastBlank > 0 &&
    lines
      .slice(lastBlank + 1)
      .every(line => SIGN_OFF.test(line) || CHERRY_PICK_NOTE.test(line))
  ) {
    let end = lastBlank;
    while (end > 1 && !lines[end - 1].trim()) end--;
    let start = end;
    while (start > 1 && lines[start - 1].trim()) start--;
    // The paragraph before is the message's own footer when it opens with a
    // field or ends in a run of fields that starts with a coauthor field.
    const tail = lines.slice(start, end);
    const coauthor = tail.findIndex(line => CO_AUTHOR_FIELD.test(line));
    if (
      tail.length &&
      (footerField.test(tail[0]) ||
        (coauthor !== -1 &&
          tail
            .slice(coauthor)
            .every(line => footerField.test(line) || /^[ \t]/.test(line))))
    )
      lines.length = end;
  }
  for (let index = lines.length - 1; index > 0; index--) {
    if (
      !CHERRY_PICK_NOTE.test(lines[index]) ||
      !lines.slice(index + 1).every(line => footerField.test(line))
    )
      continue;
    lines.splice(index, 1);
    let blank = index;
    while (blank > 1 && !lines[blank - 1].trim()) blank--;
    lines.splice(blank, index - blank);
    index = Math.min(index, lines.length);
  }
  let footerStart = lines.findLastIndex(line => line.trim() === '') + 1;
  if (lines.slice(footerStart).some(line => footerField.test(line))) {
    let end = footerStart - 1;
    while (end > 1) {
      while (end > 1 && !lines[end - 1].trim()) end--;
      let start = end;
      while (start > 1 && lines[start - 1].trim()) start--;
      const paragraph = lines.slice(start, end);
      if (
        !paragraph.length ||
        !footerField.test(paragraph[0]) ||
        !paragraph.every(line => footerField.test(line) || /^[ \t]/.test(line))
      )
        break;
      footerStart = start;
      end = start - 1;
    }
  }
  // Git reads trailers without regard to Markdown, so a fence that the body
  // opens and never closes must not hide the footer: it ends at the footer.
  // A fence closed inside the footer still marks its lines as an example.
  let scan = scanCoauthors(lines, footerStart, -1);
  if (scan.unclosedFence !== -1 && scan.unclosedFence < footerStart)
    scan = scanCoauthors(lines, footerStart, footerStart);
  return scan.coauthors;
}

function scanCoauthors(lines, footerStart, closeFenceAt) {
  const coauthors = [];
  let fence;
  let fenceStart = -1;
  // The commit subject itself is never a trailer.
  for (let i = 1; i < lines.length; i++) {
    const line = lines[i];
    if (i === closeFenceAt) fence = undefined;
    const marker = /^ {0,3}(`{3,}|~{3,})(.*)$/.exec(line);
    if (fence) {
      if (
        marker &&
        marker[1][0] === fence[0] &&
        marker[1].length >= fence.length &&
        !marker[2].trim()
      ) {
        fence = undefined;
      }
      continue;
    }
    if (marker && (marker[1][0] !== '`' || !marker[2].includes('`'))) {
      fence = marker[1];
      fenceStart = i;
      continue;
    }
    if (i < footerStart) continue;
    const field = CO_AUTHOR_FIELD.exec(line);
    if (!field) continue;
    let value = field[1];
    while (!value.includes('>') && /^[ \t]+\S/.test(lines[i + 1] ?? '')) {
      value += ' ' + lines[++i].trim();
    }
    const identity = CO_AUTHOR_IDENTITY.exec(value);
    if (
      identity &&
      identity[1].trim() &&
      !/\bco-authored-by\s*:/i.test(identity[1])
    ) {
      coauthors.push({ name: identity[1].trim(), email: identity[2] });
    }
  }
  return { coauthors, unclosedFence: fence ? fenceStart : -1 };
}

// Explicit automation markers only: a `[bot]` login, or a whole word `bot`,
// `agent` or `ai` in the name or email local part ("Renovate Bot",
// `ci-agent@`), or a noreply address on an `.ai` domain. Substrings of ordinary
// names (Kai, Talbot, Abbott) and other domains do not count.
function looksAutomated(name, email) {
  const [localPart, domain = ''] = email.split('@');
  if (`${name} ${localPart}`.toLowerCase().includes('[bot]')) {
    return true;
  }
  const words = `${name} ${localPart}`.toLowerCase().split(/[^a-z0-9]+/);
  if (words.some(word => word === 'bot' || word === 'agent' || word === 'ai')) {
    return true;
  }
  // A model the lists do not know follows the attribution rule with its name
  // and its vendor's noreply address (`DeepSeek V3 <noreply@deepseek.com>`):
  // a noreply mailbox on an organization's domain marks an agent of unknown
  // family. A personal mail service is no vendor, and GitHub user addresses
  // (`<id>+<login>@users.noreply.github.com`) are not noreply mailboxes, so
  // human co-authors there stay human.
  return (
    /^no-?reply$/.test(localPart) &&
    /^[a-z0-9-]+(?:\.[a-z0-9-]+)+$/.test(domain) &&
    !PERSONAL_MAIL_DOMAINS.has(domain)
  );
}

const PERSONAL_MAIL_DOMAINS = new Set([
  'gmail.com',
  'googlemail.com',
  'outlook.com',
  'hotmail.com',
  'live.com',
  'yahoo.com',
  'icloud.com',
  'me.com',
  'aol.com',
  'gmx.com',
  'proton.me',
  'protonmail.com',
]);

/**
 * Maps a `Co-Authored-By` trailer to its model families (sorted), `[FAMILY_UNKNOWN]`
 * for unrecognized automation, or `[]` for humans.
 */
export function trailerFamilies({ name, email }) {
  const loweredEmail = String(email ?? '').toLowerCase();
  const [localPart, domain = ''] = loweredEmail.split('@');
  // A provider domain and the model families named in the trailer all count, so
  // a family named beside the domain's cannot pass as an independent reviewer.
  // A provider domain alone is agent evidence, by design: the guard cannot
  // tell a provider employee's mailbox from an agent's, and counting a human
  // co-author as an agent costs one review, while the reverse skips one.
  const families = new Set();
  for (const [suffix, family] of Object.entries(TRAILER_DOMAINS)) {
    if (domain === suffix || domain.endsWith(`.${suffix}`)) {
      families.add(family);
    }
  }
  // GitHub noreply addresses carry the account login: `<id>+Copilot@users.noreply.github.com`.
  // The login counts beside a recognized display name, so an unknown-family
  // agent account cannot pass as the family its display name claims.
  if (domain === 'users.noreply.github.com') {
    const rawLogin = localPart.replace(/^\d+\+/, '');
    const login = normalizeLogin(rawLogin);
    const account = Object.hasOwn(REVIEWER_ACCOUNTS, login)
      ? REVIEWER_ACCOUNTS[login]
      : null;
    const loginFamily = account?.family ?? keywordFamily(login);
    if (loginFamily) {
      families.add(loginFamily);
    } else if (looksAutomated('', loweredEmail)) {
      families.add(FAMILY_UNKNOWN);
    }
  }
  for (const family of modelNameFamilies(name, families.size > 0)) {
    families.add(family);
  }
  if (families.size > 0) {
    return [...families].sort((a, b) => a.localeCompare(b));
  }
  if (looksAutomated(String(name ?? ''), loweredEmail)) {
    return [FAMILY_UNKNOWN];
  }
  return [];
}

/** Distinct AI model families present in commit messages; `[]` when no AI trailer exists. */
export function authorFamilies(messages) {
  const families = new Set();
  for (const message of messages ?? []) {
    for (const trailer of parseTrailers(message)) {
      for (const family of trailerFamilies(trailer)) {
        families.add(family);
      }
    }
  }
  return [...families].sort();
}

/**
 * Classifies a GitHub review actor from REST (`user: { login, type }`) or
 * GraphQL (`author: { login, __typename }`).
 *
 * Security invariant (#412): a missing, null, or empty login ALWAYS returns
 * `{ identified: false, human: false, bot: false, family: FAMILY_UNKNOWN }`
 * and NEVER counts as a human reviewer.
 */
export function describeReviewer(actor) {
  const rawLogin = typeof actor?.login === 'string' ? actor.login.trim() : '';
  if (!rawLogin) {
    return {
      login: 'unknown',
      identified: false,
      bot: false,
      human: false,
      family: FAMILY_UNKNOWN,
    };
  }
  const login = normalizeLogin(rawLogin);
  // GitHub reports a deleted account as the `ghost` User; it is nobody.
  if (login === 'ghost') {
    return {
      login,
      identified: false,
      bot: false,
      human: false,
      family: FAMILY_UNKNOWN,
    };
  }
  const actorType = actor?.type ?? actor?.__typename ?? null;
  const loweredLogin = rawLogin.toLowerCase();
  // A `User` named like a bot (`cursor` vs the `cursor[bot]` app) is a distinct
  // account, so a known-account match needs evidence that the actor is a bot.
  const isBot =
    actorType === 'Bot' ||
    (actorType !== 'User' &&
      (loweredLogin.endsWith('[bot]') || loweredLogin.startsWith('app/')));
  if (isBot) {
    // Own properties only: an inherited key such as `constructor` is not a known account.
    const known = Object.hasOwn(REVIEWER_ACCOUNTS, login)
      ? REVIEWER_ACCOUNTS[login]
      : null;
    return {
      login,
      identified: true,
      bot: true,
      human: false,
      family: known?.family ?? FAMILY_UNKNOWN,
    };
  }
  if (actorType === 'User') {
    return {
      login,
      identified: true,
      bot: false,
      human: true,
      family: FAMILY_UNKNOWN,
    };
  }
  // Missing/unknown actor type fails closed: never assume human.
  return {
    login,
    identified: false,
    bot: false,
    human: false,
    family: FAMILY_UNKNOWN,
  };
}

// Every state the reviews API reports; anything else is malformed evidence.
const REVIEW_STATES = new Set([
  'APPROVED',
  'COMMENTED',
  'CHANGES_REQUESTED',
  'DISMISSED',
  'PENDING',
]);

function reviewCommitSha(review) {
  return review?.commit_id ?? review?.commit?.oid ?? null;
}

function reviewActor(review) {
  return review?.user ?? review?.author ?? null;
}

// Repository roles whose approval can count as a human review. GitHub reports
// the role on the review (REST `author_association`, GraphQL `authorAssociation`);
// a missing or other role (CONTRIBUTOR, NONE, ...) does not count.
const TRUSTED_REVIEW_ASSOCIATIONS = new Set([
  'OWNER',
  'MEMBER',
  'COLLABORATOR',
]);

// Roles that show the account is neither an owner, a member nor a
// collaborator, so it has no write access. GitHub lets such accounts request
// changes, but the default guard counts only writers (GraphQL writersOnly),
// so their requests do not block here either. A missing or other role keeps
// the request blocking, since write access is then not ruled out.
const NONWRITER_ASSOCIATIONS = new Set([
  'CONTRIBUTOR',
  'FIRST_TIME_CONTRIBUTOR',
  'FIRST_TIMER',
  'NONE',
]);

function trustedAssociation(review) {
  return TRUSTED_REVIEW_ASSOCIATIONS.has(
    review?.author_association ?? review?.authorAssociation
  );
}

/**
 * Evaluates whether a PR head commit (`expectedHead`) satisfies cross-model
 * review rules.
 */
export function evaluateCrossModelReview({
  commitMessages,
  reviews,
  prAuthorLogin,
  prAuthorId,
  prAuthorType,
  expectedHead,
  complete = true,
}) {
  const families = authorFamilies(commitMessages);
  const prAuthor = accountLogin(prAuthorLogin);
  // Without the PR author, no approval can be shown to be independent of it; a
  // review record with no recognizable state may be the decisive one.
  if (
    !complete ||
    !Array.isArray(reviews) ||
    !expectedHead ||
    !prAuthor ||
    !reviews.every(
      review =>
        review !== null &&
        typeof review === 'object' &&
        typeof review.state === 'string' &&
        REVIEW_STATES.has(review.state.toUpperCase())
    )
  ) {
    return {
      satisfied: false,
      known: false,
      authorFamilies: families,
      reviewerFamilies: [],
      humanReviewers: [],
      changesRequestedBy: [],
      reasons: ['Cross-model review evidence is missing or incomplete'],
    };
  }

  // Reviews arrive in submission order. Per identified reviewer, track the latest
  // decisive state: a change request on any commit stays active until the same
  // reviewer approves `expectedHead`; only reviews on `expectedHead` can approve.
  const latestByReviewer = new Map();
  let unidentifiedCount = 0;
  let unidentifiedChangeRequests = 0;
  for (const review of reviews) {
    const state = String(review?.state ?? '').toUpperCase();
    if (!['APPROVED', 'COMMENTED', 'CHANGES_REQUESTED'].includes(state)) {
      continue;
    }
    const onHead = reviewCommitSha(review) === expectedHead;
    const actor = reviewActor(review);
    const descriptor = describeReviewer(actor);
    if (!descriptor.identified) {
      if (state === 'CHANGES_REQUESTED') {
        unidentifiedChangeRequests++;
      }
      if (onHead) {
        unidentifiedCount++;
      }
      continue;
    }
    // A bot and a user whose logins normalize alike are different accounts.
    const key = (descriptor.bot ? 'bot:' : 'user:') + descriptor.login;
    const prev = latestByReviewer.get(key);
    const sameLogin =
      accountLogin(actor.login) === prAuthor ||
      (descriptor.bot && `${descriptor.login}[bot]` === prAuthor);
    const sameAccountKind =
      (prAuthorType !== 'Bot' || descriptor.bot) &&
      (prAuthorType !== 'User' || descriptor.human);
    const entry = {
      descriptor,
      state,
      submittedAt: Date.parse(review.submittedAt ?? review.submitted_at),
      trusted: trustedAssociation(review),
      // GitHub's own write-access answer for the reviewer decides when
      // present; an organization member can still be read-only. Without it,
      // only a role that rules out write access counts.
      nonWriter:
        typeof review?.authorCanPushToRepository === 'boolean'
          ? !review.authorCanPushToRepository
          : descriptor.human &&
            NONWRITER_ASSOCIATIONS.has(
              review?.author_association ?? review?.authorAssociation
            ),
      isPrAuthor:
        (prAuthorId && (actor.node_id ?? actor.id) === prAuthorId) ||
        (sameLogin && sameAccountKind),
    };
    if (state === 'CHANGES_REQUESTED') {
      latestByReviewer.set(key, entry);
    } else if (!onHead) {
      // A review of an earlier commit neither approves nor clears a change request.
      continue;
    } else if (
      state === 'APPROVED' &&
      prev?.state === 'CHANGES_REQUESTED' &&
      Number.isFinite(entry.submittedAt) &&
      prev.submittedAt === entry.submittedAt
    ) {
      // Review IDs and API order can reflect draft creation. A tied timestamp
      // cannot establish that this approval supersedes the change request.
      continue;
    } else if (
      !prev ||
      state === 'APPROVED' ||
      (prev.state === 'COMMENTED' && state === 'COMMENTED')
    ) {
      latestByReviewer.set(key, entry);
    }
  }

  const changesRequestedBy = [];
  const humanReviewers = [];
  const reviewerFamilySet = new Set();

  for (const {
    descriptor,
    state,
    trusted,
    nonWriter,
    isPrAuthor,
  } of latestByReviewer.values()) {
    if (state === 'CHANGES_REQUESTED') {
      if (!nonWriter) changesRequestedBy.push(descriptor.login);
      continue;
    }
    if (isPrAuthor) continue;
    if (descriptor.human) {
      // A human counts only with an explicit approval; a comment is not one.
      // The approval must come from an owner, member or collaborator, so an
      // account without a role on the repository cannot satisfy the gate.
      if (state !== 'APPROVED' || !trusted) {
        continue;
      }
      humanReviewers.push(descriptor.login);
    } else if (descriptor.bot && descriptor.family !== FAMILY_UNKNOWN) {
      reviewerFamilySet.add(descriptor.family);
    }
  }

  const reviewerFamilies = [...reviewerFamilySet].sort();
  const reasons = [];

  if (changesRequestedBy.length > 0) {
    reasons.push(
      `Changes requested (not superseded by an approval of head ${expectedHead.slice(0, 9)}) by: ${changesRequestedBy.sort().join(', ')}`
    );
  }
  if (unidentifiedChangeRequests > 0) {
    reasons.push(
      `Changes requested by ${unidentifiedChangeRequests} unidentified reviewer(s); dismiss the review to proceed`
    );
  }

  if (families.length === 0) {
    // Non-agent PR: satisfied unless changes were requested on expectedHead.
    return {
      satisfied: reasons.length === 0,
      known: true,
      authorFamilies: families,
      reviewerFamilies,
      humanReviewers: humanReviewers.sort(),
      changesRequestedBy: changesRequestedBy.sort(),
      unidentifiedCount,
      reasons,
    };
  }

  const independentFamilies = reviewerFamilies.filter(
    family => family !== FAMILY_UNKNOWN && !families.includes(family)
  );
  const hasHumanApproval = humanReviewers.length > 0;
  const hasIndependentModel =
    !families.includes(FAMILY_UNKNOWN) && independentFamilies.length > 0;

  if (!hasHumanApproval && !hasIndependentModel) {
    if (families.includes(FAMILY_UNKNOWN)) {
      reasons.push(
        `Agent author family is unknown on head ${expectedHead.slice(0, 9)}; approval from a non-author trusted GitHub user account is required`
      );
    } else {
      reasons.push(
        `Missing cross-model review on head ${expectedHead.slice(0, 9)} (author families: ${families.join(', ')})`
      );
    }
  }

  return {
    satisfied: reasons.length === 0,
    known: true,
    authorFamilies: families,
    reviewerFamilies,
    independentFamilies,
    humanReviewers: humanReviewers.sort(),
    changesRequestedBy: changesRequestedBy.sort(),
    unidentifiedCount,
    reasons,
  };
}
