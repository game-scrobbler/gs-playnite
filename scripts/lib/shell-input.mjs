import { powerShellInput } from './powershell-input.mjs';

// Resolve literal command text or stdin, stopping at a real script-file operand.
// Option values such as `pipefail` and rcfile paths are not script operands.
const shellQuote = value => `'${value.replace(/'/g, `'\\''`)}'`;
// Inside double quotes only \ " $ and ` stay special.
const doubleQuote = value => value.replace(/[\\"$`]/g, '\\$&');
// Bind with the shell's quoting: single-quoted text stays literal, a
// parameter inside double quotes joins its word ("mer$1" is one word), and
// "$@" yields one word per operand.
// Returns null when the binding would be unreliable: inside a command
// substitution or a function body the parameters are not these operands.
function bindPositional(script, operands) {
  if (!operands.length) return script;
  if (/\$\(|`|\(\s*\)|\bfunction\b/.test(script)) return null;
  const values = name =>
    name === '@' || name === '*'
      ? operands.slice(1)
      : [operands[Number(name)] ?? ''];
  let output = '';
  let quote = '';
  for (let i = 0; i < script.length; i++) {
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
    if (quote === '"')
      output +=
        name === '@'
          ? list.map(doubleQuote).join('" "')
          : doubleQuote(list.join(' '));
    // Unquoted expansions are split into words.
    else
      output += list
        .flatMap(value => value.split(/[ \t\n]+/).filter(Boolean))
        .map(shellQuote)
        .join(' ');
    i += match[0].length - 1;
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
  const inline = at =>
    parsed(
      (bind && bindPositional(words[at] ?? '', words.slice(at + 1))) ??
        words[at] ??
        '',
      false
    );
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
// starts something that might (another shell, source, eval, xargs, read,
// cat, exec, a substitution). `bash -c ':' <<EOF` never runs the document.
const STDIN_READER =
  /\b(?:sh|bash|zsh|dash|ksh|mksh|fish|pwsh|powershell|cmd|source|eval|exec|xargs|read|cat|stdin|iex|invoke-expression)\b|(?:^|[\s;&|(])\.(?:\s|$)|\$\(|`|\$input/i;
export function shellReadsStdin(words, name) {
  const input = shellInput(words, name);
  if (input.noexec) return false;
  if (input.stdin) return true;
  return input.script !== null && STDIN_READER.test(input.script);
}
