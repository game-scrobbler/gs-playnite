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
// `gh pr merge 1` and not as a bare `gh`.
const quoteLiteral = value => `'${value.replace(/'/g, "''")}'`;
function bindArguments(script, operands) {
  if (!operands.length) return script;
  return script.replace(
    /[$@]\{?(?:(?:global|local|script|private):)?args\}?(?![\w:])/gi,
    () => operands.map(quoteLiteral).join(' ')
  );
}

export function powerShellInput(words, name) {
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
        bindArguments(script, words.slice(index + 2)),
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
