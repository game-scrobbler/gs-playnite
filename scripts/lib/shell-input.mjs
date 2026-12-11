import { powerShellInput } from './powershell-input.mjs';

// Resolve literal command text or stdin, stopping at a real script-file operand.
// Option values such as `pipefail` and rcfile paths are not script operands.
const shellQuote = value => `'${value.replace(/'/g, `'\\''`)}'`;
// Inside double quotes only \ " $ and ` stay special.
const doubleQuote = value => value.replace(/[\\"$`]/g, '\\$&');
// The largest script a binding may produce. Past it the binder gives up
// (returns null) and the caller keeps the unbound text, which the strict
// pass treats as computed: one budget bounds every reconstruction.
export const MAX_BOUND_SCRIPT = 256 * 1024;

const COMMAND_KEYWORDS = new Set([
  'if',
  'then',
  'else',
  'elif',
  'do',
  'while',
  'until',
  'time',
  '!',
  '{',
  'fi',
  'done',
  '}',
]);

/**
 * The command names of a POSIX script, quotes removed (`b"a"s"h"` is bash),
 * in command position only (`echo cat` runs echo). `unknown` is set when the
 * text holds a substitution, a case statement or anything else this simple
 * scan cannot place; `functions` when it defines a function.
 */
export function commandHeads(script) {
  const heads = [];
  let unknown = false;
  let functions = false;
  let expectHead = true;
  let skipNext = false;
  let word = '';
  let has = false;
  let quote = '';
  const finish = () => {
    if (!has) return;
    const value = word;
    word = '';
    has = false;
    if (skipNext) {
      skipNext = false;
      return;
    }
    if (!expectHead) return;
    if (/^[A-Za-z_]\w*=/.test(value)) return; // an assignment prefix
    if (/^\d*[<>]/.test(value)) {
      if (/^\d*[<>]+[&|]?$/.test(value)) skipNext = true;
      return;
    }
    if (value === 'case') unknown = true;
    if (value === 'function') functions = true;
    heads.push(value);
    expectHead = COMMAND_KEYWORDS.has(value);
  };
  for (let i = 0; i < script.length; i++) {
    const char = script[i];
    if (quote === "'") {
      if (char === "'") quote = '';
      else word += char;
      continue;
    }
    if (quote === '"') {
      if (char === '"') quote = '';
      else if (char === '\\' && i + 1 < script.length) word += script[++i];
      else if (char === '$' || char === '`') {
        unknown ||= /^\$\(|^`/.test(script.slice(i));
        word += char;
      } else word += char;
      continue;
    }
    if (char === "'" || char === '"') {
      quote = char;
      has = true;
      continue;
    }
    if (char === '\\') {
      word += script[++i] ?? '';
      has = true;
      continue;
    }
    if (char === '`' || (char === '$' && script[i + 1] === '(')) unknown = true;
    if ((char === '<' || char === '>') && script[i + 1] === '(') unknown = true;
    if (char === '(' && script[i + 1] === ')') functions = true;
    if (/[;&|\n()]/.test(char)) {
      finish();
      expectHead = true;
      continue;
    }
    if (/[ \t\r]/.test(char)) {
      finish();
      continue;
    }
    word += char;
    has = true;
  }
  if (quote) unknown = true;
  finish();
  return { heads, unknown, functions };
}

// Commands that change $1, $@ ... (set --, shift) or may (eval, source).
const REBINDS = new Set(['set', 'shift', 'eval', 'source', '.']);

// Bind with the shell's quoting: single-quoted text stays literal, a
// parameter inside double quotes joins its word ("mer$1" is one word), and
// "$@" yields one word per operand. An unquoted parameter splits into fields
// exactly as the shell would, keeping the boundaries with adjacent text.
// Returns null when the binding would be unreliable: after set -- or shift,
// inside a command substitution or a function body, for a value the shell
// would glob, or past MAX_BOUND_SCRIPT.
function bindPositional(script, operands) {
  const scan = commandHeads(script);
  if (
    scan.unknown ||
    scan.functions ||
    scan.heads.some(head => REBINDS.has(head))
  )
    return null;
  // With no operands at all $0 is the shell's own name: leave it as it is.
  const values = name =>
    name === '@' || name === '*'
      ? operands.slice(1)
      : name === '0' && !operands.length
        ? null
        : [operands[Number(name)] ?? ''];
  let output = '';
  let quote = '';
  for (let i = 0; i < script.length; i++) {
    if (output.length > MAX_BOUND_SCRIPT) return null;
    const char = script[i];
    if (quote === "'") {
      output += char;
      if (char === "'") quote = '';
      continue;
    }
    if (char === '\\') {
      output += char + (script[i + 1] ?? '');
      i++;
      continue;
    }
    if (char === "'" || char === '"') {
      if (char === "'" && !quote) quote = "'";
      else if (char === '"') quote = quote ? '' : '"';
      output += char;
      continue;
    }
    const match = /^\$(?:\{([@*]|\d+)\}|([@*]|\d))/.exec(script.slice(i));
    if (!match) {
      output += char;
      continue;
    }
    const name = match[1] ?? match[2];
    const list = values(name);
    const end = i + match[0].length;
    if (list === null) {
      output += match[0];
      i = end - 1;
      continue;
    }
    // A word that is exactly "$@" with no operands is no word at all; any
    // adjacent text ("x$@") keeps the word.
    if (
      quote === '"' &&
      name === '@' &&
      !list.length &&
      script[i - 1] === '"' &&
      /^[\s;&|()]?$/.test(script[i - 2] ?? '') &&
      script[end] === '"' &&
      /^[\s;&|()]?$/.test(script[end + 1] ?? '')
    ) {
      output = output.slice(0, -1);
      quote = '';
      i = end;
      continue;
    }
    let piece;
    if (quote === '"')
      piece =
        name === '@'
          ? list.map(doubleQuote).join('" "')
          : doubleQuote(list.join(' '));
    else {
      // Unquoted: the shell would glob these characters, so give up.
      if (list.some(value => /[*?[]/.test(value))) return null;
      // Split into fields; leading or trailing blanks end the adjacent word
      // (pre$1/post with " a " is pre, a, /post).
      piece = list
        .map(value =>
          value
            .split(/[ \t\n]+/)
            .map(field => (field ? shellQuote(field) : ''))
            .join(' ')
        )
        .join(' ');
    }
    if (output.length + piece.length > MAX_BOUND_SCRIPT) return null;
    output += piece;
    i = end - 1;
  }
  return output;
}

// `bind` false keeps $1 and "$@" unexpanded, for callers that refuse them.
export function shellInput(words, name, bind = true) {
  if (name === 'pwsh' || name === 'powershell')
    return powerShellInput(words, name, bind);
  const result = (script, stdin) => ({ script, stdin, chdirs: [] });
  if (name === 'fish') {
    // https://fishshell.com/docs/current/cmds/fish.html
    const initial = [];
    const commands = [];
    let file = false;
    for (let index = 1; index < words.length; index++) {
      const word = words[index];
      if (word === '-') break;
      if (word === '--') {
        file = !commands.length && index < words.length - 1;
        break;
      }
      if (!word.startsWith('-')) {
        file = !commands.length;
        break;
      }
      const long = /^--(command|init-command|init-cmd)(?:=([\s\S]*))?$/.exec(
        word
      );
      if (long) {
        const target = long[1] === 'command' ? commands : initial;
        target.push(long[2] ?? words[++index] ?? '');
        continue;
      }
      if (word.startsWith('--')) {
        if (
          /^--(?:debug|debug-output|profile|profile-startup|features)$/.test(
            word
          )
        )
          index++;
        continue;
      }
      const flags = word.slice(1);
      for (let flag = 0; flag < flags.length; flag++) {
        const char = flags[flag];
        if (char === 'c' || char === 'C') {
          (char === 'c' ? commands : initial).push(
            flags.slice(flag + 1) || words[++index] || ''
          );
          break;
        }
        if ('dopf'.includes(char)) {
          if (flag === flags.length - 1) index++;
          break;
        }
      }
    }
    const scripts = [...initial, ...commands];
    // With stdin, script contains startup commands to run before that input.
    return result(
      scripts.length ? scripts.join('\n') : null,
      !commands.length && !file
    );
  }
  if (name === 'cmd') {
    const flag = words.findIndex(
      (word, index) => index > 0 && /^\/[ck]/i.test(word)
    );
    return result(
      flag < 0
        ? null
        : [words[flag].slice(2), ...words.slice(flag + 1)].join(' '),
      flag < 0
    );
  }
  let forcedStdin = false;
  let command = false;
  // -n (noexec) only parses the input. Interactive bash, sh and dash (-i)
  // ignore it; zsh honors startup -n even when interactive.
  let noexec = false;
  let interactive = false;
  const parsed = (script, stdin) =>
    noexec && (!interactive || name === 'zsh')
      ? { ...result(null, false), noexec: true }
      : result(script, stdin);
  // zsh ignores case and underscores; `exec` is the inverse of `noexec`
  // (`-o exec` runs the script again).
  const setOption = (enable, value) => {
    const setting = value.toLowerCase().replace(/[_-]/g, '');
    if (setting === 'noexec') noexec = enable;
    if (setting === 'exec') noexec = !enable;
  };
  // The operands after a -c script are $0, $1, ...: `sh -c 'gh "$@"' _ pr
  // merge 1` runs `gh pr merge 1`, so read them in place.
  const inline = at => {
    const source = words[at] ?? '';
    if (!bind) return parsed(source, false);
    return parsed(bindPositional(source, words.slice(at + 1)) ?? source, false);
  };
  for (let index = 1; index < words.length; index++) {
    const word = words[index];
    if (word === '--')
      return command
        ? inline(index + 1)
        : parsed(null, forcedStdin || index === words.length - 1);
    if (word === '-') return command ? inline(index + 1) : parsed(null, true);
    if (!/^[+-]/.test(word))
      return command ? inline(index) : parsed(null, forcedStdin);
    if (/^--(?:rcfile|init-file)(?:=|$)/.test(word)) {
      if (!word.includes('=')) index++;
      continue;
    }
    // zsh reads --exec and +-exec as long spellings of -o exec.
    const long = /^([+-])-([\w-]+)$/.exec(word);
    if (long) {
      setOption(long[1] === '-', long[2]);
      continue;
    }
    const enable = word[0] === '-';
    const options = word.slice(1);
    for (let option = 0; option < options.length; option++) {
      const char = options[option];
      if (char === 'c') command = true;
      if (char === 's') forcedStdin = true;
      if (char === 'i') interactive = enable;
      if (char === 'n') noexec = enable;
      if (char === 'o' || char === 'O') {
        // zsh also takes the name attached (-oexec, the rest of the word);
        // bash reads `-oc pipefail` as -o pipefail -c.
        const attached = name === 'zsh' ? options.slice(option + 1) : '';
        if (attached) {
          if (char === 'o') setOption(enable, attached);
          break;
        }
        const value = words[index + 1];
        if (value && !/^[+-]/.test(value)) {
          if (char === 'o') setOption(enable, value);
          index++;
        }
      }
    }
  }
  return parsed(command ? '' : null, !command);
}

// Whether a shell started with these words can run what arrives on its stdin
// (a heredoc or a pipe): it reads stdin as its script, or its inline script
// runs anything but a few builtins known not to read stdin. Command names are
// read in command position with quotes removed, so `b"a"s"h"` counts and
// `echo cat` does not; a script the scan cannot place counts as a reader.
const NON_READERS = new Set([
  'echo',
  'printf',
  'true',
  'false',
  ':',
  'exit',
  'return',
  'cd',
  'pwd',
  'export',
  'unset',
  'set',
  'shift',
  'test',
  '[',
  'sleep',
  'local',
  'readonly',
  'declare',
  'typeset',
  'umask',
  'if',
  'then',
  'else',
  'elif',
  'fi',
  'do',
  'done',
  'while',
  'until',
  '!',
  '{',
  '}',
]);
export function shellReadsStdin(words, name) {
  const input = shellInput(words, name);
  if (input.noexec) return false;
  if (input.stdin) return true;
  if (input.script === null) return false;
  const scan = commandHeads(input.script);
  return scan.unknown || scan.heads.some(head => !NON_READERS.has(head));
}
