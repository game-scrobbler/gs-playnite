// Fail-closed gate shared by the push guard (scripts/guard-git-push.mjs) and
// the raw-merge guard (scripts/block-raw-pr-merge.mjs).
//
// Three review rounds showed the same pattern: each fix closed one spelling of
// a push or merge, and the next round found another (variables, escapes,
// printf conversions, positional parameters, other shells). This module stops
// chasing spellings. It lexes a command with a deliberately small model and
// marks every word it cannot reduce to literal text. Then:
//   - a risky command (git push for the push guard; gh pr <action>, gh api
//     and GitHub HTTP requests for the merge guard) must have literal
//     arguments, whatever else the command says;
//   - when the command mentions the risky verb anywhere (also through quotes,
//     escapes and \x, octal or [char] spellings), every construct the guards
//     do not model is refused: a computed command name, eval or source of
//     computed text, a shell or interpreter reading generated input, an
//     interpreter's inline code, if/while/for/case blocks and function or
//     alias definitions (push guard), unknown shell options, cmd.exe blocks.
// Only a command that passes here reaches the detailed parsers in the two
// guards, which then decide on literal, understood text.
//
// This is still a workflow guard, not a sandbox: a script file, a git alias in
// the repository config or a program that generates a push without naming it
// stays out of reach, as the guards' documentation says.
import { echoOptions, literalPipelineOutput } from './literal-pipeline.mjs';
import { powerShellInput } from './powershell-input.mjs';
import { shellInput } from './shell-input.mjs';

class Unparseable extends Error {}

const MAX_DEPTH = 8;

// Top-level gh commands (gh help reference). Anything else may be an alias or
// an extension.
export const GH_COMMANDS = new Set([
  'agent-task',
  'alias',
  'api',
  'attestation',
  'auth',
  'browse',
  'cache',
  'codespace',
  'completion',
  'config',
  'copilot',
  'extension',
  'gist',
  'gpg-key',
  'help',
  'issue',
  'label',
  'org',
  'pr',
  'preview',
  'project',
  'release',
  'repo',
  'ruleset',
  'run',
  'search',
  'secret',
  'ssh-key',
  'status',
  'variable',
  'workflow',
]);

const SHELLS = new Set([
  'sh',
  'bash',
  'dash',
  'zsh',
  'ksh',
  'mksh',
  'ash',
  'fish',
  'pwsh',
  'powershell',
  'cmd',
]);
const WRAPPERS = new Set([
  'env',
  'time',
  'nohup',
  'command',
  'builtin',
  'exec',
  'sudo',
  'doas',
  'nice',
  'timeout',
  'xargs',
  'stdbuf',
  'setsid',
  '!',
]);
const WRAPPER_VALUE_OPTIONS = {
  sudo: new Set([
    '-u',
    '--user',
    '-g',
    '--group',
    '-D',
    '--chdir',
    '-r',
    '--role',
    '-t',
    '--type',
    '-C',
    '--close-from',
    '-h',
    '--host',
    '-p',
    '--prompt',
    '-U',
    '--other-user',
    '-T',
    '--command-timeout',
    '-R',
    '--chroot',
    '-a',
    '--auth-type',
  ]),
  doas: new Set(['-u', '-C']),
  env: new Set(['-u', '--unset', '-C', '--chdir']),
  nice: new Set(['-n', '--adjustment']),
  exec: new Set(['-a']),
  time: new Set(['-f', '--format', '-o', '--output']),
  timeout: new Set(['-k', '--kill-after', '-s', '--signal']),
  xargs: new Set([
    '-a',
    '--arg-file',
    '-d',
    '--delimiter',
    '-E',
    '-I',
    '-L',
    '--max-lines',
    '-n',
    '--max-args',
    '-P',
    '--max-procs',
    '-s',
    '--max-chars',
  ]),
  stdbuf: new Set(['-i', '--input', '-o', '--output', '-e', '--error']),
};
// Programs that run inline code (with -e, -c and similar) or read code on
// stdin. A script-file operand stays out of scope, as for the shells.
const CODE_INTERPRETERS = new Set([
  'node',
  'nodejs',
  'deno',
  'bun',
  'python',
  'python2',
  'python3',
  'py',
  'perl',
  'ruby',
  'php',
  'lua',
  'rscript',
  'osascript',
]);
const CODE_FLAG = /^(?:-[ecpr]|-E|-pe|--eval|--print|--command)$/;
// Programs whose arguments form a command line they run.
const COMMAND_RUNNERS = new Set([
  'su',
  'runuser',
  'script',
  'watch',
  'ssh',
  'parallel',
  'nix-shell',
  'wsl',
  'concurrently',
  'start-process',
  'saps',
  'start',
  'invoke-command',
  'icm',
]);
// Programs whose arguments are text, not a command they run.
const DATA = new Set([
  'echo',
  'printf',
  'cat',
  'grep',
  'egrep',
  'fgrep',
  'rg',
  'ag',
  'head',
  'tail',
  'less',
  'more',
  'sort',
  'uniq',
  'wc',
  'tee',
  'sed',
  'jq',
  'yq',
  'man',
  'help',
  'which',
  'where',
  'type',
  'write-output',
  'write-host',
  'write-verbose',
  'write-warning',
  'write-error',
  'write-information',
  'out-file',
  'set-content',
  'add-content',
  'select-string',
  'get-help',
  'get-command',
  'git',
  'gh',
]);
const HTTP_CLIENTS = new Set([
  'curl',
  'wget',
  'http',
  'https',
  'httpie',
  'xh',
  'xhs',
  'curlie',
  'invoke-webrequest',
  'iwr',
  'invoke-restmethod',
  'irm',
]);
// Option values that only label or authenticate an HTTP request.
const HTTP_LABEL_OPTIONS = new Set([
  '-H',
  '--header',
  '-u',
  '--user',
  '-A',
  '--user-agent',
  '-o',
  '--output',
  '-e',
  '--referer',
  '-b',
  '--cookie',
  '-c',
  '--cookie-jar',
  '--oauth2-bearer',
]);
const PS_HTTP_LABEL_OPTIONS = new Set([
  '-headers',
  '-credential',
  '-outfile',
  '-useragent',
  '-token',
]);

const POSIX_COMPOUND = new Set([
  'if',
  'then',
  'elif',
  'else',
  'fi',
  'for',
  'while',
  'until',
  'do',
  'done',
  'case',
  'esac',
  'select',
  'coproc',
]);
const PS_COMPOUND = new Set([
  'if',
  'elseif',
  'else',
  'switch',
  'foreach',
  'for',
  'while',
  'do',
  'until',
  'try',
  'catch',
  'finally',
  'trap',
  'begin',
  'process',
  'end',
  'param',
  'data',
]);
const PS_DEFINITION = new Set([
  'function',
  'filter',
  'workflow',
  'class',
  'enum',
]);
const CMD_COMPOUND = new Set(['if', 'for', 'goto']);

const compound = reason => ({ kind: 'compound', reason });
const definition = reason => ({ kind: 'definition', reason });

const progName = value =>
  String(value ?? '')
    .replace(/\\/g, '/')
    .split('/')
    .pop()
    .toLowerCase()
    .replace(/\.(?:exe|cmd|bat|ps1|com)$/, '');

// ---------------------------------------------------------------------------
// Mentions: the risky verb, also through quoting and escape spellings.

function decode(text) {
  return String(text)
    .replace(/\\\r?\n/g, '')
    .replace(/`u\{([0-9a-f]{1,6})\}/gi, (_, hex) => fromCode(parseInt(hex, 16)))
    .replace(/\\x([0-9a-f]{1,2})/gi, (_, hex) => fromCode(parseInt(hex, 16)))
    .replace(/\\u([0-9a-f]{4})/gi, (_, hex) => fromCode(parseInt(hex, 16)))
    .replace(/\\U([0-9a-f]{8})/g, (_, hex) => fromCode(parseInt(hex, 16)))
    .replace(/\\0?([0-7]{1,3})/g, (_, oct) => fromCode(parseInt(oct, 8)))
    .replace(/\[char\]\s*\(?\s*(0x[0-9a-f]+|\d+)/gi, (_, n) =>
      fromCode(Number(n))
    )
    .replace(/[`'"\\^$\u2018-\u201f]/g, '');
}
const fromCode = code => {
  try {
    return String.fromCodePoint(code);
  } catch {
    return '';
  }
};

const PUSH_MENTION = /(?<![a-z])push(?![a-z]|-location)/i;
const MERGE_MENTION = /merge|(?<![a-z])gh(?![a-z])|graphql|pulls/i;
// `git merge`, `git merge-base` and friends merge locally, not a pull request.
const LOCAL_MERGE =
  /(?<![a-z])git(?:\.exe)?\s+(?:-\S+\s+)*merge(?:-[a-z]+)?(?![a-z])|merge-(?:base|tree|file|index|one-file|recursive|ours|octopus|resolve|subtree)|mergetool|--(?:no-)?merged/gi;

// A read-only config lookup (`git config --get push.default`, `git config get
// remote.origin.push`) names push only as a key; it is not a push mention.
const CONFIG_READ =
  /(?<![a-z])git(?:\.exe)?\s+config\s+(?:get\s+((?:--[\w=-]+\s+)*)|((?:--[\w=-]+\s+)+))([\w.*-]+)(?=\s*(?:$|[;&|)\n]))/gi;
