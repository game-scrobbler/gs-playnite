// Runs a guard hook so that it fails closed. One deadline covers reading
// stdin and deciding. The decision runs in a child process; when it throws,
// returns anything but an explicit null or a well-formed verdict, or has not
// answered by the deadline (a loop that never ends, or a Git call that hangs),
// the child and the processes it started are killed and the hook prints a denial instead, then exits at
// once. Each host lets a command through when its hook crashes or times out,
// so the runner must answer itself. What it cannot cover (node not starting
// at all) is handled per host: Claude Code blocks through
// `onFailure: "block"` in .claude/settings.json, and the Codex registration
// exits 2 (a block) when node fails. Cursor still fails open then: its
// failClosed option also blocks on empty output, which is how this hook says
// "no objection".
import { spawn } from 'node:child_process';

// Below every host's hook timeout (30 s in .claude/settings.json, 20 s in
// .cursor/hooks.json, Codex's 600 s default), with room for the Git calls the
// push checks make.
export const HOOK_DEADLINE_MS = 10_000;

// The child imports the guard module, decides on the payload from its stdin
// and prints {decision} (with undefined marked) or {error} as one JSON line.
const CHILD = `
const chunks = [];
process.stdin.on('data', chunk => chunks.push(chunk));
process.stdin.on('end', async () => {
  let out;
  try {
    const { module, exportName, flags } = JSON.parse(process.env.GS_GUARD_CHILD);
    const decision = await (await import(module))[exportName](
      Buffer.concat(chunks).toString('utf8'),
      flags
    );
    out = { undefined: decision === undefined, decision: decision ?? null };
  } catch (error) {
    out = { error: String(error?.stack ?? error) };
  }
  process.stdout.write(JSON.stringify(out));
});
`;

const isText = value => typeof value === 'string' && value.length > 0;

/**
 * Whether a decision is a verdict a host applies: Claude Code and Codex
 * `hookSpecificOutput` with an ask or deny and a reason, or Cursor's
 * `permission` with both messages.
 */
export function isVerdict(decision) {
  if (decision === null || typeof decision !== 'object') return false;
  const keys = Object.keys(decision);
  const hook = decision.hookSpecificOutput;
  if (keys.length === 1 && keys[0] === 'hookSpecificOutput')
    return (
      hook !== null &&
      typeof hook === 'object' &&
      hook.hookEventName === 'PreToolUse' &&
      ['ask', 'deny'].includes(hook.permissionDecision) &&
      isText(hook.permissionDecisionReason)
    );
  return (
    ['ask', 'deny'].includes(decision.permission) &&
    isText(decision.user_message) &&
    isText(decision.agent_message) &&
    keys.every(key =>
      ['permission', 'user_message', 'agent_message'].includes(key)
    )
  );
}

/**
 * Resolves to the hook's output object (or null to stay silent). Never
 * rejects: any failure resolves to `deny(message)`. The decision runs in a
 * child process, which a timeout kills even while it waits on Git (a worker
 * thread blocked in a synchronous child process holds its process open).
 */
