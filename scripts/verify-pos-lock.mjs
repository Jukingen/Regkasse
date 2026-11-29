#!/usr/bin/env node
/**
 * Verifies that the POS lockfile is in sync with frontend/package.json, i.e. that
 * `npm ci --legacy-peer-deps --workspaces=false` (the install the POS CI and Schema jobs run) works.
 *
 * Why this exists: `frontend` is also a member of the root npm workspace. Dependabot's root entry
 * (`directory: /`) bumps `frontend/package.json` and the ROOT `package-lock.json`, but never the
 * standalone `frontend/package-lock.json`. The POS CI job caches `node_modules` keyed on
 * `frontend/package-lock.json`, so after such a PR the cache still hits, `npm ci` is skipped, and the
 * drift goes unnoticed until another job does a clean install and fails.
 *
 * This copies only package.json + package-lock.json to a temp dir (no cache, no workspace root) and
 * runs the real install. Lifecycle scripts are skipped (`--ignore-scripts`): the check is about
 * lock/package.json consistency, not postinstall steps.
 *
 * Usage:  node scripts/verify-pos-lock.mjs [dir]   (default: frontend)
 * Fix:    cd frontend && npm install --package-lock-only --legacy-peer-deps --workspaces=false
 *         then commit frontend/package-lock.json. Do NOT copy the workspace root package-lock.json.
 */
import { spawnSync } from 'node:child_process';
import { copyFileSync, existsSync, mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';

const dir = resolve(process.argv[2] ?? 'frontend');
const files = ['package.json', 'package-lock.json'];

for (const file of files) {
  if (!existsSync(join(dir, file))) {
    console.error(`verify-pos-lock: missing ${join(dir, file)}`);
    process.exit(2);
  }
}

const work = mkdtempSync(join(tmpdir(), 'pos-lock-'));
try {
  for (const file of files) copyFileSync(join(dir, file), join(work, file));

  console.log(`verify-pos-lock: npm ci --legacy-peer-deps --workspaces=false in an isolated copy of ${dir}`);
  // Constant command string through the shell: `npm` is npm.cmd on Windows (nothing here is user-controlled).
  const result = spawnSync(
    'npm ci --legacy-peer-deps --workspaces=false --ignore-scripts --no-audit --no-fund',
    { cwd: work, stdio: 'inherit', shell: true },
  );

  if (result.status !== 0) {
    console.error(
      '\nverify-pos-lock: FAILED. frontend/package-lock.json is out of sync with frontend/package.json, ' +
        'so `npm ci --legacy-peer-deps --workspaces=false` fails (POS tests and Schema jobs would break).\n' +
        'Fix: cd frontend && npm install --package-lock-only --legacy-peer-deps --workspaces=false, ' +
        'then commit frontend/package-lock.json. Typical cause: a root Dependabot PR changed frontend/package.json only.',
    );
    process.exit(result.status ?? 1);
  }
  console.log('verify-pos-lock: OK');
} finally {
  rmSync(work, { recursive: true, force: true });
}
