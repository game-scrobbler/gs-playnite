// Shared startup parsing for the push and raw-merge hooks. Resolve literal
// command text, stdin and startup directories; script-file bodies stay opaque.
// Minimum spellings follow PowerShell's CommandLineParameterParser.MatchSwitch:
// https://github.com/PowerShell/PowerShell/blob/v7.7.0/src/Microsoft.PowerShell.ConsoleHost/host/msh/CommandLineParameterParser.cs
const VALUE_PARAMETERS = [
  ['encodedarguments', 'encodeda'],
  ['configurationname', 'config'],
  ['configurationfile', 'configurationfile'],
  ['custompipename', 'cus'],
  ['executionpolicy', 'ex'],
  ['inputformat', 'inp'],
  ['outputformat', 'o'],
  ['settingsfile', 'settings'],
  ['version', 'v'],
  ['windowstyle', 'w'],
];
const BOOLEAN_PARAMETERS = [
  ['noprofile', 'nop'],
  ['nologo', 'nol'],
  ['noexit', 'noe'],
  ['noninteractive', 'noni'],
  ['login', 'l'],
  ['sta', 'sta'],
  ['mta', 'mta'],
  ['noprofileloadtime', 'noprofileloadtime'],
  ['servermode', 's'],
  ['socketservermode', 'so'],
  ['v2socketservermode', 'v2so'],
  ['namedpipeservermode', 'nam'],
  ['sshservermode', 'sshs'],
  [
    'removeworkingdirectorytrailingcharacter',
    'removeworkingdirectorytrailingcharacter',
  ],
];

// `$args` and `@args` expand to the operands after a -CommandWithArgs script.
// Read them in place, so `pwsh -cwa 'gh @args' pr merge 1` is checked as
// `gh pr merge 1` and not as a bare `gh`. Single-quoted text stays literal,
// `$args[1]` selects one operand and a double-quoted reference joins them.
// Inside an expandable string `@args` is plain text and `"$args[1]"` expands
// `$args` followed by the text `[1]`. A script block or subexpression has
// its own `$args` (or code inside a string), so binding returns null there.
const quoteLiteral = value => `'${value.replace(/'/g, "''")}'`;
const ARGS =
  /^[$@]\{?(?:(?:global|local|script|private):)?args\}?(?:\[(-?\d+)\])?(?![\w:])/i;
function bindArguments(script, operands) {
  if (!operands.length) return script;
  if (/(?<!\$)\{|\$\(|@\(/.test(script)) return null;
  let output = '';
  let quote = '';
  for (let i = 0; i < script.length; i++) {
    const char = script[i];
    if (quote === "'") {
      output += char;
      if (char === "'") {
        if (script[i + 1] === "'") output += script[++i];
        else quote = '';
      }
      continue;
    }
    if (char === '`') {
      output += char + (script[i + 1] ?? '');
      i++;
      continue;
    }
    if (char === "'" && !quote) {
      quote = "'";
      output += char;
      continue;
    }
    if (char === '"') {
      if (quote === '"' && script[i + 1] === '"') output += script[i++];
      else quote = quote ? '' : '"';
      output += char;
      continue;
    }
    const match = ARGS.exec(script.slice(i));
    if (!match || (quote === '"' && char === '@')) {
      output += char;
      continue;
    }
    if (quote === '"') {
      // Only the variable expands; a subscript stays literal text.
      const variable = match[0].replace(/\[-?\d+\]$/, '');
      output += operands.map(value => value.replace(/[`"$]/g, '`$&')).join(' ');
      i += variable.length - 1;
      continue;
    }
    const list =
      match[1] === undefined ? operands : [operands.at(Number(match[1])) ?? ''];
    output += list.map(quoteLiteral).join(' ');
    i += match[0].length - 1;
  }
  return output;
}

export function powerShellInput(words, name, bind = true) {
  const chdirs = [];
  const result = (script, stdin) => ({ script, stdin, chdirs });
  const parameter = (word, name, minimum) =>
    word.startsWith('-') &&
    word.length > minimum.length &&
    name.startsWith(word.slice(1).toLowerCase());
  for (let index = 1; index < words.length; index++) {
    const original = words[index];
    const word = original.replace(/^(?:--|\/)/, '-');
    if (word === '-') return result('-', true);
    if (
      parameter(word, 'commandwithargs', 'commandwithargs') ||
      /^-cwa$/i.test(word)
    ) {
      // Only the next operand is source; later operands bind to $args.
      const script = words[index + 1] ?? '';
      return result(
        (bind && bindArguments(script, words.slice(index + 2))) ?? script,
        script === '-'
      );
    }
    if (parameter(word, 'command', 'c')) {
      const script = words.slice(index + 1).join(' ');
      return result(script, script === '-');
    }
    if (parameter(word, 'file', 'f'))
      return result(null, words[index + 1] === '-');
    if (parameter(word, 'encodedcommand', 'e') || /^-ec$/i.test(word))
      return result(null, false); // generated program, not literal input
    if (parameter(word, 'interactive', 'i')) continue;
    if (parameter(word, 'workingdirectory', 'wo') || /^-wd$/i.test(word)) {
      chdirs.push(words[++index] ?? null);
      continue;
    }
    if (
      VALUE_PARAMETERS.some(([name, minimum]) =>
        parameter(word, name, minimum)
      ) ||
      /^-(?:ea|ep|of|if)$/i.test(word)
    ) {
      index++;
      continue;
    }
    if (
      (original.startsWith('-') && original !== '-') ||
      BOOLEAN_PARAMETERS.some(([name, minimum]) =>
        parameter(word, name, minimum)
      )
    ) {
      continue;
    }
    // Windows PowerShell defaults to Command; pwsh defaults to File.
    const script = name === 'powershell' ? words.slice(index).join(' ') : null;
    return result(script, script === '-');
  }
  return result(null, true);
}

// Preserve token boundaries so an assigned literal string is not reinterpreted
// as executable source. Whitespace around the assignment operator is optional.
export function unwrapPowerShellAssignments(input) {
  const words = [...input];
  const targets = [];
  while (words.length) {
    const variable = /^(?:\[[^\]]+\])*(\$[A-Za-z_][\w:.]*)([\s\S]*)$/.exec(
      words[0]
    );
    if (!variable) break;
    const consumed = variable[2] ? 1 : 2;
    const assignment = /^(?:\?\?|[+*/%-])?=([\s\S]*)$/.exec(
      variable[2] || words[1] || ''
    );
    if (!assignment) break;
    targets.push(variable[1].slice(1));
    words.splice(0, consumed, ...(assignment[1] ? [assignment[1]] : []));
  }
  return { words, targets };
}
