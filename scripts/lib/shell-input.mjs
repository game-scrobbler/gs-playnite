import { powerShellInput } from './powershell-input.mjs';

// Resolve literal command text or stdin, stopping at a real script-file operand.
// Option values such as `pipefail` and rcfile paths are not script operands.
export function shellInput(words, name) {
  if (name === 'pwsh' || name === 'powershell')
    return powerShellInput(words, name);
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
  for (let index = 1; index < words.length; index++) {
    const word = words[index];
    if (word === '--')
      return command
        ? result(words[index + 1] ?? '', false)
        : result(null, forcedStdin || index === words.length - 1);
    if (word === '-')
      return command
        ? result(words[index + 1] ?? '', false)
        : result(null, true);
    if (!/^[+-]/.test(word))
      return command ? result(word, false) : result(null, forcedStdin);
    if (/^--(?:rcfile|init-file)(?:=|$)/.test(word)) {
      if (!word.includes('=')) index++;
      continue;
    }
    if (word.startsWith('--')) continue;
    const options = word.slice(1);
    for (let option = 0; option < options.length; option++) {
      const char = options[option];
      if (char === 'c') command = true;
      if (char === 's') forcedStdin = true;
      if (char === 'o' || char === 'O') {
        if (words[index + 1] && !/^[+-]/.test(words[index + 1])) index++;
      }
    }
  }
  return result(command ? '' : null, !command);
}