const withoutConfigReads = text =>
  text.replace(CONFIG_READ, (whole, newFlags, flags) =>
    newFlags !== undefined ||
    /(?:^|\s)--get(?:-all|-regexp|-urlmatch)?\s/.test(flags)
      ? 'git config'
      : whole
  );

export function mentions(text, guard) {
  const decoded = decode(text);
  return guard === 'push'
    ? PUSH_MENTION.test(withoutConfigReads(decoded))
    : MERGE_MENTION.test(decoded.replace(LOCAL_MERGE, ''));
}

// The verb inside a command string or inline code (`node -e "...git push"`).
// Each test finds the first program name, then searches only its suffix once,
// so text with many `git` tokens and no push is not rescanned per token.
const ordered = (first, second) => ({
  test(text) {
    const start = first.exec(text);
    return (
      start !== null && second.test(text.slice(start.index + start[0].length))
    );
  },
});
const RISK = {
  push: ordered(
    /(?<![a-z])git(?:\.exe)?(?![a-z])/i,
    /(?<![a-z])push(?![a-z])/i
  ),
  merge: {
    gh: ordered(
      /(?<![a-z])gh(?:\.exe)?(?![a-z])/i,
      /(?<![a-z])(?:merge|api)(?![a-z])/i
    ),
    test(text) {
      return (
        this.gh.test(text) ||
        /pulls\/[^/\s]+\/merge|mergepullrequest|enablepullrequestautomerge/i.test(
          text
        )
      );
    },
  },
};
const VERB = { push: 'git push', merge: 'a pull request merge' };

// ---------------------------------------------------------------------------
// Words and commands

const newWord = () => ({
  value: '',
  literal: true,
  quoted: false,
  empty: true,
});
const newCommand = pipeIn => ({
  words: [],
  redirects: [],
  docs: [],
  hereStrings: [],
  // Input redirections in source order: the last one supplies stdin.
  inputs: [],
  pipeIn,
});

function makeBuilder(commands) {
  const b = {
    cmd: newCommand(false),
    word: null,
    redirect: null,
    begin() {
      b.word ??= newWord();
      return b.word;
    },
    lit(text) {
      const word = b.begin();
      word.value += text;
      word.empty = false;
    },
    dyn(text) {
      const word = b.begin();
      word.value += text;
      word.literal = false;
      word.empty = false;
    },
    endWord() {
      if (!b.word) return;
      const fd = b.redirectFd ?? (b.redirect === '>' ? 1 : 0);
      if (b.redirect === '<<<') {
        b.cmd.hereStrings.push(b.word);
        if (fd === 0) b.cmd.inputs.push({ word: b.word });
      } else if (b.redirect) {
        b.cmd.redirects.push({ op: b.redirect, word: b.word, fd });
        if (b.redirect === '<' && fd === 0) b.cmd.inputs.push({ file: true });
        if (b.redirect === '>' && fd === 1) b.cmd.stdoutAway = true;
      } else b.cmd.words.push(b.word);
      b.redirectFd = undefined;
      b.redirect = null;
      b.word = null;
    },
    endCommand(op) {
      b.endWord();
      if (b.redirect) throw new Unparseable('a redirection has no target');
      const cmd = b.cmd;
      const has =
        cmd.words.length ||
        cmd.redirects.length ||
        cmd.docs.length ||
        cmd.hereStrings.length;
      if (has) commands.push(cmd);
      else if (op === '|') throw new Unparseable('a pipeline stage is empty');
      b.cmd = newCommand(op === '|' && Boolean(has));
    },
  };
  return b;
}

// ---------------------------------------------------------------------------
// POSIX shells

/** One `$...` or backtick expansion at src[i]; returns the next index. */
function posixExpansion(src, i, word, out, depth) {
  if (src[i] === '`') {
    let j = i + 1;
    let body = '';
    while (j < src.length && src[j] !== '`') {
      if (src[j] === '\\' && /[$`\\]/.test(src[j + 1] ?? '')) {
        body += src[j + 1];
        j += 2;
      } else body += src[j++];
    }
    if (j >= src.length) throw new Unparseable('unterminated backtick');
    out.subs.push(lexPosix(body, 0, null, depth + 1));
    word.literal = false;
    word.empty = false;
    word.value += '`...`';
    return j + 1;
  }
  const next = src[i + 1];
  word.empty = false;
  if (next === '(') {
    word.literal = false;
    if (src[i + 2] === '(') {
      let j = i + 3;
      let parens = 2;
      while (j < src.length && parens) {
        if (src[j] === '(') parens++;
        else if (src[j] === ')') parens--;
        j++;
      }
      if (parens) throw new Unparseable('unterminated arithmetic expansion');
      if (/[$`]/.test(src.slice(i + 3, j)))
        out.problems.push(
          definition('an arithmetic expansion runs a substitution')
        );
      word.value += '$((...))';
      return j;
    }
    const inner = lexPosix(src, i + 2, ')', depth + 1);
    out.subs.push(inner);
    word.value += '$(...)';
    return inner.end + 1;
  }
  if (next === '{') {
    let j = i + 2;
    let braces = 1;
    while (j < src.length && braces) {
      if (src[j] === '\\') j++;
      else if (src[j] === '{') braces++;
      else if (src[j] === '}') braces--;
      j++;
    }
    if (braces) throw new Unparseable('unterminated parameter expansion');
    if (/[$`]/.test(src.slice(i + 2, j - 1)))
      out.problems.push(
        definition('a parameter expansion contains another expansion')
      );
    word.literal = false;
    word.value += '${...}';
    return j;
  }
  if (next !== undefined && /[A-Za-z_]/.test(next)) {
    let j = i + 1;
    while (j < src.length && /\w/.test(src[j])) j++;
    word.literal = false;
    word.value += src.slice(i, j);
    return j;
  }
  if (next !== undefined && /[0-9@*#?$!-]/.test(next)) {
    word.literal = false;
    word.value += '$' + next;
    return i + 2;
  }
  word.value += '$';
  return i + 1;
}

/** Double-quoted text (terminator '"') or an unquoted heredoc body (null). */
function posixDouble(src, i, word, out, depth, terminator = '"') {
  while (i < src.length) {
    const ch = src[i];
    if (terminator && ch === terminator) return i + 1;
    if (ch === '\\') {
      const next = src[i + 1];
      if (next === '\n') {
        i += 2;
        continue;
      }
      if (next !== undefined && /[$`"\\]/.test(next)) {
        word.value += next;
        i += 2;
        continue;
      }
      word.value += '\\';
      i++;
      continue;
    }
    if (ch === '$' || ch === '`') {
      i = posixExpansion(src, i, word, out, depth);
      continue;
    }
    word.value += ch;
    i++;
  }
  if (terminator) throw new Unparseable('unterminated quote');
  return i;
}

