#!/usr/bin/env node

// Shared Claude Code and Codex PreToolUse hook (.claude/settings.json and
// .codex/hooks.json), also run as Cursor's beforeShellExecution and
// beforeMCPExecution hook with --cursor (.cursor/hooks.json), that enforces
// AGENTS.md "Working agreement" rule 2: an agent may push a WORK branch
// without asking, never `main` without a human's explicit go-ahead.
//
// Shell commands go through the strict allowlist in
// scripts/lib/command-allowlist.mjs, which does not interpret shell. A
// command that mentions git, gh, GitHub, GraphQL, merge, push, a shell, an
// interpreter or expansion syntax must be a list of literal commands in an
// allowlisted form; anything else is denied in every tool, with the allowed
// forms in the message. Cursor on Windows may run cmd.exe, so there the text
// must also pass as cmd.exe reads it.
//
// A literal push in the allowlisted form (`git push [-u] <remote>
// HEAD:refs/heads/<branch>` or `git push [-u] <remote> <branch>`) then gets
// the checks that do not depend on shell parsing: not main or master, the
// remote exists, and the checkout's configuration (push.followTags, a mirror
// remote, remote.<name>.push and push.default mappings, a local tag of the
// same name, submodule recursion) cannot widen or redirect it. When one of
// those fails:
//   Claude Code: permissionDecision "ask" (a human approves in the prompt).
//   Codex: permissionDecision "deny", because Codex parses "ask" but does not
//   support it (the tool call would go ahead).
//   Cursor: permission "ask".
// Sources: https://code.claude.com/docs/en/hooks and
// https://learn.chatgpt.com/docs/hooks (PreToolUse).
//
// A push chained after a git command that can change tags, branches or the
// checkout also needs intervention, since these checks read the checkout
// before anything runs. The CLI fails closed (scripts/lib/hook-runner.mjs):
// unreadable input, an exception or a timeout prints a denial.
//
// GitHub MCP file and ref writers get the same destination checks. In Cursor
// the hook also denies MCP merge tools, since Cursor has no merge hook.
import { execFileSync } from 'node:child_process';
import { isAbsolute, resolve } from 'node:path';

import { mcpMergeReason } from './block-raw-pr-merge.mjs';
import {
  evaluate,
  FORMS_TEXT,
  isProtectedBranch,
} from './lib/command-allowlist.mjs';
import { runHook } from './lib/hook-runner.mjs';
import { isMainModule } from './lib/is-main.mjs';

const SHELL_TOOLS = new Set(['Bash', 'PowerShell']);

class ParseError extends Error {}

/**
 * A Git boolean the way Git reads it: `true` for a valueless key, '' as false,
 * and integers as nonzero. Git parses integers with strtoimax base 0 (0x1f,
 * 017) and an optional k, m or g unit, so `0x0` and `0k` are false, and the
 * scaled value must fit a signed 32-bit int (2097151k is true, 2097152k and
 * 2147483648 are rejected). Leading whitespace is C isspace (ASCII only).
 * Returns undefined for a value Git rejects.
 */
export function gitBoolean(value) {
  if (value === undefined) return false;
  if (value === true || /^(true|yes|on)$/i.test(value)) return true;
  if (/^(false|no|off|)$/i.test(value)) return false;
  const integer =
    /^[ \t\n\v\f\r]*([+-]?)(?:0x([0-9a-f]+)|(0[0-7]*)|([1-9][0-9]*))([kmg]?)$/i.exec(
      value
    );
  if (!integer) return undefined;
  const [, sign, hex, octal, decimal, unit] = integer;
  const scale = { '': 1n, k: 1n << 10n, m: 1n << 20n, g: 1n << 30n };
  let number =
    (hex !== undefined
      ? BigInt('0x' + hex)
      : decimal !== undefined
        ? BigInt(decimal)
        : BigInt('0o' + (octal.slice(1) || '0'))) * scale[unit.toLowerCase()];
  if (sign === '-') number = -number;
  if (number > 2147483647n || number < -2147483648n) return undefined;
  return number !== 0n;
}

