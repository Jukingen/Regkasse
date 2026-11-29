#!/usr/bin/env node
/**
 * Verifies that the admin Docker build can run `npm ci --omit=dev`.
 *
 * frontend-admin/Dockerfile installs from ONLY `package.json` + `package-lock.json` in the
 * `./frontend-admin` build context (not from the workspace root lock that CI `npm ci` uses).
 * Dependabot intentionally does not update that standalone lock, so it can drift from
 * package.json and break the image (and the Deploy workflow) without any other CI job noticing.
 *
 * This copies just those two files to a temp dir (the Docker context in miniature) and runs the
 * same install the Dockerfile's `prod-deps` stage runs. Lifecycle scripts are skipped
 * (`--ignore-scripts`): the check is about lock/package.json consistency, not postinstall steps.
 *
 * Usage:  node scripts/verify-admin-docker-lock.mjs [contextDir]   (default: frontend-admin)
 * Fix:    copy the two files to an empty dir, run `npm install --package-lock-only`,
 *         copy package-lock.json back. Do NOT copy the workspace root package-lock.json.
 */
import { spawnSync } from 'node:child_process';
import { copyFileSync, existsSync, mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';

const contextDir = resolve(process.argv[2] ?? 'frontend-admin');
const files = ['package.json', 'package-lock.json'];

for (const file of files) {
  if (!existsSync(join(contextDir, file))) {
    console.error(`verify-admin-docker-lock: missing ${join(contextDir, file)}`);
    process.exit(2);
  }
}

const work = mkdtempSync(join(tmpdir(), 'admin-docker-lock-'));
try {
  for (const file of files) copyFileSync(join(contextDir, file), join(work, file));

  console.log(`verify-admin-docker-lock: npm ci --omit=dev in an isolated copy of ${contextDir}`);
  // Constant command string through the shell: `npm` is npm.cmd on Windows, and this avoids the
  // args-with-shell deprecation warning (nothing here is user-controlled).
  const result = spawnSync('npm ci --omit=dev --ignore-scripts --no-audit --no-fund', {
    cwd: work,
    stdio: 'inherit',
    shell: true,
  });

  if (result.status !== 0) {
    console.error(
      '\nverify-admin-docker-lock: FAILED. frontend-admin/package-lock.json is out of sync with ' +
        'frontend-admin/package.json, so the admin Docker image (and Deploy) would fail at `npm ci --omit=dev`.\n' +
        'Fix: copy both files to an empty directory, run `npm install --package-lock-only` there, ' +
        'then copy package-lock.json back. Do not copy the workspace root package-lock.json.',
    );
    process.exit(result.status ?? 1);
  }
  console.log('verify-admin-docker-lock: OK');
} finally {
  rmSync(work, { recursive: true, force: true });
}
