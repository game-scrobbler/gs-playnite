// Strict allowlist shared by the push guard (scripts/guard-git-push.mjs) and
// the raw-merge block (scripts/block-raw-pr-merge.mjs).
//
// It does not interpret shell. Four review rounds showed that modelling bash,
// PowerShell and cmd.exe semantics never converges, so this module only asks
// two questions of the raw text:
//
// 1. Is the command sensitive? Its text, matched without case and without
//    unquoting (and again with quote, escape and caret characters deleted),
//    names git, gh, GitHub, GraphQL, merge or push, an interpreter, a shell,
//    an indirection (eval, source, exec, xargs, env, ...), a downloader, a
//    text decoder (printf, base64, ...), or uses expansion syntax ($,
//    backtick, braces, parentheses, a lone &, a glob in command position).
//    Anything else passes untouched.
// 2. If it is sensitive, is it a short list of literal commands in an
//    allowlisted form? The text must pass a strict lexical check (bare words,
//    simple quoted strings, `&&`, `||`, `;` and newlines; nothing else), and
//    every segment must match a form in ALLOWED_FORMS. Otherwise it is denied.
//
// False positives are acceptable here; false negatives are not. This is still
// a workflow guard, not a sandbox: a script file, a git alias or a program
// that pushes without its text naming the verb stays out of reach, and a
// command can be staged across several tool calls through files. Server-side
// branch protection is the durable control where the plan allows it.
import { realpathSync } from 'node:fs';
import { homedir } from 'node:os';
import { isAbsolute, resolve } from 'node:path';

// ---------------------------------------------------------------------------
// Sensitivity

const VERB_WORDS = /(?<![A-Za-z0-9])(?:git|gh|hub)(?![A-Za-z0-9])/i;
const VERB_TEXT = /github|graphql|merge|push/i;

// Programs and keywords that run, decode or fetch code. Matched as a whole
// token (a path such as /bin/sh counts), so `pnpm test:watch` or
// `--env-file` does not match `watch` or `env`.
const RUNNERS = [
  'sh',
  'bash',
  'zsh',
  'dash',
  'ksh',
  'mksh',
  'csh',
  'tcsh',
  'fish',
  'ash',
  'busybox',
  'pwsh',
  'powershell',
  'cmd',
  'wsl',
  'eval',
  'source',
  'exec',
  'xargs',
  'env',
  'command',
  'builtin',
  'alias',
  'function',
  'hash',
  'enable',
  'shopt',
  'trap',
  'nohup',
  'sudo',
  'doas',
  'su',
  'runas',
  'parallel',
  'awk',
  'gawk',
  'mawk',
  'nawk',
  'sed',
  'perl',
  'ruby',
  'php',
  'lua',
  'osascript',
  'cscript',
  'wscript',
  'mshta',
  'tclsh',
  'expect',
  'curl',
  'wget',
  'http',
  'https',
  'xh',
  'aria2c',
  'iwr',
  'irm',
  'iex',
  'icm',
  'saps',
  'sajb',
  'invoke-webrequest',
  'invoke-restmethod',
  'invoke-expression',
  'invoke-command',
  'invoke-item',
  'start-process',
  'start-job',
  'add-type',
  'set-alias',
  'new-alias',
  'sal',
  'nal',
  'doskey',
  'forfiles',
  'schtasks',
  'wmic',
  'rundll32',
  'regsvr32',
  'crontab',
  'printf',
  'base64',
  'base32',
  'xxd',
  'uudecode',
  'openssl',
  'iconv',
  'chmod',
];
const RUNNER_SET = new Set(RUNNERS);
// As an argument, a wrapper that runs another named program (`pnpm exec x`,
// `find -exec x`) only matters through that program's name, which is
// checked on its own. Shells, interpreters and decoders count anywhere.
const PROGRAM_ONLY = new Set([
  'exec',
  'env',
  'command',
  'builtin',
  'nohup',
  'sudo',
  'doas',
  'su',
  'runas',
  'enable',
  'hash',
  'alias',
  'function',
  'trap',
  'shopt',
  'chmod',
]);
const ARG_RUNNER_TOKEN = new RegExp(
  String.raw`(?:^|[\s;&|(){}<>'"\x60=/\\])(?:` +
    RUNNERS.filter(word => !PROGRAM_ONLY.has(word))
      .map(word => word.replace(/-/g, '\\-'))
      .join('|') +
    String.raw`)(?:\.exe)?(?=$|[\s;&|(){}<>'"\x60])`,
  'i'
);
const RUNNER_TOKEN = new RegExp(
  String.raw`(?:^|[\s;&|(){}<>'"\x60=/\\])(?:` +
    RUNNERS.map(word => word.replace(/-/g, '\\-')).join('|') +
    String.raw`)(?:\.exe)?(?=$|[\s;&|(){}<>'"\x60])`,
  'i'
);

// Interpreters count when they evaluate inline code or read their program
// from stdin: an eval flag anywhere in the command, or nothing after the
// interpreter name. `node scripts/x.mjs` alone is not sensitive.
const INTERPRETERS = [
  'node',
  'nodejs',
  'deno',
  'bun',
  'tsx',
  'ts-node',
  'python',
  'python2',
  'python3',
  'py',
  'pypy',
  'pypy3',
];
const INTERPRETER_SET = new Set(INTERPRETERS);
const INTERPRETER_WORD = new RegExp(
  String.raw`(?:^|[\s;&|(){}'"/\\])(?:` +
    INTERPRETERS.join('|').replace(/-/g, '\\-') +
    String.raw`|python3\.\d+)(?:\.exe)?(?=$|[\s;&|(){}<>'"])`,
  'i'
);
const INTERPRETER_STDIN = new RegExp(
  INTERPRETER_WORD.source + String.raw`[ \t]*(?:$|[\r\n|;&<>)])`,
  'i'
);
const EVAL_FLAG =
  /(?:^|\s)(?:-[A-Za-z]*[ecpEC][A-Za-z]*|--(?:eval|print|command|input-type)(?:=\S*)?|-)(?=\s|$)/;