// Config keys compare section and variable names without case and the
// subsection (a remote name) exactly.
const remoteKey = (rawKey, variable) => {
  const match = /^remote\.(.+)\.([^.]+)$/i.exec(rawKey);
  return match && match[2].toLowerCase() === variable ? match[1] : null;
};

// Exactly HEAD or @: Git reads a differently cased `head` as a ref name (a
// local tag called head on a case-sensitive filesystem), so it is looked up.
const isHeadAlias = ref => ref === 'HEAD' || ref === '@';

// remote.<name>.mirror as Git reads it: the last value in config order
// (local overrides global), and any value Git would reject keeps the push
// from going through unasked.
function effectiveMirror(entries, remote) {
  let mirror = false;
  for (const [key, value] of entries) {
    if (remoteKey(key, 'mirror') !== remote) continue;
    const parsed = gitBoolean(value);
    if (parsed === undefined) return true;
    mirror = parsed;
  }
  return mirror;
}

// push.recurseSubmodules (or submodule.recurse=true when it is unset) makes
// Git push submodule commits to their own remotes as well. `check` and `no`
// only verify or skip; any other value can publish more than the one ref.
function recursionPushes(value) {
  if (value === undefined || value === null) return false;
  return !/^(?:check|no|false|off|0)$/i.test(String(value).trim());
}

/** The remote and the one refspec of an allowlisted push. */
function parsePush(args) {
  const positional = args.filter(arg => !arg.startsWith('-'));
  const noFollowTags = args.includes('--no-follow-tags');
  const [remote, spec] = positional;
  const colon = spec.indexOf(':');
  return {
    remote,
    src: colon < 0 ? spec : spec.slice(0, colon),
    dst: colon < 0 ? null : spec.slice(colon + 1),
    noFollowTags,
  };
}

/** Why this allowlisted push may not go through unasked, or null. */
function pushReason({ dir, args, afterRefChange }, deps) {
  const push = parsePush(args);
  if (isProtectedBranch(push.dst ?? push.src))
    return 'its destination is main or master';
  if (afterRefChange)
    return 'an earlier command in the same call can change tags, branches or the checkout, and the push checks read the checkout before anything runs (run the push as its own command)';
  if (!dir)
    return 'the working directory could not be determined, so the real target cannot be determined';
  let target;
  try {
    target = deps.pushTargetOf(dir, {
      remote: push.remote,
      sources: isHeadAlias(push.src) ? [] : [push.src],
    });
  } catch {
    target = null;
  }
  if (!target)
    return 'the checkout could not be read (not a repository, unreadable or invalid configuration)';
  if (Array.isArray(target.remotes) && !target.remotes.includes(push.remote))
    return `the remote ${push.remote} is not configured in this checkout`;
  if (target.followTags && !push.noFollowTags)
    return 'push.followTags adds tag pushes';
  if (target.remoteMirror)
    return 'the selected remote is configured to mirror refs';
  if (target.tagSources?.length)
    return 'the source ref resolves to a local tag';
  if (recursionPushes(target.recurseSubmodules))
    return 'push.recurseSubmodules or submodule.recurse lets Git push submodule commits to other remotes too';
  // Without `:dst`, Git maps a source through remote.<name>.push, and with
  // push.default=upstream (or tracking) through branch.<src>.merge, so
  // `git push origin feature` can update main.
  if (push.dst === null && target.remotePush)
    return 'a remote.<name>.push setting can map the source to another destination; name it explicitly (for example feature:refs/heads/feature)';
  if (
    push.dst === null &&
    /^(upstream|tracking)$/i.test(target.pushDefault ?? '')
  )
    return 'push.default=upstream maps the source to its upstream branch; name the destination explicitly (for example feature:refs/heads/feature)';
  return null;
}