function lexPosix(src, start = 0, stop = null, depth = 0) {
  if (depth > MAX_DEPTH) throw new Unparseable('nesting too deep');
  const commands = [];
  const out = { commands, problems: [], subs: [], end: src.length };
  const b = makeBuilder(commands);
  let pendingDocs = [];
  let groups = 0;
  let i = start;
  const endCommand = op => {
    b.endWord();
    const first = b.cmd.words[0];
    if (first && first.literal && !first.quoted && b.redirect === null) {
      if (POSIX_COMPOUND.has(first.value))
        out.problems.push(
          compound(`a shell ${first.value} block is not modelled`)
        );
      else if (first.value === 'function')
        out.problems.push(definition('a shell function definition'));
    }
    b.endCommand(op);
  };
  const readDocs = () => {
    for (const doc of pendingDocs) {
      let cursor = i;
      let found = false;
      for (;;) {
        const newline = src.indexOf('\n', cursor);
        const end = newline < 0 ? src.length : newline;
        let line = src.slice(cursor, end).replace(/\r$/, '');
        if (doc.strip) line = line.replace(/^\t+/, '');
        if (line === doc.delimiter) {
          doc.body = src.slice(i, cursor);
          if (doc.strip) doc.body = doc.body.replace(/^\t+/gm, '');
          i = newline < 0 ? src.length : newline + 1;
          found = true;
          break;
        }
        if (newline < 0) break;
        cursor = newline + 1;
      }
      if (!found) throw new Unparseable('unterminated heredoc');
      if (!doc.quoted) {
        const word = newWord();
        posixDouble(doc.body, 0, word, out, depth, null);
        doc.literal = word.literal;
      }
    }
    pendingDocs = [];
  };
  while (i < src.length) {
    const ch = src[i];
    if (ch === '\\') {
      if (src[i + 1] === '\n') i += 2;
      else if (src[i + 1] === '\r' && src[i + 2] === '\n') i += 3;
      else if (i + 1 >= src.length) {
        b.lit('\\');
        i++;
      } else {
        b.lit(src[i + 1]);
        i += 2;
      }
      continue;
    }
    if (ch === "'") {
      const end = src.indexOf("'", i + 1);
      if (end < 0) throw new Unparseable('unterminated quote');
      const word = b.begin();
      if (word.empty) word.quoted = true;
      b.lit(src.slice(i + 1, end));
      i = end + 1;
      continue;
    }
    if (ch === '"') {
      const word = b.begin();
      if (word.empty) word.quoted = true;
      word.empty = false;
      i = posixDouble(src, i + 1, word, out, depth);
      continue;
    }
    if (ch === '$' && src[i + 1] === "'") {
      // ANSI-C quoting decodes \x, octal and other escapes: not modelled.
      let j = i + 2;
      while (j < src.length && src[j] !== "'") j += src[j] === '\\' ? 2 : 1;
      if (j >= src.length) throw new Unparseable('unterminated quote');
      b.dyn(src.slice(i, j + 1));
      i = j + 1;
      continue;
    }
    if (ch === '$' && src[i + 1] === '"') {
      const word = b.begin();
      word.literal = false;
      word.empty = false;
      i = posixDouble(src, i + 2, word, out, depth);
      continue;
    }
    if (ch === '$' || ch === '`') {
      i = posixExpansion(src, i, b.begin(), out, depth);
      b.word.splittable = true; // unquoted: field splitting and globbing
      continue;
    }
    if (stop && ch === stop && groups === 0) {
      endCommand(';');
      if (pendingDocs.length) throw new Unparseable('unterminated heredoc');
      out.end = i;
      return out;
    }
    // An unquoted # starts a comment only at the start of a word: `''#` is
    // the argument `#`.
    if (ch === '#' && !b.word) {
      while (i < src.length && src[i] !== '\n') i++;
      continue;
    }
    if (ch === ' ' || ch === '\t' || ch === '\r') {
      b.endWord();
      i++;
      continue;
    }
    if (ch === '\n') {
      endCommand('\n');
      i++;
      readDocs();
      continue;
    }
    if (ch === ';') {
      if (src[i + 1] === ';') out.problems.push(compound('a case block'));
      endCommand(';');
      i += src[i + 1] === ';' ? 2 : 1;
      continue;
    }
    if (ch === '&') {
      if (src[i + 1] === '&') {
        endCommand('&&');
        i += 2;
      } else if (src[i + 1] === '>') {
        b.endWord();
        b.redirect = '>';
        i += src[i + 2] === '>' ? 3 : 2;
      } else {
        endCommand('&');
        i++;
      }
      continue;
    }
    if (ch === '|') {
      if (src[i + 1] === '|') {
        endCommand('||');
        i += 2;
      } else {
        // `|&` pipes stderr too: still a pipe.
        endCommand('|');
        i += src[i + 1] === '&' ? 2 : 1;
      }
      continue;
    }
    if (ch === '<' || ch === '>') {
      const word = b.word;
      // The descriptor of `2>` or `3<<<`; without one, < is fd 0, > fd 1.
      let fd = ch === '<' ? 0 : 1;
      if (word && word.literal && !word.quoted && /^\d+$/.test(word.value)) {
        fd = Number(word.value);
        b.word = null;
      } else b.endWord();
      b.redirectFd = fd;
      if (src[i + 1] === '(') {
        out.problems.push(
          definition('a process substitution runs a command as a file')
        );
        const inner = lexPosix(src, i + 2, ')', depth + 1);
        out.subs.push(inner);
        b.dyn('<(...)');
        i = inner.end + 1;
        continue;
      }
      if (src.startsWith('<<<', i)) {
        b.redirect = '<<<';
        i += 3;
        continue;
      }
      if (src.startsWith('<<', i)) {
        let j = i + 2;
        const strip = src[j] === '-';
        if (strip) j++;
        while (src[j] === ' ' || src[j] === '\t') j++;
        let delimiter = '';
        let quoted = false;
        while (j < src.length && !/[\s;&|<>()]/.test(src[j])) {
          const c = src[j];
          if (c === "'" || c === '"') {
            const end = src.indexOf(c, j + 1);
            if (end < 0) throw new Unparseable('unterminated quote');
            delimiter += src.slice(j + 1, end);
            quoted = true;
            j = end + 1;
          } else if (c === '\\') {
            quoted = true;
            delimiter += src[j + 1] ?? '';
            j += 2;
          } else {
            delimiter += c;
            j++;
          }
        }
        if (!delimiter && !quoted)
          throw new Unparseable('a heredoc has no delimiter');
        const doc = { delimiter, quoted, strip, body: null, literal: true };
        b.cmd.docs.push(doc);
        // Only a document on fd 0 is stdin; its body is still lexed for
        // substitutions whichever descriptor it feeds.
        if (fd === 0) b.cmd.inputs.push({ doc });
        pendingDocs.push(doc);
        i = j;
        continue;
      }
      let j = i + 1;
      if (src[j] === '&') {
        j++;
        // `>&2` moves stdout away; `<&3` replaces stdin with fd 3.
        if (fd === 1 && ch === '>') b.cmd.stdoutAway = true;
        if (fd === 0 && ch === '<') b.cmd.inputs.push({ file: true });
        while (/[\d-]/.test(src[j] ?? '')) j++;
        i = j;
        continue;
      }
      if (src[j] === ch || src[j] === '|' || (ch === '<' && src[j] === '>'))
        j++;
      b.redirect = ch;
      i = j;
      continue;
    }
    if (ch === '(') {
      if (b.word || b.cmd.words.length)
        out.problems.push(
          definition('a function definition or array assignment')
        );
      else if (src[i + 1] === '(')
        out.problems.push(compound('an arithmetic command'));
      endCommand(';');
      groups++;
      i++;
      continue;
    }
    if (ch === ')') {
      if (!groups) throw new Unparseable('unbalanced parenthesis');
      endCommand(';');
      groups--;
      i++;
      continue;
    }
    if (
      (ch === '{' || ch === '}') &&
      !b.word &&
      !b.cmd.words.length &&
      /[\s;&|()]/.test(src[i + 1] ?? ' ')
    ) {
      out.problems.push(compound('a { } group is not modelled'));
      endCommand(';');
      i++;
      continue;
    }
    if (ch === '{' || ch === '}' || ch === '*' || ch === '?') {
      b.dyn(ch); // brace expansion or a glob
      b.word.splittable = true;
      i++;
      continue;
    }
    if (ch === '[') {
      b.begin().bracket = true;
      b.lit(ch);
      i++;
      continue;
    }
    if (ch === ']' && b.word?.bracket) {
      b.dyn(ch);
      i++;
      continue;
    }
    if (ch === '~' && !b.word) {
      b.dyn(ch);
      i++;
      continue;
    }
    b.lit(ch);
    i++;
  }
  if (stop) throw new Unparseable('unterminated substitution');
  endCommand('\n');
  if (pendingDocs.length) throw new Unparseable('unterminated heredoc');
  if (groups) throw new Unparseable('unbalanced parenthesis');
  return out;
}

// ---------------------------------------------------------------------------
// PowerShell