export function decideFailClosed({
  module,
  exportName,
  raw,
  flags = {},
  deny,
  timeoutMs = HOOK_DEADLINE_MS,
}) {
  return new Promise(resolveDecision => {
    let settled = false;
    let closed = false;
    let child;
    const finish = decision => {
      if (settled) return;
      settled = true;
      clearTimeout(timer);
      // A decision that did not end with the process closing (a timeout, a
      // spawn error): stop everything it started. Normal replies come after
      // close and need no cleanup.
      if (child && !closed) {
        killTree(child);
        child.unref();
        child.stdout?.destroy();
      }
      resolveDecision(decision);
    };
    const fail = why => finish(deny(`the guard failed (${why})`));
    const timer = setTimeout(
      () => fail(`no decision within ${timeoutMs} ms`),
      Math.max(0, timeoutMs)
    );
    try {
      child = spawn(process.execPath, ['--input-type=commonjs', '-e', CHILD], {
        env: {
          ...process.env,
          GS_GUARD_CHILD: JSON.stringify({
            module: String(module),
            exportName,
            flags,
          }),
        },
        stdio: ['pipe', 'pipe', 'ignore'],
        windowsHide: true,
        // Its own process group on POSIX, so a timeout can kill the Git
        // processes it started along with it.
        detached: process.platform !== 'win32',
      });
    } catch (error) {
      fail(String(error?.message ?? error));
      return;
    }
    let out = '';
    child.stdout.setEncoding('utf8');
    child.stdout.on('data', chunk => (out += chunk));
    child.once('error', error => fail(String(error?.message ?? error)));
    child.once('close', (code, signal) => {
      closed = true;
      // A process that crashed or exited non-zero may have printed a
      // complete answer first; it does not count.
      if (code !== 0) {
        fail(
          `the decision process ${signal ? `was stopped by ${signal}` : `exited with code ${code}`}`
        );
        return;
      }
      let message;
      try {
        message = JSON.parse(out);
      } catch {
        fail('the decision process exited without an answer');
        return;
      }
      if (message?.error !== undefined)
        fail(String(message.error).split('\n')[0]);
      else if (message?.undefined) fail('it returned no decision');
      else if (message?.decision === null || isVerdict(message?.decision))
        finish(message.decision);
      else fail('it returned an unexpected value');
    });
    child.stdin.on('error', () => {}); // a child that died early
    child.stdin.end(raw);
  });
}

// Stops the decision process and every process it started (the Git
// lookups), which would otherwise run on to their own timeouts, without
// waiting on anything, so the denial still goes out on time.
// POSIX: the decision process leads its own process group; the group is
// signalled even when the leader has already exited, since a helper it
// started may still hold the group open.
// Windows: Node puts every process it spawns in a job object that kills the
// job's processes when its last handle closes, so terminating the decision
// process also ends the Git processes it started (and this process's own
// exit would end the decision process). No synchronous taskkill.
function killTree(child) {
  if (process.platform !== 'win32')
    try {
      process.kill(-child.pid, 'SIGKILL');
    } catch {
      // The group is already gone.
    }
  if (child.exitCode === null && child.signalCode === null)
    try {
      child.kill('SIGKILL');
    } catch {
      // Already gone.
    }
}

/** Reads stdin to its end, or rejects at the deadline. */
function readInput(stream, deadline) {
  return new Promise((resolveText, reject) => {
    const chunks = [];
    const timer = setTimeout(
      () => {
        stream.pause();
        reject(new Error('the hook input did not arrive in time'));
      },
      Math.max(0, deadline - performance.now())
    );
    stream.on('data', chunk => chunks.push(chunk));
    stream.once('end', () => {
      clearTimeout(timer);
      resolveText(Buffer.concat(chunks).toString('utf8'));
    });
    stream.once('error', error => {
      clearTimeout(timer);
      reject(error);
    });
  });
}

/**
 * Reads stdin, decides fail-closed, prints the decision and exits. One
 * deadline (`timeoutMs`) covers both the read and the decision.
 */
export async function runHook(options) {
  const { timeoutMs = HOOK_DEADLINE_MS, stdin = process.stdin } = options;
  // Monotonic: a system clock set back must not stretch the deadline.
  const deadline = performance.now() + timeoutMs;
  let decision;
  try {
    const raw = await readInput(stdin, deadline);
    decision = await decideFailClosed({
      ...options,
      raw,
      timeoutMs: deadline - performance.now(),
    });
  } catch (error) {
    decision = options.deny(
      `the guard failed (the hook input could not be read: ${error?.message ?? error})`
    );
  }
  const text = decision ? JSON.stringify(decision) : '';
  process.stdout.write(text, () => process.exit(0));
}
