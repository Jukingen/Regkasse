import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import path from 'node:path';
import test from 'node:test';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');

function runScript(name) {
  return spawnSync(process.execPath, [path.join('scripts', name)], {
    cwd: root,
    encoding: 'utf8',
  });
}

test('seed:reset-demo-passwords refuses without --confirm', () => {
  const result = runScript('seed-reset-demo-passwords.mjs');
  assert.notEqual(result.status, 0);
  assert.match(result.stderr, /--confirm/);
});

test('seed:prune-dev-users refuses without --confirm', () => {
  const result = runScript('seed-prune-dev-users.mjs');
  assert.notEqual(result.status, 0);
  assert.match(result.stderr, /--confirm/);
});
