/**
 * True when the module at `importMetaUrl` is the script node was started with.
 *
 * The guard scripts are both CLIs and libraries: the `node --test` suites
 * import their pure functions, so the CLI body must run only when invoked
 * directly, never on import.
 *
 * Windows compares case-insensitively: `process.argv[1]` keeps whatever drive
 * letter case the shell passed (`c:\` from Git Bash, `C:\` from cmd), while
 * `import.meta.url` is normalised.
 */

import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

export const isMainModule = importMetaUrl => {
  if (!process.argv[1]) return false;
  const invoked = resolve(process.argv[1]);
  const self = fileURLToPath(importMetaUrl);
  return process.platform === 'win32'
    ? invoked.toLowerCase() === self.toLowerCase()
    : invoked === self;
};
