// Runs a guard hook so that it fails closed. The decision runs in a worker
// thread; when it throws, returns something that is not a decision, or has
// not answered by the deadline (a loop that never ends cannot be stopped from
// its own thread), the hook prints a denial instead. A crashed or timed-out
// hook would otherwise let the command through: Claude Code, Codex and Cursor
// all treat a failing hook as no objection.
import { readFileSync } from 'node:fs';
import { Worker } from 'node:worker_threads';

// Below every host's hook timeout (Cursor's is 20 s in .cursor/hooks.json,
// Claude Code's default 60 s), with room for the Git calls the push checks make.
export const HOOK_DEADLINE_MS = 10_000;

const WORKER = `
const { parentPort, workerData } = require('node:worker_threads');
import(workerData.module)
  .then(module => module[workerData.exportName](workerData.raw, workerData.flags))
  .then(
    decision => parentPort.postMessage({ decision: decision ?? null }),
    error => parentPort.postMessage({ error: String(error?.stack ?? error) })
  );
`;

/**
 * Resolves to the hook's output object (or null to stay silent). Never
 * rejects: any failure resolves to `deny(message)`.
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
    let worker;
    const finish = decision => {
      if (settled) return;
      settled = true;
      clearTimeout(timer);
      worker?.terminate().catch(() => {});
      resolveDecision(decision);
    };
    const fail = why => finish(deny(`the guard failed (${why})`));
    const timer = setTimeout(
      () => fail(`no decision within ${timeoutMs} ms`),
      timeoutMs
    );
    try {
      worker = new Worker(WORKER, {
        eval: true,
        workerData: { module: String(module), exportName, raw, flags },
      });
    } catch (error) {
      fail(String(error?.message ?? error));
      return;
    }
    worker.once('message', message => {
      if (message?.error !== undefined)
        fail(String(message.error).split('\n')[0]);
      else if (message?.decision === null || isObject(message?.decision))
        finish(message.decision);
      else fail('it returned an unexpected value');
    });
    worker.once('error', error => fail(String(error?.message ?? error)));
    worker.once('exit', code => fail(`the worker exited with code ${code}`));
  });
}

const isObject = value =>
  value !== null && typeof value === 'object' && !Array.isArray(value);

/** Reads stdin, decides fail-closed and prints the decision. */
export async function runHook(options) {
  let raw;
  try {
    raw = readFileSync(0, 'utf8');
  } catch (error) {
    write(
      options.deny(
        `the guard failed (the hook input could not be read: ${error?.code ?? error})`
      )
    );
    return;
  }
  write(await decideFailClosed({ ...options, raw }));
}

function write(decision) {
  if (decision) process.stdout.write(JSON.stringify(decision));
}
