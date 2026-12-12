#!/usr/bin/env node

// Shared Claude Code and Codex PreToolUse hook (.claude/settings.json and
// .codex/hooks.json). Agents must merge through scripts/merge-pr.mjs, which
// refuses red CI and unresolved review threads. A raw `gh pr merge`, a merge
// API call or a GitHub MCP merge tool skips both checks, so this hook denies
// them and names the guarded command. gs-playnite's main has no branch
// protection, so this and the push guard are the only merge controls for
// agents. Ported from game-scrobbler/gs-mono.
//
// Shell commands go through the strict allowlist in
// scripts/lib/command-allowlist.mjs, which does not interpret shell: a command
// that mentions git, gh, GitHub, GraphQL, merge, push, a shell, an interpreter
// or expansion syntax must be a list of literal commands in an allowlisted
// form, and no allowlisted form merges a pull request (`gh pr merge`, a
// non-GET `gh api` call to pulls/<n>/merge and GraphQL mutations are not on
// the list). Everything else is denied.

import { evaluate, FORMS_TEXT } from './lib/command-allowlist.mjs';
import { runHook } from './lib/hook-runner.mjs';
import { isMainModule } from './lib/is-main.mjs';

const GUARD =
  'node scripts/merge-pr.mjs --pr <number> --expected-head <full-sha> --merge';

const MERGE_ROUTE = /\bpulls\/[^/\s]+\/merge\b/;
// Any mention of a merge mutation's name, wherever it sits in the text:
// in a comment, a string or a field. GraphQL names cannot be escaped, so a
// merge always spells the name out, and reading comments and (block)
// strings exactly is not needed to catch it. A read that only mentions the
// name is refused too.
const MERGE_MUTATION = /mergePullRequest|enablePullRequestAutoMerge/i;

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

/** Why an MCP call merges a pull request without the guard, or null. */
export function mcpMergeReason(tool, input) {
  if (typeof tool !== 'string') return null;
  if (MCP_MERGE.test(tool))
    return 'MCP tool ' + tool + ' merges a pull request without the guard.';
  if (
    /^mcp__.*(?:__|_)(?:graphql|api|http_request)(?:_|$)/i.test(tool) &&
    containsMergeRequest(input)
  )
    return 'This MCP API request merges a pull request without the guard.';
  return null;
}

export function rawMergeReason(input) {
  const tool = input?.tool_name ?? '';
  const mcp = mcpMergeReason(tool, input?.tool_input);
  if (mcp) return { reason: mcp, merge: true };
  // Claude Code's PowerShell tool (Windows) carries the same tool_input.command.
  if (tool !== 'Bash' && tool !== 'PowerShell') return null;
  // A missing or null command is malformed shell input: evaluate refuses
  // anything that is not text.
  const command = input?.tool_input?.command;
  // A non-text command reaches evaluate as it is, which refuses it.
  const text =
    typeof command === 'string' ? command : String(JSON.stringify(command));
  const result = evaluate(command, { powershell: tool === 'PowerShell' });
  if (!result.deny) return null;
  return {
    reason:
      'This command is refused because ' + result.deny + '. ' + FORMS_TEXT,
    merge: looksLikeMerge(text),
  };
}

// Whether a refused command is a merge attempt (quotes, escapes and carets
// removed): gh with merge (`gh pr merge`, also wrapped or quoted), the REST
// merge route, a merge mutation name or auto-merge. Only then does the
// denial point at the merge guard; `git log --grep=merge | head` gets the
// syntax reason and the allowed forms alone.
function looksLikeMerge(text) {
  const plain = text.replace(
    /['"\x60^\\\u2018\u2019\u201a\u201b\u201c\u201d\u201e]/g,
    ''
  );
  return (
    /(?<![A-Za-z0-9])gh(?![A-Za-z0-9])[\s\S]*merge/i.test(plain) ||
    MERGE_ROUTE.test(plain) ||
    MERGE_MUTATION.test(plain) ||
    /auto-?merge/i.test(plain)
  );
}

export function decide(input) {
  const found = rawMergeReason(input);
  if (!found) return null;
  if (!found.merge) return failureDenial(found.reason);
  return {
    hookSpecificOutput: {
      hookEventName: 'PreToolUse',
      permissionDecision: 'deny',
      permissionDecisionReason:
        '[merge guard] ' +
        found.reason +
        ' Merge with `' +
        GUARD +
        '`. It refuses failing or pending CI and unresolved review threads' +
        ' (bots included); resolve each thread on GitHub first. See AGENTS.md' +
        ' "Merging a pull request".',
    },
  };
}

/**
 * Decision for one raw hook payload (the text on stdin). Throws when the
 * payload is not a JSON object; the CLI turns any throw into a denial.
 */
export function decideHookInput(raw) {
  const input = JSON.parse(raw);
  if (input === null || typeof input !== 'object' || Array.isArray(input))
    throw new Error('the hook input is not a JSON object');
  return decide(input);
}

/** The denial printed when the guard itself fails. */
export const failureDenial = reason => ({
  hookSpecificOutput: {
    hookEventName: 'PreToolUse',
    permissionDecision: 'deny',
    permissionDecisionReason: `[merge guard] ${reason}`,
  },
});

if (isMainModule(import.meta.url))
  await runHook({
    module: import.meta.url,
    exportName: 'decideHookInput',
    deny: reason => failureDenial(`Blocked because ${reason}. ${FORMS_TEXT}`),
  });
