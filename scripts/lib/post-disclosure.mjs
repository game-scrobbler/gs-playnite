/**
 * The visible first line every post made under a person's GitHub account must
 * open with (AGENTS.md, working agreement rule 4). Agents and scripts post
 * through the owner's account, so without this line their issues, comments,
 * pull request text and reviews read as written by the owner.
 *
 * - An agent names the tool, the model and the effort it actually ran with,
 *   read from its own session. The helper refuses to guess: a missing field
 *   throws instead of printing "unknown".
 * - A script is not a model: it says it is an automated script and names
 *   itself.
 *
 * `withDisclosure` keeps leading HTML-comment marker lines first, because
 * readers such as the merge train find their own comments by a marker at the
 * very start of the body. The disclosure becomes the first visible line.
 */

const FIELD = /^[^\n\r`*]{1,80}$/;

const requireField = (value, name) => {
  const text = String(value ?? '').trim();
  if (!FIELD.test(text)) {
    throw new Error(
      `post disclosure needs a ${name} read from the session, got ${JSON.stringify(value ?? null)}`
    );
  }
  return text;
};

// The account and tool sit in Markdown prose, not a code span, so a label such
// as `Tool _Preview_` or `<x>` would render as emphasis or markup. A backslash
// before these ASCII punctuation characters makes GitHub show them verbatim.
const escapeProse = text => text.replace(/[\\_~<>[\]&]/g, '\\$&');

/**
 * The line for an AI agent posting on a person's behalf.
 *
 * @param {{ account: string, tool: string, model: string, effort: string }} who
 */
export function agentDisclosure({ account, tool, model, effort } = {}) {
  const person = escapeProse(requireField(account, 'account'));
  return `> **Posted by an AI agent, not by ${person}.** ${escapeProse(requireField(tool, 'tool'))}, model \`${requireField(model, 'model')}\`, effort \`${requireField(effort, 'effort')}\`, acting on ${person}'s behalf.`;
}

/**
 * The line for an automated script posting with a person's token.
 *
 * @param {{ script: string }} who  The script's repo path, e.g. `scripts/merge-train.mjs`.
 */
export function scriptDisclosure({ script } = {}) {
  return `> **Posted by an automated script, not by a person.** \`${requireField(script, 'script')}\` ran under this account.`;
}

// A whole line of one or more HTML comments with only whitespace between
// them. Each comment stops at its first `-->`, so visible text between two
// comments on one line does not count as a marker. At most three leading
// spaces: GitHub renders a line indented four spaces (or a tab) as a visible
// indented code block, not a hidden comment.
const MARKER_LINE = /^ {0,3}(?:<!--(?:(?!-->)[\s\S])*-->[ \t]*)+$/;

// A comment that opens on one line and closes on a later one. GitHub hides it
// as one HTML block that ends on the first line containing `-->`; after that,
// only whitespace or further whole comments may follow.
const MULTILINE_OPEN = /^ {0,3}<!--(?:(?!-->)[\s\S])*$/;
const MULTILINE_CLOSE =
  /^(?:(?!-->)[\s\S])*-->[ \t]*(?:<!--(?:(?!-->)[\s\S])*-->[ \t]*)*$/;

const trimEnd = value => value.replace(/\s+$/, '');
const isBlank = value => value.trim() === '';

/**
 * The index just past the marker (single-line or multiline comment) that
 * starts at `lines[index]`, or -1 when that line does not start one.
 */
const markerEnd = (lines, index) => {
  const first = trimEnd(lines[index]);
  if (MARKER_LINE.test(first)) {
    return index + 1;
  }
  if (!MULTILINE_OPEN.test(first)) {
    return -1;
  }
  for (let next = index + 1; next < lines.length; next++) {
    const value = trimEnd(lines[next]);
    if (value.includes('-->')) {
      return MULTILINE_CLOSE.test(value) ? next + 1 : -1;
    }
  }
  return -1;
};

/**
 * Inserts the disclosure line above the visible text of `body`, after any
 * leading HTML-comment marker lines. A body whose first visible line (past
 * markers and blank lines) is already the exact line is returned unchanged;
 * the same line anywhere else (a fenced example, below an intro) does not
 * count.
 */
export function withDisclosure(body, line) {
  const text = String(body ?? '');
  const lines = text.split('\n');
  let index = 0;
  while (index < lines.length) {
    const end = markerEnd(lines, index);
    if (end < 0) {
      break;
    }
    index = end;
  }
  let visible = index;
  while (visible < lines.length) {
    if (isBlank(lines[visible])) {
      visible++;
      continue;
    }
    const end = markerEnd(lines, visible);
    if (end < 0) {
      break;
    }
    visible = end;
  }
  if (visible < lines.length && lines[visible].replace(/\r$/, '') === line) {
    return text;
  }
  const head = lines.slice(0, index);
  const rest = lines.slice(index).join('\n');
  return [...head, line, ...(rest ? ['', rest] : [])].join('\n');
}
