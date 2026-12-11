#!/usr/bin/env node

// Shared Claude Code and Codex PreToolUse hook (.claude/settings.json and
// .codex/hooks.json), also run as Cursor's beforeShellExecution hook with
// --cursor (.cursor/hooks.json), that enforces AGENTS.md "Working agreement" rule 2: an
// agent may push a WORK branch without asking, never `main` without a human's
// explicit go-ahead. Only a plain, non-forced push whose destination is
// provably a work branch passes silently (exit 0, no output, so the tool's
// normal permission flow is untouched). Everything that could reach main or
// master, rewrite or delete remote history, push tags or several refs at
// once, or whose real target cannot be determined, is stopped:
//   Claude Code: permissionDecision "ask" (a human approves in the prompt).
//   Codex: permissionDecision "deny", because Codex parses "ask" but does not
//   support it (the run is reported as a failed hook and the tool call goes
//   ahead), so a hook that asked would let the push through.
// Sources: https://code.claude.com/docs/en/hooks and
// https://learn.chatgpt.com/docs/hooks (PreToolUse).
//
// Fail closed first (scripts/lib/fail-closed.mjs): a push whose arguments are
// not all literal, and any construct this guard does not model (variables,
// substitutions, escapes, eval or source of computed text, a shell reading
// generated input, if/while/for blocks, function bodies, unknown wrappers or
// shell options, cmd.exe blocks) in a command that mentions push, is denied
// in every tool, with the explicit-refspec push as the way forward. Only
// literal, understood commands reach the analysis below, which tokenizes
// `git -C`, `git -c`, env prefixes, `cd x && git push`, chains, pipes,
// subshells, `bash -c`, `eval` and PowerShell. A script file, a git alias in
// the repository config or a program that generates a push without naming it
// stays out of reach: this is a workflow guard, not a shell sandbox.
// Unreadable hook input is allowed so a hook bug never blocks ordinary work,
// except when the text still looks like a git push, which then fails closed.
import { execFileSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { homedir } from 'node:os';
import { isAbsolute, resolve } from 'node:path';

import { failClosed } from './lib/fail-closed.mjs';
import { isMainModule } from './lib/is-main.mjs';
import {
  expressionInput,
  literalPipelineOutput,
  powerShellEscapes,
  powerShellBlockCommentEnd,
  powerShellLiteral,
  quotePowerShellLiteral,
  stripPowerShellBlockComments,
} from './lib/literal-pipeline.mjs';
import { unwrapPowerShellAssignments } from './lib/powershell-input.mjs';
import { shellInput, shellReadsStdin } from './lib/shell-input.mjs';

const MAX_DEPTH = 6;
const SHELL_TOOLS = new Set(['Bash', 'PowerShell']);

class ParseError extends Error {}

const OPEN = Symbol('open');
const CLOSE = Symbol('close');
const BLOCK_OPEN = Symbol('block open');
const BLOCK_CLOSE = Symbol('block close');
const PIPE = Symbol('pipe');
const AND = Symbol('and');
const OR = Symbol('or');
const SEP = Symbol('separator'); // ; or a newline: a new command list
const BACKGROUND = Symbol('background'); // a lone &: the list before it runs apart

const progName = word =>
  String(word ?? '')
    .replace(/\\/g, '/')
    .split('/')
    .pop()
    .toLowerCase()
    .replace(/\.(exe|cmd|bat|ps1)$/, '');

// ---------------------------------------------------------------------------
// Directories

/** Absolute path of a cd/-C target, or null when it cannot be known statically. */
function resolveDir(target, base) {
  if (target == null || target === '-' || /[$`%*?]/.test(target)) return null;
  let path = String(target);
  if (/^~([/\\]|$)/.test(path)) path = homedir() + path.slice(1);
  else if (path.startsWith('~')) return null;
  // Git Bash writes drive paths as /c/...
  if (process.platform === 'win32')
    path = path.replace(/^\/([a-zA-Z])(?=\/|$)/, '$1:/');
  if (!isAbsolute(path)) {
    if (!base) return null;
    path = resolve(base, path);
  }
  return resolve(path);
}

// The pushd stack is persistent (a linked list, null when empty): a snapshot
// is the reference itself, so saving and restoring it costs nothing however
// deep it grows. Equal references mean the stack did not change.
const sameStack = (a, b) => a === b;

const CD_COMMANDS = new Set([
  'cd',
  'chdir',
  'pushd',
  'popd',
  'set-location',
  'sl',
  'push-location',
  'pop-location',
]);

function applyCd(prog, words, state) {
  if (prog === 'popd' || prog === 'pop-location') {
    state.dir = state.dirs ? state.dirs.top : null;
    state.dirs = state.dirs ? state.dirs.rest : null;
    return;
  }
  let target;
  for (let i = 1; i < words.length; i++) {
    const word = words[i];
    if (/^-(path|literalpath|lp)$/i.test(word)) {
      target = words[i + 1];
      break;
    }
    if (word === '/d') continue; // cmd.exe `cd /d X`
    if (word.startsWith('-') && word !== '-') continue; // -P, -L, -PassThru
    target = word;
    break;
  }
  if (prog === 'pushd' || prog === 'push-location')
    state.dirs = { top: state.dir, rest: state.dirs };
  state.dir = target === undefined ? homedir() : resolveDir(target, state.dir);
}

// ---------------------------------------------------------------------------
// Shell parsing: just enough to find each command, its directory and words.

const HEREDOC_START = /^<<(?!<)(-?)[ \t]*(['"]?)([A-Za-z_][\w-]*)\2/;

function heredocClosingLine(
  text,
  start,
  tag,
  stripTabs = false,
  prefix = false
) {
  for (let cursor = start; cursor < text.length;) {
    const newline = text.indexOf('\n', cursor);
    const end = newline < 0 ? text.length : newline;
    let line = text.slice(cursor, end).replace(/\r$/, '');
    if (stripTabs) line = line.replace(/^\t+/, '');
    if (prefix ? line.startsWith(tag) : line === tag)
      return { start: cursor, end };
    cursor = end + 1;
  }
  throw new ParseError('unterminated heredoc or here-string');
}

/** Closing ) of a substitution, excluding parentheses in its literal data. */
function substitutionEnd(text, start, ps, depth = 0) {
  if (depth > MAX_DEPTH) throw new ParseError('nesting too deep');
  let parens = 1;
  let quote = null;
  const docs = [];
  const esc = ps ? '`' : '\\';
  for (let i = start; i < text.length; i++) {
    const char = text[i];
    if (char === esc && quote !== "'") {
      i++;
      continue;
    }
    if (quote === "'") {
      if (char === "'") quote = null;
      continue;
    }
    if (char === '$' && text[i + 1] === '(') {
      i = substitutionEnd(text, i + 2, ps, depth + 1);
      continue;
    }
    if (char === '`' && !ps) {
      let end = i + 1;
      for (; end < text.length; end++) {
        if (text[end] === '\\') end++;
        else if (text[end] === '`') break;
      }
      if (end >= text.length) throw new ParseError('unterminated backtick');
      i = end;
      continue;
    }
    if (quote === '"') {
      if (char === '"') quote = null;
      continue;
    }
    if (
      ps &&
      char === '<' &&
      text[i + 1] === '#' &&
      (i === start || /[\s;|&(){}=,]/.test(text[i - 1]))
    ) {
      i = powerShellBlockCommentEnd(text, i) - 1;
      continue;
    }
    if (char === '#' && (i === start || /[\s;|&()]/.test(text[i - 1]))) {
      const newline = text.indexOf('\n', i);
      if (newline < 0) break;
      i = newline - 1;
      continue;
    }
    const here = ps && /^@(['"])\r?\n/.exec(text.slice(i));
    if (here) {
      const tag = here[1] + '@';
      const closing = heredocClosingLine(
        text,
        i + here[0].length,
        tag,
        false,
        true
      );
      i = closing.start + tag.length - 1;
      continue;
    }
    const doc = !ps && text[i - 1] !== '<' && HEREDOC_START.exec(text.slice(i));
    if (doc) {
      docs.push({ tag: doc[3], stripTabs: doc[1] === '-' });
      i += doc[0].length - 1;
      continue;
    }
    if (char === '\n' && docs.length) {
      let cursor = i + 1;
      for (const doc of docs)
        cursor =
          heredocClosingLine(text, cursor, doc.tag, doc.stripTabs).end + 1;
      docs.length = 0;
      i = cursor - 1;
      continue;
    }
    if (char === "'" || char === '"') quote = char;
    else if (char === '(') parens++;
    else if (char === ')' && --parens === 0) return i;
  }
  throw new ParseError('unterminated substitution');
}

/**
 * Drops heredoc and PowerShell here-string bodies: they are data (commit
 * messages, SQL), unless they feed a shell or hold unquoted `$(...)`, in
 * which case they come back as `extras` to analyze as commands.
 */
function stripHeredocs(source, ps) {
  const lines = source.split('\n');
  const kept = [];
  const extras = [];
  let lineStart = 0; // offset of the current line in the returned text
  const keep = line => {
    kept.push(line);
    lineStart += line.length + 1;
  };
  let quote = null;
  const esc = ps ? '`' : '\\';
  for (let i = 0; i < lines.length; i++) {
    let line = lines[i];
    const tags = [];
    for (let j = 0; j < line.length; j++) {
      const char = line[j];
      if (char === esc && quote !== "'") {
        j++;
        continue;
      }
      if (quote) {
        if (char === quote) quote = null;
        continue;
      }
      if (char === '#' && (j === 0 || /\s/.test(line[j - 1]))) break;
      // Only an unquoted opener starts a PowerShell here-string. Its double
      // quoted body expands $() expressions; its single quoted body is data.
      const here = ps && /^@(['"])\r?$/.exec(line.slice(j));
      if (here) {
        let end = i + 1;
        while (end < lines.length && !lines[end].startsWith(here[1] + '@'))
          end++;
        if (end === lines.length)
          throw new ParseError('unterminated here-string');
        const body = lines
          .slice(i + 1, end)
          .join('\n')
          .replace(/\r$/, '');
        if (here[1] === '"')
          extras.push({
            body,
            asCommands: false,
            expandable: true,
            at: lineStart + j,
          });
        // Retain the value for inline command arguments and known pipeline
        // consumers. Merely printing a here-string must not execute its text.
        const value = quotePowerShellLiteral(
          here[1] === '"' ? powerShellEscapes(body) : body
        );
        line = line.slice(0, j) + value + lines[end].slice(2);
        i = end;
        j += value.length - 1;
        continue;
      }
      const tag =
        !ps && line[j - 1] !== '<' && HEREDOC_START.exec(line.slice(j));
      if (tag) {
        tags.push({
          tag: tag[3],
          strip: tag[1] === '-',
          quoted: !!tag[2],
          at: lineStart + j,
        });
        j += tag[0].length - 1;
      } else if (char === "'" || char === '"') quote = char;
    }
    const feedsShell = tags.length > 0 && lineFeedsShell(line, ps);
    keep(line);
    for (const { tag, strip, quoted, at } of tags) {
      let end = i + 1;
      while (
        end < lines.length &&
        (strip ? lines[end].trim() : lines[end].replace(/\r$/, '')) !== tag
      )
        end++;
      if (end === lines.length) throw new ParseError('unterminated heredoc');
      const body = lines.slice(i + 1, end).join('\n');
      if (feedsShell) extras.push({ body, asCommands: true, at, line });
      else if (!quoted)
        extras.push({ body, asCommands: false, expandable: true, at });
      // Retain a valid empty heredoc for a nested substitution's own pass.
      // Dropping the terminator leaves its still-present opener unterminated.
      keep(tag);
      i = end;
    }
  }
  return { text: kept.join('\n'), extras };
}

const SHELLS = new Set([
  'sh',
  'bash',
  'dash',
  'zsh',
  'ksh',
  'fish',
  'pwsh',
  'powershell',
  'cmd',
]);

/** The program a command on a heredoc's line runs, if it reads that input as code. */
function heredocReceiver(words, tokens = {}) {
  // A later `<file` or here-string replaces the document (or the pipe).
  if (tokens.stdinFile || tokens.hereString !== undefined) return null;
  const prog = progName(words[0]);
  if (prog === 'source' || prog === '.') return prog;
  // `bash -n` only checks the syntax of what it reads, and `bash -c ':'`
  // never reads the document at all.
  if (SHELLS.has(prog) && shellReadsStdin(words, prog)) return prog;
  return null;
}

/**
 * Whether a heredoc opened on this line can reach a shell: a command on the
 * line runs a shell (`bash <<EOF`, `cat <<EOF | sudo sh`) or `source`/`.`
 * after its wrappers. An operand named bash (`tee bash <<EOF`) is a file, and
 * `bash -n` does not run its input. A line that does not tokenize falls back
 * to a loose text match.
 */
function lineFeedsShell(line, ps) {
  try {
    return splitSegments(line, ps).some(
      item =>
        typeof item === 'string' &&
        heredocReceiver(
          stripPrefixes(tokenize(item, ps).words, ps).words,
          tokenize(item, ps)
        ) !== null
    );
  } catch {
    return /\b(?:ba|z|da|k)?sh\b|\bpwsh\b|\bpowershell\b|\bcmd\b/i.test(line);
  }
}

/**
 * `$(...)` and backtick substitutions that the shell would run, each with the
 * offset where it starts so it is checked in the directory it runs in.
 */
function substitutionBodies(text, ps, expandable = false) {
  const bodies = [];
  let quote = null;
  for (let i = 0; i < text.length; i++) {
    const char = text[i];
    if (char === '\\' && !ps && quote !== "'") {
      i++;
      continue;
    }
    if (char === '`' && ps) {
      i++;
      continue;
    }
    if (!expandable && quote === "'") {
      if (char === "'") quote = null;
      continue;
    }
    if (!expandable && char === "'" && quote === null) {
      quote = "'";
      continue;
    }
    if (!expandable && char === '"') {
      quote = quote === '"' ? null : '"';
      continue;
    }
    if (char === '$' && text[i + 1] === '(') {
      const end = substitutionEnd(text, i + 2, ps);
      bodies.push({ body: text.slice(i + 2, end), at: i });
      // Analyze the body recursively, where its own quotes/heredocs apply.
      // Scanning it again in the enclosing quote context would execute text
      // that belongs to a literal heredoc inside the substitution.
      i = end;
    } else if (char === '`' && !ps) {
      const end = text.indexOf('`', i + 1);
      if (end < 0) throw new ParseError('unterminated backtick');
      bodies.push({ body: text.slice(i + 1, end), at: i });
      i = end;
    }
  }
  return bodies;
}

/**
 * Splits on && || ; | & newlines and parentheses outside quotes; drops
 * comments. `items.ends[k]` is the source offset where item k ends.
 */
function splitSegments(source, ps) {
  const esc = ps ? '`' : '\\';
  const items = [];
  const ends = [];
  items.ends = ends;
  let current = '';
  let quote = null;
  let i = 0;
  const flush = () => {
    if (current.trim()) {
      items.push(current.trim());
      ends.push(i);
    }
    current = '';
  };
  const symbol = item => {
    items.push(item);
    ends.push(i + 1);
  };
  for (; i < source.length; i++) {
    const char = source[i];
    if (quote) {
      current += char;
      if (ps && quote === "'" && char === "'" && source[i + 1] === "'") {
        current += "'";
        i++;
      } else if (char === quote) quote = null;
      else if (char === esc && quote === '"' && i + 1 < source.length)
        current += source[++i];
      continue;
    }
    if (char === "'" || char === '"') {
      quote = char;
      current += char;
      continue;
    }
    if (char === esc && i + 1 < source.length) {
      current += char + source[++i];
      if (ps && source[i] === '\r' && source[i + 1] === '\n')
        current += source[++i];
      continue;
    }
    if (char === '#' && (i === 0 || /\s/.test(source[i - 1]))) {
      while (i + 1 < source.length && source[i + 1] !== '\n') i++;
      continue;
    }
    const two = source.slice(i, i + 2);
    if (two === '&&' || two === '||') {
      flush();
      symbol(two === '&&' ? AND : OR);
      i++;
      continue;
    }
    // Redirection ampersands are data. Otherwise & terminates a command even
    // without spaces; PowerShell's leading call operator stays on its command.
    const loneAmp =
      char === '&' &&
      source[i - 1] !== '>' &&
      source[i + 1] !== '>' &&
      !(ps && !current.trim());
    if (char === '(' || char === ')') {
      flush();
      symbol(char === '(' ? OPEN : CLOSE);
      continue;
    }
    if (ps && (char === '{' || char === '}')) {
      flush();
      symbol(char === '{' ? BLOCK_OPEN : BLOCK_CLOSE);
      continue;
    }
    if (char === '|') {
      flush();
      symbol(PIPE);
      if (!ps && source[i + 1] === '&') i++; // `|&` pipes stderr too
      continue;
    }
    // A newline after && || or | continues the same list or pipeline.
    if (
      (char === '\n' || char === '\r') &&
      !current.trim() &&
      [AND, OR, PIPE].includes(items[items.length - 1])
    )
      continue;
    if (char === ';' || char === '\n' || char === '\r' || loneAmp) {
      flush();
      symbol(loneAmp ? BACKGROUND : SEP);
      continue;
    }
    current += char;
  }
  if (quote) throw new ParseError('unterminated quote');
  flush();
  return items;
}

/** Words of one segment with quotes removed and redirections dropped. */
function tokenize(segment, ps) {
  const esc = ps ? '`' : '\\';
  const words = [];
  let current = '';
  let has = false;
  let quote = null;
  let skipNext = false; // the word after a redirection or here-string is data
  let captureStdin = false;
  let hereString;
  let splatted = false;
  // Redirections apply left to right: the last one on fd 0 is stdin, and a
  // stdout redirect (>file, >&2) sends nothing down the pipe.
  let lastInput = null;
  let stdoutAway = false;
  const flush = () => {
    if (has) {
      if (skipNext) {
        if (captureStdin) hereString = current;
        skipNext = false;
        captureStdin = false;
      } else words.push(current);
    }
    current = '';
    has = false;
  };
  for (let i = 0; i < segment.length; i++) {
    const char = segment[i];
    if (quote) {
      if (ps && quote === "'" && char === "'" && segment[i + 1] === "'") {
        current += "'";
        i++;
      } else if (char === quote) quote = null;
      else if (char === esc && quote === '"' && i + 1 < segment.length) {
        const next = segment[i + 1];
        if (next === '\n' || (ps && next === '\r'))
          i += next === '\r' && segment[i + 2] === '\n' ? 2 : 1;
        else if (ps || /["\\$`]/.test(next)) current += segment[++i];
        else current += char;
      } else current += char;
      continue;
    }
    if (char === "'" || char === '"') {
      quote = char;
      has = true;
      continue;
    }
    if (ps && !has && !skipNext && /^@[\p{L}\p{N}_?:]/u.test(segment.slice(i)))
      splatted = true;
    if (char === esc && i + 1 < segment.length) {
      if (segment[i + 1] === '\n' || (ps && segment[i + 1] === '\r')) {
        // Escaped newlines join a word; surrounding spaces still delimit it.
        i += segment[i + 1] === '\r' && segment[i + 2] === '\n' ? 2 : 1;
        continue;
      }
      // Outside quotes, Bash removes the escape before any next character.
      current += segment[++i];
      has = true;
      continue;
    }
    if (/\s/.test(char)) {
      flush();
      continue;
    }
    if (char === '&' && segment[i + 1] === '>') {
      flush();
      current = '&';
      has = true;
      continue;
    }
    if (ps && char === '&') {
      flush();
      words.push('&');
      continue;
    }
    if (char === '>' || char === '<') {
      let fd = '';
      if (/^(\d|&|\*)$/.test(current)) {
        fd = current;
        current = ''; // fd prefix of the operator (2>, &>, *>), not a word
        has = false;
      } else flush();
      let j = i + 1;
      while (segment[j] === char || segment[j] === '|') j++;
      captureStdin = char === '<' && j - i === 3 && (fd === '' || fd === '0');
      if (captureStdin) lastInput = 'here';
      else if (char === '<' && j - i === 2 && (fd === '' || fd === '0'))
        lastInput = 'doc'; // the heredoc operator itself
      else if (char === '<' && j - i === 1 && (fd === '' || fd === '0'))
        lastInput = 'file';
      if (char === '>' && ['', '1', '&', '*'].includes(fd)) stdoutAway = true;
      if (char === '>' && segment[j] === '&') {
        j++; // >&1, >&2, >&-: fd duplication, no file
        if (segment[j] === '1' && fd === '') stdoutAway = false;
        while (j < segment.length && /[\d-]/.test(segment[j])) j++;
        i = j - 1;
        continue;
      }
      if (char === '<' && segment[j] === '&') {
        j++; // <&3: stdin now comes from another descriptor
        if (fd === '' || fd === '0') lastInput = 'file';
        while (j < segment.length && /[\d-]/.test(segment[j])) j++;
        i = j - 1;
        continue;
      }
      i = j - 1;
      skipNext = true;
      continue;
    }
    current += char;
    has = true;
  }
  if (quote) throw new ParseError('unterminated quote');
  flush();
  return {
    words,
    hereString: lastInput === 'here' ? hereString : undefined,
    stdinFile: lastInput === 'file',
    stdoutAway,
    splatted,
  };
}

const ASSIGNMENT = /^[A-Za-z_]\w*=/;
const WRAPPERS = new Set([
  'env',
  'time',
  'nohup',
  'command',
  'builtin',
  'exec',
  'sudo',
  'nice',
  'timeout',
  'xargs',
  'stdbuf',
  'setsid',
  '!',
  '&',
  'then',
  'do',
  'else',
  'elif',
  'if',
  'while',
  'until',
  'and',
  'or',
]);
// Options that consume the next word, per wrapper.
const WRAPPER_VALUE_OPTIONS = {
  sudo: new Set(['-u', '--user', '-g', '--group', '-D', '--chdir', '-r', '-t']),
  env: new Set(['-u', '--unset', '-C', '--chdir']),
  nice: new Set(['-n', '--adjustment']),
  exec: new Set(['-a']),
  timeout: new Set(['-k', '--kill-after', '-s', '--signal']),
  xargs: new Set(['-a', '-d', '-E', '-I', '-L', '-n', '-P', '-s']),
  stdbuf: new Set(['-i', '-o', '-e']),
};
// Variables that point git at a different repository or config.
const GIT_REDIRECTING_ENV = /^GIT_(DIR|WORK_TREE|COMMON_DIR|CONFIG|NAMESPACE)/i;

/** Strips env assignments, wrappers and shell keywords before the real command. */
function stripPrefixes(words, ps = false) {
  const assignment = ps
    ? unwrapPowerShellAssignments(words)
    : { words, targets: [] };
  const rest = [...assignment.words];
  const found = {
    gitEnv: false,
    chdirs: [],
    gitStateUnknown: assignment.targets.some(
      target =>
        /^env:/i.test(target) && GIT_REDIRECTING_ENV.test(target.slice(4))
    ),
  };
  while (rest.length) {
    const first = rest[0].replace(/^(?:\$?\(|\{)+/, ''); // "(cd", "$(git", "{git"
    if (first !== rest[0]) {
      if (first) rest[0] = first;
      else rest.shift();
      continue;
    }
    if (ASSIGNMENT.test(first)) {
      if (GIT_REDIRECTING_ENV.test(first)) found.gitEnv = true;
      rest.shift();
      continue;
    }
    const name = progName(first);
    if (!WRAPPERS.has(name)) break;
    rest.shift();
    const valueOptions = WRAPPER_VALUE_OPTIONS[name];
    while (rest[0]?.startsWith('-') && rest[0] !== '-') {
      const option = rest.shift();
      if (option === '--') break;
      if (name === 'env' || name === 'sudo') {
        const short = name === 'env' ? '-C' : '-D';
        if (option === short || option === '--chdir')
          found.chdirs.push(rest[0] ?? null);
        else if (option.startsWith('--chdir='))
          found.chdirs.push(option.slice('--chdir='.length));
        else if (option.startsWith(short) && option.length > 2)
          found.chdirs.push(option.slice(2));
      }
      if (valueOptions?.has(option)) rest.shift();
    }
    if (name === 'timeout') rest.shift(); // the duration
  }
  return { words: rest, ...found };
}

// ---------------------------------------------------------------------------
// git

/** Applies git's global options (-C, -c, --git-dir, --work-tree) and finds the subcommand. */
function gitInfo(words, dir, gitEnv) {
  let current = dir;
  let configUnknown = gitEnv;
  // Git applies -c settings in argument order and the last one wins, with
  // section and key names compared without case. Keep every pair in order:
  // folding a repeat into its first slot reorders it against differently
  // cased spellings of the same key.
  const overrides = [];
  let i = 1;
  while (i < words.length) {
    const word = words[i];
    let match;
    if (word === '-C') {
      current = resolveDir(words[i + 1], current); // each -C is relative to the previous one
      i += 2;
    } else if (word === '-c') {
      // `-c key` (no `=`) is a valueless setting, which Git reads as boolean
      // true; `-c key=` is an explicit empty string, which Git reads as false.
      const [key, ...value] = String(words[i + 1] ?? '').split('=');
      overrides.push([key, value.length ? value.join('=') : true]);
      i += 2;
    } else if (
      (match = /^--(work-tree|git-dir)=(.*)$/.exec(word)) ||
      word === '--work-tree' ||
      word === '--git-dir'
    ) {
      const value = match ? match[2] : words[i + 1];
      const path = resolveDir(value, current);
      current = path && /[\\/]\.git$/.test(path) ? resolve(path, '..') : path;
      configUnknown = true; // a different repository than the one we can read
      i += match ? 1 : 2;
    } else if (/^--config-env(=|$)/.test(word)) {
      configUnknown = true;
      i += word.includes('=') ? 1 : 2;
    } else if (
      ['--namespace', '--attr-source', '--super-prefix'].includes(word)
    ) {
      i += 2;
    } else if (word.startsWith('-')) {
      i++;
    } else break;
  }
  return {
    dir: current,
    overrides,
    configUnknown,
    sub: words[i] ?? '',
    args: words.slice(i + 1),
  };
}

/**
 * A Git boolean the way Git reads it: `true` for a valueless key, '' as false,
 * and integers as nonzero. Git parses integers with strtoimax base 0 (0x1f,
 * 017) and an optional k, m or g unit, so `0x0` and `0k` are false, and the
 * scaled value must fit a signed 32-bit int (2097151k is true, 2097152k and
 * 2147483648 are rejected). Returns undefined for a value Git rejects.
 */
export function gitBoolean(value) {
  if (value === undefined) return false;
  if (value === true || /^(true|yes|on)$/i.test(value)) return true;
  if (/^(false|no|off|)$/i.test(value)) return false;
  const integer =
    /^[ \t\n\v\f\r]*([+-]?)(?:0x([0-9a-f]+)|(0[0-7]*)|([1-9][0-9]*))([kmg]?)$/i.exec(
      value
    );
  if (!integer) return undefined;
  const [, sign, hex, octal, decimal, unit] = integer;
  const scale = { '': 1n, k: 1n << 10n, m: 1n << 20n, g: 1n << 30n };
  let number =
    (hex !== undefined
      ? BigInt('0x' + hex)
      : decimal !== undefined
        ? BigInt(decimal)
        : BigInt('0o' + (octal.slice(1) || '0'))) * scale[unit.toLowerCase()];
  if (sign === '-') number = -number;
  if (number > 2147483647n || number < -2147483648n) return undefined;
  return number !== 0n;
}

// Config keys compare section and variable names without case and the
// subsection (a remote name) exactly.
const remoteKey = (rawKey, variable) => {
  const match = /^remote\.(.+)\.([^.]+)$/i.exec(rawKey);
  return match && match[2].toLowerCase() === variable ? match[1] : null;
};

const isProtectedBranch = ref =>
  /^(?:(?:refs\/)?heads\/)?(?:main|master)$/i.test(String(ref ?? ''));
const isHeadAlias = ref => /^(?:head|@)$/i.test(ref);

const SAFE_LONG_PUSH_OPTIONS = new Set([
  '--set-upstream',
  '--dry-run',
  '--verify',
  '--quiet',
  '--verbose',
  '--porcelain',
  '--progress',
  '--no-progress',
  '--atomic',
  '--no-atomic',
  '--signed',
  '--no-signed',
  '--no-force',
  '--no-mirror',
  '--thin',
  '--no-thin',
  '--ipv4',
  '--ipv6',
]);

/** What the push flags and refspecs ask for, without looking at the checkout. */
function parsePushArgs(args) {
  const out = {
    force: false,
    deletes: false,
    wide: [],
    unusualRemote: false,
    refspecs: [],
    sources: [],
    sourceOnly: false,
    noFollowTags: false,
    noVerify: false,
    unknownOptions: [],
  };
  const positional = [];
  let followTags = null;
  for (let i = 0; i < args.length; i++) {
    const arg = args[i];
    if (arg === '--') {
      positional.push(...args.slice(i + 1));
      break;
    }
    if (
      arg === '--force' ||
      arg === '--force-if-includes' ||
      arg.startsWith('--force-with-lease')
    )
      out.force = true;
    else if (arg === '--delete') out.deletes = true;
    // AGENTS.md bans --no-verify on pushes; ask instead.
    else if (arg === '--no-verify') out.noVerify = true;
    // The last of --follow-tags and --no-follow-tags wins (Git reads them in
    // order); --no-follow-tags also overrides push.followTags=true.
    else if (arg === '--no-follow-tags') followTags = false;
    else if (arg === '--follow-tags') followTags = true;
    else if (
      ['--all', '--branches', '--mirror', '--tags', '--prune'].includes(arg)
    )
      out.wide.push(arg);
    else if (/^--(repo|receive-pack|exec)(=|$)/.test(arg)) {
      out.unusualRemote = true;
      if (!arg.includes('=')) i++;
    } else if (arg === '--push-option') i++;
    else if (
      arg.startsWith('--push-option=') ||
      SAFE_LONG_PUSH_OPTIONS.has(arg) ||
      arg.startsWith('--signed=')
    )
      continue;
    // Git accepts abbreviations of long options. An unrecognized spelling
    // must not silently hide --mirror/--delete/--force or a future wide flag.
    else if (arg.startsWith('--')) out.unknownOptions.push(arg);
    else if (arg.startsWith('-') && arg !== '-') {
      // A short group such as `-foci.skip` is `-f -o ci.skip` to Git: read
      // every flag up to the value of -o, whatever characters the value has.
      for (let j = 1; j < arg.length; j++) {
        const flag = arg[j];
        if (flag === 'f') out.force = true;
        else if (flag === 'd') out.deletes = true;
        else if (flag === 'o') {
          if (j === arg.length - 1) i++; // `-o value`; `-ovalue` carries its own
          break;
        } else if (!'nquv46'.includes(flag)) {
          out.unknownOptions.push(arg);
          break;
        }
      }
    } else positional.push(arg);
  }
  // positional[0] is the remote; with --repo it is already a refspec, but
  // that case is stopped as an unusual remote anyway.
  for (const spec of positional.slice(1)) {
    const plus = spec.startsWith('+');
    if (plus) out.force = true;
    const body = plus ? spec.slice(1) : spec;
    if (body === ':') {
      out.wide.push(':'); // matching refspec
      continue;
    }
    const colon = body.lastIndexOf(':');
    const src = colon < 0 ? body : body.slice(0, colon);
    const dst = colon < 0 ? body : body.slice(colon + 1);
    if (colon >= 0 && src === '') out.deletes = true; // `:branch`
    if (colon < 0 && !isHeadAlias(body)) out.sourceOnly = true;
    out.sources.push(src);
    out.refspecs.push(dst);
  }
  out.remote = positional[0];
  out.bare = positional.length < 2; // no refspec: the current branch is pushed
  if (followTags === true) out.wide.push('--follow-tags');
  out.noFollowTags = followTags === false;
  return out;
}

/** Why this push may not go through unasked, or null for a plain work-branch push. */
function pushReason(info, deps) {
  const push = parsePushArgs(info.args);
  const reasons = [];
  if (push.force) reasons.push('it is a forced push');
  if (push.deletes) reasons.push('it deletes a remote ref');
  if (push.wide.length)
    reasons.push(
      `it pushes more than one named branch (${push.wide.join(' ')})`
    );
  if (push.unusualRemote)
    reasons.push('it uses --repo, --receive-pack or --exec');
  if (push.noVerify)
    reasons.push(
      'it uses --no-verify, which AGENTS.md prohibits on pushes (rerun without it)'
    );
  if (push.unknownOptions.length)
    reasons.push(`unrecognized push option ${push.unknownOptions.join(' ')}`);
  if (push.refspecs.length > 1)
    reasons.push('it pushes multiple explicit refs');
  if (
    info.args.some(arg => /[$`%{}]/.test(arg)) ||
    info.overrides.some(entry => entry.some(value => /[$`%{}]/.test(value)))
  )
    reasons.push(
      'shell expansion makes its target or configuration indeterminate'
    );
  for (const dst of push.refspecs) {
    if (dst === '') reasons.push('a refspec has an empty destination');
    else if (isProtectedBranch(dst))
      reasons.push('its destination is main or master');
    else if (/[*?[\]]/.test(dst)) reasons.push(`wildcard refspec ${dst}`);
    else if (
      dst.startsWith('refs/') &&
      !/^refs\/heads\/[^/]/.test(dst) // tags, notes, other namespaces
    )
      reasons.push(`${dst} is not a branch ref`);
  }
  if (reasons.length) return [...new Set(reasons)].join('; ');

  const implicit = push.bare || push.refspecs.some(isHeadAlias);
  // Even explicit refspecs can send tags or mirror refs through configuration.
  if (info.configUnknown)
    return 'its repository or config comes from --git-dir, --work-tree, --config-env or GIT_* variables, so the real target cannot be determined';
  if (!info.dir)
    return 'the working directory could not be determined, so the real target cannot be determined';
  let target;
  try {
    target = deps.pushTargetOf(info.dir, {
      remote: push.remote,
      sources: push.sources,
      overrides: info.overrides,
    });
  } catch {
    target = null;
  }
  if (!target || (implicit && !target.branch))
    return 'the current branch could not be determined (detached HEAD or not a repository)';
  const config = { ...target };
  // Only the pushed remote's push and mirror settings apply to this push.
  const remoteName = push.remote ?? config.remoteName ?? 'origin';
  for (const [rawKey, value] of info.overrides) {
    const key = rawKey.toLowerCase();
    if (key === 'push.default') config.pushDefault = value;
    else if (remoteKey(rawKey, 'push') === remoteName)
      config.remotePush = value;
    else if (key === `branch.${config.branch}.merge`.toLowerCase())
      config.upstream = value;
    // A value Git rejects (undefined) counts as enabled: never guess false.
    else if (key === 'push.followtags')
      config.followTags = gitBoolean(value) ?? true;
    else if (remoteKey(rawKey, 'mirror') === remoteName)
      config.remoteMirror = gitBoolean(value) ?? true;
  }
  // --no-follow-tags beats push.followTags (git-push(1)).
  if (push.noFollowTags) config.followTags = false;
  if (config.followTags) return 'push.followTags adds tag pushes';
  if (config.remoteMirror)
    return 'the selected remote is configured to mirror refs';
  if (config.tagSources?.length) return 'a source ref resolves to a local tag';
  if (implicit && isProtectedBranch(config.branch))
    return 'the current branch is main or master';
  // Without `:dst`, Git maps a source through remote.<name>.push, and with
  // push.default=upstream (or tracking) through branch.<src>.merge, so
  // `git push origin feature` can update main.
  if (push.sourceOnly && config.remotePush)
    return 'a remote.<name>.push setting can map the source to another destination; name it explicitly (for example feature:refs/heads/feature)';
  if (
    push.sourceOnly &&
    /^(upstream|tracking)$/i.test(config.pushDefault ?? '')
  )
    return 'push.default=upstream maps the source to its upstream branch; name the destination explicitly (for example feature:refs/heads/feature)';
  if (push.bare) {
    // Keep specific diagnostics for unsafe upstream/default configurations,
    // even though every implicit destination requires intervention below.
    if (isProtectedBranch(config.upstream))
      return 'the current branch tracks main or master as its upstream';
    if (/^matching$/i.test(config.pushDefault ?? ''))
      return 'push.default=matching pushes every matching branch, main included';
    if (config.remotePush)
      return 'a remote.<name>.push setting changes what a bare push sends';
  }
  // A checkout can switch after this hook exits. Never silently allow a
  // destination Git will derive later from HEAD or mutable upstream settings.
  if (implicit)
    return 'its implicit destination can change after this check; specify an explicit work-branch destination (for example HEAD:refs/heads/feature)';
  return null;
}

/** The push's current branch, upstream and the config that can widen a bare push. */
export function realPushTarget(
  dir,
  { remote, sources = [], overrides = [] } = {}
) {
  const configArgs = overrides.flatMap(([key, value]) => [
    '-c',
    value === true ? key : `${key}=${value}`,
  ]);
  const git = (...args) =>
    execFileSync('git', ['-C', dir, ...configArgs, ...args], {
      encoding: 'utf8',
      stdio: ['ignore', 'pipe', 'ignore'],
      timeout: 5000,
      windowsHide: true,
    }).trim();
  const optional = (...args) => {
    try {
      return git(...args);
    } catch (error) {
      if (error.status === 1) return ''; // unset config/ref
      throw error; // a timeout or unreadable config is not proof of absence
    }
  };
  // Batch the reads instead of spawning Git once per config key and source.
  // Preserve the deadline and fail closed on timeouts or unreadable config.
  const branch = optional('symbolic-ref', '--short', '-q', 'HEAD');
  const entries = optional(
    'config',
    '--null',
    '--get-regexp',
    '^(push[.](default|followtags)|remote[.].*[.](push|mirror)|remote[.]pushdefault|branch[.].*[.](merge|remote|pushremote))$'
  )
    .split('\0')
    .filter(Boolean)
    .map(entry => {
      const split = entry.indexOf('\n');
      return split < 0
        ? [entry, true]
        : [entry.slice(0, split), entry.slice(split + 1)];
    });
  const config = new Map(entries);
  const get = key => config.get(key);
  const bool = key => {
    const value = gitBoolean(get(key));
    if (value === undefined)
      throw new ParseError('invalid Git boolean configuration');
    return value;
  };
  const remoteName =
    remote ||
    get(`branch.${branch}.pushremote`) ||
    get('remote.pushdefault') ||
    get(`branch.${branch}.remote`) ||
    'origin';
  const tags = sources.length
    ? new Set(
        git('for-each-ref', '--format=%(refname)', 'refs/tags').split('\n')
      )
    : new Set();
  return {
    branch,
    remoteName,
    followTags: bool('push.followtags'),
    remoteMirror: bool(`remote.${remoteName}.mirror`),
    // Git tries refs/<src> before refs/tags/<src>, so `tags/v1` is the tag.
    tagSources: sources.filter(
      src =>
        src.startsWith('refs/tags/') ||
        tags.has(`refs/tags/${src}`) ||
        tags.has(`refs/${src}`)
    ),
    upstream: get(`branch.${branch}.merge`),
    pushDefault: get('push.default'),
    remotePush: entries.some(([key]) => remoteKey(key, 'push') === remoteName),
  };
}

// ---------------------------------------------------------------------------
// Commands

const unknownStream = stdin =>
  stdin.incomplete === 'size'
    ? 'a literal pipeline was too large to model, so the script it feeds is unknown'
    : 'the guard could not inspect the shell input: a literal pipeline uses a printf option, conversion or escape it does not model, so the script it feeds is unknown';

function checkSegment(segment, ps, state, deps, depth, stdin = []) {
  const {
    words: tokens,
    hereString,
    stdinFile,
    splatted,
  } = tokenize(segment, ps);
  const stripped = stripPrefixes(tokens, ps);
  state.gitStateUnknown ||= stripped.gitStateUnknown;
  const words = stripped.words;
  if (!words.length) {
    if (stripped.gitEnv) state.gitStateUnknown = true;
    return null;
  }
  const prog = progName(words[0]);
  // State set by an earlier command is not present in this hook's own process.
  // Do not guess its resulting repository/config when a later push is checked.
  if (
    ([
      'export',
      'declare',
      'typeset',
      'local',
      'readonly',
      'set',
      'setenv',
      'set-item',
      'set-content',
    ].includes(prog) &&
      words
        .slice(1)
        .some(word =>
          /^(?:\$?env:)?GIT_(DIR|WORK_TREE|COMMON_DIR|CONFIG|NAMESPACE)/i.test(
            word
          )
        )) ||
    /^\$env:GIT_(DIR|WORK_TREE|COMMON_DIR|CONFIG|NAMESPACE)/i.test(words[0])
  )
    state.gitStateUnknown = true;
  if (CD_COMMANDS.has(prog)) {
    applyCd(prog, words, state);
    return null;
  }
  if (prog === 'eval' || prog === 'invoke-expression' || prog === 'iex') {
    const evaluated = { ...state, dirs: state.dirs };
    const scripts = expressionInput(words, ps, stdin);
    if (scripts === stdin && stdin.incomplete) return unknownStream(stdin);
    for (const script of scripts) {
      const reason = analyze(script, ps, evaluated, deps, depth + 1);
      if (reason) return reason;
    }
    Object.assign(state, evaluated);
    return null;
  }
  if (SHELLS.has(prog)) {
    // The inline script: `-c` (sh family, may be clustered as `-lc`), `-Command`
    // or any unambiguous prefix of it (PowerShell), `/c` or `/k` (cmd).
    const powershell = prog === 'pwsh' || prog === 'powershell';
    const input = shellInput(words, prog);
    if (!input.stdin && input.script === null) return null;
    // A file redirect (`sh </dev/null`) replaces the pipe as the script.
    const piped = stdinFile ? [] : stdin;
    if (input.stdin && hereString === undefined && piped.incomplete)
      return unknownStream(piped);
    const script = input.stdin
      ? [
          input.script ?? '',
          ...(hereString === undefined ? piped : [hereString]),
        ].join('\n')
      : input.script;
    const shellState = { ...state, dirs: null };
    for (const path of [...stripped.chdirs, ...input.chdirs])
      shellState.dir = resolveDir(path, shellState.dir);
    shellState.gitStateUnknown ||= stripped.gitEnv;
    return analyze(script, powershell, shellState, deps, depth + 1);
  }
  if (prog !== 'git') return null;

  let dir = state.dir;
  for (const path of stripped.chdirs) dir = resolveDir(path, dir);
  const info = gitInfo(words, dir, stripped.gitEnv || state.gitStateUnknown);
  if (splatted && (info.sub === 'push' || info.sub?.startsWith('@')))
    return 'PowerShell splatting makes its command or push arguments indeterminate';
  // A subcommand the shell computes (`git $verb`, `git %VERB%`, `git $(...)`)
  // may expand to push, so it cannot pass as a non-push command.
  if (/[$%`]|^[@(]/.test(info.sub))
    return 'the git subcommand is computed at run time, so it may be a push';
  if (
    info.sub === 'config' &&
    !info.args.some(arg =>
      /^(?:--(?:get(?:-all|-regexp|-urlmatch)?|list)|get|list)$/.test(arg)
    ) &&
    (info.args.length > 1 ||
      info.args.some(arg => /^--(?:unset|remove|rename|replace|add)/.test(arg)))
  )
    state.gitStateUnknown = true;
  if (info.sub !== 'push') return null;
  // `git push -h` only prints usage; accepted only when it is the sole argument.
  if (info.args.length === 1 && /^(-h|--help)$/.test(info.args[0])) return null;
  return pushReason(info, deps);
}

// Reconstruct literal producers only. Files and generated program output remain
// outside this workflow guard; plain cat forwards a known pipe/here-string.
function pipelineOutput(segment, ps, stdin) {
  const { words, hereString, stdoutAway } = tokenize(segment, ps);
  // `printf ... >/dev/null | sh`: the pipe carries nothing.
  if (stdoutAway) return [];
  const command = stripPrefixes(words, ps).words;
  return literalPipelineOutput(
    command,
    ps,
    stdin,
    ps ? powerShellLiteral(segment) : null,
    hereString
  );
}

/** The program a segment runs, after env prefixes and wrappers. */
function segmentProgram(segment, ps) {
  return progName(stripPrefixes(tokenize(segment, ps).words, ps).words[0]);
}

function analyze(source, ps, outer, deps, depth) {
  if (depth > MAX_DEPTH) throw new ParseError('nesting too deep');
  if (ps) source = stripPowerShellBlockComments(source);
  const { text, extras } = stripHeredocs(source, ps);
  // Substitutions and heredoc bodies run when the shell reaches the command
  // that holds them, so each is checked in the state at that position (a
  // preceding `cd` applies). They run in a child, so their own changes do not
  // leak back.
  const pending = [
    ...substitutionBodies(text, ps).map(({ body, at }) => ({
      at,
      scripts: [body],
    })),
    ...extras.map(extra => ({
      at: extra.at,
      line: extra.asCommands ? extra.line : undefined,
      scripts: extra.asCommands
        ? [extra.body]
        : substitutionBodies(extra.body, ps, extra.expandable).map(
            sub => sub.body
          ),
    })),
  ].sort((a, b) => a.at - b.at);
  // `eval` shares the caller's directory stack; a new shell starts empty.
  const state = {
    dir: outer.dir,
    dirs: outer.dirs ?? null,
    gitStateUnknown: outer.gitStateUnknown,
  };
  // Each heredoc opener line is tokenized once, however many bodies it has.
  const parsedLines = new Map();
  const lineSegments = line => {
    if (parsedLines.has(line)) return parsedLines.get(line);
    const segments = [];
    try {
      for (const segment of splitSegments(line, ps)) {
        if (typeof segment !== 'string') continue;
        try {
          const tokens = tokenize(segment, ps);
          const stripped = stripPrefixes(tokens.words, ps);
          segments.push({
            chdirs: stripped.chdirs,
            gitEnv: stripped.gitEnv,
            receiver: heredocReceiver(stripped.words, tokens) !== null,
          });
        } catch {
          segments.ambiguous = true;
        }
      }
    } catch {
      segments.ambiguous = true;
    }
    parsedLines.set(line, segments);
    return segments;
  };
  let next = 0;
  const runPending = until => {
    // An index walks the sorted entries; shift() would move the rest each time.
    while (next < pending.length && pending[next].at < until) {
      const entry = pending[next++];
      // A heredoc that feeds a shell runs where that shell starts:
      // `env -C /x bash <<EOF` runs the body in /x, and not at all if the
      // cd fails. With one identifiable receiver, check only its directory;
      // otherwise every directory a command on the line could start in.
      // Identical starts are checked once.
      const starts = [];
      const seen = new Set();
      const add = start => {
        const key = `${start.dir}\0${start.gitEnv}`;
        if (seen.has(key)) return;
        seen.add(key);
        starts.push(start);
      };
      const receivers = [];
      const others = [];
      for (const segment of entry.line === undefined
        ? []
        : lineSegments(entry.line)) {
        let dir = state.dir;
        for (const path of segment.chdirs) dir = resolveDir(path, dir);
        const start = { dir, gitEnv: segment.gitEnv };
        if (segment.receiver) receivers.push(start);
        else if (segment.chdirs.length || segment.gitEnv) others.push(start);
      }
      if (receivers.length === 1 && !lineSegments(entry.line).ambiguous)
        add(receivers[0]);
      else {
        add({ dir: state.dir, gitEnv: false });
        for (const start of [...receivers, ...others]) add(start);
      }
      for (const script of entry.scripts)
        for (const start of starts) {
          const child = {
            dir: start.dir,
            dirs: null,
            gitStateUnknown: state.gitStateUnknown || start.gitEnv,
          };
          const reason = analyze(script, ps, child, deps, depth + 1);
          if (reason) return reason;
        }
    }
    return null;
  };
  const items = splitSegments(text, ps);
  const saved = [];
  let piped = false;
  let output = [];
  // && and ||: a command after an operator may not run. Within a list, a
  // command after `&&` alone runs only if every earlier one (any `cd`
  // included) succeeded, so it sees their directory. After a `||`, or once the
  // list ends, a directory change made by a command that may not have run
  // leaves the directory unknown. `cd x || exit` keeps x.
  let op = null; // the operator before the current pipeline, if any
  let sawOr = false;
  let changed = false; // some command in this list changed the directory
  let uncertain = false; // ...and it, or the fallback after it, may not run
  const endList = () => {
    if (uncertain) {
      state.dir = null;
      state.dirs = null;
    }
    op = null;
    sawOr = false;
    changed = false;
    uncertain = false;
  };
  // A list ended by a lone & runs in the background, in a child shell: its
  // directory and stack changes never reach the next list. Restore the state
  // the list started with; if it closes a group that opened in an earlier
  // list (`{ cd x; } &`, `fi &`), that state is unknown.
  let listStart = { dir: state.dir, dirs: state.dirs };
  let listFirst = null;
  for (let k = 0; k < items.length; k++) {
    const item = items[k];
    if (listFirst === null && item !== SEP && item !== BACKGROUND)
      listFirst = item;
    // A command's own substitutions run after the fallback adjustment below,
    // in the directory the command itself may run in; everything before it
    // ran with the previous item.
    if (typeof item !== 'string') {
      const reason = runPending(items.ends[k]);
      if (reason) return reason;
    }
    if (item === AND || item === OR) {
      op = item;
      sawOr ||= item === OR;
      continue;
    }
    if (item !== PIPE && typeof item !== 'string') endList();
    if (item === SEP || item === BACKGROUND) {
      if (item === BACKGROUND) {
        const closesGroup =
          typeof listFirst === 'string' &&
          /^(?:\}|fi|done|esac)(?![^\s;&|<>])/.test(listFirst);
        state.dir = closesGroup ? null : listStart.dir;
        state.dirs = closesGroup ? null : listStart.dirs;
      }
      listStart = { dir: state.dir, dirs: state.dirs };
      listFirst = null;
      piped = false;
      output = [];
      continue;
    }
    if (item === PIPE) {
      piped = true;
      continue;
    }
    const stdin = piped ? output : [];
    const afterPipe = piped;
    piped = false;
    if (item === OPEN || item === BLOCK_OPEN) {
      saved.push({
        state: {
          dir: state.dir,
          dirs: state.dirs,
          gitStateUnknown: state.gitStateUnknown,
        },
        listStart,
        listFirst,
      });
      listStart = { dir: state.dir, dirs: state.dirs };
      listFirst = null;
    } else if (item === CLOSE || item === BLOCK_CLOSE) {
      if (saved.length) {
        const { state: before, ...list } = saved.pop();
        ({ listStart, listFirst } = list);
        if (item === CLOSE) Object.assign(state, before); // subshell state does not leak
        else if (
          state.dir !== before.dir ||
          !sameStack(state.dirs, before.dirs) ||
          state.gitStateUnknown !== before.gitStateUnknown
        ) {
          // A PowerShell block may execute conditionally or in another scope.
          state.dir = null;
          state.dirs = null;
          state.gitStateUnknown = true;
        }
      }
    } else {
      // A fallback may run in the directory before the change; check it
      // there as unknown, then go on assuming the change took effect.
      const fallback = changed && (op === OR || (op !== null && sawOr));
      const assumed = state.dir;
      const assumedDirs = state.dirs;
      // The stack may hold entries pushed by commands that did not run: an
      // eval fallback that pops one must not find a known directory.
      if (fallback) {
        state.dir = null;
        state.dirs = null;
      }
      const pendingReason = runPending(items.ends[k]);
      if (pendingReason) return pendingReason;
      const before = { dir: state.dir, dirs: state.dirs };
      const reason = checkSegment(item, ps, state, deps, depth, stdin);
      if (reason) return reason;
      // A POSIX pipeline runs its commands in subshells, except that zsh and
      // ksh run the last one in the current shell. A command feeding a pipe
      // therefore cannot change the directory, so undo its change before the
      // list bookkeeping sees it. PowerShell pipelines run in the current
      // scope. GIT_* state stays sticky either way.
      if (!ps && items[k + 1] === PIPE) {
        state.dir = before.dir;
        state.dirs = before.dirs;
      }
      if (fallback && state.dir === null) {
        state.dir = assumed;
        if (state.dirs === null) state.dirs = assumedDirs;
        // Only a fallback that ends the shell keeps the destination: after
        // `cd missing || false` the next command still runs, in the old one,
        // and so it does after a top-level `return` (Bash reports an error
        // and continues), so only `exit` counts.
        if (segmentProgram(item, ps) !== 'exit') uncertain = true;
      } else if (
        state.dir !== before.dir ||
        !sameStack(state.dirs, before.dirs)
      ) {
        // A pushd or popd that may not run leaves the stack unknown too.
        changed = true;
        if (op !== null) uncertain = true;
      }
      if (items[k + 1] !== PIPE) op = null;
      // The last command of a POSIX pipeline may or may not run in the
      // current shell (lastpipe), so a directory or stack it changes becomes
      // unknown: a later popd must not restore a known but wrong directory.
      if (
        !ps &&
        afterPipe &&
        items[k + 1] !== PIPE &&
        (state.dir !== before.dir || !sameStack(state.dirs, before.dirs))
      ) {
        state.dir = null;
        state.dirs = null;
      }
      output = pipelineOutput(item, ps, stdin);
      continue;
    }
    output = [];
  }
  endList();
  const reason = runPending(Infinity);
  if (reason) return reason;
  outer.dir = state.dir;
  outer.dirs = state.dirs;
  outer.gitStateUnknown = state.gitStateUnknown;
  return null;
}

// Loose net for text that could not be parsed: better a spurious prompt than a
// missed push to main.
const LOOKS_LIKE_PUSH = /\bgit\b[\s\S]*\bpush\b/i;

const UNPARSEABLE =
  'the command could not be parsed, so its destination cannot be determined';

// File and ref writers from both the GitHub MCP server and connector. Object
// creation (create_commit/create_tree) and reads do not move a branch ref.
const MCP_WRITER =
  /^mcp__.*?(?:__|_)(push_files|create_or_update_file|create_file|update_file|delete_file|update_ref|delete_ref|delete_branch|create_branch)$/i;

function mcpWriteReason(tool, input) {
  const match = typeof tool === 'string' && MCP_WRITER.exec(tool);
  if (!match) return null;
  const action = match[1].toLowerCase();
  // Ref actions and GitHub's unique writers remain recognizable under generic
  // server names. Generic file actions need repository/branch arguments so
  // unrelated filesystem tools continue to pass.
  if (
    !/github/i.test(tool) &&
    ![
      'push_files',
      'create_or_update_file',
      'update_ref',
      'delete_ref',
      'delete_branch',
      'create_branch',
    ].includes(action) &&
    ![
      'branch',
      'branch_name',
      'repo',
      'repository',
      'repository_full_name',
      'repository_name',
    ].some(key => typeof input?.[key] === 'string')
  )
    return null;
  if (
    action === 'delete_ref' ||
    action === 'delete_branch' ||
    input?.force === true
  )
    return 'the MCP tool deletes or forcibly updates a remote ref';
  const ref =
    action === 'update_ref'
      ? (input?.ref ?? input?.branch_name)
      : (input?.branch ?? input?.branch_name);
  if (typeof ref !== 'string' || !ref || /[$`%*?[\]]/.test(ref))
    return 'the MCP write target is implicit or indeterminate';
  if (isProtectedBranch(ref))
    return 'the MCP write destination is main or master';
  if (
    (action === 'update_ref' &&
      input?.ref != null &&
      !/^(?:refs\/)?heads\/.+/.test(ref)) ||
    (ref.startsWith('refs/') && !ref.startsWith('refs/heads/'))
  )
    return 'the MCP write targets a tag or another non-branch ref';
  return null;
}

const RULE =
  'AGENTS.md "Working agreement" rule 2: an agent may push a plain, ' +
  "non-forced work branch without asking, never main without a human's " +
  'explicit go-ahead.';

function intervention(reason, codex) {
  const message = codex
    ? `[git push guard] ${RULE} Blocked because ${reason}. Codex hooks cannot ask for approval, so a human must run this push themselves (or the agent can push a plain work branch instead).`
    : `[git push guard] ${RULE} Needs approval because ${reason}.`;
  return {
    hookSpecificOutput: {
      hookEventName: 'PreToolUse',
      permissionDecision: codex ? 'deny' : 'ask',
      permissionDecisionReason: message,
    },
  };
}

// What the fail-closed denial tells the agent to do instead.
const LITERAL_PUSH =
  'Only a fully literal push is allowed: run it as its own command with ' +
  'literal arguments and an explicit work-branch destination, for example ' +
  '`git push origin HEAD:refs/heads/<branch>` (no variables, substitutions, ' +
  'escapes, eval, source, piped scripts or if/while/for blocks around it).';

function failClosedIntervention(reason, cursor = false) {
  const message = `[git push guard] ${RULE} Blocked because ${reason}, so the guard cannot tell where the push goes. ${LITERAL_PUSH}`;
  if (cursor)
    return {
      permission: 'deny',
      user_message: message,
      agent_message: message,
    };
  return {
    hookSpecificOutput: {
      hookEventName: 'PreToolUse',
      permissionDecision: 'deny',
      permissionDecisionReason: message,
    },
  };
}

/**
 * Decision for one PreToolUse payload: a hook output object, or null to stay
 * silent. `options.codex` selects deny (Codex) over ask (Claude Code);
 * `options.pushTargetOf(dir)` resolves the checkout and is injected in tests.
 */
export function decide(input, options = {}) {
  const codex = options.codex ?? input?.turn_id !== undefined;
  const deps = { pushTargetOf: options.pushTargetOf ?? realPushTarget };
  const tool = input?.tool_name;
  const mcpReason = mcpWriteReason(tool, input?.tool_input);
  if (mcpReason) return intervention(mcpReason, codex);
  if (!SHELL_TOOLS.has(tool)) return null;
  const command = input?.tool_input?.command;
  if (command === undefined || command === null) return null;
  if (typeof command !== 'string')
    return LOOKS_LIKE_PUSH.test(JSON.stringify(input.tool_input))
      ? intervention(UNPARSEABLE, codex)
      : null;
  if (!command.trim()) return null;
  const strict = failClosed(command, {
    guard: 'push',
    dialect: tool === 'PowerShell' ? 'powershell' : 'posix',
  });
  if (strict.reason) return failClosedIntervention(strict.reason);
  const cwd =
    typeof input.cwd === 'string' && input.cwd && isAbsolute(input.cwd)
      ? resolve(input.cwd)
      : null;
  try {
    const reason = analyze(
      command,
      tool === 'PowerShell',
      { dir: cwd },
      deps,
      0
    );
    return reason ? intervention(reason, codex) : null;
  } catch {
    return LOOKS_LIKE_PUSH.test(command)
      ? intervention(UNPARSEABLE, codex)
      : null;
  }
}

// Cursor's beforeShellExecution answer. Cursor documents `ask` for this hook
// (https://cursor.com/docs/agent/hooks). A silent run prints nothing: Cursor
// lists "no output" among hook failures that fail open, while an `allow` could
// approve a command the user's own Cursor settings would have asked about.
function cursorIntervention(reason) {
  const message = `[git push guard] ${RULE} Needs approval because ${reason}.`;
  return { permission: 'ask', user_message: message, agent_message: message };
}

// cmd.exe as a POSIX reading: `^` escapes the next character, a leading `@`
// only hides the echo, and %VAR% / !VAR! expand at run time. Rewriting them
// lets the POSIX parser see `ma^in` as main, `@git` as git and %VAR% as an
// expansion. Over-approximate on purpose (carets inside quotes are literal in
// cmd): a spurious prompt is better than a missed push to main.
const cmdAsPosix = command =>
  command
    .replace(/\^([\s\S])/g, '$1')
    .replace(/(^|[\r\n&|(]\s*)@+(?=\S)/g, '$1')
    .replace(/[%!]([A-Za-z_]\w*)[%!]/g, '$$$1');

// A heredoc is POSIX-only: PowerShell rejects `<` and cmd reads `<<` as a file
// redirect, so a command that uses one cannot run in either of them.
const POSIX_HEREDOC = /<<-?\s*['"]?[A-Za-z_]/;

// Cursor's beforeMCPExecution does not apply an `ask` answer, only `deny`
// (Cursor team reply, November 2026, at
// https://forum.cursor.com/t/beforemcpexecution-hook-does-not-respect-ask-permission/179026),
// so an `ask` would let the write run unprompted. Deny instead.
function cursorMcpDenial(reason) {
  const message = `[git push guard] ${RULE} Blocked because ${reason}. Cursor does not enforce approval prompts for MCP calls, so a human must make this write themselves (or the agent can write to a plain work branch instead).`;
  return { permission: 'deny', user_message: message, agent_message: message };
}

/** Cursor's beforeMCPExecution: the GitHub writer checks the other hooks run. */
function decideCursorMcp(input) {
  const server = String(input.mcp_server_name ?? '');
  const tool = String(input.tool_name ?? '');
  let args = input.tool_input;
  if (typeof args === 'string') {
    try {
      args = JSON.parse(args);
    } catch {
      args = {}; // a writer with unreadable arguments has an unknown target
    }
  }
  if (args === null || typeof args !== 'object') args = {};
  const reason = mcpWriteReason(`mcp__${server}__${tool}`, args);
  return reason ? cursorMcpDenial(reason) : null;
}

/**
 * Decision for one Cursor payload: beforeShellExecution (`command`, `cwd`) or
 * beforeMCPExecution (`tool_name`, `tool_input`, `mcp_server_name`). Returns a
 * hook response, or null to print nothing. Cursor does not say which shell
 * runs a command, so it is read as a POSIX shell and as PowerShell, and on
 * Windows also as cmd.exe; any reading that needs approval asks.
 */
export function decideCursor(input, options = {}) {
  if (
    input?.hook_event_name === 'beforeMCPExecution' ||
    input?.tool_name !== undefined
  )
    return decideCursorMcp(input);
  const deps = { pushTargetOf: options.pushTargetOf ?? realPushTarget };
  const platform = options.platform ?? process.platform;
  const command = input?.command;
  if (command === undefined || command === null) return null;
  if (typeof command !== 'string')
    return LOOKS_LIKE_PUSH.test(JSON.stringify(command))
      ? cursorIntervention(UNPARSEABLE)
      : null;
  if (!command.trim()) return null;
  const cwd =
    typeof input.cwd === 'string' && input.cwd && isAbsolute(input.cwd)
      ? resolve(input.cwd)
      : null;
  // Fail closed in every reading the text parses in. A reading it does not
  // parse in is handled below, and a POSIX heredoc cannot be PowerShell or
  // cmd.exe input.
  const dialects = ['posix', 'powershell'];
  if (platform === 'win32') dialects.push('cmd');
  let posixStrictParsed = false;
  for (const dialect of dialects) {
    if (dialect !== 'posix' && posixStrictParsed && POSIX_HEREDOC.test(command))
      continue;
    const strict = failClosed(command, { guard: 'push', dialect });
    if (dialect === 'posix') posixStrictParsed = strict.parsed;
    if (strict.parsed && strict.reason)
      return failClosedIntervention(strict.reason, true);
  }
  const readings = [
    { text: command, ps: false, posix: true },
    { text: command, ps: true },
  ];
  if (platform === 'win32')
    readings.push({ text: cmdAsPosix(command), ps: false });
  let posixParsed = false;
  let unparsed = false;
  for (const reading of readings) {
    try {
      const reason = analyze(reading.text, reading.ps, { dir: cwd }, deps, 0);
      if (reason) return cursorIntervention(reason);
      if (reading.posix) posixParsed = true;
    } catch {
      unparsed = true;
    }
  }
  // A reading that fails to parse is ignored only when it cannot be the shell
  // that runs the command: a POSIX heredoc that the POSIX reading understood.
  if (
    unparsed &&
    !(posixParsed && POSIX_HEREDOC.test(command)) &&
    LOOKS_LIKE_PUSH.test(command)
  )
    return cursorIntervention(UNPARSEABLE);
  return null;
}

/** Entry for unreadable hook input: only stop text that still looks like a push. */
export function decideRaw(text, options = {}) {
  if (!LOOKS_LIKE_PUSH.test(text)) return null;
  return options.cursor
    ? cursorIntervention(UNPARSEABLE)
    : intervention(UNPARSEABLE, options.codex ?? false);
}

if (isMainModule(import.meta.url)) {
  const codex = process.argv.includes('--codex');
  const cursor = process.argv.includes('--cursor');
  let raw = '';
  try {
    raw = readFileSync(0, 'utf8');
  } catch {
    process.exit(0); // nothing to read: allow, so a hook bug never blocks work
  }
  let input;
  try {
    input = JSON.parse(raw);
  } catch {
    const decision = decideRaw(raw, { codex, cursor });
    if (decision) process.stdout.write(JSON.stringify(decision));
    process.exit(0);
  }
  let decision = null;
  try {
    // Valid JSON of the wrong shape (a bare string, null): same raw check.
    if (input === null || typeof input !== 'object')
      decision = decideRaw(raw, { codex, cursor });
    else if (cursor) decision = decideCursor(input);
    else
      decision = decide(input, {
        codex: codex || input?.turn_id !== undefined,
      });
  } catch {
    decision = null; // a guard bug must not wedge ordinary work
  }
  if (decision) process.stdout.write(JSON.stringify(decision));
}