// Expansion and grouping syntax: variables, substitutions, script blocks,
// brace expansion, PowerShell expressions and the call or background `&`.
const EXPANSION = /[$`(){}]|(?<!&)&(?!&)/;
// Blanks after a separator stop at a line break, so a run of blank lines is
// scanned once, not once per line.
const DOT_SOURCE = /(?:^|[\r\n;&|(])[^\S\r\n]*\.\s/;
// A data: URL carries code in the command itself, possibly encoded, so the
// words git or push need not appear (`node --import 'data:text/javascript,...'`).
const INLINE_MODULE = /(?<![A-Za-z0-9])data:[^,]*,/i;
const CMD_VARIABLE = /%[^%\s]+%|![^!\s]+!/;
const WRAPPERS_FOR_POSITION = new Set([
  'time',
  '!',
  'nice',
  'nohup',
  'sudo',
  'doas',
  'exec',
  'command',
  'builtin',
  'env',
  'timeout',
  'stdbuf',
  'ionice',
  'setsid',
  'chrt',
  'taskset',
  'xargs',
  'strace',
  'ltrace',
]);

// Deleting quote, escape and caret characters joins `g'i't`, `g\it`,
// `g^it` and `g``it` back into the word the shell runs.
const normalize = text => text.replace(/['"\x60^\\‘-‟]/g, '');

/** A glob character in the program position of any crude command piece. */
function globInCommandPosition(text) {
  for (const piece of text.split(/[\r\n;&|(){}]/)) {
    const words = piece.trim().split(/\s+/).filter(Boolean);
    let index = 0;
    while (
      index < words.length &&
      (/^[A-Za-z_]\w*=/.test(words[index]) ||
        WRAPPERS_FOR_POSITION.has(words[index].toLowerCase()) ||
        (index > 0 && words[index].startsWith('-')) ||
        (index > 0 && /^\d+[smhd]?$/.test(words[index])))
    )
      index++;
    if (index < words.length && /[*?[\]]/.test(words[index])) return true;
  }
  return false;
}

/**
 * Whether a command needs the allowlist. `options.cmd` adds cmd.exe's
 * `%VAR%` and `!VAR!` expansions (only Cursor on Windows may run cmd.exe).
 */
export function isSensitive(text, options = {}) {
  if (typeof text !== 'string') return true;
  const forms = [text, normalize(text)];
  return forms.some(
    form =>
      VERB_WORDS.test(form) ||
      VERB_TEXT.test(form) ||
      RUNNER_TOKEN.test(form) ||
      (INTERPRETER_WORD.test(form) &&
        (EVAL_FLAG.test(form) || INTERPRETER_STDIN.test(form))) ||
      EXPANSION.test(form) ||
      DOT_SOURCE.test(form) ||
      INLINE_MODULE.test(form) ||
      globInCommandPosition(form) ||
      (options.cmd && CMD_VARIABLE.test(form))
  );
}

// ---------------------------------------------------------------------------
// Lexical check

const BARE = /[A-Za-z0-9._/:@=+,%^~-]/;
const PS_QUOTES = /[‘-‟]/;
const SAFE_ENV = new Set([
  'MSYS_NO_PATHCONV',
  'MSYS2_ARG_CONV_EXCL',
  'PYTHONUTF8',
  'GOMEMLIMIT',
  'FORCE_COLOR',
  'NO_COLOR',
  'CI',
]);

class LexError extends Error {}

const isControl = char => {
  const code = char.charCodeAt(0);
  return code < 0x20 || code === 0x7f;
};

const describe = char =>
  char === '\n'
    ? 'a line break inside a quoted string'
    : isControl(char)
      ? 'a control character'
      : `\`${char}\``;

// Whitespace other than a space, a tab and a line feed (a carriage return,
// a form feed, a no-break space, U+2028 and the like): the shells disagree on
// it, so both lexers refuse it instead of looping on it.
const unsupportedSpace = char =>
  char !== ' ' &&
  char !== '\t' &&
  char !== '\n' &&
  /[\s\u200b\ufeff]/.test(char);
const unsupportedText = char =>
  char === ''
    ? 'an unexpected end of the command'
    : `${char === '\r' ? 'a carriage return' : `U+${char.codePointAt(0).toString(16).toUpperCase().padStart(4, '0')}`} (only spaces, tabs and line feeds separate words)`;

// The first character a quoted string may not hold: PowerShell's typographic
// quotes end its strings early, and control characters (other than a tab, and
// a line break inside single quotes) are never literal text here.
function forbiddenIn(content, single) {
  for (const char of content) {
    if (PS_QUOTES.test(char)) return char;
    if (isControl(char) && char !== '\t' && !(single && char === '\n'))
      return char;
    if (!single && /[$\x60\\!]/.test(char)) return char;
  }
  return null;
}

/**
 * Splits a command into segments of literal tokens, or throws LexError.
 * The grammar is the intersection of what bash and PowerShell read the same
 * way: bare words, single-quoted strings, double-quoted strings without `$`,
 * backtick, backslash or `!`, joined by `&&`, `||`, `;` or line breaks, with
 * an optional `> file`, `>> file` and `2>&1` at the end of a segment.
 */
function lexPortable(text, { powershell = false } = {}) {
  const segments = [];
  let tokens = [];
  let redirected = false;
  let index = 0;
  const end = (separator, at) => {
    if (!tokens.length) {
      // A trailing separator or blank line is fine; an empty command between
      // two separators (`a && && b`, `; a`) is not.
      if (separator === '\n' || separator === null) {
        if (
          separator === null &&
          segments.length &&
          segments.at(-1).separator !== ';' &&
          segments.at(-1).separator !== '\n'
        )
          throw new LexError('the command ends with `&&` or `||`');
        return;
      }
      throw new LexError(`an empty command before \`${separator}\``);
    }
    segments.push({ tokens, separator, at });
    tokens = [];
    redirected = false;
  };
  const boundary = at => at >= text.length || /[\s;&|]/.test(text[at]);
  while (index < text.length) {
    const char = text[index];
    if (char === ' ' || char === '\t') {
      index++;
      continue;
    }
    if (char === '\n') {
      end('\n', index);
      index++;
      continue;
    }
    // Bash keeps a carriage return as part of the word and PowerShell reads
    // it (and other Unicode whitespace) as a separator, so no reading is
    // shared. Every character either advances the lexer or is refused here.
    if (unsupportedSpace(char)) throw new LexError(unsupportedText(char));
    if (char === ';') {
      end(';', index);
      index++;
      continue;
    }
    if (text.startsWith('&&', index) || text.startsWith('||', index)) {
      end(text.slice(index, index + 2), index);
      index += 2;
      continue;
    }
    if (text.startsWith('2>&1', index) && boundary(index + 4)) {
      if (!tokens.length) throw new LexError('`2>&1` without a command');
      redirected = true;
      index += 4;
      continue;
    }
    if (char === '>' && tokens.length) {
      // `> file` or `>> file`: stdout to a literal file. It changes where
      // the output goes, never what runs.
      index += text.startsWith('>>', index) ? 2 : 1;
      while (text[index] === ' ' || text[index] === '\t') index++;
      const start = index;
      while (index < text.length && BARE.test(text[index])) index++;
      if (index === start || !boundary(index))
        throw new LexError('a redirect that is not `> <literal file>`');
      redirected = true;
      continue;
    }
    if (char === '|' || char === '&' || char === '<' || char === '>')
      throw new LexError(
        `\`${char}\` (pipes, background jobs and input redirects are not allowed)`
      );
    if (redirected)
      throw new LexError(
        'words after a redirect (only a trailing `> file` and `2>&1` are allowed)'
      );
    tokens.push(readToken());
  }
  end(null, index);
  return segments;

  function readToken() {
    const start = index;
    let value = '';
    let quotedOnly = null;
    let pieces = 0;
    let status = false;
    while (index < text.length && !/[\s;|&>]/.test(text[index])) {
      const char = text[index];
      if (
        char === '$' &&
        text[index + 1] === '?' &&
        (index + 2 >= text.length || /[\s;|&>]/.test(text[index + 2]))
      ) {
        // `echo EXIT=$?`: the exit status, a number in bash and a boolean
        // in PowerShell. Only echo may print it (see classify).
        value += '$?';
        index += 2;
        status = true;
        pieces++;
        if (quotedOnly === null) quotedOnly = false;
        continue;
      }
      if (char === "'" || char === '"') {
        if (pieces > 0 && quotedOnly) throw new LexError(concatenated());
        const close = text.indexOf(char, index + 1);
        if (close < 0) throw new LexError('an unterminated quoted string');
        const content = text.slice(index + 1, close);
        if (!content)
          throw new LexError(
            'an empty quoted string (PowerShell drops it, bash keeps it)'
          );
        const bad = forbiddenIn(content, char === "'");
        if (bad)
          throw new LexError(
            `${describe(bad)} inside a ${char === "'" ? 'single' : 'double'}-quoted string`
          );
        if (pieces === 0) quotedOnly = true;
        value += content;
        index = close + 1;
        pieces++;
        // PowerShell reads `'a'b` as two arguments and bash as one.
        if (quotedOnly && index < text.length && !/[\s;|&>]/.test(text[index]))
          throw new LexError(concatenated());
        continue;
      }
      if (!BARE.test(char))
        throw new LexError(
          `${describe(char)} outside quotes (${PS_QUOTES.test(char) ? 'PowerShell reads it as a quote' : 'not a literal word character'})`
        );
      if (pieces === 0) quotedOnly = false;
      let run = '';
      while (index < text.length && BARE.test(text[index]))
        run += text[index++];
      value += run;
      pieces++;
      if (text[index] === "'" || text[index] === '"') {
        // `x'y'` is one argument in both shells, but `''` is an escaped
        // quote to PowerShell.
        if (text[index + 1] === text[index])
          throw new LexError('an empty quoted string inside a word');
      }
    }
    if (index === start) throw new LexError(unsupportedText(text[index] ?? ''));
    const raw = text.slice(start, index);
    if (/^\d+$/.test(raw) && /[<>]/.test(text[index] ?? ''))
      throw new LexError('a numbered redirect such as `2>file`');
    if (/^,|,$|,,/.test(raw))
      throw new LexError(
        'a comma at the edge of a word (PowerShell reads `,x` as an array)'
      );
    if (raw === '--%')
      throw new LexError('`--%` (PowerShell stops parsing after it)');
    // PowerShell splats `@name` (an unset variable passes nothing).
    if (powershell && /^@\w+$/.test(raw))
      throw new LexError('`@name`, which PowerShell reads as splatting');
    return { value, raw, quoted: quotedOnly === true, status };
  }

  function concatenated() {
    return 'a quoted string joined to other text (PowerShell splits `"a"b` into two arguments)';
  }
}

/**
 * The same text as cmd.exe passes it to a program: `'` is not a quote, `;`
 * is an ordinary character, `^` escapes the next one, and only `"` quotes.
 */
function lexCmd(text) {
  const segments = [];
  let tokens = [];
  let redirected = false;
  let index = 0;
  const end = (separator, at) => {
    if (!tokens.length) {
      if (separator === '\n' || separator === null) return;
      throw new LexError(`an empty command before \`${separator}\``);
    }
    segments.push({ tokens, separator, at });
    tokens = [];
    redirected = false;
  };
  while (index < text.length) {
    const char = text[index];
    if (char === ' ' || char === '\t') {
      index++;
      continue;
    }
    if (char === '\n' || (char === '\r' && text[index + 1] === '\n')) {
      end('\n', index);
      index += char === '\r' ? 2 : 1;
      continue;
    }
    if (unsupportedSpace(char)) throw new LexError(unsupportedText(char));
    if (text.startsWith('&&', index) || text.startsWith('||', index)) {
      end(text.slice(index, index + 2), index);
      index += 2;
      continue;
    }
    if (text.startsWith('2>&1', index)) {
      if (!tokens.length) throw new LexError('`2>&1` without a command');
      redirected = true;
      index += 4;
      continue;
    }
    if (char === '>' && tokens.length) {
      index += text.startsWith('>>', index) ? 2 : 1;
      while (text[index] === ' ' || text[index] === '\t') index++;
      const start = index;
      while (index < text.length && /[A-Za-z0-9._/:@=+,~-]/.test(text[index]))
        index++;
      if (index === start)
        throw new LexError('a redirect that is not `> <literal file>`');
      redirected = true;
      continue;
    }
    if (char === '|' || char === '&' || char === '<' || char === '>')
      throw new LexError(
        `\`${char}\` (pipes, background jobs and input redirects are not allowed)`
      );
    if (redirected)
      throw new LexError(
        'words after a redirect (only a trailing `> file` and `2>&1` are allowed)'
      );
    let value = '';
    let raw = '';
    let quote = false;
    const start = index;
    while (index < text.length) {
      const c = text[index];
      if (c === '\r' || c === '\n') {
        if (quote) throw new LexError('a line break inside a quoted string');
        if (c === '\n' || text[index + 1] === '\n') break;
        throw new LexError(unsupportedText(c));
      }
      if ((!quote && unsupportedSpace(c)) || (isControl(c) && c !== '\t'))
        throw new LexError(unsupportedText(c));
      if (!quote && /[\s&|<>]/.test(c)) break;
      if (c === '%') throw new LexError('`%` (cmd.exe expands `%VAR%`)');
      if (c === '"') quote = !quote;
      else if (c === '^' && !quote) {
        const next = text[index + 1];
        if (next === undefined || !/[A-Za-z0-9._/:@=+,~'-]/.test(next))
          throw new LexError('a `^` escape outside a word (cmd.exe)');
        value += next;
        raw += c + next;
        index += 2;
        continue;
      } else value += c;
      raw += c;
      index++;
    }
    if (quote) throw new LexError('an unterminated quoted string');
    if (index === start) throw new LexError(unsupportedText(text[index] ?? ''));
    if (/^\d+$/.test(raw) && /[<>]/.test(text[index] ?? ''))
      throw new LexError('a numbered redirect such as `2>file`');
    tokens.push({ value, raw, quoted: /"/.test(raw), status: false });
  }
  end(null, index);
  return segments;
}

// ---------------------------------------------------------------------------
// Forms

export const ALLOWED_FORMS = [
  '`git push [-u|--set-upstream] <remote> HEAD:refs/heads/<branch>` or `git push [-u] <remote> <branch>` (literal, one ref; not main or master, no force, delete, tags, mirror or --all)',
  'read-only git: status, log, diff, show, fetch, branch, rev-parse, remote -v, config --get, grep, ls-files, ls-remote, merge-base and similar',
  'other local git: add, commit, switch, checkout, restore, reset, stash, worktree, rebase (no --exec), merge, pull, cherry-pick, revert, tag (no -c, --git-dir, --no-verify)',
  'gh reads: pr view/list/checks/diff/status, issue view/list, run view/list/watch, repo view, auth status, label list, variable list/get, workflow list/view, `gh api <literal path>` (GET) and read-only `gh api graphql -f query=...`',
  'gh writes that are not merges: pr create/comment/edit/ready, issue create/comment/edit, label create',
  '`node scripts/merge-pr.mjs ...`, `node --test ...`, `node <script file> ...` `powershell -ExecutionPolicy Bypass -File <script>.ps1 ...` and other programs (pnpm, npm, npx, cd, echo, cat, grep, rg, ls) whose arguments mention git, GitHub, merge or push only inside a file path',
];

export const FORMS_TEXT =
  'Allowed forms in a command that mentions git, gh, GitHub, merge, push, a shell or an interpreter: ' +
  ALLOWED_FORMS.map((form, index) => `(${index + 1}) ${form}`).join('; ') +
  '. Write each command literally: no variables, substitutions, pipes, globs, here-documents, escapes or shell wrappers; join commands only with `&&`, `||`, `;` or line breaks.';

const isProtectedBranch = ref =>
  /^(?:(?:refs\/)?heads\/)?(?:main|master)$/i.test(String(ref ?? ''));
export { isProtectedBranch };

const BRANCH =
  /^(?![-+])(?!.*\.\.)(?!.*\/\/)(?!.*@\{)[A-Za-z0-9._/+-]+(?<![./])$/;
const REMOTE = /^[A-Za-z0-9][A-Za-z0-9._-]*$/;
const progName = word =>
  word
    .replace(/\\/g, '/')
    .split('/')
    .pop()
    .toLowerCase()
    .replace(/\.(exe|cmd|bat|ps1|com)$/, '');

/** Absolute path of a literal cd or -C target, or null. */
export function resolveDir(target, base) {
  if (target == null || target === '-' || target === '+') return null;
  let path = String(target);
  if (/^~([/\\]|$)/.test(path)) path = homedir() + path.slice(1);
  else if (path.startsWith('~')) return null;
  if (process.platform === 'win32')
    path = path.replace(/^\/([a-zA-Z])(?=\/|$)/, '$1:/');
  if (!isAbsolute(path)) {
    if (!base) return null;
    path = resolve(base, path);
  }
  return resolve(path);
}

const deny = reason => ({ deny: reason });

// A cd or -C target as the shell reads it. Bash expands a leading `~` only
// when it is unquoted, PowerShell resolves `~` even inside quotes and cmd.exe
// never does, so a `~` that any reading leaves literal is an unknown
// directory rather than a guess.
function targetDir(token, base, mode) {
  if (token.value.startsWith('~') && (mode.cmd || token.raw !== token.value))
    return null;
  if (mode.physical && hasParentStep(token.value))
    return physicalDir(token.value, base);
  return resolveDir(token.value, base);
}

// Bash searches CDPATH for a bare relative cd operand (`cd work`), and
// PowerShell's Set-Location can resolve one against other providers, so only
// an absolute path, ~, or a path starting with ./ or ../ has a known target.
function cdTarget(token, base, mode) {
  const value = token.value;
  // `cd D:` prints or enters D:'s own current directory, depending on the
  // shell, and `cd D:work` is relative to it. Neither target is known here.
  if (/^[A-Za-z]:(?![/\\])/.test(value)) return null;
  if (!/^(?:[/\\~]|[A-Za-z]:|\.\.?(?:[/\\]|$))/.test(value)) return null;
  const target = targetDir(token, base, mode);
  // Without /d, cmd.exe remembers a directory on another drive but stays on
  // the active one, so the next command does not run in the target.
  if (mode.cmd && driveOf(target) !== driveOf(base)) return null;
  return target;
}

const driveOf = (path) => /^[A-Za-z]:/.exec(path ?? '')?.[0].toLowerCase();

const hasParentStep = path => /(?:^|[/\\])\.\.(?:[/\\]|$)/.test(path);

// Git changes into a -C directory with chdir, so on POSIX `link/..` is the
// parent of wherever the symlink points, not the directory holding it (cd
// in bash and PowerShell collapses `..` textually first, and Windows path
// handling is textual too). Resolve such a path through the filesystem;
// when it does not resolve, the directory is unknown.
function physicalDir(target, base) {
  if (process.platform === 'win32') return resolveDir(target, base);
  let path = String(target);
  if (/^~(?:\/|$)/.test(path)) path = homedir() + path.slice(1);
  if (!path.startsWith('/')) {
    if (!base) return null;
    path = `${base}/${path}`;
  }
  try {
    return realpathSync.native(path);
  } catch {
    return null;
  }
}

// A token excused from the verb check: a file path that merely contains the
// word (scripts/merge-pr.mjs, .github/workflows/ci.yml), never a URL, a
// GitHub API host or a path to a git, gh, shell or interpreter binary.
function pathLike(token) {
  let value = token.value;
  if (value.startsWith('-')) {
    const equals = value.indexOf('=');
    if (equals < 0) return false;
    value = value.slice(equals + 1);
  }
  if (!value || /\s/.test(value)) return false;
  if (/:\/\/|github\.com|api\.github|^github:|graphql/i.test(value))
    return false;
  if (!/\//.test(value) && !/\.[A-Za-z0-9]{1,8}$/.test(value)) return false;
  const base = progName(value);
  if (
    ['git', 'gh', 'hub'].includes(base) ||
    RUNNER_SET.has(base) ||
    INTERPRETER_SET.has(base)
  )
    return false;
  return true;
}

const verbIn = text =>
  [text, normalize(text)].some(
    form => VERB_WORDS.test(form) || VERB_TEXT.test(form)
  );
const runnerIn = text =>
  [text, normalize(text)].some(form => RUNNER_TOKEN.test(form));
const interpreterToken = token =>
  INTERPRETER_SET.has(progName(token.value)) ||
  /^python3\.\d+$/.test(progName(token.value));

// Programs whose arguments are only data: nothing they are given runs.
const DATA_PROGRAMS = new Set([
  'echo',
  'cat',
  'head',
  'tail',
  'wc',
  'ls',
  'dir',
  'pwd',
  'grep',
  'egrep',
  'fgrep',
  'rg',
  'findstr',
  'true',
  'false',
  'sleep',
  'write-output',
  'write-host',
  'get-content',
  'select-string',
  'sls',
]);

// Shell, PowerShell and cmd.exe keywords: conditionals, loops and blocks
// decide which of the following commands run, so none may appear.
const KEYWORDS = new Set([
  'if',
  'then',
  'else',
  'elif',
  'elseif',
  'fi',
  'for',
  'foreach',
  'while',
  'until',
  'do',
  'done',
  'case',
  'esac',
  'select',
  'in',
  'coproc',
  'time',
  '[[',
  'switch',
  'try',
  'catch',
  'finally',
  'param',
  'begin',
  'process',
  'end',
  'filter',
  'workflow',
  'data',
  'throw',
  'break',
  'continue',
  'goto',
  'setlocal',
  'endlocal',
]);

// Programs that change the directory or environment of later commands.
const STATE_PROGRAMS = new Set([
  'chdir',
  'pushd',
  'popd',
  'set-location',
  'sl',
  'push-location',
  'pop-location',
  'export',
  'set',
  'setx',
  'unset',
  'declare',
  'typeset',
  'readonly',
  'local',
  'set-item',
  'si',
  'set-variable',
  'sv',
  'new-variable',
  'nv',
  'z',
]);

/**
 * Checks one literal segment. Returns {ok: true}, {deny: reason},
 * {cd: dir} or {push: {dir, args}}.
 */
function classify(tokens, dir, mode = {}) {
  let start = 0;
  while (
    start < tokens.length - 1 &&
    /^[A-Za-z_]\w*=/.test(tokens[start].raw) &&
    !tokens[start].quoted
  ) {
    const name = tokens[start].raw.split('=')[0];
    if (!SAFE_ENV.has(name))
      return deny(
        `the environment assignment ${name}= (only ${[...SAFE_ENV].join(', ')} may prefix a command)`
      );
    start++;
  }
  tokens = tokens.slice(start);
  const program = tokens[0];
  if (
    tokens.some(token => token.status) &&
    !['echo', 'write-output', 'write-host'].includes(progName(program.value))
  )
    return deny('`$?` outside an echo');
  if (program.quoted || program.raw !== program.value)
    return deny('a quoted program name');
  const name = progName(program.value);
  const exact = program.value.toLowerCase().replace(/\.exe$/, '');
  if (exact === 'git') return classifyGit(tokens, dir, mode);
  if (exact === 'gh') return classifyGh(tokens);
  if (name === 'git' || name === 'gh')
    return deny(`${program.value}: run git and gh by name, not by path`);
  if (exact === 'cd') {
    if (tokens.length > 2) return deny('cd with more than one argument');
    return {
      cd:
        tokens.length === 1
          ? mode.cmd
            ? null // cmd.exe's bare cd prints the directory
            : homedir()
          : cdTarget(tokens[1], dir, mode),
    };
  }
  if (KEYWORDS.has(program.value.toLowerCase()))
    return deny(
      `the keyword ${program.value} (no conditionals, loops or blocks)`
    );
  if (program.value === '.')
    return deny('`.` (it sources a script into the shell)');
  if (STATE_PROGRAMS.has(name))
    return deny(
      `${program.value}, which changes the directory or environment of the next command (use \`cd <dir> &&\` or \`git -C <dir>\`)`
    );
  if (interpreterToken(program)) return classifyInterpreter(tokens, name);
  if (name === 'powershell' || name === 'pwsh')
    return classifyPowerShellFile(tokens);
  if (RUNNER_SET.has(name) || runnerIn(program.raw))
    return deny(`${program.value}, which runs, decodes or fetches code`);
  if (verbIn(program.raw) && !pathLike(program))
    return deny(`the program ${program.value}`);
  if (DATA_PROGRAMS.has(name)) {
    if (
      name === 'rg' &&
      tokens.some(token => /^--pre(?:=|$)/.test(token.value))
    )
      return deny('rg --pre, which runs a program on each file');
    return { ok: true };
  }
  return genericArguments(tokens, 1, program.value);
}

/** Arguments of a program that is not itself sensitive. */
function genericArguments(tokens, from, label) {
  for (let index = from; index < tokens.length; index++) {
    const token = tokens[index];
    if (INLINE_MODULE.test(token.value))
      return deny(`${label} is given a data: URL (inline code)`);
    if (interpreterToken(token)) {
      const next = tokens[index + 1];
      if (!next || next.value.startsWith('-') || !pathLike(next))
        return deny(
          `${label} runs ${token.value} without a script file (inline code or stdin)`
        );
      index++;
      continue;
    }
    const base = progName(token.value);
    if (
      [token.raw, normalize(token.raw)].some(form =>
        ARG_RUNNER_TOKEN.test(form)
      ) ||
      (RUNNER_SET.has(base) && !PROGRAM_ONLY.has(base))
    )
      return deny(
        `${label} is given \`${token.value}\`, which runs, decodes or fetches code`
      );
    if (verbIn(token.raw) && !pathLike(token))
      return deny(
        `${label} is given \`${token.value}\` (git, gh, GitHub, merge and push may appear only inside a file path here)`
      );
  }
  return { ok: true };
}

const NODE_EVAL =
  /^(?:-[A-Za-z]*[ep][A-Za-z]*|--(?:eval|print|input-type)(?:=.*)?|-)$/;
// Options that load a module before the script. The module must be a file or
// a package name: a URL (data:, https:) is code the guard cannot read.
const NODE_MODULE_OPTION =
  /^(?:--(?:import|require|loader|experimental-loader)|-r)(?:=([\s\S]*))?$/;
const URL_SCHEME = /^(?!(?:file|node):|[A-Za-z]:)[A-Za-z][A-Za-z0-9+.-]*:/i;
const NODE_VALUE_OPTIONS =
  /^(?:--(?:import|require|loader|experimental-loader|env-file|env-file-if-exists|conditions|disable-warning|test-name-pattern|test-skip-pattern|test-reporter|test-reporter-destination|test-concurrency|test-timeout|test-shard|max-old-space-size|stack-size)|-r|-C)$/;
const NODE_SAFE_OPTION =
  /^--(?:import|require|loader|experimental-loader|env-file|env-file-if-exists|conditions|disable-warning|test|test-[a-z-]+|experimental-[a-z-]+|no-warnings|no-deprecation|enable-source-maps|max-old-space-size|stack-size|trace-[a-z-]+|watch|watch-path|expose-gc|preserve-symlinks)(?:=.*)?$/;
const REQUIRE_RESOLVE = /^require\.resolve\((['"])[A-Za-z0-9@._/-]+\1\)$/;
const SCRIPT_FILE = /\.(?:mjs|cjs|js|mts|cts|ts|py)$/i;

function classifyInterpreter(tokens, name) {
  const args = tokens.slice(1);
  if (
    name === 'node' &&
    args.length === 2 &&
    /^-(?:p|e|pe)$/.test(args[0].value) &&
    REQUIRE_RESOLVE.test(args[1].value)
  )
    return { ok: true };
  let index = 0;
  let test = false;
  while (index < args.length && args[index].value.startsWith('-')) {
    const option = args[index].value;
    if (option === '--') break;
    if (NODE_EVAL.test(option) || !NODE_SAFE_OPTION.test(option)) {
      if (name === 'node' || !/^-[uBO]+$/.test(option))
        return deny(
          `${tokens[0].value} ${option} (inline code, stdin or an option the guard does not allow)`
        );
    }
    const module = NODE_MODULE_OPTION.exec(option);
    if (module && URL_SCHEME.test(module[1] ?? args[index + 1]?.value ?? ''))
      return deny(
        `${tokens[0].value} ${option.split('=')[0]} with a URL (inline or remote code)`
      );
    if (option === '--test') test = true;
    index += NODE_VALUE_OPTIONS.test(option) && !option.includes('=') ? 2 : 1;
  }
  if (test && name === 'node') {
    for (const token of args.slice(index))
      if (NODE_EVAL.test(token.value))
        return deny(`node --test with ${token.value}`);
    return genericArguments(args, index, 'node --test');
  }
  const script = args[index];
  if (!script || !SCRIPT_FILE.test(script.value) || !pathLike(script))
    return deny(
      `${tokens[0].value} without a script file (inline code or stdin)`
    );
  if (/(?:^|\/)scripts\/merge-pr\.mjs$/.test(script.value.replace(/\\/g, '/')))
    return { ok: true };
  return genericArguments(
    args,
    index + 1,
    `${tokens[0].value} ${script.value}`
  );
}

// gs-playnite: AGENTS.md and CLAUDE.md tell agents to run repository scripts
// as `powershell -ExecutionPolicy Bypass -File scripts/<name>.ps1`
// (setup-hooks.ps1, format-code.ps1). Only that form passes: a literal .ps1
// file path after -File, with -NoProfile, -NonInteractive and
// -ExecutionPolicy before it; -Command, -EncodedCommand and every other
// option stay denied. A script file is out of reach, as for `node <file>`.
const PS_FLAG = /^-(?:NoProfile|NonInteractive|NoLogo)$/i;
const PS_FILE = /\.ps1$/i;

function classifyPowerShellFile(tokens) {
  let index = 1;
  while (index < tokens.length) {
    const option = tokens[index].value;
    if (PS_FLAG.test(option)) index++;
    else if (/^-ExecutionPolicy$/i.test(option)) {
      if (!/^(?:Bypass|RemoteSigned)$/i.test(tokens[index + 1]?.value ?? ''))
        return deny(`${tokens[0].value} -ExecutionPolicy without Bypass or RemoteSigned`);
      index += 2;
    } else break;
  }
  const file = tokens[index + 1];
  if (
    !/^-File$/i.test(tokens[index]?.value ?? '') ||
    !file ||
    !PS_FILE.test(file.value) ||
    !pathLike(file)
  )
    return deny(
      `${tokens[0].value} without \`-File <script>.ps1\` (inline code, stdin or an option the guard does not allow)`
    );
  return genericArguments(
    tokens,
    index + 2,
    `${tokens[0].value} -File ${file.value}`
  );
}

// git subcommands an agent may run in a sensitive command, with options that
// would run code, skip hooks or reach another repository refused.
const GIT_LOCAL = new Set([
  'status',
  'log',
  'diff',
  'show',
  'shortlog',
  'describe',
  'rev-parse',
  'rev-list',
  'merge-base',
  'ls-files',
  'ls-tree',
  'ls-remote',
  'cat-file',
  'grep',
  'blame',
  'reflog',
  'for-each-ref',
  'show-ref',
  'name-rev',
  'range-diff',
  'whatchanged',
  'count-objects',
  'check-ignore',
  'check-attr',
  'diff-tree',
  'diff-index',
  'diff-files',
  'version',
  'help',
  'add',
  'rm',
  'mv',
  'restore',
  'reset',
  'switch',
  'checkout',
  'stash',
  'worktree',
  'commit',
  'cherry-pick',
  'revert',
  'tag',
  'merge',
  'pull',
  'fetch',
  'branch',
  'clean',
  'apply',
  'am',
  'format-patch',
  'init',
  'notes',
  'sparse-checkout',
  'gc',
  'prune',
  'fsck',
  'symbolic-ref',
  'update-ref',
  'update-index',
  'hash-object',
  'write-tree',
  'read-tree',
  'rebase',
  'bisect',
  'config',
  'remote',
  'submodule',
  'clone',
]);
const CONFIG_READ =
  /^(?:--get|--get-all|--get-regexp|--get-urlmatch|--list|-l|get|list)$/;
const CONFIG_SCOPE =
  /^(?:--global|--local|--system|--worktree|--show-origin|--show-scope|--null|-z|--name-only|--includes|--no-includes|--bool|--int|--path|--type=\w+|--default=.*)$/;

function classifyGit(tokens, dir, mode = {}) {
  let index = 1;
  let gitDir = dir;
  while (index < tokens.length && tokens[index].value.startsWith('-')) {
    const option = tokens[index].value;
    if (option === '-C') {
      const target = tokens[index + 1];
      if (!target) return deny('git -C without a directory');
      gitDir = targetDir(target, gitDir, { ...mode, physical: true });
      index += 2;
    } else if (option === '--no-pager' || option === '-P') index++;
    else
      return deny(
        `the git option ${option} (only -C <dir> and --no-pager may come before the subcommand)`
      );
  }
  const sub = tokens[index]?.value;
  if (!sub) return deny('git without a subcommand');
  const args = tokens.slice(index + 1).map(token => token.value);
  const skip = hookSkipOption(sub, args);
  if (skip)
    return deny(
      `${skip}, which AGENTS.md prohibits (hooks and signing are never bypassed: --no-verify, --no-gpg-sign)`
    );
  if (sub === 'push') {
    const reason = pushFormReason(tokens.slice(index + 1));
    if (reason) return deny(reason);
    return { push: { dir: gitDir, args } };
  }
  if (!GIT_LOCAL.has(sub))
    return deny(
      `git ${sub} (not an allowlisted subcommand; aliases are refused)`
    );
  const has = pattern => args.some(arg => pattern.test(arg));
  if (['fetch', 'pull', 'clone', 'ls-remote'].includes(sub)) {
    if (has(/^--upload-pack(?:=|$)/)) return deny(`git ${sub} --upload-pack`);
    if (
      sub === 'clone' &&
      has(/^(?:-u|-c|--config(?:=|$)|--template(?:=|$)|--upload-pack)/)
    )
      return deny('git clone with -u, -c, --config or --template');
  }
  if (sub === 'rebase' && has(/^(?:--exec(?:=|$)|-[A-Za-z]*x)/))
    return deny('git rebase --exec');
  if (sub === 'bisect' && args[0] === 'run') return deny('git bisect run');
  if (sub === 'submodule' && !['status', 'summary'].includes(args[0] ?? ''))
    return deny(`git submodule ${args[0] ?? ''}`.trim());
  if (sub === 'config') {
    let at = 0;
    while (at < args.length && CONFIG_SCOPE.test(args[at])) at++;
    if (!CONFIG_READ.test(args[at] ?? ''))
      return deny(
        'git config other than a read (--get, --get-all, --get-regexp, --list)'
      );
  }
  if (sub === 'remote') {
    const ok =
      args.length === 0 ||
      (args.length === 1 && /^(?:-v|--verbose)$/.test(args[0])) ||
      (args.length === 2 && ['show', 'get-url'].includes(args[0]));
    if (!ok) return deny('git remote other than -v, show or get-url');
  }
  return { ok: true, refChange: changesRefs(sub, args) };
}

// Subcommands that can create a tag, rename or switch a branch or change what
// a branch tracks. The push checks read the checkout before the whole command
// runs, so a push chained after one of these is checked against stale state.
// Committing, merging or rebasing in place only moves the current branch tip,
// which no push check reads.
// For branch and tag: the long options that only list (anything else may
// create, delete, move, copy or re-point a ref), and those that take a value.
const LISTING_LONG =
  /^--(?:list|show-current|all|remotes|verbose|quiet|no-color|color(?:=.*)?|column(?:=.*)?|no-column|sort=.*|format=.*|ignore-case|omit-empty|abbrev(?:=.*)?|no-abbrev|contains(?:=.*)?|no-contains(?:=.*)?|merged(?:=.*)?|no-merged(?:=.*)?|points-at(?:=.*)?)$/;
const LISTING_VALUE =
  /^--(?:contains|no-contains|merged|no-merged|points-at|sort|format)$/;
function changesRefs(sub, args) {
  // A bisect step checks out another commit; these only report.
  if (sub === 'bisect')
    return !['log', 'terms', 'view', 'visualize'].includes(args[0]);
  if (['branch', 'tag'].includes(sub)) {
    // Any write option counts, wherever it is: `git tag -m --list v1`
    // creates v1, whatever `--list` looks like.
    let listing = false;
    let positional = false;
    for (let at = 0; at < args.length; at++) {
      const arg = args[at];
      if (arg === '--') {
        positional ||= at + 1 < args.length;
        break;
      }
      if (/^-[^-]/.test(arg)) {
        // -n<num> (tag) and -vv are listing; anything else in the group may write.
        if (sub === 'tag' && /^-n\d*$/.test(arg)) continue;
        if (
          /^-[lrv]+$/.test(arg) ||
          (sub === 'branch' && /^-[alrv]+$/.test(arg))
        ) {
          if (arg.includes('l')) listing = true;
          continue;
        }
        // Any other short group (-m, -d, -am, an unknown letter) may write.
        return true;
      }
      if (arg.startsWith('--')) {
        if (!LISTING_LONG.test(arg)) return true;
        if (/^--(?:list|show-current)$/.test(arg)) listing = true;
        if (LISTING_VALUE.test(arg)) at++;
        continue;
      }
      positional = true;
    }
    // A name without -l/--list creates a branch or tag.
    return positional && !listing;
  }
  return [
    'checkout',
    'switch',
    'reset',
    'fetch',
    'pull',
    'clone',
    'worktree',
    'stash',
    'rebase',
    'update-ref',
    'symbolic-ref',
    'replace',
  ].includes(sub);
}

// Subcommands with a --no-verify option (it skips the pre-commit,
// commit-msg, pre-merge-commit, pre-rebase or pre-push hook): their short
// options that take a value, their long options that take a value, and
// whether a short -n means --no-verify (commit only; elsewhere it is
// --no-stat or --dry-run).
const HOOK_SKIPPING = new Map([
  [
    'commit',
    {
      short: 'mFCct',
      long: [
        'message',
        'file',
        'reuse-message',
        'reedit-message',
        'template',
        'author',
        'date',
        'trailer',
        'fixup',
        'squash',
        'cleanup',
        'pathspec-from-file',
      ],
      n: true,
    },
  ],
  [
    'merge',
    {
      short: 'mFsX',
      long: [
        'message',
        'file',
        'strategy',
        'strategy-option',
        'cleanup',
        'into-name',
      ],
    },
  ],
  [
    'pull',
    {
      short: 'sX',
      long: [
        'strategy',
        'strategy-option',
        'upload-pack',
        'depth',
        'deepen',
        'shallow-since',
        'shallow-exclude',
        'negotiation-tip',
      ],
    },
  ],
  [
    'rebase',
    {
      short: 'sXx',
      long: ['onto', 'strategy', 'strategy-option', 'exec', 'empty'],
    },
  ],
  [
    'am',
    {
      short: 'pC',
      long: [
        'directory',
        'exclude',
        'include',
        'whitespace',
        'resolvemsg',
        'patch-format',
      ],
    },
  ],
  [
    'cherry-pick',
    {
      short: 'mX',
      long: ['mainline', 'strategy', 'strategy-option', 'cleanup'],
    },
  ],
  [
    'revert',
    {
      short: 'mX',
      long: ['mainline', 'strategy', 'strategy-option', 'cleanup'],
    },
  ],
  ['push', { short: '', long: [] }],
  [
    'tag',
    {
      short: 'mFu',
      long: [
        'message',
        'file',
        'local-user',
        'cleanup',
        'trailer',
        'sort',
        'format',
        'contains',
        'no-contains',
        'merged',
        'no-merged',
        'points-at',
        'color',
        'column',
      ],
    },
  ],
]);

/**
 * The hook-skipping option a git command passes, or null. One scan, as Git
 * parses: an option's value is skipped (`--message -n` is a subject), a
 * short group ends at its first value-taking letter (`-mn` is message "n",
 * `-an` is -a -n), a long option may be any prefix Git accepts (`--fil`,
 * `--no-verif`), and `--` ends the options. A prefix of a value-taking option
 * that is also a prefix of another option is ambiguous, and Git refuses it.
 */
function hookSkipOption(sub, args) {
  const spec = HOOK_SKIPPING.get(sub);
  if (!spec) return null;
  for (let at = 0; at < args.length; at++) {
    const arg = args[at];
    if (arg === '--') return null;
    if (arg.startsWith('--')) {
      const name = arg.slice(2).split('=')[0];
      if (name.length >= 5 && 'no-verify'.startsWith(name)) return arg;
      // Turning commit or tag signing off (`--no-gpg-sign`, tag's
      // `--no-sign`, and the prefixes Git accepts).
      if (name.length >= 4 && 'no-gpg-sign'.startsWith(name)) return arg;
      if (sub === 'tag' && name.length >= 5 && 'no-sign'.startsWith(name))
        return arg;
      if (
        !arg.includes('=') &&
        name &&
        spec.long.some(option => option.startsWith(name))
      )
        at++;
      continue;
    }
    if (!/^-[^-]/.test(arg)) continue;
    for (let letter = 1; letter < arg.length; letter++) {
      const char = arg[letter];
      if (spec.n && char === 'n') return `git commit ${arg}`;
      if (spec.short.includes(char)) {
        if (letter === arg.length - 1) at++; // the value is the next word
        break;
      }
    }
  }
  return null;
}

const PUSH_OPTIONS = new Set([
  '-u',
  '--set-upstream',
  '--dry-run',
  '-n',
  '-q',
  '--quiet',
  '-v',
  '--verbose',
  '--porcelain',
  '--progress',
  '--no-progress',
  '--no-follow-tags',
]);

/** Why these push arguments are not an allowlisted form, or null. */
function pushFormReason(tokens) {
  const positional = [];
  for (const token of tokens) {
    if (token.quoted || token.raw !== token.value)
      return 'a quoted push argument (write the remote and ref as bare words)';
    if (token.value.startsWith('-')) {
      if (!PUSH_OPTIONS.has(token.value))
        return `the push option ${token.value} (only -u, --set-upstream, --dry-run, -q, -v, --porcelain, --progress and --no-follow-tags are allowed)`;
    } else positional.push(token.value);
  }
  if (positional.length !== 2)
    return 'a push without exactly one remote and one ref (name both: `git push origin HEAD:refs/heads/<branch>`)';
  const [remote, spec] = positional;
  if (!REMOTE.test(remote))
    return `the push remote ${remote} (name a configured remote)`;
  const colon = spec.indexOf(':');
  const src = colon < 0 ? spec : spec.slice(0, colon);
  const dst = colon < 0 ? null : spec.slice(colon + 1);
  if (colon < 0) {
    if (
      /^(?:head|@)$/i.test(src) ||
      !BRANCH.test(src) ||
      src.startsWith('refs/')
    )
      return `the push ref ${spec} (use HEAD:refs/heads/<branch> or a branch name)`;
  } else {
    if (src !== 'HEAD' && (!BRANCH.test(src) || src.startsWith('refs/')))
      return `the push source ${src} (use HEAD or a branch name)`;
    if (!dst.startsWith('refs/heads/') || !BRANCH.test(dst.slice(11)))
      return `the push destination ${dst} (use refs/heads/<branch>)`;
  }
  return null; // protected destinations are a semantic check (the guard asks)
}

const GH_REPO = /^[A-Za-z0-9_.-]+\/[A-Za-z0-9_.-]+$/;
const GH_FORMS = {
  pr: [
    'view',
    'list',
    'checks',
    'diff',
    'status',
    'create',
    'comment',
    'edit',
    'ready',
  ],
  issue: ['view', 'list', 'create', 'comment', 'edit'],
  run: ['view', 'list', 'watch'],
  repo: ['view'],
  auth: ['status'],
  label: ['list', 'create'],
  variable: ['list', 'get'],
  workflow: ['list', 'view'],
};
const MERGE_HINT =
  'merge through `node scripts/merge-pr.mjs --pr <number> --expected-head <full-sha> --merge`';

// gh options that take the next word as their value (a body, a title, a
// label, a jq filter...). That word is text, never an option: `--body -R`
// is a comment saying -R.
const GH_VALUE_OPTION =
  /^(?:-[btFlamprBHqTLsSAX]|--(?:body|title|body-file|label|assignee|milestone|project|base|head|reviewer|jq|template|json|limit|state|search|author|add-label|remove-label|add-assignee|remove-assignee|add-reviewer|remove-reviewer|add-project|remove-project|method|field|raw-field|header|input|preview|cache|branch|commit|workflow|event|user|status|created|job|name|description|color|ref|env|org|repos|visibility|body-text|subject))$/;

function classifyGh(tokens) {
  const args = [];
  const values = new Set();
  for (let index = 1; index < tokens.length; index++) {
    const value = tokens[index].value;
    if (GH_VALUE_OPTION.test(value) && index + 1 < tokens.length) {
      args.push(tokens[index], tokens[index + 1]);
      values.add(tokens[index + 1]);
      index++;
    } else if (value === '-R' || value === '--repo') {
      const repo = tokens[index + 1]?.value;
      if (!repo || !GH_REPO.test(repo))
        return deny('gh --repo without owner/repo');
      index++;
    } else if (value.startsWith('--repo=')) {
      if (!GH_REPO.test(value.slice(7)))
        return deny('gh --repo without owner/repo');
    } else if (/^--hostname(?:=|$)/.test(value)) return deny('gh --hostname');
    else args.push(tokens[index]);
  }
  const [group, action] = args.map(token => token.value);
  if (group === 'pr' && action === 'merge')
    return deny(`gh pr merge (${MERGE_HINT})`);
  if (group === 'api') return classifyGhApi(args.slice(1));
  // gs-playnite documents no `gh variable set` or `gh workflow run`, so
  // the shared version's exceptions for them are dropped.
  if (group && GH_FORMS[group]?.includes(action)) {
    if (args.some(token => !values.has(token) && /^--auto$/.test(token.value)))
      return deny('gh --auto');
    return { ok: true };
  }
  return deny(
    `gh ${[group, action].filter(Boolean).join(' ')} (not an allowlisted gh command)`
  );
}

const GH_API_VALUE = new Set([
  'method',
  'field',
  'raw-field',
  'header',
  'input',
  'jq',
  'template',
  'cache',
  'preview',
]);
const GH_API_FLAG = new Set([
  'include',
  'paginate',
  'silent',
  'slurp',
  'verbose',
]);
const GH_API_SHORT_VALUE = {
  X: 'method',
  F: 'field',
  f: 'raw-field',
  H: 'header',
  q: 'jq',
  t: 'template',
  p: 'preview',
};
const GH_API_SHORT_FLAG = new Set(['i']);
const API_PATH = /^\/?[A-Za-z0-9._~/{}:-]+(?:\?[A-Za-z0-9._~=&%+,:-]*)?$/;

function classifyGhApi(tokens) {
  let method = null;
  const fields = [];
  const positional = [];
  const take = (name, value) => {
    if (name === 'method') method = value.toUpperCase();
    else if (name === 'field' || name === 'raw-field')
      fields.push({ name, value });
    else if (name === 'input') fields.push({ name, value });
    else if (
      name === 'header' &&
      !/^(?:accept|x-github-api-version)\s*:/i.test(value)
    )
      throw new LexError(`the gh api header ${value}`);
  };
  try {
    for (let index = 0; index < tokens.length; index++) {
      const arg = tokens[index].value;
      const long = /^--([^=]+)(?:=([\s\S]*))?$/.exec(arg);
      if (arg === '--') {
        positional.push(...tokens.slice(index + 1).map(token => token.value));
        break;
      }
      if (long) {
        const [, name, inline] = long;
        if (GH_API_VALUE.has(name)) {
          const value = inline ?? tokens[++index]?.value;
          if (value === undefined)
            return deny(`gh api --${name} without a value`);
          take(name, value);
        } else if (!GH_API_FLAG.has(name))
          return deny(`the gh api option --${name}`);
        continue;
      }
      if (/^-[^-]/.test(arg)) {
        for (let at = 1; at < arg.length; at++) {
          const flag = arg[at];
          if (GH_API_SHORT_FLAG.has(flag)) continue;
          const name = GH_API_SHORT_VALUE[flag];
          if (!name) return deny(`the gh api option -${flag}`);
          // gh's flag parser drops the `=` of an attached shorthand value
          // (-X=GET), as it does for -XGET.
          let value = arg.slice(at + 1).replace(/^=/, '');
          if (value === '') value = tokens[++index]?.value;
          if (value === undefined)
            return deny(`gh api -${flag} without a value`);
          take(name, value);
          break;
        }
        continue;
      }
      positional.push(arg);
    }
  } catch (error) {
    if (error instanceof LexError) return deny(error.message);
    throw error;
  }
  if (positional.length !== 1)
    return deny('gh api without exactly one endpoint');
  const endpoint = positional[0];
  if (endpoint === 'graphql') {
    if (method && method !== 'POST')
      return deny(`gh api graphql -X ${String(method)}`);
    const query = fields.find(field => field.value.startsWith('query='));
    if (!query) return deny('gh api graphql without -f query=...');
    for (const field of fields) {
      if (field.name === 'input') return deny('gh api graphql --input');
      if (field.name === 'field' && /^[^=]*=@/.test(field.value))
        return deny('gh api graphql reading a field from a file');
    }
    if (fields.some(field => /mutation|subscription/i.test(field.value)))
      return deny(
        `a GraphQL mutation (only read queries are allowed; ${MERGE_HINT})`
      );
    return { ok: true };
  }
  if (
    !API_PATH.test(endpoint) ||
    /:\/\/|^[a-z]+:/i.test(endpoint) ||
    /^\/?graphql\b/i.test(endpoint)
  )
    return deny(`the gh api endpoint ${endpoint} (a literal REST path)`);
  if (fields.length) return deny('gh api with -f, -F or --input (a write)');
  if (method === null || method === 'GET') return { ok: true };
  // gs-playnite documents no branch deletion through the API, so the shared
  // version's `gh api -X DELETE .../git/refs/heads/<work-branch>` exception is dropped.
  return deny(
    `gh api -X ${String(method)} (${/\/merge\b/.test(endpoint) ? MERGE_HINT : 'only GET is allowed'})`
  );
}

// ---------------------------------------------------------------------------
// Entry

/**
 * Evaluates one shell command. Returns {sensitive: false} when the text
 * needs no check, {deny: reason} when it is refused, or
 * {sensitive: true, pushes: [{dir, args}]} with every literal push to check.
 * `options.powershell` refuses PowerShell-only readings (`@name` splatting);
 * `options.cmd` also reads the text as cmd.exe would; `options.cwd` is the
 * absolute directory the command starts in.
 */
export function evaluate(command, options = {}) {
  if (typeof command !== 'string') return deny('the command is not text');
  if (!isSensitive(command, options)) return { sensitive: false };
  const readings = [lexPortable];
  if (options.cmd) readings.push(lexCmd);
  const pushes = [];
  for (const lex of readings) {
    let segments;
    try {
      segments = lex(command, options);
    } catch (error) {
      if (error instanceof LexError)
        return deny(
          `it contains ${error.message}${lex === lexCmd ? ' when read by cmd.exe' : ''}`
        );
      throw error;
    }
    // A cd moves the commands chained after it with `&&`. Anything that may
    // run without it (after `||`, `;` or a line break, or a cd that is
    // itself the right side of `||`) runs in an unknown directory.
    let dir = options.cwd ?? null;
    let chained = false;
    let previous = null;
    let refsChanged = false;
    for (const segment of segments) {
      const result = classify(segment.tokens, dir, { cmd: lex === lexCmd });
      if (result.deny)
        return deny(
          `\`${segment.tokens.map(token => token.raw).join(' ')}\` is not allowed: ${result.deny}`
        );
      if (result.push)
        pushes.push(
          refsChanged ? { ...result.push, afterRefChange: true } : result.push
        );
      if (result.refChange) refsChanged = true;
      if ('cd' in result) {
        dir = previous === '||' ? null : result.cd;
        chained = true;
      }
      if (chained && segment.separator !== '&&') dir = null;
      previous = segment.separator;
    }
  }
  return { sensitive: true, pushes };
}