const PS_SINGLE = /['\u2018\u2019\u201a\u201b]/;
const PS_DOUBLE = /["\u201c\u201d\u201e]/;

function psDollar(src, i, word, out, depth) {
  const next = src[i + 1];
  word.empty = false;
  if (next === '(') {
    const inner = lexPs(src, i + 2, ')', depth + 1);
    out.subs.push(inner);
    word.literal = false;
    word.value += '$(...)';
    return inner.end + 1;
  }
  if (next === '{') {
    const end = src.indexOf('}', i + 2);
    if (end < 0) throw new Unparseable('unterminated variable');
    word.literal = false;
    word.value += src.slice(i, end + 1);
    return end + 1;
  }
  if (next !== undefined && /[?^$]/.test(next)) {
    word.literal = false;
    word.value += '$' + next;
    return i + 2;
  }
  if (next !== undefined && /[\w:]/.test(next)) {
    let j = i + 1;
    while (j < src.length && /[\w:]/.test(src[j])) j++;
    word.literal = false;
    word.value += src.slice(i, j);
    return j;
  }
  word.value += '$';
  return i + 1;
}

function psDouble(src, i, word, out, depth, terminator = true) {
  while (i < src.length) {
    const ch = src[i];
    if (terminator && PS_DOUBLE.test(ch)) {
      if (PS_DOUBLE.test(src[i + 1] ?? '')) {
        word.value += '"';
        i += 2;
        continue;
      }
      return i + 1;
    }
    if (ch === '`') {
      word.literal = false; // an escape: `n, `u{..}
      word.value += ch + (src[i + 1] ?? '');
      i += 2;
      continue;
    }
    if (ch === '$') {
      i = psDollar(src, i, word, out, depth);
      continue;
    }
    word.value += ch;
    i++;
  }
  if (terminator) throw new Unparseable('unterminated quote');
  return i;
}

function lexPs(src, start = 0, stop = null, depth = 0) {
  if (depth > MAX_DEPTH) throw new Unparseable('nesting too deep');
  const commands = [];
  const out = { commands, problems: [], subs: [], end: src.length };
  const b = makeBuilder(commands);
  let i = start;
  const endCommand = op => {
    b.endWord();
    const first = b.cmd.words[0];
    if (first && first.literal && !first.quoted) {
      const keyword = first.value.toLowerCase();
      if (PS_COMPOUND.has(keyword))
        out.problems.push(
          compound(`a PowerShell ${keyword} block is not modelled`)
        );
      else if (PS_DEFINITION.has(keyword))
        out.problems.push(definition(`a PowerShell ${keyword} definition`));
      else if (first.value === '--%')
        out.problems.push(definition('the stop-parsing token --%'));
    }
    b.endCommand(op);
  };
  while (i < src.length) {
    const ch = src[i];
    if (stop && ch === stop) {
      endCommand(';');
      out.end = i;
      return out;
    }
    if (ch === '`') {
      if (src[i + 1] === '\n') i += 2;
      else if (src[i + 1] === '\r' && src[i + 2] === '\n') i += 3;
      else {
        b.dyn('`' + (src[i + 1] ?? ''));
        i += 2;
      }
      continue;
    }
    if (ch === '@' && !b.word) {
      const here = /^@(['"\u2018\u2019\u201c\u201d])[ \t]*\r?\n/.exec(
        src.slice(i)
      );
      if (here) {
        const single = PS_SINGLE.test(here[1]);
        const closing = new RegExp(
          `^${single ? "['\u2018\u2019]" : '["\u201c\u201d]'}@`,
          'm'
        );
        const bodyStart = i + here[0].length;
        const match = closing.exec(src.slice(bodyStart));
        if (!match) throw new Unparseable('unterminated here-string');
        const body = src.slice(bodyStart, bodyStart + match.index);
        const word = b.begin();
        word.quoted = true;
        if (single) b.lit(body);
        else {
          word.empty = false;
          psDouble(body, 0, word, out, depth, false);
        }
        i = bodyStart + match.index + 2;
        continue;
      }
      if (src[i + 1] === '(' || src[i + 1] === '{') {
        const inner = lexPs(
          src,
          i + 2,
          src[i + 1] === '(' ? ')' : '}',
          depth + 1
        );
        // A hashtable of literal keys and values is itself literal text.
        if (src[i + 1] === '{' && fullyLiteral(inner))
          b.lit(src.slice(i, inner.end + 1));
        else {
          out.subs.push(inner);
          b.dyn('@...');
        }
        i = inner.end + 1;
        continue;
      }
      if (/[\p{L}\p{N}_?:]/u.test(src[i + 1] ?? '')) {
        // PowerShell rejects a splatted variable as the command itself.
        if (!b.cmd.words.length)
          throw new Unparseable('a splatted variable cannot be a command');
        let j = i + 1;
        while (j < src.length && /[\p{L}\p{N}_?:]/u.test(src[j])) j++;
        b.dyn(src.slice(i, j)); // splatting
        b.word.splat = true;
        i = j;
        continue;
      }
    }
    if (PS_SINGLE.test(ch)) {
      let j = i + 1;
      let value = '';
      for (;;) {
        if (j >= src.length) throw new Unparseable('unterminated quote');
        if (PS_SINGLE.test(src[j])) {
          if (PS_SINGLE.test(src[j + 1] ?? '')) {
            value += "'";
            j += 2;
            continue;
          }
          break;
        }
        value += src[j++];
      }
      const word = b.begin();
      if (word.empty) word.quoted = true;
      word.quoteAt ??= word.value.length;
      b.lit(value);
      i = j + 1;
      continue;
    }
    if (PS_DOUBLE.test(ch)) {
      const word = b.begin();
      if (word.empty) word.quoted = true;
      word.quoteAt ??= word.value.length;
      word.empty = false;
      i = psDouble(src, i + 1, word, out, depth);
      continue;
    }
    if (ch === '$') {
      i = psDollar(src, i, b.begin(), out, depth);
      continue;
    }
    if (ch === '(') {
      const inner = lexPs(src, i + 1, ')', depth + 1);
      out.subs.push(inner);
      b.dyn('(...)');
      i = inner.end + 1;
      continue;
    }
    if (ch === '{') {
      out.problems.push(compound('a PowerShell script block is not modelled'));
      const inner = lexPs(src, i + 1, '}', depth + 1);
      out.subs.push(inner);
      b.dyn('{...}');
      i = inner.end + 1;
      continue;
    }
    if (ch === ')' || ch === '}') throw new Unparseable('unbalanced bracket');
    if (ch === '[' && !b.word) {
      const end = src.indexOf(']', i + 1);
      if (end < 0) throw new Unparseable('unterminated type literal');
      b.dyn(src.slice(i, end + 1)); // [char]0x67 and other casts
      i = end + 1;
      continue;
    }
    if (ch === '#' && !b.word) {
      while (i < src.length && src[i] !== '\n') i++;
      continue;
    }
    if (ch === '<' && src[i + 1] === '#' && !b.word) {
      const end = src.indexOf('#>', i + 2);
      if (end < 0) throw new Unparseable('unterminated block comment');
      i = end + 2;
      continue;
    }
    if (ch === '<' && src.startsWith('<<<', i)) {
      b.endWord();
      b.redirect = '<<<';
      i += 3;
      continue;
    }
    // PowerShell has no heredoc: a POSIX heredoc is not PowerShell input.
    if (ch === '<' && src[i + 1] === '<')
      throw new Unparseable('PowerShell has no heredoc');
    if (ch === '<') {
      b.endWord();
      b.redirect = '<';
      i++;
      continue;
    }
    if (ch === ' ' || ch === '\t' || ch === '\r') {
      b.endWord();
      i++;
      continue;
    }
    if (ch === '\n' || ch === ';') {
      endCommand(';');
      i++;
      continue;
    }
    if (ch === '&') {
      if (src[i + 1] === '&') {
        endCommand('&&');
        i += 2;
      } else if (!b.word && !b.cmd.words.length) {
        b.cmd.words.push({ ...newWord(), value: '&', empty: false });
        i++;
      } else {
        endCommand('&');
        i++;
      }
      continue;
    }
    if (ch === '|') {
      if (src[i + 1] === '|') {
        endCommand('||');
        i += 2;
      } else {
        endCommand('|');
        i++;
      }
      continue;
    }
    if (ch === '>') {
      const word = b.word;
      if (
        word &&
        word.literal &&
        !word.quoted &&
        /^(?:\d|\*)$/.test(word.value)
      ) {
        // 2> and *> name the stream; *> includes stdout.
        b.redirectFd = word.value === '*' ? 1 : Number(word.value);
        b.word = null;
      } else b.endWord();
      let j = i + 1;
      if (src[j] === '>') j++;
      if (src[j] === '&') {
        j++;
        while (/\d/.test(src[j] ?? '')) j++;
        b.redirectFd = undefined;
        i = j;
        continue;
      }
      b.redirect = '>';
      i = j;
      continue;
    }
    b.lit(ch);
    i++;
  }
  if (stop) throw new Unparseable('unterminated bracket');
  endCommand(';');
  return out;
}

// ---------------------------------------------------------------------------
// cmd.exe

function lexCmd(src) {
  const commands = [];
  const out = { commands, problems: [], subs: [], end: src.length };
  const b = makeBuilder(commands);
  let i = 0;
  const endCommand = op => {
    b.endWord();
    const first = b.cmd.words[0];
    if (first && first.literal && CMD_COMPOUND.has(first.value.toLowerCase()))
      out.problems.push(
        compound(`a cmd.exe ${first.value.toLowerCase()} block is not modelled`)
      );
    b.endCommand(op);
  };
  while (i < src.length) {
    const ch = src[i];
    if (ch === '"') {
      let end = src.indexOf('"', i + 1);
      if (end < 0) end = src.length;
      const text = src.slice(i + 1, end);
      const word = b.begin();
      if (word.empty) word.quoted = true;
      if (text.includes('%')) b.dyn(text);
      else b.lit(text);
      i = end + 1;
      continue;
    }
    if (ch === '^') {
      b.dyn(src[i + 1] ?? '');
      i += 2;
      continue;
    }
    if (ch === '%') {
      b.dyn('%');
      i++;
      continue;
    }
    if (ch === '@' && !b.word && !b.cmd.words.length) {
      i++;
      continue;
    }
    if (ch === ' ' || ch === '\t') {
      b.endWord();
      i++;
      continue;
    }
    if (ch === '\r' || ch === '\n') {
      endCommand(';');
      i++;
      continue;
    }
    if (ch === '&') {
      if (src[i + 1] === '&') {
        endCommand('&&');
        i += 2;
        continue;
      }
      // cmd.exe runs the next command in the same shell, after this one:
      // a POSIX reading would take it as a background list.
      out.problems.push(
        compound(
          'a cmd.exe & list (it runs the next command in the same shell)'
        )
      );
      endCommand(';');
      i++;
      continue;
    }
    if (ch === '|') {
      if (src[i + 1] === '|') {
        endCommand('||');
        i += 2;
      } else {
        endCommand('|');
        i++;
      }
      continue;
    }
    if (ch === '(' || ch === ')') {
      out.problems.push(compound('a cmd.exe ( ) block is not modelled'));
      endCommand(';');
      i++;
      continue;
    }
    if (ch === '<' || ch === '>') {
      const word = b.word;
      if (word && word.literal && /^\d$/.test(word.value)) {
        b.word = null;
        b.redirectFd = Number(word.value);
      } else b.endWord();
      let j = i + 1;
      if (src[j] === '>') j++;
      if (src[j] === '&') {
        j++;
        while (/\d/.test(src[j] ?? '')) j++;
        b.redirectFd = undefined;
        i = j;
        continue;
      }
      b.redirect = ch;
      i = j;
      continue;
    }
    b.lit(ch);
    i++;
  }
  endCommand(';');
  return out;
}

function lex(text, dialect, depth = 0) {
  if (dialect === 'powershell') return lexPs(text, 0, null, depth);
  if (dialect === 'cmd') return lexCmd(text);
  return lexPosix(text, 0, null, depth);
}

// ---------------------------------------------------------------------------
// Evaluation

function evaluate(parsed, ctx) {
  for (const sub of parsed.subs) {
    const reason = evaluate(sub, ctx);
    if (reason) return reason;
  }
  // The merge guard does not depend on the directory or other shell state, so
  // it reads each command inside a block on its own; definitions can still
  // rename a merge.
  for (const problem of parsed.problems)
    if (ctx.mention && (ctx.guard === 'push' || problem.kind !== 'compound'))
      return problem.reason;
  for (let k = 0; k < parsed.commands.length; k++) {
    const reason = evalCommand(parsed.commands, k, ctx);
    if (reason) return reason;
  }
  return null;
}

function evaluateText(text, dialect, ctx) {
  if (ctx.depth >= MAX_DEPTH) return 'shells are nested too deeply to inspect';
  const inner = {
    ...ctx,
    dialect,
    depth: ctx.depth + 1,
    mention: ctx.mention || mentions(text, ctx.guard),
  };
  let parsed;
  try {
    parsed = lex(text, dialect, inner.depth);
  } catch (error) {
    if (!(error instanceof Unparseable)) throw error;
    return inner.mention
      ? `a nested script could not be parsed (${error.message})`
      : null;
  }
  return evaluate(parsed, inner);
}

const bare = word => word.literal && !word.quoted;

/** The words that name and configure the command, after wrappers. */
function unwrap(cmd, ctx) {
  const words = [...cmd.words];
  const keywords =
    ctx.dialect === 'powershell'
      ? PS_COMPOUND
      : ctx.dialect === 'cmd'
        ? CMD_COMPOUND
        : POSIX_COMPOUND;
  // Block keywords, and in PowerShell the condition and script blocks that
  // follow them (`if (...) { ... }`, `try { } catch { }`), are not the
  // command: their contents are checked as substitutions.
  const block = word =>
    (bare(word) &&
      (keywords.has(word.value.toLowerCase()) || word.value === '{')) ||
    (ctx.dialect === 'powershell' &&
      !word.literal &&
      (word.value === '{...}' || word.value === '(...)'));
  while (words.length && block(words[0])) words.shift();
  const found = { words, extraArgs: false, splitString: false, value: false };
  if (ctx.dialect === 'powershell') {
    // `$x = <expression>`: only a bare command name after = runs a command.
    const first = words[0];
    const target = /^(?:\[[^\]]+\])*\$[\w:]+$/;
    const assign = /^[-+*/%?]?\??=/;
    if (first && !first.literal && target.test(first.value) && words[1]) {
      const operator = assign.exec(words[1].value);
      if (operator) {
        const rest = words[1].value.slice(operator[0].length);
        const quoted = words[1].quoteAt === operator[0].length;
        words.splice(
          0,
          2,
          ...(rest ? [{ ...words[1], value: rest, quoted }] : [])
        );
        if (!words.length || words[0].quoted || !words[0].literal) {
          found.value = true;
          return found;
        }
      }
    } else if (
      first &&
      !first.literal &&
      /^(?:\[[^\]]+\])*\$[\w:]+=/.test(first.value)
    ) {
      found.value = true;
      return found;
    }
  }
  while (words.length) {
    const word = words[0];
    if (
      ctx.dialect !== 'powershell' &&
      !word.quoted &&
      /^[A-Za-z_]\w*=/.test(word.value)
    ) {
      words.shift();
      continue;
    }
    if (!word.literal) break;
    const name = progName(word.value);
    if (
      (ctx.dialect === 'powershell' && word.value === '&') ||
      (ctx.dialect === 'cmd' && name === 'call')
    ) {
      words.shift();
      found.callOperator = true;
      continue;
    }
    if (!WRAPPERS.has(name)) break;
    words.shift();
    if (name === 'xargs') found.extraArgs = true;
    const values = WRAPPER_VALUE_OPTIONS[name];
    while (words[0]?.value.startsWith('-') && words[0].value !== '-') {
      const option = words.shift();
      if (option.value === '--') break;
      if (name === 'env' && /^(?:-S|--split-string)/.test(option.value))
        found.splitString = true;
      if (values?.has(option.value)) words.shift();
    }
    if (name === 'env')
      while (words[0] && /^[A-Za-z_]\w*=/.test(words[0].value)) words.shift();
    if (name === 'timeout') words.shift();
  }
  return found;
}

function evalCommand(commands, k, ctx) {
  const cmd = commands[k];
  const { words, extraArgs, splitString, value, callOperator } = unwrap(
    cmd,
    ctx
  );
  if (value) return null;
  // A PowerShell statement that starts with a variable is an expression
  // (`($false)`, `$x | iex`), and so is one that starts with a string
  // (`("pulls/$n")`); only `& $x` runs either as a command.
  if (
    ctx.dialect === 'powershell' &&
    !callOperator &&
    words[0] &&
    !words[0].literal &&
    (/^(?:\$[\w:]+|\$\{[^}]*\})$/.test(words[0].value) ||
      (words[0].quoted && words[0].quoteAt === 0))
  )
    return null;
  if (splitString && ctx.mention)
    return 'env -S splits a string into a command the guard does not model';
  if (!words.length) return null;
  const head = words[0];
  if (!head.literal)
    return ctx.mention ? 'the command name is computed at run time' : null;
  const prog = progName(head.value);
  if (['alias', 'set-alias', 'new-alias', 'sal', 'nal'].includes(prog))
    return ctx.mention ? 'an alias definition can rename a command' : null;
  if (SHELLS.has(prog)) return evalShell(prog, words, commands, k, ctx);
  if (prog === 'eval' && ctx.dialect !== 'powershell') {
    const args = words.slice(1);
    if (!args.length) return null;
    if (args.some(word => !word.literal))
      return ctx.mention ? 'eval runs text computed at run time' : null;
    return evaluateText(args.map(word => word.value).join(' '), 'posix', ctx);
  }
  if (prog === 'iex' || prog === 'invoke-expression') {
    const args = words.slice(1).filter(word => !/^-command$/i.test(word.value));
    if (args.length) {
      if (args.some(word => !word.literal))
        return ctx.mention
          ? 'Invoke-Expression runs text computed at run time'
          : null;
      return evaluateText(
        args.map(word => word.value).join(' '),
        'powershell',
        ctx
      );
    }
    return evalStdin(cmd, commands, k, 'powershell', ctx, prog);
  }
  if (prog === 'source' || prog === '.')
    return ctx.mention
      ? `${prog} runs a file in the current shell, which the guard cannot read`
      : null;
  if (ctx.guard === 'push' && prog === 'git')
    return evalGit(words, extraArgs, ctx);
  if (ctx.guard === 'merge' && prog === 'gh')
    return evalGh(words, extraArgs, ctx);
  if (ctx.guard === 'merge' && HTTP_CLIENTS.has(prog)) {
    const reason = evalHttp(prog, words, ctx);
    if (reason) return reason;
  }
  if (CODE_INTERPRETERS.has(prog)) {
    const reason = evalInterpreter(prog, words, cmd, commands, k, ctx);
    if (reason) return reason;
  }
  if (AWKS.has(prog)) return evalAwk(prog, words, ctx);
  if (COMMAND_RUNNERS.has(prog) && ctx.mention && words.some(w => !w.literal))
    return `${prog} runs a command line computed at run time`;
  // cmd.exe passes ; and the rest of the line to an unknown program as text,
  // so only its known runners (start) are read as running a command there.
  if (
    !DATA.has(prog) &&
    !(ctx.guard === 'push' && HTTP_CLIENTS.has(prog)) &&
    (ctx.dialect !== 'cmd' || COMMAND_RUNNERS.has(prog))
  ) {
    const tail = words
      .slice(1)
      .map(word => word.value)
      .join(' ');
    if (RISK[ctx.guard].test(decode(tail)))
      return `${prog} runs ${VERB[ctx.guard]} in a form the guard does not model`;
  }
  return null;
}

