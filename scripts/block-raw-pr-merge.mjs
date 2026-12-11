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
import { readFileSync } from 'node:fs';

import { evaluate, FORMS_TEXT } from './lib/command-allowlist.mjs';
import { isMainModule } from './lib/is-main.mjs';

const GUARD =
  'node scripts/merge-pr.mjs --pr <number> --expected-head <full-sha> --merge';

const MERGE_ROUTE = /\bpulls\/[^/\s]+\/merge\b/;
const MERGE_MUTATION =
  /\bmutation\b[\s\S]*\b(?:mergePullRequest|enablePullRequestAutoMerge)\b/;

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
  if (mcp) return mcp;
  // Claude Code's PowerShell tool (Windows) carries the same tool_input.command.
  if (tool !== 'Bash' && tool !== 'PowerShell') return null;
  const command = input?.tool_input?.command;
  if (command === undefined || command === null) return null;
  const result = evaluate(
    typeof command === 'string' ? command : JSON.stringify(command)
  );
  if (result.deny)
    return (
      'This command is refused because ' +
      result.deny +
      ', so it may merge a pull request without the guard. ' +
      FORMS_TEXT
    );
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
        '[merge guard] ' +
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
