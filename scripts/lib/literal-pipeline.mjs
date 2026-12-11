// Known string producers only: never execute code or read files to infer output.
const MAX_PRINTF_OUTPUT = 1 << 20;

export function readPowerShellHereString(source, start) {
  const opener = /^@(['"])\r?\n/.exec(source.slice(start));
  if (!opener) return null;
  const bodyStart = start + opener[0].length;
  const closing = new RegExp(`^${opener[1]}@`, 'm');
  const match = closing.exec(source.slice(bodyStart));
  if (!match) throw new Error('Unterminated PowerShell here-string');
  const end = bodyStart + match.index;
  return {
    body: source.slice(bodyStart, end).replace(/\r?\n$/, ''),
    expandable: opener[1] === '"',
    end: end + 2,
  };
}

export function powerShellEscapes(value) {
  const escapes = {
    0: '\0',
    a: '\x07',
    b: '\b',
    e: '\x1b',
    f: '\f',
    n: '\n',
    r: '\r',
    t: '\t',
    v: '\v',
  };
  return value.replace(/`(\r?\n|[\s\S])/g, (_, char) =>
    char === '\n' || char === '\r\n' ? '' : (escapes[char] ?? char)
  );
}

export function quotePowerShellLiteral(value) {
  return "'" + value.replaceAll("'", "''") + "'";
}

export function powerShellBlockCommentEnd(source, start) {
  // PowerShell ends a block comment at the first #>; comments do not nest.
  const end = source.indexOf('#>', start + 2);
  if (end < 0) throw new Error('Unterminated PowerShell block comment');
  return end + 2;
}

export function stripPowerShellBlockComments(source) {
  let output = '';
  let quote = '';
  let boundary = true;
  for (let index = 0; index < source.length; index++) {
    const char = source[index];
    if (char === '`' && quote !== "'") {
      const next = source[++index] ?? '';
      output += char + next;
      if (next === '\r' && source[index + 1] === '\n')
        output += source[++index];
      if (next !== '\r' && next !== '\n') boundary = false;
    } else if (quote) {
      output += char;
      if (quote === "'" && char === "'" && source[index + 1] === "'")
        output += source[++index];
      else if (char === quote) quote = '';
    } else if (boundary && source.startsWith('<#', index)) {
      index = powerShellBlockCommentEnd(source, index) - 1;
      // Newlines inside the comment are not command separators either.
      output += ' ';
    } else if (boundary && char === '#') {
      const end = source.indexOf('\n', index);
      output += source.slice(index, end < 0 ? source.length : end);
      index = (end < 0 ? source.length : end) - 1;
    } else if (
      boundary &&
      char === '@' &&
      readPowerShellHereString(source, index)
    ) {
      const here = readPowerShellHereString(source, index);
      output += source.slice(index, here.end);
      index = here.end - 1;
      boundary = false;
    } else {
      output += char;
      if (char === "'" || char === '"') quote = char;
      boundary = /[\s;|&(){}=,]/.test(char);
    }
  }
  return output;
}

// Only an entire quoted expression is a bare PowerShell string producer.
export function powerShellLiteral(source) {
  const text = stripPowerShellBlockComments(source).trim();
  const here = readPowerShellHereString(text, 0);
  if (here) {
    if (here.end !== text.length) return null;
    return here.expandable ? powerShellEscapes(here.body) : here.body;
  }
  const quote = text[0];
  if (quote !== "'" && quote !== '"') return null;
  let value = '';
  for (let index = 1; index < text.length; index++) {
    const char = text[index];
    if (quote === '"' && char === '`' && index + 1 < text.length) {
      value += char + text[++index];
    } else if (char === quote) {
      if (text[index + 1] === quote) {
        value += quote;
        index++;
      } else if (index === text.length - 1) {
        return quote === '"' ? powerShellEscapes(value) : value;
      } else return null;
    } else value += char;
  }
  return null;
}

export function expressionInput(words, powershell, stdin) {
  const args = words.slice(1);
  if (powershell && /^-command$/i.test(args[0] ?? '')) args.shift();
  // Bash eval reads arguments, not stdin. Invoke-Expression binds pipeline input
  // only when its Command parameter was not supplied explicitly.
  return args.length
    ? [args.join(' ')]
    : powershell && /^(?:iex|invoke-expression)$/i.test(words[0])
      ? stdin
      : [];
}

/**
 * Bash echo options, read in one pass: each leading word of only n, e and E
 * letters is an option, and its letters apply in order (`-Ee` expands,
 * `-eE` does not). Returns whether escapes expand and where operands start.
 */
export function echoOptions(args, from = 0) {
  let expand = false;
  let start = from;
  while (start < args.length && /^-[neE]+$/.test(args[start])) {
    for (const letter of args[start].slice(1)) {
      if (letter === 'e') expand = true;
      if (letter === 'E') expand = false;
    }
    start++;
  }
  return { expand, start };
}

export function literalPipelineOutput(
  command,
  powershell,
  stdin,
  literal = null,
  hereString
) {
  if (powershell && literal !== null) return [literal];
  const name = (command[0] ?? '')
    .split(/[\\/]/)
    .at(-1)
    .toLowerCase()
    .replace(/\.(?:exe|cmd|bat|ps1)$/, '');
  const args = command.slice(1);
  // One left-to-right scan decodes \\ \n \r \t, so the second backslash of
  // \\ is never read as the start of another escape. Any other escape (octal,
  // \x, \c, ...) or a trailing lone backslash is not decoded: a stream that
  // holds one is unknown, so a shell reading it is refused rather than handed
  // text that differs from what Bash prints.
  const ESCAPES = { '\\': '\\', n: '\n', r: '\r', t: '\t' };
  let unmodelled = false;
  const escapes = value =>
    value.replace(/\\([\s\S]?)/g, (pair, char) => {
      if (Object.hasOwn(ESCAPES, char)) return ESCAPES[char];
      unmodelled = true;
      return pair;
    });
  // `incomplete` says why the stream is unknown: 'size' past the printf
  // limit, 'format' for options, conversions or escapes that are not modelled.
  const incomplete = (output, why = 'format') =>
    Object.assign(output, { incomplete: why });
  if (name === 'cat' && !args.length)
    return hereString === undefined ? stdin : [hereString];
  if (name === 'echo' || (powershell && name === 'write-output')) {
    const { expand, start } =
      name === 'echo' ? echoOptions(args) : { expand: false, start: 0 };
    const output = args.slice(start).join(' ');
    if (!expand) return [output];
    const decoded = escapes(output);
    return unmodelled ? incomplete([output]) : [decoded];
  }
  if (name === 'printf') {
    // After `--` a leading hyphen is part of the format (`printf -- '-%s'`).
    const endOfOptions = args[0] === '--';
    if (endOfOptions) args.shift();
    // Options (such as -v), conversions other than %s, %b and %% (widths,
    // %d, %q) and unmodelled escapes make the stream unknown.
    let unknown =
      (!endOfOptions && /^-./.test(args[0] ?? '')) ||
      (args[0] ?? '').replace(/%%|%s|%b/g, '').includes('%');
    const format = escapes(args.shift() ?? '');
    const output = [];
    let size = 0;
    // Operands are consumed by index: shifting would move the rest each time.
    let next = 0;
    const rest = () => args.slice(next).join(' ');
    do {
      const before = next;
      const chunk = format.replace(/%%|%s|%b/g, spec => {
        if (spec === '%%') return '%';
        const value = args[next++] ?? '';
        if (spec === '%s') return value;
        return escapes(value);
      });
      output.push(chunk);
      size += chunk.length;
      // Bound the work before any exit. Past the limit the real stream is
      // unknown (a command may span the cut), so mark it incomplete: a shell
      // or eval reading it must be treated as running an unknown script.
      if (size > MAX_PRINTF_OUTPUT)
        return incomplete([output.join(''), rest()], 'size');
      if (next === before) break;
    } while (next < args.length);
    if (unmodelled) unknown = true;
    // printf writes nothing for operands that no conversion consumed.
    return unknown ? incomplete([output.join(''), rest()]) : [output.join('')];
  }
  return [];
}