/** The checkout's remotes, branch and the config that can widen a push. */
export function realPushTarget(dir, { remote, sources = [] } = {}) {
  // `git config` reads the file GIT_CONFIG names, but `git push` ignores that
  // variable, so drop it: the check must read the config the push will use.
  const env = { ...process.env };
  for (const key of Object.keys(env))
    if (key.toUpperCase() === 'GIT_CONFIG') delete env[key];
  const git = (...args) =>
    execFileSync('git', ['-C', dir, ...args], {
      env,
      encoding: 'utf8',
      stdio: ['ignore', 'pipe', 'ignore'],
      timeout: 5000,
      windowsHide: true,
    }).trim();
  const optional = (...args) => {
    try {
      return git(...args);
    } catch (error) {
      if (error.status === 1) return ''; // unset config/ref
      throw error; // a timeout or unreadable config is not proof of absence
    }
  };
  // Batch the reads instead of spawning Git once per config key and source.
  // Preserve the deadline and fail closed on timeouts or unreadable config.
  const branch = optional('symbolic-ref', '--short', '-q', 'HEAD');
  const remotes = git('remote').split('\n').filter(Boolean);
  const entries = optional(
    'config',
    '--null',
    '--get-regexp',
    '^(push[.](default|followtags|recursesubmodules)|submodule[.]recurse|remote[.].*[.](push|mirror))$'
  )
    .split('\0')
    .filter(Boolean)
    .map(entry => {
      const split = entry.indexOf('\n');
      return split < 0
        ? [entry, true]
        : [entry.slice(0, split), entry.slice(split + 1)];
    });
  const config = new Map(
    entries.map(([key, value]) => [key.toLowerCase(), value])
  );
  const get = key => config.get(key.toLowerCase());
  const bool = key => {
    const value = gitBoolean(get(key));
    if (value === undefined)
      throw new ParseError('invalid Git boolean configuration');
    return value;
  };
  const tags = sources.length
    ? new Set(
        git('for-each-ref', '--format=%(refname)', 'refs/tags').split('\n')
      )
    : new Set();
  // Git reads push.recurseSubmodules first and falls back to
  // submodule.recurse (true means on-demand).
  const recurse = get('push.recursesubmodules');
  return {
    branch,
    remotes,
    followTags: bool('push.followtags'),
    remoteMirror: effectiveMirror(entries, remote),
    // Git tries refs/<src> before refs/tags/<src>, so `tags/v1` is the tag.
    tagSources: sources.filter(
      src =>
        src.startsWith('refs/tags/') ||
        tags.has(`refs/tags/${src}`) ||
        tags.has(`refs/${src}`)
    ),
    pushDefault: get('push.default'),
    remotePush: entries.some(([key]) => remoteKey(key, 'push') === remote),
    recurseSubmodules:
      recurse !== undefined
        ? recurse
        : bool('submodule.recurse')
          ? 'on-demand'
          : undefined,
  };
}

// ---------------------------------------------------------------------------
// MCP writers

// File and ref writers from both the GitHub MCP server and connector. Object
// creation (create_commit/create_tree) and reads do not move a branch ref.
const MCP_WRITER =
  /^mcp__.*?(?:__|_)(push_files|create_or_update_file|create_file|update_file|delete_file|update_ref|delete_ref|delete_branch|create_branch)$/i;

