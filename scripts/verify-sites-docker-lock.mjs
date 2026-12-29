#!/usr/bin/env node
/**
 * Verifies that the sites Docker build can run `npm ci`.
 *
 * frontend-sites/Dockerfile installs from ONLY `package.json` + `package-lock.json` in the
 * `./frontend-sites` build context (not from the workspace root lock that CI `npm ci` uses).
 * The image never copies the repo-root `.npmrc` (`legacy-peer-deps=true`), so a stale peer
 * range in the standalone lockfile fails Deploy even when Sites CI (root workspace install) is green.
 *
 * This copies just those two files to a temp dir (the Docker context in miniature) and runs the
 * same full install the Dockerfile's `deps` stage runs. Lifecycle scripts are skipped
 * (`--ignore-scripts`): the check is about lock/package.json consistency, not postinstall steps.
 *
 * Usage:  node scripts/verify-sites-docker-lock.mjs [contextDir]   (default: frontend-sites)
 * Fix:    copy the two files to an empty dir, run `npm install --package-lock-only`,
 *         copy package-lock.json back. Do NOT copy the workspace root package-lock.json.
 */
import { spawnSync } from 'node:child_process';
import { copyFileSync, existsSync, mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';

const contextDir = resolve(process.argv[2] ?? 'frontend-sites');
const files = ['package.json', 'package-lock.json'];

for (const file of files) {
  if (!existsSync(join(contextDir, file))) {
    console.error(`verify-sites-docker-lock: missing ${join(contextDir, file)}`);
    process.exit(2);
  }
}

const work = mkdtempSync(join(tmpdir(), 'sites-docker-lock-'));
try {
  for (const file of files) copyFileSync(join(contextDir, file), join(work, file));

  console.log(`verify-sites-docker-lock: npm ci in an isolated copy of ${contextDir}`);
  // Constant command string through the shell: `npm` is npm.cmd on Windows, and this avoids the
  // args-with-shell deprecation warning (nothing here is user-controlled).
  const result = spawnSync('npm ci --ignore-scripts --no-audit --no-fund', {
    cwd: work,
    stdio: 'inherit',
    shell: true,
  });

  if (result.status !== 0) {
    console.error(
      '\nverify-sites-docker-lock: FAILED. frontend-sites/package-lock.json is out of sync with ' +
        'frontend-sites/package.json, so the sites Docker image (and Deploy) would fail at `npm ci`.\n' +
        'Fix: copy both files to an empty directory, run `npm install --package-lock-only` there, ' +
        'then copy package-lock.json back. Do not copy the workspace root package-lock.json.',
    );
    process.exit(result.status ?? 1);
  }
  console.log('verify-sites-docker-lock: OK');
} finally {
  rmSync(work, { recursive: true, force: true });
}