function evalInterpreter(prog, words, cmd, commands, k, ctx) {
  const args = words.slice(1);
  const inline =
    args.some(word => word.literal && CODE_FLAG.test(word.value)) ||
    (prog === 'deno' && args[0]?.value === 'eval');
  if (inline)
    return ctx.mention && args.some(word => !word.literal)
      ? `${prog} receives inline code computed at run time`
      : null;
  const operand = args.find(word => !(word.literal && /^-./.test(word.value)));
  if (operand && operand.value !== '-') return null; // a script file
  const stdin = stdinText(cmd, commands, k, ctx);
  if (stdin === null)
    return ctx.mention ? `${prog} reads code generated at run time` : null;
  if (stdin && RISK[ctx.guard].test(decode(stdin)))
    return `${prog} runs ${VERB[ctx.guard]} from code on its input, which the guard does not model`;
  return null;
}

// awk can run commands: system(), `print | "cmd"`, `"cmd" | getline` and
// |& coprocesses. A program without them is a filter (data). One with them is
// code: it is refused when the command mentions the guarded verb, and also
// when a command it runs is not a plain string constant (concatenation,
// sprintf, variables), since such text can spell the verb unseen.
const AWKS = new Set(['awk', 'gawk', 'mawk', 'nawk', 'busybox-awk']);
function evalAwk(prog, words, ctx) {
  const args = words.slice(1);
  let program = null;
  for (let j = 0; j < args.length; j++) {
    const word = args[j];
    if (!word.literal)
      return ctx.mention
        ? `${prog} receives a program computed at run time`
        : null;
    const value = word.value;
    if (value === '--') {
      program = args[j + 1] ?? null;
      break;
    }
    if (/^-(?:f|-file)/.test(value) || /^-(?:E|-exec)/.test(value))
      return ctx.mention
        ? `${prog} runs a program file the guard cannot read`
        : null;
    if (
      /^-[vFW]$/.test(value) ||
      /^--(?:assign|field-separator)$/.test(value)
    ) {
      j++;
      continue;
    }
    if (value.startsWith('-') && value !== '-') continue;
    program = word;
    break;
  }
  if (!program) return null;
  if (typeof program !== 'object' || !program.literal)
    return ctx.mention
      ? `${prog} receives a program computed at run time`
      : null;
  const text = program.value;
  const runs =
    /\bsystem\s*\(/.test(text) ||
    /\|\s*(?:getline\b|&)/.test(text) ||
    /\b(?:print|printf)\b[^;{}\n]*\|/.test(text);
  if (!runs) return null;
  if (ctx.mention)
    return `an ${prog} program runs commands (system(), a command pipe or getline), which the guard does not model`;
  const commandsRun = [
    ...text.matchAll(/\bsystem\s*\(\s*("([^"\\]*)")?/g),
    ...text.matchAll(/("([^"\\]*)")?\s*\|\s*(?:getline\b|&)/g),
    ...text.matchAll(/\b(?:print|printf)\b[^;{}\n]*\|&?\s*("([^"\\]*)")?/g),
  ];
  const constant = match => {
    if (!match[1]) return false;
    // The constant must stand alone, not be one part of a concatenation.
    const after = text.slice(match.index + match[0].length).trimStart();
    return !/^"/.test(after);
  };
  if (!commandsRun.every(constant))
    return `an ${prog} program runs a command it builds at run time, which the guard cannot read`;
  if (commandsRun.some(match => RISK[ctx.guard].test(decode(match[2]))))
    return `an ${prog} program runs ${VERB[ctx.guard]}`;
  return null;
}

/** Text a shell, eval or interpreter reads on stdin: string, null (unknown) or undefined (none). */
function stdinText(cmd, commands, k, ctx) {
  // Redirections apply left to right, so the last input one wins
  // (`bash <<< "$x" < /dev/null` reads /dev/null). Substitutions in earlier
  // operands still run; they are evaluated with the command's subs.
  const last = cmd.inputs.at(-1);
  if (last?.word) return last.word.literal ? last.word.value : null;
  if (last?.doc) return last.doc.literal ? last.doc.body : null;
  if (last?.file) return undefined;
  if (cmd.pipeIn) return producerOutput(commands, k - 1, ctx);
  return undefined;
}

/** The exact output of a literal producer, or null when it cannot be known. */
function producerOutput(commands, k, ctx) {
  const cmd = commands[k];
  if (!cmd) return null;
  // Bash connects the pipe first, then applies `>file` or `>&2`: the next
  // command then reads nothing from this one.
  if (cmd.stdoutAway) return '';
  const { words } = unwrap(cmd, ctx);
  if (!words.length || words.some(word => !word.literal)) return null;
  if (ctx.dialect === 'powershell' && words.length === 1 && words[0].quoted)
    return words[0].value;
  const prog = progName(words[0].value);
  const args = words.slice(1).map(word => word.value);
  if (prog === 'cat') {
    if (args.length) return ''; // a file: script files stay out of scope
    const text = stdinText(cmd, commands, k, ctx);
    return text === undefined ? '' : text;
  }
  if (ctx.dialect === 'powershell') {
    if (prog === 'echo' || prog === 'write-output') return args.join('\n');
    return null;
  }
  // Write-Output is not a POSIX command; modelling it as printing its
  // arguments still scans whatever a PowerShell-like shell would print.
  if (prog === 'write-output') return args.join('\n');
  if (prog === 'echo') {
    const { expand, start } = echoOptions(args);
    // Without -e, dash's echo still decodes escapes and bash's does not.
    if (!expand) {
      const operands = args.slice(start);
      return operands.some(arg => arg.includes('\\'))
        ? null
        : operands.join(' ');
    }
    // The same options, so literalPipelineOutput reads them identically.
    const output = literalPipelineOutput(['echo', ...args], false, []);
    return output.incomplete ? null : output.join('\n');
  }
  if (prog === 'printf') {
    const endOfOptions = args[0] === '--';
    const format = args[endOfOptions ? 1 : 0];
    if (format === undefined || (!endOfOptions && format.startsWith('-')))
      return null;
    if (format.replace(/%%|%s|%b/g, '').includes('%')) return null;
    // Escapes are decoded (or marked incomplete) by literalPipelineOutput.
    const output = literalPipelineOutput(['printf', ...args], false, []);
    return output.incomplete ? null : output.join('\n');
  }
  return null;
}

function evalStdin(cmd, commands, k, dialect, ctx, consumer) {
  const text = stdinText(cmd, commands, k, ctx);
  if (text === undefined) return null;
  if (text === null)
    return ctx.mention
      ? `${consumer} reads a script generated at run time (a variable, an escape or a program's output)`
      : null;
  return evaluateText(text, dialect, ctx);
}

// Options of the sh family that do not change whether or what the shell runs.
const SAFE_SHELL_FLAGS = new Set([...'cslieuxvnfabhmCEHPBkt']);
const SAFE_SHELL_SETTINGS = new Set([
  'pipefail',
  'errexit',
  'nounset',
  'xtrace',
  'verbose',
  'posix',
  'noglob',
  'noclobber',
  'allexport',
  'monitor',
  'emacs',
  'vi',
  // noexec stops execution; the detailed parsers read it (and +o noexec).
  'noexec',
]);

// zsh spells every setting as -o name, -oname or --name (case, _ and -
// ignored), and exec is the inverse of noexec. shellInput reads the same
// spellings, so a script that runs again is still evaluated.
const settingName = setting => setting.toLowerCase().replace(/[_-]/g, '');
const safeSetting = (prog, setting) =>
  SAFE_SHELL_SETTINGS.has(settingName(setting)) ||
  (prog === 'zsh' && settingName(setting) === 'exec');

function shellOptionsProblem(values, prog) {
  for (let i = 1; i < values.length; i++) {
    const value = values[i];
    if (value === '--' || value === '-' || !/^[+-]/.test(value)) return null;
    if (
      /^--(?:login|noprofile|norc|posix|restricted|verbose|noediting)$/.test(
        value
      )
    )
      continue;
    if (/^--(?:rcfile|init-file)(?:=|$)/.test(value)) {
      if (!value.includes('=')) i++;
      continue;
    }
    const long = /^[+-]-([\w-]+)$/.exec(value);
    if (prog === 'zsh' && long && safeSetting(prog, long[1])) continue;
    if (/^[+-]-/.test(value))
      return `the ${prog} option ${value} is not understood`;
    const flags = value.slice(1);
    for (let f = 0; f < flags.length; f++) {
      const flag = flags[f];
      if (flag === 'o' || flag === 'O') {
        // zsh takes the setting attached (-oexec); bash reads -oc as -o -c.
        const attached = prog === 'zsh' ? flags.slice(f + 1) : '';
        const setting = attached || values[++i] || '';
        if (flag === 'o' && !safeSetting(prog, setting))
          return `the ${prog} setting ${setting} is not understood`;
        if (attached) break;
        continue;
      }
      if (!SAFE_SHELL_FLAGS.has(flag))
        return `the ${prog} option ${value} is not understood`;
    }
    // With -c, the next word is the script.
    if (flags.includes('c')) return null;
  }
  return null;
}

function isEncodedParameter(value) {
  const word = value.replace(/^(?:--|\/)/, '-').toLowerCase();
  return (
    /^-ec$/.test(word) ||
    (/^-e/.test(word) &&
      'encodedcommand'.startsWith(word.slice(1)) &&
      word.length > 1)
  );
}

function evalShell(prog, words, commands, k, ctx) {
  const cmd = commands[k];
  if (words.some(word => !word.literal))
    return ctx.mention ? `${prog} runs a script computed at run time` : null;
  const values = words.map(word => word.value);
  if (prog === 'cmd') {
    const at = values.findIndex(
      (value, index) => index > 0 && /^\/[ck]/i.test(value)
    );
    if (at < 0) return evalStdin(cmd, commands, k, 'cmd', ctx, prog);
    return evaluateText(
      [values[at].slice(2), ...values.slice(at + 1)].join(' '),
      'cmd',
      ctx
    );
  }
  if (prog === 'pwsh' || prog === 'powershell') {
    // Only a startup switch can be -EncodedCommand: words after the script
    // parameter (-c, -cwa, -File) or a positional script are its operands.
    let encoded = -1;
    for (let index = 1; index < values.length; index++) {
      const word = values[index].replace(/^(?:--|\/)/, '-').toLowerCase();
      if (isEncodedParameter(values[index])) {
        encoded = index;
        break;
      }
      if (
        !word.startsWith('-') ||
        word === '-' ||
        /^-(?:c|co|com|comm|comma|comman|command|cwa|commandwithargs|f|fi|fil|file)$/.test(
          word
        )
      )
        break;
    }
    if (encoded >= 0) {
      let text = '';
      try {
        text = Buffer.from(values[encoded + 1] ?? '', 'base64').toString(
          'utf16le'
        );
      } catch {
        text = '';
      }
      return ctx.mention || !text || mentions(text, ctx.guard)
        ? 'an encoded PowerShell command hides its text from the guard'
        : null;
    }
    // Literal operands bind into the script (quote-aware); a binding that
    // cannot be made reliably leaves $args in place, which stays computed.
    const input = powerShellInput(values, prog);
    if (input.script !== null && input.script !== '-') {
      const reason = evaluateText(input.script, 'powershell', ctx);
      if (reason) return reason;
    }
    if (input.stdin)
      return evalStdin(cmd, commands, k, 'powershell', ctx, prog);
    return null;
  }
  if (prog !== 'fish') {
    const problem = shellOptionsProblem(values, prog);
    if (problem) return ctx.mention ? problem : null;
  }
  const input = shellInput(values, prog);
  if (input.script) {
    const reason = evaluateText(input.script, 'posix', ctx);
    if (reason) return reason;
  }
  if (input.stdin) return evalStdin(cmd, commands, k, 'posix', ctx, prog);
  return null;
}

function evalGit(words, extraArgs, ctx) {
  let i = 1;
  let computedOption = false;
  let alias = false;
  while (i < words.length) {
    const word = words[i];
    if (!word.literal)
      return 'a git option or subcommand is computed at run time, so it may be a push';
    const value = word.value;
    if (
      [
        '-C',
        '-c',
        '--git-dir',
        '--work-tree',
        '--namespace',
        '--config-env',
        '--exec-path',
        '--super-prefix',
        '--attr-source',
        '--list-cmds',
      ].includes(value)
    ) {
      const next = words[i + 1];
      if (next && !next.literal) computedOption = true;
      if (value === '-c' && next && /^alias\./i.test(next.value)) alias = true;
      i += 2;
      continue;
    }
    if (value.startsWith('-')) {
      i++;
      continue;
    }
    break;
  }
  if (alias && ctx.mention)
    return 'a -c alias.* override can turn any git subcommand into a push';
  if (words[i]?.value !== 'push') return null;
  if (computedOption) return 'a git option before push is computed at run time';
  if (extraArgs) return 'xargs appends push arguments the guard cannot see';
  if (words.slice(i + 1).some(word => !word.literal))
    return 'the push arguments are computed at run time (a variable, substitution, escape or glob)';
  return null;
}

function evalGh(words, extraArgs, ctx) {
  let i = 1;
  while (i < words.length) {
    const word = words[i];
    if (!word.literal)
      return 'a gh option or subcommand is computed at run time, so it may be pr merge';
    if (['-R', '--repo', '--hostname'].includes(word.value)) i += 2;
    else if (word.value.startsWith('-')) i++;
    else break;
  }
  const sub = words[i];
  if (!sub) return null;
  if (!GH_COMMANDS.has(sub.value))
    return ctx.mention
      ? `gh ${sub.value} is not a built-in gh command (an alias or extension can run pr merge)`
      : null;
  // `gh alias list` only prints the aliases; set, import and delete change them.
  if (
    sub.value === 'alias' &&
    !extraArgs &&
    ['list', 'ls'].includes(words[i + 1]?.value) &&
    words.slice(i + 1).every(word => word.literal)
  )
    return null;
  if (sub.value === 'alias')
    return ctx.mention
      ? 'a gh alias can run pr merge under another name'
      : null;
  if (sub.value === 'pr') {
    let j = i + 1;
    while (j < words.length) {
      const word = words[j];
      if (!word.literal)
        return 'the gh pr action is computed at run time, so it may be merge';
      if (['-R', '--repo'].includes(word.value)) j += 2;
      else if (word.value.startsWith('-')) j++;
      else break;
    }
    if (extraArgs && j >= words.length)
      return 'xargs appends the gh pr action, which the guard cannot see';
    return null;
  }
  if (sub.value === 'api') return evalGhApi(words.slice(i + 1), extraArgs);
  return null;
}

const GH_API_VALUE = new Set([
  'method',
  'field',
  'raw-field',
  'input',
  'header',
  'jq',
  'template',
  'cache',
  'hostname',
  'preview',
]);

function evalGhApi(args, extraArgs) {
  if (extraArgs) return 'xargs appends gh api arguments the guard cannot see';
  let route = null;
  let dynamicRoute = false;
  let method = null;
  let body = false;
  let opaqueBody = false;
  const fieldValue = (name, value) => {
    body = true;
    if (!value || !value.literal) opaqueBody = true;
    else if ((name === 'F' || name === 'field') && /^[^=]*=@/.test(value.value))
      opaqueBody = true; // -F key=@file reads a file
  };
  for (let j = 0; j < args.length; j++) {
    const word = args[j];
    if (!word.literal) {
      // A route such as "repos/o/r/pulls/$n/comments": one word that starts
      // with literal text cannot become an option or several arguments.
      if (
        route === null &&
        !dynamicRoute &&
        !word.splittable &&
        !word.splat &&
        /^[\w/]/.test(word.value)
      ) {
        dynamicRoute = true;
        continue;
      }
      return 'a gh api argument is computed at run time, so its method or route may be a merge';
    }
    const value = word.value;
    const long = /^--([^=]+)(?:=([\s\S]*))?$/.exec(value);
    if (long) {
      const [, name, inline] = long;
      if (!GH_API_VALUE.has(name)) continue;
      const operand =
        inline === undefined ? args[++j] : { value: inline, literal: true };
      if (operand?.splittable || operand?.splat)
        return 'a gh api option value may split into several arguments at run time';
      if (name === 'method' && operand && !operand.literal)
        return 'the gh api method is computed at run time';
      if (name === 'method') method = operand?.value ?? '';
      if (name === 'field' || name === 'raw-field') fieldValue(name, operand);
      if (name === 'input') body = opaqueBody = true;
      continue;
    }
    if (/^-[^-]/.test(value)) {
      for (let at = 1; at < value.length; at++) {
        const flag = value[at];
        if ('ih'.includes(flag)) continue;
        if (!'XFfHqtp'.includes(flag)) break;
        const rest = value.slice(at + 1);
        const operand = rest ? { value: rest, literal: true } : args[++j];
        if (operand?.splittable || operand?.splat)
          return 'a gh api option value may split into several arguments at run time';
        if (flag === 'X' && operand && !operand.literal)
          return 'the gh api method is computed at run time';
        if (flag === 'X') method = operand?.value ?? '';
        if (flag === 'F' || flag === 'f') fieldValue(flag, operand);
        break;
      }
      continue;
    }
    route ??= value;
  }
  if (
    dynamicRoute &&
    (method === null ? body : !/^(?:get|head)$/i.test(method))
  )
    return 'the gh api route is computed at run time for a request that may write';
  if (route !== null && /(?:^|\/)graphql\/?$/i.test(route) && opaqueBody)
    return 'the GraphQL request body comes from a file, stdin or a computed value, so a merge mutation cannot be ruled out';
  return null;
}

const fullyLiteral = parsed =>
  !parsed.subs.length &&
  !parsed.problems.length &&
  parsed.commands.every(
    cmd =>
      !cmd.redirects.length &&
      !cmd.docs.length &&
      !cmd.hereStrings.length &&
      cmd.words.every(word => word.literal)
  );

// PowerShell binds a computed value to one parameter and never reads it as
// another parameter (splatting aside), so only the method, the body and a
// computed target of a mutating request matter.
function evalPsHttp(prog, words, ctx) {
  let method = null;
  let body = false;
  let opaqueBody = false;
  let dynamicTarget = false;
  let graphql = false;
  for (let j = 1; j < words.length; j++) {
    const word = words[j];
    if (word.splat)
      return `the ${prog} parameters are splatted from a variable`;
    const option = word.literal
      ? /^(-[a-z]+)(?::(.*))?$/i.exec(word.value)
      : null;
    if (!option) {
      if (!word.literal) dynamicTarget = true;
      else if (/graphql/i.test(word.value)) graphql = true;
      continue;
    }
    const name = option[1].toLowerCase();
    let value =
      option[2] === undefined ? null : { literal: true, value: option[2] };
    const takeValue = () =>
      (value ??= words[++j] ?? { literal: true, value: '' });
    if (
      /^-(?:me(?:t(?:h(?:od?)?)?)?|cu(?:s(?:t(?:o(?:m(?:m(?:e(?:t(?:h(?:od?)?)?)?)?)?)?)?)?)?)$/.test(
        name
      )
    ) {
      const v = takeValue();
      if (!v.literal) return `the ${prog} HTTP method is computed at run time`;
      method = v.value.toUpperCase();
    } else if (/^-(?:b(?:o(?:dy?)?)?|f(?:o(?:rm?)?)?)$/.test(name)) {
      const v = takeValue();
      body = true;
      if (!v.literal) opaqueBody = true;
      else if (/graphql/i.test(v.value)) graphql = true;
    } else if (/^-inf/.test(name)) {
      takeValue();
      body = opaqueBody = true;
    } else if (/^-u(?:ri?)?$/.test(name)) {
      const v = takeValue();
      if (!v.literal) dynamicTarget = true;
      else if (/graphql/i.test(v.value)) graphql = true;
    } else if (PS_HTTP_LABEL_OPTIONS.has(name)) j++;
  }
  const reads = method === null ? !body : method === 'GET' || method === 'HEAD';
  if (reads) return null;
  if (dynamicTarget)
    return `the ${prog} request target is computed at run time for a request that may write`;
  if (graphql && opaqueBody)
    return 'the GraphQL request body is computed or read from a file, so a merge mutation cannot be ruled out';
  return null;
}

function evalHttp(prog, words, ctx) {
  if (ctx.dialect === 'powershell') {
    const reason = evalPsHttp(prog, words, ctx);
    return reason && ctx.mention ? reason : null;
  }
  let graphql = false;
  let fileBody = false;
  for (let j = 1; j < words.length; j++) {
    const word = words[j];
    if (!word.literal) {
      if (ctx.mention)
        return `the ${prog} request target or body is computed at run time`;
      continue;
    }
    const value = word.value;
    if (/graphql/i.test(value)) graphql = true;
    if (/^-d@|^--data(?:-binary|-raw|-urlencode)?=@|^--json=@/.test(value))
      fileBody = true;
    if (
      /^(?:-d|--data(?:-binary|-raw|-urlencode)?|--json|-F|--form)$/.test(
        value
      ) &&
      /^@|^[^=]*=@/.test(words[j + 1]?.value ?? '')
    )
      fileBody = true;
    if (/^(?:-T|--upload-file)$/.test(value) || /^-infile$/i.test(value))
      fileBody = true;
    if (
      HTTP_LABEL_OPTIONS.has(value) ||
      PS_HTTP_LABEL_OPTIONS.has(value.toLowerCase())
    )
      j++;
  }
  if (graphql && fileBody)
    return 'the GraphQL request body is read from a file, so a merge mutation cannot be ruled out';
  return null;
}

/**
 * Fail-closed check for one shell command. `guard` is 'push' or 'merge';
 * `dialect` is 'posix', 'powershell' or 'cmd'. Returns `{ parsed, reason }`:
 * `reason` is why the command must be refused, or null; `parsed` is false
 * when this dialect could not read the text at all.
 */
export function failClosed(source, { guard, dialect = 'posix' }) {
  const text = String(source ?? '');
  const mention = mentions(text, guard);
  let parsed;
  try {
    parsed = lex(text, dialect);
  } catch (error) {
    if (!(error instanceof Unparseable))
      return {
        parsed: false,
        reason: mention ? 'the guard could not analyze the command' : null,
      };
    return {
      parsed: false,
      reason: mention
        ? `the command could not be parsed (${error.message})`
        : null,
    };
  }
  try {
    return {
      parsed: true,
      reason: evaluate(parsed, { guard, dialect, mention, depth: 0 }),
    };
  } catch {
    return {
      parsed: true,
      reason: mention ? 'the guard could not analyze the command' : null,
    };
  }
}