function mcpWriteReason(tool, input) {
  const match = typeof tool === 'string' && MCP_WRITER.exec(tool);
  if (!match) return null;
  const action = match[1].toLowerCase();
  // Ref actions and GitHub's unique writers remain recognizable under generic
  // server names. Generic file actions need repository/branch arguments so
  // unrelated filesystem tools continue to pass.
  if (
    !/github/i.test(tool) &&
    ![
      'push_files',
      'create_or_update_file',
      'update_ref',
      'delete_ref',
      'delete_branch',
      'create_branch',
    ].includes(action) &&
    ![
      'branch',
      'branch_name',
      'repo',
      'repository',
      'repository_full_name',
      'repository_name',
    ].some(key => typeof input?.[key] === 'string')
  )
    return null;
  if (
    action === 'delete_ref' ||
    action === 'delete_branch' ||
    input?.force === true
  )
    return 'the MCP tool deletes or forcibly updates a remote ref';
  const ref =
    action === 'update_ref'
      ? (input?.ref ?? input?.branch_name)
      : (input?.branch ?? input?.branch_name);
  if (typeof ref !== 'string' || !ref || /[$`%*?[\]]/.test(ref))
    return 'the MCP write target is implicit or indeterminate';
  if (isProtectedBranch(ref))
    return 'the MCP write destination is main or master';
  if (
    (action === 'update_ref' &&
      input?.ref != null &&
      !/^(?:refs\/)?heads\/.+/.test(ref)) ||
    (ref.startsWith('refs/') && !ref.startsWith('refs/heads/'))
  )
    return 'the MCP write targets a tag or another non-branch ref';
  return null;
}

// ---------------------------------------------------------------------------
// Decisions

const RULE =
  'AGENTS.md "Working agreement" rule 2: an agent may push a plain, ' +
  "non-forced work branch without asking, never main without a human's " +
  'explicit go-ahead.';

function intervention(reason, codex) {
  const message = codex
    ? `[git push guard] ${RULE} Blocked because ${reason}. Codex hooks cannot ask for approval, so a human must run this push themselves (or the agent can push a plain work branch instead).`
    : `[git push guard] ${RULE} Needs approval because ${reason}.`;
  return {
    hookSpecificOutput: {
      hookEventName: 'PreToolUse',
      permissionDecision: codex ? 'deny' : 'ask',
      permissionDecisionReason: message,
    },
  };
}

function allowlistDenial(reason, cursor = false) {
  const message = `[git push guard] Blocked because ${reason}. ${FORMS_TEXT}`;
  if (cursor)
    return {
      permission: 'deny',
      user_message: message,
      agent_message: message,
    };
  return {
    hookSpecificOutput: {
      hookEventName: 'PreToolUse',
      permissionDecision: 'deny',
      permissionDecisionReason: message,
    },
  };
}

// Cursor's beforeShellExecution answer. Cursor documents `ask` for this hook
// (https://cursor.com/docs/agent/hooks). A silent run prints nothing: an
// `allow` could approve a command the user's own Cursor settings would have
// asked about.
function cursorIntervention(reason) {
  const message = `[git push guard] ${RULE} Needs approval because ${reason}.`;
  return { permission: 'ask', user_message: message, agent_message: message };
}

const cwdOf = input =>
  typeof input?.cwd === 'string' && input.cwd && isAbsolute(input.cwd)
    ? resolve(input.cwd)
    : null;

/** The allowlist verdict and push checks for one shell command. */
function shellVerdict(command, { cwd, cmd, powershell = false }, deps) {
  const result = evaluate(command, { cwd, cmd, powershell });
  if (result.deny) return { deny: result.deny };
  const seen = new Set();
  for (const push of result.pushes ?? []) {
    const key = JSON.stringify(push);
    if (seen.has(key)) continue;
    seen.add(key);
    const reason = pushReason(push, deps);
    if (reason) return { ask: reason };
  }
  return null;
}

/**
 * Decision for one PreToolUse payload: a hook output object, or null to stay
 * silent. `options.codex` selects deny (Codex) over ask (Claude Code);
 * `options.pushTargetOf(dir, {remote, sources})` reads the checkout and is
 * injected in tests.
 */
export function decide(input, options = {}) {
  const codex = options.codex ?? input?.turn_id !== undefined;
  const deps = { pushTargetOf: options.pushTargetOf ?? realPushTarget };
  const tool = input?.tool_name;
  const mcpReason = mcpWriteReason(tool, input?.tool_input);
  if (mcpReason) return intervention(mcpReason, codex);
  if (!SHELL_TOOLS.has(tool)) return null;
  // A missing or null command is malformed shell input, refused like any
  // other command that is not text.
  const command = input?.tool_input?.command;
  if (typeof command !== 'string')
    return allowlistDenial('the command is not text');
  const verdict = shellVerdict(
    command,
    { cwd: cwdOf(input), cmd: false, powershell: tool === 'PowerShell' },
    deps
  );
  if (!verdict) return null;
  if (verdict.deny) return allowlistDenial(verdict.deny);
  return intervention(verdict.ask, codex);
}

// Cursor's beforeMCPExecution does not apply an `ask` answer, only `deny`
// (Cursor team reply, November 2026, at
// https://forum.cursor.com/t/beforemcpexecution-hook-does-not-respect-ask-permission/179026),
// so an `ask` would let the write run unprompted. Deny instead.
function cursorMcpDenial(reason) {
  const message = `[git push guard] ${RULE} Blocked because ${reason}. Cursor does not enforce approval prompts for MCP calls, so a human must make this write themselves (or the agent can write to a plain work branch instead).`;
  return { permission: 'deny', user_message: message, agent_message: message };
}

/** Cursor's beforeMCPExecution: GitHub writer and merge checks. */
function decideCursorMcp(input) {
  const server = String(input.mcp_server_name ?? '');
  const tool = String(input.tool_name ?? '');
  let args = input.tool_input;
  if (typeof args === 'string') {
    try {
      args = JSON.parse(args);
    } catch {
      args = {}; // a writer with unreadable arguments has an unknown target
    }
  }
  if (args === null || typeof args !== 'object') args = {};
  const name = `mcp__${server}__${tool}`;
  const merge = mcpMergeReason(name, args);
  if (merge)
    return cursorMcpDenial(
      `${merge} Merge with \`node scripts/merge-pr.mjs --pr <number> --expected-head <full-sha> --merge\``
    );
  const reason = mcpWriteReason(name, args);
  return reason ? cursorMcpDenial(reason) : null;
}

/**
 * Decision for one Cursor payload: beforeShellExecution (`command`, `cwd`) or
 * beforeMCPExecution (`tool_name`, `tool_input`, `mcp_server_name`). Returns a
 * hook response, or null to print nothing. Cursor does not say which shell
 * runs a command; on Windows the text must also pass as cmd.exe reads it.
 */
export function decideCursor(input, options = {}) {
  if (
    input?.hook_event_name === 'beforeMCPExecution' ||
    input?.tool_name !== undefined
  )
    return decideCursorMcp(input);
  const deps = { pushTargetOf: options.pushTargetOf ?? realPushTarget };
  const platform = options.platform ?? process.platform;
  const command = input?.command;
  if (command === undefined || command === null) return null;
  if (typeof command !== 'string')
    return allowlistDenial('the command is not text', true);
  const verdict = shellVerdict(
    command,
    { cwd: cwdOf(input), cmd: platform === 'win32' },
    deps
  );
  if (!verdict) return null;
  if (verdict.deny) return allowlistDenial(verdict.deny, true);
  return cursorIntervention(verdict.ask);
}

/**
 * Decision for one raw hook payload (the text on stdin). Throws when the
 * payload is not a JSON object; the CLI turns any throw into a denial.
 */
export function decideHookInput(raw, { codex = false, cursor = false } = {}) {
  const input = JSON.parse(raw);
  if (input === null || typeof input !== 'object' || Array.isArray(input))
    throw new Error('the hook input is not a JSON object');
  if (cursor) return decideCursor(input);
  return decide(input, { codex: codex || input.turn_id !== undefined });
}

/** The denial printed when the guard itself fails, in the host's shape. */
export const failureDenial = (reason, { cursor = false } = {}) =>
  allowlistDenial(reason, cursor);

if (isMainModule(import.meta.url)) {
  const flags = {
    codex: process.argv.includes('--codex'),
    cursor: process.argv.includes('--cursor'),
  };
  await runHook({
    module: import.meta.url,
    exportName: 'decideHookInput',
    flags,
    deny: reason => failureDenial(reason, flags),
  });
}
