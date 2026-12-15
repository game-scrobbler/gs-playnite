import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import {
  mkdirSync,
  mkdtempSync,
  rmSync,
  symlinkSync,
  writeFileSync,
} from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';

test('isMainModule is true when node starts the entry through a symlinked directory', () => {
  const root = mkdtempSync(join(tmpdir(), 'gs-is-main-'));
  try {
    const real = join(root, 'real');
    const link = join(root, 'link');
    mkdirSync(real);
    writeFileSync(
      join(real, 'entry.mjs'),
      `import { isMainModule } from ${JSON.stringify(
        new URL('./is-main.mjs', import.meta.url).href
      )};\nprocess.stdout.write(String(isMainModule(import.meta.url)));\n`
    );
    writeFileSync(
      join(real, 'importer.mjs'),
      "import './entry.mjs';\nprocess.stdout.write(' imported');\n"
    );
    // A junction needs no elevated rights on Windows.
    symlinkSync(real, link, process.platform === 'win32' ? 'junction' : 'dir');
    const run = file =>
      execFileSync(process.execPath, [file], { encoding: 'utf8' });
    assert.equal(run(join(real, 'entry.mjs')), 'true');
    assert.equal(run(join(link, 'entry.mjs')), 'true');
    // Importing stays inert, through the link too.
    assert.equal(run(join(link, 'importer.mjs')), 'false imported');
  } finally {
    rmSync(root, { recursive: true, force: true });
  }
});
