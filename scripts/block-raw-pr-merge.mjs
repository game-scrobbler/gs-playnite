#!/usr/bin/env node

// Shared Claude Code and Codex PreToolUse hook (.claude/settings.json and
// .codex/hooks.json). Agents must merge
// through scripts/merge-pr.mjs, which refuses red CI and unresolved review
// threads. A raw `gh pr merge`, a merge API call or a GitHub MCP merge tool
// skips both checks, so this hook denies them and names the guarded command.
// gs-playnite's main has no branch protection, so this hook and the guard
// are the only merge controls for agents. Ported from game-scrobbler/gs-mono.
//
// The hook fails closed first (scripts/lib/fail-closed.mjs): `gh pr <action>`,
// `gh api` and GitHub HTTP requests must have literal arguments, and a
// command that mentions a merge must not hide one behind eval, source, a
// shell reading generated input, an interpreter's inline code, an alias or a
// function. Only literal, understood commands reach the detailed check below.
import { readFileSync } from 'node:fs';

import { failClosed, GH_COMMANDS } from './lib/fail-closed.mjs';
import { isMainModule } from './lib/is-main.mjs';
import {
  expressionInput,
  literalPipelineOutput,
  powerShellEscapes,
  powerShellBlockCommentEnd,
  powerShellLiteral,
  readPowerShellHereString,
  stripPowerShellBlockComments,
} from './lib/literal-pipeline.mjs';
import { unwrapPowerShellAssignments } from './lib/powershell-input.mjs';
import { shellInput, shellReadsStdin } from './lib/shell-input.mjs';

const GUARD =
  'node scripts/merge-pr.mjs --pr <number> --expected-head <full-sha> --merge';

