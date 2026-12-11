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
// PowerShell treats the typographic quotes as quotes too; doubling any of
// them inside a single-quoted string keeps it as data.
const PS_SINGLE = /['\u2018\u2019\u201a\u201b]/;
const PS_DOUBLE = /["\u201c\u201d\u201e]/;
const quoteLiteral = value =>
  `'${value.replace(/['\u2018\u2019\u201a\u201b]/g, '$&$&')}'`;
const expandable = value => value.replace(/[`$"\u201c\u201d\u201e]/g, '`$&');
// The same budget as the POSIX binder (shell-input.mjs MAX_BOUND_SCRIPT).
const MAX_BOUND_SCRIPT = 256 * 1024;
const ARGS =
  /^[$@]\{?(?:(?:global|local|script|private):)?args\}?(?:\[(-?\d+)\])?(?![\w:])/i;
function bindArguments(script, operands) {
  if (!operands.length) return script;
  let output = '';
  let quote = '';
  for (let i = 0; i < script.length; i++) {
    if (output.length > MAX_BOUND_SCRIPT) return null;
    const char = script[i];
    if (quote === "'") {
      output += char;
      if (PS_SINGLE.test(char)) {
        if (PS_SINGLE.test(script[i + 1] ?? '')) output += script[++i];
        else quote = '';
      }
      continue;
    }
    if (char === '`') {
      output += char + (script[i + 1] ?? '');
      i++;
      continue;
    }
    if (PS_SINGLE.test(char) && !quote) {
      quote = "'";
      output += char;
      continue;
    }
    if (PS_DOUBLE.test(char)) {
      if (quote === '"' && PS_DOUBLE.test(script[i + 1] ?? ''))
        output += script[i++];
      else quote = quote ? '' : '"';
      output += char;
      continue;
    }
    // A script block (outside strings), a subexpression or an array
    // expression has its own $args or runs code: the binding is not sound.
    if (
      (char === '{' && !quote && script[i - 1] !== '$') ||
      ((char === '$' || char === '@') && script[i + 1] === '(')
    )
      return null;
    const match = ARGS.exec(script.slice(i));
    if (!match || (quote === '"' && char === '@')) {
      output += char;
      continue;
    }
    // `$args = ...` rebinds the parameter: later references are not these.
    if (
      !quote &&
      /^\s*(?:\[[^\]]*\]\s*)?[+-]?=(?!=)/.test(
        script.slice(i + match[0].length)
      )
    )
      return null;
    let piece;
    let length = match[0].length;
    if (quote === '"') {
      // Only the variable expands; a subscript stays literal text.
      length = match[0].replace(/\[-?\d+\]$/, '').length;
      piece = operands.map(expandable).join(' ');
    } else {
      const list =
        match[1] === undefined
          ? operands
          : [operands.at(Number(match[1])) ?? ''];
      piece = list.map(quoteLiteral).join(' ');
    }
    if (output.length + piece.length > MAX_BOUND_SCRIPT) return null;
    output += piece;
    i += length - 1;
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
      const bound = bind
        ? (bindArguments(script, words.slice(index + 2)) ?? script)
        : script;
      return result(bound, script === '-');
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