// Tokenize commands and executable substitutions while preserving literal text.
// This is a workflow check, not a shell interpreter or a security sandbox.
function shellCommands(source, literal = false, depth = 0, powershell = false) {
  if (powershell && !literal) source = stripPowerShellBlockComments(source);
  const commands = [];
  let index = 0;
  function parse(stop = '', literalMode = false, nesting = depth) {
    if (nesting > MAX_SHELL_DEPTH) throw new Error('Shell nesting limit');
    let words = [];
    let word = '';
    // An empty quoted word ('' or "") is still an argument.
    let started = false;
    let quote = '';
    let escaped = false;
    let commandStart = index;
    let lineCommandIndex = commands.length;
    const heredocs = [];
    const endWord = () => {
      if (word || started) words.push(word);
      word = '';
      started = false;
    };
    const endCommand = (end = index) => {
      endWord();
      const ended = words;
      if (powershell)
        ended.literal = powerShellLiteral(source.slice(commandStart, end));
      if (words.length) commands.push(words);
      words = [];
      commandStart = index;
      return ended;
    };
    while (index < source.length) {
      const char = source[index++];
      if (escaped) {
        if (powershell && char === '\r' && source[index] === '\n') index++;
        else if (char !== '\n') word += char;
        escaped = false;
      } else if (
        char === (powershell ? '`' : '\\') &&
        quote !== "'" &&
        (powershell || quote !== '"' || /[$`"\\\n]/.test(source[index] ?? ''))
      ) {
        escaped = true;
      } else if (stop && char === stop && (!quote || stop === '`')) {
        endCommand(index - 1);
        return;
      } else if (
        !quote &&
        !powershell &&
        !literalMode &&
        char === '$' &&
        source[index] === "'"
      ) {
        index++;
        quote = 'ansi';
        started = true;
      } else if (
        quote !== "'" &&
        quote !== 'ansi' &&
        char === '$' &&
        source[index] === '('
      ) {
        index++;
        parse(')', false, nesting + 1);
        word += '$()';
      } else if (
        powershell &&
        quote !== "'" &&
        char === '$' &&
        source[index] === '{'
      ) {
        // A braced variable is part of this word, not an executable block.
        const start = index - 1;
        index++;
        let closed = false;
        while (index < source.length) {
          const char = source[index++];
          if (char === '`' && index < source.length) index++;
          else if (char === '}') {
            closed = true;
            break;
          }
        }
        if (!closed) throw new Error('Unterminated PowerShell variable');
        word += source.slice(start, index);
      } else if (
        !powershell &&
        quote !== "'" &&
        quote !== 'ansi' &&
        char === '`'
      ) {
        parse('`', false, nesting + 1);
        word += '`substitution`';
      } else if (
        powershell &&
        !quote &&
        !literalMode &&
        !word &&
        char === '<' &&
        source[index] === '#'
      ) {
        index = powerShellBlockCommentEnd(source, index - 1);
      } else if (literalMode) {
        word += char;
      } else if (quote) {
        if (
          powershell &&
          quote === "'" &&
          char === "'" &&
          source[index] === "'"
        ) {
          word += "'";
          index++;
        } else if (char === (quote === 'ansi' ? "'" : quote)) quote = '';
        else word += char;
      } else if (
        powershell &&
        char === '@' &&
        readPowerShellHereString(source, index - 1)
      ) {
        const here = readPowerShellHereString(source, index - 1);
        if (here.expandable)
          commands.push(...shellCommands(here.body, true, nesting + 1, true));
        word += here.expandable ? powerShellEscapes(here.body) : here.body;
        index = here.end;
      } else if (char === '#' && !word && !started) {
        // `''#` is the argument #, not a comment.
        while (index < source.length && source[index] !== '\n') index++;
      } else if (char === '"' || char === "'") {
        quote = char;
        started = true;
      } else if (char === '<' && source.slice(index, index + 2) === '<<') {
        endWord();
        words.push('<<<');
        index += 2;
      } else if (char === '<' && source[index] === '<') {
        const match =
          /^<<(-?)[\t ]*(?:(['"])([^'"\n]+)\2|([a-zA-Z_][\w-]*))/.exec(
            source.slice(index - 1)
          );
        if (match) {
          heredocs.push({
            delimiter: match[3] ?? match[4],
            quoted: Boolean(match[2]),
            tabs: match[1] === '-',
            // The command that owns the document, and where: a later stdin
            // redirect on it (`bash -s <<EOF </dev/null`) replaces it.
            owner: words,
            at: words.length + (word || started ? 1 : 0),
          });
          index += match[0].length - 1;
          endWord();
        } else word += char;
      } else if (char === '(') {
        if (powershell) {
          // PowerShell groups argument expressions here rather than starting
          // a POSIX subshell. Retain the value on the surrounding command.
          const start = index - 1;
          parse(')', false, nesting + 1);
          word += source.slice(start, index);
        } else {
          endCommand();
          parse(')', false, nesting + 1);
        }
      } else if (powershell && char === '{') {
        // Inspect commands inside the block without detaching the outer
        // command's arguments (notably a hashtable body followed by a URL).
        const start = index - 1;
        endWord();
        parse('}', false, nesting + 1);
        words.push(source.slice(start, index));
      } else if (';&|)\n'.includes(char)) {
        const ended = endCommand(index - 1);
        if (char === '|' && source[index] === '|') {
          index++;
          commandStart = index;
        } else if (char === '|' && ended.length) ended.piped = true;
        if (char === '\n') {
          // Keep here-doc text out of the surrounding shell's quote state.
          // Print and search commands only mention a shell name (grep bash).
          // The program after its wrappers reads the heredoc as code: an
          // operand named bash (`tee bash`) is a file, `bash -n` only
          // checks syntax and `bash -c 'echo ok'` does not read stdin.
          // A stdin redirect (`<file`, `0<file`, `<&3` or a here-string)
          // replaces the document or the pipe as that command's input.
          const STDIN_REDIRECT = /^0?</;
          const readsAsCode = command => {
            // Redirections are not operands (`bash </dev/null <<EOF`).
            const operands = [];
            for (let at = 0; at < command.length; at++) {
              if (/^\d*[<>]+[&|]?$/.test(command[at])) at++;
              else if (!/^\d*[<>]/.test(command[at]))
                operands.push(command[at]);
            }
            const words = unwrapCommand(operands, powershell);
            const name = basename(words[0] ?? '');
            return (
              name === 'source' ||
              name === '.' ||
              (SHELLS.has(name) && shellReadsStdin(words, name))
            );
          };
          const line = commands.slice(lineCommandIndex);
          for (const doc of heredocs.splice(0)) {
            const replaced = doc.owner
              .slice(doc.at)
              .some(word => STDIN_REDIRECT.test(word));
            const runsShell =
              !replaced &&
              line.some(command =>
                command === doc.owner
                  ? readsAsCode(command)
                  : !command.some(word => STDIN_REDIRECT.test(word)) &&
                    readsAsCode(command)
              );
            const start = index;
            let lineStart = index;
            while (lineStart < source.length) {
              const newline = source.indexOf('\n', lineStart);
              const end = newline < 0 ? source.length : newline;
              const line = source.slice(lineStart, end);
              if (
                (doc.tabs ? line.replace(/^\t+/, '') : line) === doc.delimiter
              ) {
                if (runsShell || !doc.quoted)
                  commands.push(
                    ...shellCommands(
                      source.slice(start, lineStart),
                      !runsShell,
                      nesting + 1,
                      powershell
                    )
                  );
                index = newline < 0 ? end : end + 1;
                break;
              }
              lineStart = end + 1;
            }
          }
          lineCommandIndex = commands.length;
        }
      } else if (/\s/.test(char)) endWord();
      else word += char;
    }
    endCommand();
  }
  parse('', literal);
  return commands;
}

const MERGE_ROUTE = /\bpulls\/[^/\s]+\/merge\b/;
const MERGE_MUTATION =
  /\bmutation\b[\s\S]*\b(?:mergePullRequest|enablePullRequestAutoMerge)\b/;
const WRAPPERS = new Set([
  'command',
  'builtin',
  'exec',
  'sudo',
  'env',
  'nohup',
  'time',
  'nice',
  'timeout',
  'xargs',
  'stdbuf',
  'setsid',
  'do',
  'then',
  'else',
  'if',
  '!',
  'while',
  'until',
]);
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
const READ_ONLY_MENTIONS = new Set([
  'rg',
  'grep',
  'cat',
  'echo',
  'printf',
  'write-output',
]);
const MAX_SHELL_DEPTH = 10;
const basename = value =>
  value
    .split(/[\\/]/)
    .at(-1)
    ?.toLowerCase()
    .replace(/\.(?:exe|cmd|bat)$/, '');
// Options belong to their wrapper: sudo -n is boolean, nice -n takes a value.
const WRAPPER_VALUE_OPTIONS = {
  sudo: new Set([
    '-u',
    '--user',
    '-g',
    '--group',
    '-a',
    '--auth-type',
    '-C',
    '--close-from',
    '-D',
    '--chdir',
    '-R',
    '--chroot',
    '-T',
    '--command-timeout',
    '-p',
    '--prompt',
    '-r',
    '--role',
    '-t',
    '--type',
    '-U',
    '--other-user',
    '-h',
    '--host',
  ]),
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

function unwrapCommand(command, powershell = false) {
  const words = powershell
    ? unwrapPowerShellAssignments(command).words
    : [...command];
  while (
    words.length &&
    (/^[a-z_]\w*=/i.test(words[0]) || WRAPPERS.has(basename(words[0])))
  ) {
    const wrapper = basename(words.shift());
    while (words[0]?.startsWith('-')) {
      const option = words.shift();
      if (option === '--') break;
      if (WRAPPER_VALUE_OPTIONS[wrapper]?.has(option)) words.shift();
    }
    if (wrapper === 'timeout') words.shift();
  }
  return words;
}

function isRawShellMerge(source, depth = 0, powershell = false) {
  if (depth > MAX_SHELL_DEPTH) return true;
  let commands;
  try {
    commands = shellCommands(source, false, depth, powershell);
  } catch {
    return true;
  }
  let output = [];
  return commands.some((command, commandIndex) => {
    const words = unwrapCommand(command, powershell);
    const name = basename(words[0] ?? '');
    const stdin = commands[commandIndex - 1]?.piped ? output : [];
    const hereString = words.indexOf('<<<');
    output = command.piped
      ? literalPipelineOutput(
          hereString < 0 ? words : words.slice(0, hereString),
          powershell || name === 'write-output',
          stdin,
          command.literal ?? null,
          hereString < 0 ? undefined : words.slice(hereString + 1).join(' ')
        )
      : [];
    if (SHELLS.has(name)) {
      const childPowerShell = name === 'pwsh' || name === 'powershell';
      const input = shellInput(
        hereString < 0 ? words : words.slice(0, hereString),
        name
      );
      if (
        input.script !== null &&
        isRawShellMerge(input.script, depth + 1, childPowerShell)
      )
        return true;
      if (
        input.stdin &&
        hereString >= 0 &&
        isRawShellMerge(
          words.slice(hereString + 1).join(' '),
          depth + 1,
          childPowerShell
        )
      )
        return true;
      // A truncated or unmodelled literal stream could hide a merge.
      if (input.stdin && hereString < 0 && stdin.incomplete) {
        unresolvedStream = true;
        return true;
      }
      // A here-string replaces the pipe as the shell's input.
      if (
        input.stdin &&
        hereString < 0 &&
        stdin.some(script =>
          isRawShellMerge(script, depth + 1, childPowerShell)
        )
      )
        return true;
    }
    if (['eval', 'invoke-expression', 'iex'].includes(name)) {
      const scripts = expressionInput(words, powershell, stdin);
      if (scripts === stdin && stdin.incomplete) {
        unresolvedStream = true;
        return true;
      }
      return scripts.some(script =>
        isRawShellMerge(script, depth + 1, powershell)
      );
    }
    let readOnlyApi = false;
    if (name === 'gh') {
      const subcommand = ghSubcommand(words);
      // An unrecognized first operand may be an unknown option's value: keep
      // the conservative search for `pr` anywhere then.
      const pr =
        subcommand < 0 || !GH_COMMANDS.has(words[subcommand])
          ? words.indexOf('pr')
          : words[subcommand] === 'pr'
            ? subcommand
            : -1;
      if (pr >= 0) {
        const args = words.slice(pr + 1);
        while (args[0]?.startsWith('-')) {
          const option = args.shift();
          if (GH_VALUE_OPTIONS.has(option)) args.shift();
        }
        if (args[0] === 'merge') return true;
      }
      readOnlyApi =
        subcommand >= 0 &&
        words[subcommand] === 'api' &&
        ghApiIsGet(words.slice(subcommand + 1));
    }
    // Match the operation, independent of HTTP client and PR-number variables.
    // Text-search/print commands and git messages are allowed to mention APIs.
    if (
      READ_ONLY_MENTIONS.has(name) ||
      (name === 'git' && ['grep', 'commit'].includes(words[1]))
    )
      return false;
    const args = words.slice(1).join(' ');
    return (
      (!readOnlyApi && MERGE_ROUTE.test(args)) || MERGE_MUTATION.test(args)
    );
  });
}

// Top-level gh commands come from the fail-closed module (gh help
// reference). Anything else falls back to the conservative search.
const GH_VALUE_OPTIONS = new Set(['-R', '--repo', '--hostname']);

function ghSubcommand(words) {
  for (let index = 1; index < words.length; index++) {
    if (GH_VALUE_OPTIONS.has(words[index])) index++;
    else if (!words[index].startsWith('-')) return index;
  }
  return -1;
}

// gh api sends GET unless --method says otherwise or a body parameter
// (-f/-F/--field/--raw-field/--input) switches the default to POST. Options
// are parsed the way gh parses them: a value-taking option consumes its
// operand (so `--template '-XGET'` is a template, not a method) and short
// flags may be grouped (`-iX PUT`, `-iXPUT`). An option the hook does not
// know, or one missing its operand, leaves the request unknown: not a GET.
const GH_API_LONG_VALUE = new Set([
  'method',
  'field',
  'raw-field',
  'header',
  'input',
  'jq',
  'template',
  'cache',
  'hostname',
  'preview',
]);
const GH_API_LONG_FLAG = new Set([
  'include',
  'paginate',
  'silent',
  'slurp',
  'verbose',
  'help',
]);
const GH_API_SHORT_VALUE = new Set(['X', 'F', 'f', 'H', 'q', 't', 'p']);
const GH_API_SHORT_FLAG = new Set(['i', 'h']);

function ghApiIsGet(args) {
  let method = null;
  let body = false;
  const take = (name, value) => {
    if (name === 'X' || name === 'method') method = value;
    else if (/^(?:F|f|field|raw-field|input)$/.test(name)) body = true;
  };
  for (let index = 0; index < args.length; index++) {
    const arg = args[index];
    // An expansion at the start of an argument may turn it into an option
    // (-X PUT). The fail-closed pass has already refused expansions that can
    // split into several arguments, so a quoted route such as
    // "repos/o/r/pulls/$pr/merge" stays one operand here.
    if (/^[-$`]/.test(arg) && /[$`]/.test(arg)) return false;
    if (arg === '--') break;
    const long = /^--([^=]+)(?:=([\s\S]*))?$/.exec(arg);
    if (long) {
      const [, name, inline] = long;
      if (GH_API_LONG_VALUE.has(name)) {
        if (inline === undefined && index + 1 >= args.length) return false;
        take(name, inline ?? args[++index]);
      } else if (!GH_API_LONG_FLAG.has(name)) return false;
      continue;
    }
    if (!/^-[^-]/.test(arg)) continue;
    for (let at = 1; at < arg.length; at++) {
      const name = arg[at];
      if (GH_API_SHORT_FLAG.has(name)) continue;
      if (!GH_API_SHORT_VALUE.has(name)) return false;
      const rest = arg.slice(at + 1);
      if (rest === '' && index + 1 >= args.length) return false;
      take(name, rest === '' ? args[++index] : rest);
      break;
    }
  }
  return method === null ? !body : /^get$/i.test(method);
}

// ChatGPT's GitHub connector exposes both merge_pull_request and
// enable_auto_merge. Scheduling a later merge bypasses the guard too.
const MCP_MERGE =
  /^mcp__.*(?:merge_?pull_?request|enable_?(?:pull_?request_?)?auto_?merge)/i;

// A request object whose method is explicitly GET only reads the merge route
// (merge status); a missing or other method stays a possible merge.
function containsMergeRequest(value, readOnly = false) {
  if (typeof value === 'string') {
    // Generic HTTP tools may accept a JSON-encoded request body too.
    if (/^\s*[[{]/.test(value)) {
      try {
        return containsMergeRequest(JSON.parse(value), readOnly);
      } catch {
        // Not JSON: check the text itself.
      }
    }
    return (!readOnly && MERGE_ROUTE.test(value)) || MERGE_MUTATION.test(value);
  }
  if (value === null || typeof value !== 'object') return false;
  const methods = Array.isArray(value)
    ? []
    : Object.entries(value).filter(([key]) => /^method$/i.test(key));
  // Only a string method can be GET; any other value stays unknown (and is
  // never coerced, which can throw for objects such as {toString: null}).
  const childReadOnly = methods.length
    ? methods.every(
        ([, method]) =>
          typeof method === 'string' && /^get$/i.test(method.trim())
      )
    : readOnly;
  return Object.values(value).some(child =>
    containsMergeRequest(child, childReadOnly)
  );
}

// Set when isRawShellMerge refuses a stream it could not model, so the
// message does not claim a confirmed merge.
let unresolvedStream = false;

export function rawMergeReason(input) {
  const tool = input?.tool_name ?? '';
  if (MCP_MERGE.test(tool))
    return 'MCP tool ' + tool + ' merges a pull request without the guard.';
  if (/^mcp__.*(?:__|_)(?:graphql|api|http_request)(?:_|$)/i.test(tool)) {
    if (containsMergeRequest(input?.tool_input))
      return 'This MCP API request merges a pull request without the guard.';
  }
  // Claude Code's PowerShell tool (Windows) carries the same tool_input.command.
  if (tool !== 'Bash' && tool !== 'PowerShell') return null;
  const command = String(input?.tool_input?.command ?? '');
  const strict = failClosed(command, {
    guard: 'merge',
    dialect: tool === 'PowerShell' ? 'powershell' : 'posix',
  });
  if (strict.reason)
    return (
      'This command cannot be resolved to literal arguments (' +
      strict.reason +
      '), so it may merge a pull request without the guard. Run the merge as' +
      ' a literal command.'
    );
  unresolvedStream = false;
  if (isRawShellMerge(command, 0, tool === 'PowerShell'))
    return unresolvedStream
      ? 'The guard could not inspect the shell input (a literal pipeline' +
          ' uses a printf option, conversion or escape it does not model, or' +
          ' is too large), so it may merge a pull request without the guard.' +
          ' Run the merge as a literal command.'
      : 'This command merges a pull request without the guard.';
  return null;
}

export function decide(input) {
  const reason = rawMergeReason(input);
  if (!reason) return null;
  return {
    hookSpecificOutput: {
      hookEventName: 'PreToolUse',
      permissionDecision: 'deny',
      permissionDecisionReason:
        reason +
        ' Merge with `' +
        GUARD +
        '`. It refuses failing or pending CI and unresolved review threads' +
        ' (bots included); resolve each thread on GitHub first. See AGENTS.md' +
        ' "Merging a pull request".',
    },
  };
}

if (isMainModule(import.meta.url)) {
  let input;
  try {
    input = JSON.parse(readFileSync(0, 'utf8'));
  } catch {
    // Unreadable hook input: allow, so a hook bug never blocks every command.
    process.exit(0);
  }
  const decision = decide(input);
  if (decision) process.stdout.write(JSON.stringify(decision));
}
